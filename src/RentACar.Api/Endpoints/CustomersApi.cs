using RentACar.Api.Common;
using RentACar.Api.Dtos;
using RentACar.Application.Authorization;
using RentACar.Application.Common;
using RentACar.Application.Customers;
using RentACar.Domain.Entities;
using RentACar.Domain.Enums;

namespace RentACar.Api.Endpoints;

/// <summary>Cari JSON CRUD. Okuma: OperationsWrite, FinanceWrite ya da ViewReports (web ile aynı); yazma: OperationsWrite; silme: OperationsDelete. Tenant izolasyonu
/// JWT → ApiIdentity → RLS. Benzersizlik ihlali (TC/Vergi No) → 409 (hata zarfı). KVKK view: <see cref="CustomerResponse"/>.</summary>
public static class CustomersApi
{
    private static readonly Permission[] ReadPermissions = [Permission.OperationsWrite, Permission.FinanceWrite, Permission.ViewReports];

    public static IEndpointRouteBuilder MapCustomersApi(this IEndpointRouteBuilder app)
    {
        var grp = app.MapGroup("/api/v1/customers").WithTags("Customers").RequireAuthorization();

        // Sayfalı + aramalı liste: ?q=&page=&pageSize=
        grp.MapGet("/", async (CustomerService svc, CancellationToken ct,
            string? q = null, int page = 1, int pageSize = 20) =>
        {
            var filter = new CustomerFilter { Query = q, Page = page, PageSize = pageSize };
            return Results.Ok(PagedResponse.From(await svc.SearchAsync(filter, ct), CustomerResponse.From));
        }).RequireAnyPermission(ReadPermissions);

        grp.MapGet("/{id:guid}", async (Guid id, CustomerService svc, CancellationToken ct) =>
            await svc.GetAsync(id, ct) is { } c
                ? Results.Ok(CustomerResponse.From(c))
                : NotFound())
            .RequireAnyPermission(ReadPermissions);

        grp.MapPost("/", async (CustomerRequest req, CustomerService svc, CancellationToken ct) =>
        {
            var id = await svc.CreateAsync(req.ToInput(), ct);
            var created = await svc.GetAsync(id, ct);
            return Results.Created($"/api/v1/customers/{id}", CustomerResponse.From(created!));
        }).RequirePermission(Permission.OperationsWrite);

        grp.MapPut("/{id:guid}", async (Guid id, CustomerRequest req, CustomerService svc, CancellationToken ct) =>
        {
            // Version is read BEFORE the record: a change between merge and write gives 409 instead of restoring old values.
            var version = await svc.GetVersionAsync(id, ct);
            var stored = await svc.GetAsync(id, ct);
            if (version is null || stored is null) return NotFound();
            RequireMergeable(stored, req);
            return await svc.UpdateAsync(id, req.ToInput(stored), version, ct)
                ? Results.Ok(CustomerResponse.From((await svc.GetAsync(id, ct))!))
                : NotFound();
        }).RequirePermission(Permission.OperationsWrite);

        grp.MapDelete("/{id:guid}", async (Guid id, CustomerService svc, CancellationToken ct) =>
            await svc.DeleteAsync(id, ct)
                ? Results.NoContent()
                : NotFound())
            .RequirePermission(Permission.OperationsDelete);

        return app;
    }

    /// <summary>
    /// Rejects a PUT that would silently lose or expose a hidden value (same as the web card): an undecryptable number would
    /// look empty and be wiped; switching individual → corporate would return the hidden tax number (maybe a national id).
    /// </summary>
    private static void RequireMergeable(Customer stored, CustomerRequest req)
    {
        static bool Unreadable(string? cipher, string? plain) => !string.IsNullOrEmpty(cipher) && string.IsNullOrEmpty(plain);
        if (req.TcKimlik is null && Unreadable(stored.TcKimlikEnc, stored.TcKimlik))
            throw new ValidationException("Kayıtlı TC Kimlik No okunamadı; yeniden girin ya da temizleyin.", "tcKimlik");
        if (Unreadable(stored.EhliyetNoEnc, stored.EhliyetNo) || Unreadable(stored.PasaportNoEnc, stored.PasaportNo))
            throw new ValidationException("Kayıtlı ehliyet/pasaport no okunamadı; kaydı yönetim arayüzünden düzeltin.");
        if (stored.Tip == CustomerType.Bireysel && req.Tip != CustomerType.Bireysel
            && req.VergiNo is null && !string.IsNullOrEmpty(stored.VergiNo))
            throw new ValidationException("Tür değişikliğinde vergi no yeniden girilmeli.", "vergiNo");
    }

    private static IResult NotFound()
        => Results.Json(new ApiError("not_found", "Cari bulunamadı."), statusCode: StatusCodes.Status404NotFound);
}
