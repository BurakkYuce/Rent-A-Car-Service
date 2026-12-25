using RentACar.Api.Common;
using RentACar.Api.Dtos;
using RentACar.Application.Authorization;
using RentACar.Application.Bookings;
using RentACar.Application.Common;
using RentACar.Application.ExchangeRates;
using RentACar.Application.Finance;
using RentACar.Domain.Common;

namespace RentACar.Api.Endpoints;

/// <summary>
/// Finans JSON API: tahsilat/ödeme/virman/ters kayıt + cari bakiye/ekstre + fatura. Tüm grup
/// FinanceWrite (Admin/Yönetici/Muhasebe) → yetkisiz 403, token yok 401. Para mantığı mevcut
/// (adversarial-incelenmiş) CashService/InvoiceService'tedir; API yalnız taşıma + DTO. Tenant
/// izolasyonu JWT→ApiIdentity→RLS; dengesizlik/geçersizlik → 400.
/// <para><b>Duplicate submission:</b> collect/pay/transfer require the <c>Idempotency-Key</c> header (400 without it).
/// Repeating a key: collect/pay give 409 <c>duplicate_submission</c>; transfer gives 200 for the same content (no write) and
/// 409 for different content. Reversal (second → 409) and invoice from rental (no new charge → 400) are structurally
/// protected and need no header.</para>
/// <para><b>Branch scope and limits:</b> same shared rules as the web (<see cref="CashEntryRules"/>, <see cref="MoneyInputRules"/>).</para>
/// </summary>
public static class FinanceApi
{
    public static IEndpointRouteBuilder MapFinanceApi(this IEndpointRouteBuilder app)
    {
        var grp = app.MapGroup("/api/v1/finance").WithTags("Finance").RequirePermission(Permission.FinanceWrite);

        // ---- Nakit ----
        grp.MapGet("/cash", async (CashService svc, CancellationToken ct) =>
            Results.Ok((await svc.ListAsync(ct)).Select(CashTransactionResponse.From)));

        grp.MapGet("/cash/{id:guid}", async (Guid id, CashService svc, CancellationToken ct) =>
            await svc.GetAsync(id, ct) is { } t ? Results.Ok(CashTransactionResponse.From(t)) : CashNotFound());

        grp.MapPost("/cash/collect", async (CashRequest req, HttpContext http, CashService svc, RentalService rentals,
            ExchangeRateResolver rates, CancellationToken ct) =>
        {
            var id = await svc.CollectAsync(await CashEntryAsync(req, http, collection: true, rentals, rates, ct), ct);
            return Results.Created($"/api/v1/finance/cash/{id}", CashTransactionResponse.From((await svc.GetAsync(id, ct))!));
        });

        grp.MapPost("/cash/pay", async (CashRequest req, HttpContext http, CashService svc, RentalService rentals,
            ExchangeRateResolver rates, CancellationToken ct) =>
        {
            var id = await svc.PayAsync(await CashEntryAsync(req, http, collection: false, rentals, rates, ct), ct);
            return Results.Created($"/api/v1/finance/cash/{id}", CashTransactionResponse.From((await svc.GetAsync(id, ct))!));
        });

        grp.MapPost("/cash/transfer", async (TransferRequest req, HttpContext http, CashService svc, ExchangeRateResolver rates, CancellationToken ct) =>
        {
            var key = IdempotencyHeader.RequiredKey(http);
            var currency = MoneyInputRules.Money(req.Tutar, req.Doviz, req.Kur);
            await MoneyInputRules.ResolvedBaseAsync(rates, req.Tutar, currency, req.Kur, date: null, ct);
            MoneyInputRules.Text(req.MakbuzNo, 32, "makbuzNo");
            MoneyInputRules.Text(req.Sube, 128, "sube");
            MoneyInputRules.Text(req.Aciklama, 512, "aciklama");
            await svc.TransferAsync(req.Kaynak, req.Hedef, req.Tutar, currency, req.Kur, req.Aciklama, operationKey: key,
                sourceAccountId: req.KaynakHesapId, targetAccountId: req.HedefHesapId,
                receiptNo: req.MakbuzNo, branch: req.Sube, ct: ct);   // FAZ-50
            return Results.Ok(new { transferred = true });
        });

        grp.MapPost("/cash/{id:guid}/reverse", async (Guid id, CashService svc, RentalService rentals, ICurrentUser user, CancellationToken ct) =>
        {
            if (await svc.GetAsync(id, ct) is { } tx) await CashEntryRules.RequireReversalInScopeAsync(tx, rentals, user, ct);
            var reversalId = await svc.ReverseAsync(id, ct);
            return Results.Created($"/api/v1/finance/cash/{reversalId}", CashTransactionResponse.From((await svc.GetAsync(reversalId, ct))!));
        }).RequirePermission(Permission.FinanceReverse); // on top of the group gate; same as the service

        // ---- Cari bakiye / ekstre ----
        grp.MapGet("/customers/{cariId:guid}/balance", async (Guid cariId, CashService svc, CancellationToken ct) =>
            Results.Ok(new { cariId, bakiye = await svc.GetAccountBalanceAsync(cariId, ct) }));

        grp.MapGet("/customers/{cariId:guid}/statement", async (Guid cariId, CashService svc, CancellationToken ct) =>
            Results.Ok((await svc.GetStatementAsync(cariId, ct: ct)).Satirlar.Select(LedgerEntryResponse.From)));

        // ---- Fatura ----
        grp.MapGet("/invoices", async (InvoiceService svc, CancellationToken ct) =>
        {
            var invoices = await svc.ListAsync(ct);
            var visible = await svc.VisibleIdsAsync([.. invoices.Select(i => i.Id)], ct);
            return Results.Ok(invoices.Where(i => visible.Contains(i.Id)).Select(InvoiceResponse.From));
        });

        grp.MapGet("/invoices/{id:guid}", async (Guid id, InvoiceService svc, CancellationToken ct) =>
        {
            if (await svc.GetAsync(id, ct) is not { } invoice)
                return Results.Json(new ApiError("not_found", "Fatura bulunamadı."), statusCode: StatusCodes.Status404NotFound);
            await svc.RequireInScopeAsync(id, ct);
            return Results.Ok(InvoiceResponse.From(invoice));
        });

        grp.MapPost("/invoices/from-rental/{rentalId:guid}", async (Guid rentalId, InvoiceService svc, RentalService rentals, CancellationToken ct,
            decimal? kdvRate = null) =>
        {
            // İstemci-kontrollü kdvRate sınırı (0..1) → geçersizse 400 (adversarial: negatif 500'e kaçmasın).
            if (kdvRate is < 0m or > 1m)
                throw new ValidationException("KDV oranı 0 ile 1 arasında olmalıdır.");
            await CashEntryRules.RentalInScopeAsync(rentals, rentalId, ct, "rentalId"); // CreateFromRentalAsync has no branch check
            var id = await svc.CreateFromRentalAsync(rentalId, kdvRate, ct: ct);
            return Results.Created($"/api/v1/finance/invoices/{id}", InvoiceResponse.From((await svc.GetAsync(id, ct))!));
        });

        return app;
    }

    private static async Task<CashInput> CashEntryAsync(CashRequest req, HttpContext http, bool collection,
        RentalService rentals, ExchangeRateResolver rates, CancellationToken ct)
    {
        var input = req.ToInput(IdempotencyHeader.RequiredKey(http));
        await CashEntryRules.PrepareAsync(input, collection, rentals, ct, rentalField: "rentalId");
        await MoneyInputRules.ResolvedBaseAsync(rates, input.Tutar, input.Doviz, input.Kur, input.Tarih, ct);
        return input;
    }

    private static IResult CashNotFound()
        => Results.Json(new ApiError("not_found", "İşlem bulunamadı."), statusCode: StatusCodes.Status404NotFound);
}
