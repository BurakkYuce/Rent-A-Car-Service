using RentACar.Application.VehicleLoans;
using RentACar.Application.VehicleOrders;
using RentACar.Application.Authorization;
using RentACar.Application.Bafs;
using RentACar.Application.Bookings;
using RentACar.Application.Common;
using RentACar.Application.Customers;
using RentACar.Application.DropDefinitions;
using RentACar.Application.Expenses;
using RentACar.Application.FleetRentals;
using RentACar.Application.Finance;
using RentACar.Application.Legal;
using RentACar.Application.Locations;
using RentACar.Application.Penalties;
using RentACar.Application.Personnel;
using RentACar.Application.Regulation;
using RentACar.Application.VehicleSales;
using RentACar.Application.Vehicles;
using RentACar.Domain.Entities;
using RentACar.Domain.Enums;
using RentACar.Web.Api.Rentals;
using RentACar.Web.Identity;

namespace RentACar.Web.Reports;

/// <summary>
/// Liste export uçları (roadmap G6): GET /listeler/export/{liste}?format=excel|csv — araç/cari/fatura
/// listelerini Excel/CSV indirir (ReportExportService deseni). ViewReports. Salt-okur.
/// </summary>
public static class ListExportEndpoints
{
    public static IEndpointRouteBuilder MapListExportEndpoints(this IEndpointRouteBuilder app)
    {
        var grp = app.MapGroup("/listeler/export").RequirePermission(Permission.ViewReports);

        grp.MapGet("/{liste}", async (string liste, string? format, HttpRequest req,
            VehicleService vs, CustomerService cs, InvoiceService inv,
            PenaltyService ps, ExpenseService es, CashService cash,
            VehicleSaleService vss, VehicleOrderService asp, VehicleLoanService akr, BafService baf,
            RentalService rs, ReservationService rez, LocationService loc, DropDefinitionService drop,
            FleetRentalService fks, DueService vade, LegalCaseService hukuk,
            ReportExportService ex, PdfExportService pdf,
            Microsoft.EntityFrameworkCore.IDbContextFactory<RentACar.Infrastructure.Persistence.AppDbContext> dbf) =>
        {
            // KVKK: anonim cari bayrakları TEK yerden (ekrandaki kural) — her cari adı/iletişimi sütunu bundan geçer.
            var privacy = await CustomerPrivacy.LoadAsync(dbf, req.HttpContext.RequestAborted);

            // Same branch scope as the invoice screens.
            async Task<IReadOnlyList<T>> VisibleInvoicesAsync<T>(IReadOnlyList<T> rows, Func<T, Guid> invoiceId)
            {
                var ids = await inv.VisibleIdsAsync([.. rows.Select(invoiceId).Distinct()]);
                return [.. rows.Where(r => ids.Contains(invoiceId(r)))];
            }

            // Cari ekstre parametreli (cariId) → switch dışında; carinin defter satır-detayı + yürüyen bakiye.
            if (liste == "cari-ekstre")
            {
                var customerId = FormParse.Id(req.Query["cariId"].ToString());
                if (customerId is null) return Results.BadRequest("cariId gerekli.");
                // FAZ-65: ekrandaki filtre export'a AYNEN taşınır (gördüğün = indirdiğin).
                var statement = await cash.GetStatementAsync(customerId.Value, new CustomerStatementFilter
                {
                    Bas = FormParse.Date(req.Query["bas"].ToString()),
                    Bit = FormParse.Date(req.Query["bit"].ToString())?.AddDays(1).AddTicks(-1),
                    Doviz = NullIfEmpty(req.Query["doviz"].ToString()),
                    SourceType = NullIfEmpty(req.Query["kaynak"].ToString()),
                    KiraDurum = Enum.TryParse<RentalStatus>(req.Query["kiraDurum"].ToString(), out var kd) ? kd : null
                });
                return ExportFile(ListExportCatalog.AccountStatement(statement.Satirlar, statement.Devir), format, ex, pdf, "cari-ekstre");
            }

            // Sütun tanımları test-edilebilir katalogda (ListExportCatalog); endpoint yalnız dispatch eder.
            ExportTable? t = liste switch
            {
                "araclar" => ListExportCatalog.Vehicles(await vs.ListAsync()),
                "cariler" => ListExportCatalog.Customers(await cs.ListAsync(), privacy),
                "faturalar" => ListExportCatalog.Invoices(await VisibleInvoicesAsync(await inv.ListAsync(), i => i.Id), CustomerResolver(await cs.ListAsync()), privacy),
                "cezalar" => ListExportCatalog.Penalties(await ps.ListAsync()),
                // FAZ-63: ekrandaki arama export'a AYNEN taşınır (gördüğün = indirdiğin).
                // Şube kapsamı servis içinde ayrıca uygulanır — filtre onu genişletemez.
                "giderler" => ListExportCatalog.Expenses(await es.ListAsync(new ExpenseFilter
                {
                    Ara = NullIfEmpty(req.Query["ara"].ToString()),
                    Plaka = NullIfEmpty(req.Query["plaka"].ToString()),
                    CariId = FormParse.Id(req.Query["cariId"].ToString()),
                    Tip = Enum.TryParse<ExpenseType>(req.Query["tip"].ToString(), out var gt) ? gt : null,
                    Sube = NullIfEmpty(req.Query["sube"].ToString()),
                    Bas = FormParse.Date(req.Query["bas"].ToString()),
                    Bit = FormParse.Date(req.Query["bit"].ToString())?.AddDays(1).AddTicks(-1)
                })),
                // FAZ-52: fatura satır detayı — ekrandaki filtre export'a AYNEN taşınır.
                "fatura-detaylari" => ListExportCatalog.InvoiceDetails(await VisibleInvoicesAsync(await inv.ListLinesAsync(
                    new RentACar.Application.Finance.InvoiceLineRowFilter
                    {
                        CariId = FormParse.Id(req.Query["cariId"].ToString()),
                        Ara = NullIfEmpty(req.Query["ara"].ToString()),
                        Plaka = NullIfEmpty(req.Query["plaka"].ToString()),
                        Ofis = NullIfEmpty(req.Query["ofis"].ToString()),
                        Bas = FormParse.Date(req.Query["bas"].ToString()),
                        Bit = FormParse.Date(req.Query["bit"].ToString())?.AddDays(1).AddTicks(-1),
                        IptalleriGizle = req.Query["iptal"].ToString() == "gizle"
                    }), r => r.FaturaId), privacy),
                // FAZ-67: export ekranla AYNI kaynaktan (cari adı/kodu çözümlü) ve ekrandaki
                // süzgeçlerle beslenir — "gördüğün = indirdiğin".
                "nakit-islemler" => ListExportCatalog.CashTransactions(await cash.SearchTransactionsAsync(new CashFilter
                {
                    Ara = NullIfEmpty(req.Query["q"].ToString()),
                    Tip = Enum.TryParse<CashTransactionType>(req.Query["tip"].ToString(), out var nkTip) ? nkTip : null,
                    Hesap = Enum.TryParse<LedgerAccountType>(req.Query["hesap"].ToString(), out var nkHes) ? nkHes : null,
                    Kanal = NullIfEmpty(req.Query["kanal"].ToString()),
                    Bas = FormParse.Date(NullIfEmpty(req.Query["bas"].ToString())),
                    Bit = FormParse.Date(NullIfEmpty(req.Query["bit"].ToString()))?.AddDays(1).AddTicks(-1),
                    EnFazla = 5000
                }), privacy),
                "arac-satislari" => ListExportCatalog.VehicleSales(await vss.ListAsync()),
                // FAZ-17: ekrandaki filtre export'a AYNEN taşınır (giderler/AracKredi deseni) —
                // kullanıcı gördüğü listeyi indirir, sessizce tüm tabloyu değil.
                "arac-siparisleri" => ListExportCatalog.VehicleOrders(
                    await asp.SearchAsync(new VehicleOrderFilter
                    {
                        CariId = FormParse.Id(req.Query["cariF"].ToString()),
                        Ara = NullIfEmpty(req.Query["araF"].ToString()),
                        Arac = NullIfEmpty(req.Query["aracF"].ToString()),
                        DosyaNo = NullIfEmpty(req.Query["dosyaF"].ToString()),
                        Durum = Enum.TryParse<OrderStatus>(req.Query["durumF"].ToString(), out var sd) ? sd : null,
                        Bas = FormParse.Date(req.Query["bas"].ToString()),
                        Bit = FormParse.Date(req.Query["bit"].ToString())?.AddDays(1).AddTicks(-1)
                    }), privacy,
                    CustomerResolver(await cs.ListAsync()), LoanResolver(await akr.ListAsync())),
                // FAZ-13: ekrandaki filtre export'a AYNEN taşınır (giderler deseni) — kullanıcı
                // gördüğü listeyi indirir, sessizce tüm tabloyu değil.
                "arac-kredileri" => ListExportCatalog.VehicleLoans(
                    await akr.SearchAsync(new VehicleLoanFilter
                    {
                        CariId = FormParse.Id(req.Query["cariF"].ToString()),
                        Plaka = NullIfEmpty(req.Query["plakaF"].ToString()),
                        DosyaNo = NullIfEmpty(req.Query["dosyaF"].ToString()),
                        Durum = Enum.TryParse<LoanStatus>(req.Query["durumF"].ToString(), out var kd) ? kd : null,
                        Bas = FormParse.Date(req.Query["bas"].ToString()),
                        Bit = FormParse.Date(req.Query["bit"].ToString())?.AddDays(1).AddTicks(-1)
                    }), privacy,
                    CustomerResolver(await cs.ListAsync()), PlateResolver(await vs.ListAsync())),
                "baflar" => ListExportCatalog.Bafs(await baf.ListAsync()),
                // F4.2: SPA kira listesinin süzgeçleri export'a AYNEN taşınır (gördüğün = indirdiğin) —
                // parametre adları ve kurallar /api/ui/v1/kiralar ile TEK kaynaktan (KiraListeFiltresi).
                // Parametresiz çağrı (Blazor listesinin bağlantısı) eskisi gibi TÜM kiralar. Şube kapsamı
                // serviste ayrıca uygulanır — filtre onu genişletemez.
                "kiralar" => ListExportCatalog.Rentals(await rs.SearchAsync(RentalExportFilter(req.Query)), privacy),
                // FAZ-48: ekrandaki süzgeç export'a AYNEN taşınır (gördüğün = indirdiğin).
                // Şube kapsamı servis içinde ayrıca uygulanır — filtre onu genişletemez.
                "rezervasyonlar" => ListExportCatalog.Reservations(await rez.SearchAsync(new ReservationFilter
                {
                    Query = NullIfEmpty(req.Query["ara"].ToString()),
                    Durum = Enum.TryParse<ReservationStatus>(req.Query["durum"].ToString(), out var rzd) ? rzd : null,
                    TarihMin = FormParse.Date(req.Query["bas"].ToString()),
                    TarihMax = FormParse.Date(req.Query["bit"].ToString())?.AddDays(1).AddTicks(-1),
                    Kaynak = NullIfEmpty(req.Query["kaynak"].ToString())
                }), privacy),
                "lokasyonlar" => ListExportCatalog.Locations(await loc.ListAsync()),
                "drop-tanimlari" => ListExportCatalog.DropDefinitions(await drop.ListAsync()),
                "filo-kiralama" => ListExportCatalog.FleetRentals(await fks.ListAsync(),
                    PlateResolver(await vs.ListAsync()), CustomerResolver(await cs.ListAsync()), privacy),
                "vade" => ListExportCatalog.Dues(await vade.GetAllAsync(ct: default),
                    PlateResolver(await vs.ListAsync())),
                // FAZ-41: ekrandaki süzgeç export'a AYNEN taşınır (gördüğün = indirdiğin).
                "hukuk" => ListExportCatalog.LegalCases(await hukuk.SearchAsync(new LegalCaseFilter
                {
                    CariId = FormParse.Id(req.Query["cariId"].ToString()),
                    Bas = FormParse.Date(req.Query["bas"].ToString()),
                    Bit = FormParse.Date(req.Query["bit"].ToString())?.AddDays(1).AddTicks(-1),
                    FaturaNo = NullIfEmpty(req.Query["faturaNo"].ToString()),
                    DosyaNo = NullIfEmpty(req.Query["dosyaNo"].ToString()),
                    Ara = NullIfEmpty(req.Query["ara"].ToString()),
                    Tur = Enum.TryParse<LegalType>(req.Query["tur"].ToString(), out var ht) ? ht : null,
                    Durum = Enum.TryParse<LegalStatus>(req.Query["durum"].ToString(), out var hd) ? hd : null
                }), privacy),
                _ => null
            };
            if (t is null) return Results.NotFound();
            return ExportFile(t, format, ex, pdf, liste);
        });

        // Personel export AYRI grup — HASSAS PII (TC + maaş) → ManageUsers (Admin) gate'i (ViewReports YETMEZ).
        // KVKK: docs/ops/kvkk-export-notu.md. decrypt cipher'ları bellekte çözer; erişim Serilog request-log'unda izlenir.
        var staff = app.MapGroup("/listeler/export-personel").RequirePermission(Permission.ManageUsers);
        staff.MapGet("/", async (PersonnelService ps, ISecretProtector secrets, ReportExportService ex, PdfExportService pdf, string? format) =>
        {
            var t = ListExportCatalog.Personnel(await ps.ListAsync(), c => secrets.Unprotect(c));
            return ExportFile(t, format, ex, pdf, "personel");
        });

        return app;
    }

