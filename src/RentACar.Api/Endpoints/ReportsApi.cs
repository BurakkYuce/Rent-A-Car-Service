using Microsoft.EntityFrameworkCore;
using RentACar.Application.Authorization;
using RentACar.Application.Customers;
using RentACar.Application.Reporting;
using RentACar.Api.Common;
using RentACar.Domain.Common;
using RentACar.Domain.Enums;
using RentACar.Infrastructure.Persistence;

namespace RentACar.Api.Endpoints;

/// <summary>Salt-okunur raporlar (JSON). ViewReports (Admin/Yönetici/Muhasebe), closed to a branch-restricted user; tenant izolasyonu
/// JWT→RLS ile otomatik. ReportService DTO'ları döner (entity sızdırmaz); customer names/contacts go through <see cref="CustomerMask"/>.</summary>
public static class ReportsApi
{
    public static IEndpointRouteBuilder MapReportsApi(this IEndpointRouteBuilder app)
    {
        var grp = app.MapGroup("/api/v1/reports").WithTags("Reports").RequirePermission(Permission.ViewReports)
            .AddEndpointFilter(UtcDates.Filter) // from/to/asOf sorgu tarihleri DB'ye UTC gider
            // Every report here is firm-wide, as on the web. A branch-narrowed report must not be added to this group.
            .AddEndpointFilter((ctx, next) =>
            {
                BranchScope.RequireFirmWide(ctx.HttpContext.RequestServices.GetRequiredService<ICurrentUser>());
                return next(ctx);
            });

        grp.MapGet("/kasa-banka", async (DateTimeOffset? from, DateTimeOffset? to, ReportService svc, CancellationToken ct) =>
            Results.Ok(await svc.GetCashBankSummaryAsync(from, to, ct)));

        // FAZ-50: hesapId opsiyonel — boş: türün tümü, Guid.Empty: "hesap belirtilmemiş" (legacy) kova.
        grp.MapGet("/account-ledger", async (ReportService svc, IDbContextFactory<AppDbContext> dbf, CancellationToken ct,
            LedgerAccountType type = LedgerAccountType.Kasa, DateTimeOffset? from = null, DateTimeOffset? to = null,
            Guid? hesapId = null) =>
        {
            var mask = await dbf.LoadCustomerMaskAsync(null, ct);
            return Results.Ok((await svc.GetAccountLedgerAsync(type, from, to, hesapId, ct))
                .Select(r => r with { CariAd = mask.NameOrNull(r.CariAd) }));
        });

        // FAZ-50: hesap-bazlı kasa/banka özeti (her FinancialAccount ayrı satır + legacy kova).
        grp.MapGet("/kasa-banka/hesaplar", async (DateTimeOffset? from, DateTimeOffset? to, ReportService svc, CancellationToken ct) =>
            Results.Ok(await svc.GetAccountBasedSummaryAsync(from, to, ct)));

        grp.MapGet("/gelir-gider", async (DateTimeOffset? from, DateTimeOffset? to, ReportService svc, CancellationToken ct) =>
            Results.Ok(await svc.GetRevenueExpenseAsync(from, to, ct)));

        // FAZ-62: filtre parametreleri opsiyonel — hiçbiri verilmezse davranış eskisiyle AYNI.
        // `min` string alınır: boş "?min=" ile gelen istek decimal? bağlamasında 400 verirdi.
        grp.MapGet("/cari-bakiye", async (
            ReportService svc, IDbContextFactory<AppDbContext> dbf, CancellationToken ct,
            string? ara = null, string? ozelKod = null, string? sinif = null, string? doviz = null,
            string? tip = null, string? bakiye = null, string? min = null) =>
        {
            var rows = await svc.GetAccountBalancesAsync(new CariBakiyeFilter
            {
                Ara = ara, OzelKod = ozelKod, Sinif = sinif, Doviz = doviz,
                Kurumsal = tip switch { "kurumsal" => true, "bireysel" => false, _ => (bool?)null },
                BakiyeTuru = bakiye,
                MinTutar = decimal.TryParse(min, System.Globalization.NumberStyles.Number,
                    System.Globalization.CultureInfo.InvariantCulture, out var m) ? m : null
            }, ct);
            var mask = await dbf.LoadCustomerMaskAsync(rows.Select(r => r.CariId), ct);
            return Results.Ok(rows.Select(r => r with
            {
                Ad = mask.Name(r.CariId, r.Ad), Telefon = mask.Phone(r.CariId, r.Telefon), Email = mask.Email(r.CariId, r.Email),
            }));
        });

        grp.MapGet("/aging", async (DateTimeOffset? asOf, ReportService svc, IDbContextFactory<AppDbContext> dbf, CancellationToken ct) =>
        {
            var rows = await svc.GetAgingAsync(asOf ?? DateTimeOffset.UtcNow, ct);
            var mask = await dbf.LoadCustomerMaskAsync(rows.Select(r => r.CariId), ct);
            return Results.Ok(rows.Select(r => r with { Ad = mask.Name(r.CariId, r.Ad) }));
        });

        grp.MapGet("/filo", async (ReportService svc, CancellationToken ct) =>
            Results.Ok(await svc.GetFleetUtilizationAsync(ct)));

        grp.MapGet("/servis-maliyet", async (DateTimeOffset? from, DateTimeOffset? to, ReportService svc, CancellationToken ct) =>
            Results.Ok(await svc.GetServiceCostSummaryAsync(from, to, ct)));

        // FAZ-79: kaynak/sipp filtreleri + kdvDurum (salt gösterim) eklendi; mevcut sorgu-dizesi çağrıları
        // (from/to/sube/grup/plaka) aynen çalışır ve AYNI Gelir/Gider/NetKar'ı döndürür.
        grp.MapGet("/karlilik", async (ReportService svc, IDbContextFactory<AppDbContext> dbf, CancellationToken ct,
            DateTimeOffset? from = null, DateTimeOffset? to = null, string? sube = null, string? grup = null,
            string? plaka = null, string? kaynak = null, string? sipp = null, bool kdvDahil = false) =>
        {
            var report = await svc.GetProfitabilityAsync(from, to, sube, grup, plaka, kaynak, sipp,
                kdvDahil ? VatStatus.KdvDahil : VatStatus.Kdvsiz, ct);
            var mask = await dbf.LoadCustomerMaskAsync(null, ct);
            return Results.Ok(report with { Satirlar = report.Satirlar.Select(r => r with { CariAd = mask.NameOrNull(r.CariAd) }).ToList() });
        });

        return app;
    }
}
