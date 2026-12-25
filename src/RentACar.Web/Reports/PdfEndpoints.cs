using RentACar.Application.Authorization;
using RentACar.Application.DocumentTemplates;
using RentACar.Application.Bookings;
using RentACar.Application.Customers;
using RentACar.Application.Finance;
using RentACar.Application.TenantSettings;
using RentACar.Domain.Enums;
using RentACar.Web.Identity;

namespace RentACar.Web.Reports;

/// <summary>PDF indirme uçları (roadmap F4 + PR-C): kira sözleşmesi + fatura + tahsilat/ödeme makbuzu.
/// Salt-okur GET (antiforgery gerekmez). Fatura/makbuz TenantSettings'ten firma markası + logo taşır.</summary>
public static class PdfEndpoints
{
    /// <summary>TenantSettings'ten PDF marka bilgisi (logo + firma) kur.
    /// PR-A: basılamayacak logo (absürt küçük / ölçüsü okunamayan) null'lanır → PDF'in metin
    /// fallback'i devreye girer. Fatura/makbuz `PdfMarka`'yı BURADA kuruyor, `SozlesmeService`'ten
    /// ayrı — bu yüzden kapı iki yerde de açıkça uygulanmak zorunda (tek yerde sanılırsa fatura
    /// başlığı lekeyi basmaya devam ederdi).</summary>
    // Read from the repository: TenantSettingsService needs ManageUsers, so accountants could not open the PDF.
    private static async Task<PdfMarka> BrandAsync(ITenantSettingsRepository settings, CancellationToken ct)
    {
        var s = await settings.GetAsync(ct) ?? new Domain.Entities.TenantSettings();
        var logo = RentACar.Application.Common.LogoValidationRules.IsPrintable(s.LogoBytes) ? s.LogoBytes : null;
        return new PdfMarka(logo, s.FirmaUnvan, s.FirmaMarka, s.FirmaAdres, s.FirmaTel, s.FirmaVergiDairesi, s.FirmaVergiNo);
    }

    public static IEndpointRouteBuilder MapPdfEndpoints(this IEndpointRouteBuilder app)
    {
        var rentals = app.MapGroup("/kiralar").RequirePermission(Permission.OperationsWrite);

        // VARSAYILAN: tarayıcıda GÖRÜNTÜLE (inline — her tıklama indirme klasörünü doldurmasın; oradan
        // yazdırılabilir/kaydedilebilir). ?indir=1 → klasik dosya indirme (Content-Disposition: attachment).
        rentals.MapGet("/{id:guid}/pdf", async (Guid id, ContractService sozlesme, PdfExportService pdf, string? indir, CancellationToken ct) =>
        {
            var s = await sozlesme.GetAsync(id, ct); // HTML-print ile AYNI view-model (içerik tek kaynak)
            if (s is null) return Results.NotFound();
            var bytes = pdf.Contract(s);
            return indir == "1"
                ? Results.File(bytes, "application/pdf", $"{s.SozlesmeNo}.pdf")
                : Results.File(bytes, "application/pdf");
        });

        // Örnek (şablon) sözleşme PDF'i — gerçek kira gerekmez; RentPro markalı numune (OrnekSozlesme.Ornek()).
        // Gerçek sözleşmeyle AYNI renderer (PdfExportService.Contract) → çıktı formatı tek kaynak.
        rentals.MapGet("/ornek-sozlesme/pdf", (PdfExportService pdf, string? indir) =>
            indir == "1"
                ? Results.File(pdf.Contract(SampleContract.Sample()), "application/pdf", "ornek-sozlesme.pdf")
                : Results.File(pdf.Contract(SampleContract.Sample()), "application/pdf"));

        var finance = app.MapGroup("/faturalar").RequirePermission(Permission.FinanceWrite);
        finance.MapGet("/{id:guid}/pdf", async (Guid id, InvoiceService svc, CustomerService cs,
            ITenantSettingsRepository ts, DocumentTemplateResolver sablon, PdfExportService pdf, string? indir, CancellationToken ct) =>
        {
            var inv = await svc.GetAsync(id, ct);
            if (inv is null) return Results.NotFound();
            await svc.RequireInScopeAsync(id, ct);
            var account = await cs.GetAsync(inv.CariId, ct);
            var bytes = pdf.Invoice(inv, await BrandAsync(ts, ct), account?.DisplayName,
                await sablon.DefaultAsync(BelgeTuru.Fatura, ct));
            return indir == "1"
                ? Results.File(bytes, "application/pdf", $"{inv.No}.pdf")
                : Results.File(bytes, "application/pdf");
        });

        // PR-C: tahsilat/ödeme makbuzu PDF (CashTransaction'dan; markalı).
        app.MapGroup("/kasa").RequirePermission(Permission.FinanceWrite)
            .MapGet("/makbuz/{id:guid}/pdf", async (Guid id, CashService cash, CustomerService cs,
                ITenantSettingsRepository ts, DocumentTemplateResolver sablon, PdfExportService pdf, string? indir, CancellationToken ct) =>
            {
                var tx = await cash.GetAsync(id, ct);
                if (tx is null) return Results.NotFound();
                var account = await cs.GetAsync(tx.CariId, ct);
                var bytes = pdf.CollectionReceipt(tx, await BrandAsync(ts, ct), account?.DisplayName,
                    await sablon.DefaultAsync(BelgeTuru.Makbuz, ct));
                return indir == "1"
                    ? Results.File(bytes, "application/pdf", $"makbuz-{tx.No}.pdf")
                    : Results.File(bytes, "application/pdf");
            });

        return app;
    }
}