    /// <summary>Ortak dispatch: ?format=excel(default)|csv|pdf → ExportTable'ı ilgili byte'a çevirip File döner.
    /// PDF PdfExportService.Table (Excel/CSV ile AYNI veri; generic tablo renderer). TÜM liste export'ları buradan.</summary>
    internal static IResult ExportFile(ExportTable t, string? format, ReportExportService ex, PdfExportService pdf, string name)
    {
        var fmt = (format ?? "excel").Trim().ToLowerInvariant();
        return fmt switch
        {
            "csv" => Results.File(ex.Csv(t.Headers, t.Rows), "text/csv", $"{name}.csv"),
            "pdf" => Results.File(pdf.Table(t.Sheet, t.Headers, t.Rows), "application/pdf", $"{name}.pdf"),
            _ => Results.File(ex.Xlsx(t.Sheet, t.Headers, t.Rows),
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"{name}.xlsx")
        };
    }

    /// <summary>
    /// Kira export süzgeci: SPA listesinin gönderdiği adlar (<c>q, durum, fatura, tarihTuru, basMin, basMax, ofis,
    /// ofisDurum, sahip, grup, kaynak, personelId</c>) → <see cref="RentalApi.RentalListFilter"/> (API ile AYNI
    /// dönüşüm: İstanbul günü, enum adı). Tanımsız enum adı <see cref="ValidationException"/> (sessizce "filtre yok"a
    /// düşüp tüm listeyi indirtmez); biçimsiz tarih/bayrak/kimlik yok sayılır (SPA bunları zaten üretmez).
    /// </summary>
    internal static RentalFilter RentalExportFilter(IQueryCollection q) => new RentalApi.RentalListFilter
    {
        Q = NullIfEmpty(q["q"].ToString()),
        Durum = NullIfEmpty(q["durum"].ToString()),
        Fatura = bool.TryParse(q["fatura"].ToString(), out var invoice) ? invoice : null,
        TarihTuru = NullIfEmpty(q["tarihTuru"].ToString()),
        BasMin = Day(q["basMin"].ToString()),
        BasMax = Day(q["basMax"].ToString()),
        Ofis = NullIfEmpty(q["ofis"].ToString()),
        OfisDurum = NullIfEmpty(q["ofisDurum"].ToString()),
        Sahip = NullIfEmpty(q["sahip"].ToString()),
        Grup = NullIfEmpty(q["grup"].ToString()),
        Kaynak = NullIfEmpty(q["kaynak"].ToString()),
        PersonelId = Guid.TryParse(q["personelId"].ToString(), out var pid) ? pid : null,
    }.ToFilter();

    private static DateOnly? Day(string? s)
        => DateOnly.TryParseExact(s, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.None, out var g) ? g : null;

    /// <summary>Boş/whitespace sorgu değeri → null (filtre alanı "verilmemiş" sayılsın).</summary>
    private static string? NullIfEmpty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s;

    // FK→ad çözücüler (filo-kiralama/vade export'ları için): liste bir kez çekilip dict'e alınır.
    private static Func<Guid, string?> PlateResolver(IReadOnlyList<Vehicle> vehicles)
    {
        var d = vehicles.ToDictionary(x => x.Id, x => (string?)x.Plaka);
        return id => d.TryGetValue(id, out var p) ? p : null;
    }

    private static Func<Guid, string?> CustomerResolver(IReadOnlyList<Customer> customers)
    {
        var d = customers.ToDictionary(x => x.Id, x => (string?)x.DisplayName);
        return id => d.TryGetValue(id, out var n) ? n : null;
    }

    /// <summary>FAZ-17: sipariş export'unda Kredi_No kolonu — kredi Id'si yerine "KR-000001 — Banka".</summary>
    private static Func<Guid, string?> LoanResolver(IReadOnlyList<AracKredi> loans)
    {
        var d = loans.ToDictionary(x => x.Id, x => (string?)$"{x.No} — {x.BankaAdi}");
        return id => d.TryGetValue(id, out var n) ? n : null;
    }
}
