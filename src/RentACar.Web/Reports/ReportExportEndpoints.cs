using Microsoft.EntityFrameworkCore;
using RentACar.Application.Authorization;
using RentACar.Application.Reporting;
using RentACar.Domain.Enums;
using RentACar.Infrastructure.Persistence;
using RentACar.Web.Api.Reports;
using RentACar.Web.Identity;

namespace RentACar.Web.Reports;

/// <summary>Rapor export uçları (roadmap B1): GET /raporlar/export/{rapor}?format=excel|csv&amp;from=&amp;to=&amp;asOf=&amp;gun=&amp;hesap=.
/// Salt-okur → ViewReports. Veri ReportService'ten, byte[] ReportExportService'ten.</summary>
public static class ReportExportEndpoints
{
    private sealed record Table(string Sheet, IReadOnlyList<string> Headers, IReadOnlyList<object?[]> Rows);

    public static IEndpointRouteBuilder MapReportExportEndpoints(this IEndpointRouteBuilder app)
    {
        var grp = app.MapGroup("/raporlar/export").RequirePermission(Permission.ViewReports);

        grp.MapGet("/{rapor}", async (string rapor, HttpRequest req, ReportService rs, ReportExportService ex, PdfExportService pdf,
            RentACar.Application.FinancialAccounts.FinancialAccountService fas, IDbContextFactory<AppDbContext> dbf) =>
        {
            // KVKK: cari adı/iletişimi ekrandaki TEK kuralla (CustomerMask) — export ham DisplayName yazıyordu.
            // Ad kümesi tabanlı maske tembel yüklenir (adı olmayan raporlar ek sorgu yapmaz).
            var ct = req.HttpContext.RequestAborted;
            CustomerMask? nameMask = null;
            async Task<CustomerMask> NameMask() => nameMask ??= await CustomerMask.LoadAsync(dbf, null, ct);

            // Tarihler EKRANLA AYNI kuralla çözülür (Api/Reports/ReportPeriod): bağlantılar yyyy-MM-dd İSTANBUL günü
            // taşır. Eskiden FormParse.Date sunucunun yerel saatinde gece yarısına çeviriyordu → +03 sunucuda gün bir
            // geri kayıyor (Günlük Faaliyet / Araç Günlük Durum dünü veriyordu) ve "to" bitiş gününün BAŞI olduğu için
            // bitiş günü hiç dahil olmuyordu (Karşılaştırmalı CSV'de bugün başlayan kira eksikti).
            var period = ExportPeriod.Parse(req.Query["from"].ToString(), req.Query["to"].ToString());
            var from = period.From;
            var to = period.To;
            var asOf = ExportPeriod.DayEnd(req.Query["asOf"].ToString()) ?? DateTimeOffset.UtcNow;
            var dayAnchor = ExportPeriod.DayAnchor(req.Query["gun"].ToString());
            var account = string.Equals(req.Query["hesap"].ToString(), "Banka", StringComparison.OrdinalIgnoreCase)
                ? LedgerAccountType.Banka : LedgerAccountType.Kasa;
            string? branch = NullIfEmpty(req.Query["sube"].ToString());
            string? group = NullIfEmpty(req.Query["grup"].ToString());
            string? plate = NullIfEmpty(req.Query["plaka"].ToString());
            // FAZ-50: ekrandaki hesap filtresi export'a AYNEN taşınır (gördüğün = indirdiğin).
            Guid? accountId = Guid.TryParse(req.Query["hesapId"].ToString(), out var hid) ? hid : null;
            // FAZ-57 — ekrandaki süzgeçler export'a AYNEN taşınır ("gördüğün = indirdiğin").
            string? cbCurrency = NullIfEmpty(req.Query["doviz"].ToString());
            string? cbType = NullIfEmpty(req.Query["tur"].ToString());
            string? cbBranch = NullIfEmpty(req.Query["sube"].ToString());
            var cbCarryForward = req.Query["devir"].ToString() is "true" or "True";

            Table? t = rapor switch
            {
                // FAZ-79: ekrandaki filtre export'a AYNEN taşınır (gördüğün = indirdiğin). "kdv" parametresi eski
                // bağlantılar için okunur ama tabloyu değiştirmez: KDV referans kolonları her zaman yazılır.
                "karlilik" => Profitability(await rs.GetProfitabilityAsync(from, to, branch, group, plate,
                    NullIfEmpty(req.Query["kaynak"].ToString()), NullIfEmpty(req.Query["sipp"].ToString()),
                    string.Equals(req.Query["kdv"].ToString(), "dahil", StringComparison.OrdinalIgnoreCase)
                        ? VatStatus.KdvDahil : VatStatus.Kdvsiz), await NameMask()),
                "karlilik-grup" => ProfitabilitySummary(await rs.GetProfitabilitySummaryAsync("grup", from, to)),
                "karlilik-sube" => ProfitabilitySummary(await rs.GetProfitabilitySummaryAsync("sube", from, to)),
                "karlilik-segment" => ProfitabilitySummary(await rs.GetProfitabilitySummaryAsync("segment", from, to)),
                "karlilik-otopark" => ProfitabilitySummary(await rs.GetProfitabilitySummaryAsync("otopark", from, to)),
                "karlilik-sipp" => ProfitabilitySummary(await rs.GetProfitabilitySummaryAsync("sipp", from, to)),
                "gelir-gider" => RevenueExpense(await rs.GetRevenueExpenseAsync(from, to)),
                // ADVERSARIAL L2 — ekranın "Hesap" kolonu export'ta yoktu ("gördüğün = indirdiğin" ihlali).
                "kasa-banka" => CashBank(account,
                    await rs.GetAccountLedgerAsync(account, from, to, accountId,
                        currency: cbCurrency, transactionType: cbType, branch: cbBranch, carryForward: cbCarryForward),
                    (await fas.ListAsync()).ToDictionary(h => h.Id, h => h.Ad), await NameMask()),
                // FAZ-62: ekrandaki filtre export'a AYNEN taşınır (gördüğün = indirdiğin).
                "cari-bakiye" => await AccountBalance(dbf, ct, await rs.GetAccountBalancesAsync(new CariBakiyeFilter
                {
                    Ara = NullIfEmpty(req.Query["ara"].ToString()),
                    OzelKod = NullIfEmpty(req.Query["ozelKod"].ToString()),
                    Sinif = NullIfEmpty(req.Query["sinif"].ToString()),
                    Doviz = NullIfEmpty(req.Query["doviz"].ToString()),
                    Kurumsal = req.Query["tip"].ToString() switch
                    { "kurumsal" => true, "bireysel" => false, _ => (bool?)null },
                    BakiyeTuru = NullIfEmpty(req.Query["bakiye"].ToString()),
                    MinTutar = FormParse.Dec(req.Query["min"].ToString())
                })),
                // FAZ-27: hacim pivotu — ekrandaki seçim export'a AYNEN taşınır.
                "karsilastirmali-analiz" => ComparativeAnalysis(await rs.GetComparativeAnalysisAsync(
                    new RentACar.Application.Reporting.KarsilastirmaliAnalizFilter
                    {
                        Tablo = NullIfEmpty(req.Query["tablo"].ToString()) ?? "Kira",
                        VeriTuru = NullIfEmpty(req.Query["veri"].ToString()) ?? "Adet",
                        Kirilim = NullIfEmpty(req.Query["kirilim"].ToString()) ?? "AracGrubu",
                        Ofis = NullIfEmpty(req.Query["ofis"].ToString()),
                        Bas = from,
                        Bit = to
                    })),
                "yaslandirma" => await Aging(dbf, ct, await rs.GetAgingAsync(asOf)),
                // Ekran (ReportApi.Fleet) günleri UTC çıpasıyla verir → aynı çıpa.
                "doluluk" => Occupancy(await rs.GetOccupancyAsync(
                    period.FromAnchor ?? dayAnchor.AddMonths(-1), period.ToAnchor ?? dayAnchor)),
                "filo" => Fleet(await rs.GetFleetUtilizationAsync()),
                "servis-ozet" => Service(await rs.GetServiceCostSummaryAsync(from, to)),
                "periyodik-servis" => PeriodicService(await rs.GetPeriodicServiceAsync()),
                "km-detay" => KmDetail(await rs.GetKmDetailAsync(from, to)),
                "rezervasyon-kaynak" => ReservationSource(await rs.GetReservationSourceAsync(
                    new RentACar.Application.Reporting.RezervasyonKaynakFilter { Bas = from, Bit = to })),
                "fatura-donem" => InvoicePeriod(await rs.GetInvoicePeriodAsync(from, to), await NameMask()),
                // FAZ-53 — ekrandaki "Kira Faturalama Durumu" sekmesi (süzgeç birebir taşınır).
                "kira-fatura-durum" => RentalInvoiceStatus(await rs.GetRentalInvoiceStatusAsync(from, to,
                    new KiraFaturaDurumFilter
                    {
                        Q = NullIfEmpty(req.Query["q"].ToString()),
                        Faturalanan = req.Query["faturaDurum"].ToString() switch
                        {
                            "yok" => false, "var" => true, _ => (bool?)null
                        },
                        SubeId = Guid.TryParse(req.Query["sube"].ToString(), out var fsid) ? fsid : null
                    }), await NameMask()),
                // Ekran (ReportApi.Operations) gün çıpası kullanır → aynı çıpa.
                "arac-durum-takip" => VehicleStatusTracking(await rs.GetVehicleStatusTrackingAsync(
                    VehicleTrackingFilter(req), period.FromAnchor, period.ToAnchor)),
                // FAZ-12 Bölüm A/B — ekrandaki görünüm ve filtre export'a AYNEN taşınır.
                "arac-durum-takip-arac" => VehicleStatusTrackingVehicle(await rs.GetVehicleStatusTrackingByVehicleAsync(
                    VehicleTrackingFilter(req), period.FromAnchor, period.ToAnchor)),
                // Kabul bulgusu d-rapor-arac-gunluk-04: ekranla aynı gün çıpası (bugün başlayan kira dosyada da var).
                "arac-gunluk-durum" => VehicleDailyStatus(await rs.GetVehicleDailyStatusAsync(
                    dayAnchor,
                    new AracGunlukDurumFilter
                    {
                        Plaka = plate, Grup = group, Sipp = NullIfEmpty(req.Query["sipp"].ToString()),
                        AracSahibi = NullIfEmpty(req.Query["aracSahibi"].ToString()),
                        Ofis = NullIfEmpty(req.Query["ofis"].ToString())
                    }), await NameMask()),
                // Kabul bulgusu d-rapor-gunluk-04: ekranla aynı gün çıpası + ekrandaki şube süzgeci.
                "gunluk" => Daily(await rs.GetDailyActivityAsync(dayAnchor, branch)),
                "kdv-listesi" => Vat(await rs.GetVatListAsync(from, to)),
                // FAZ-53 — KDV geniş format (satır=belge, sütun=oran); ?alis=1 → gelen e-Fatura dahil.
                "kdv-genis" => VatWide(await rs.GetVatExtendedAsync(from, to,
                    req.Query["alis"].ToString() is "1" or "on" or "true"), await NameMask()),
                "ek-hizmet" => AddOn(await rs.GetAddOnReportAsync(from, to)),
                // FAZ-12 Bölüm C — araç-bazlı pivot (ad-bazlı özet export'u DEĞİŞMEDİ).
                "ek-hizmet-arac" => AddOnVehiclePivot(await rs.GetAddOnVehiclePivotAsync(from, to)),
                "tahsilat-fatura" => CollectionInvoice(await rs.GetCollectionInvoiceAsync(from, to)),
                // Araç karnesi (vehicleId zorunlu; bulunamayan/başka-tenant araç → null → 404) + filo analiz.
                "arac-karne" => ToTable(ScorecardExportCatalog.VehicleScorecard(await rs.GetVehicleScorecardAsync(
                    Guid.TryParse(req.Query["vehicleId"].ToString(), out var vid) ? vid : Guid.Empty, from, to))),
                "filo-analiz" => ToTable(ScorecardExportCatalog.FleetAnalysis(await rs.GetFleetAnalysisAsync(
                    from, to, NullIfEmpty(req.Query["siralama"].ToString())))),
                _ => null
            };
            if (t is null) return Results.NotFound($"Bilinmeyen rapor veya kayıt: {rapor}");

            // ?format=excel(default)|csv|pdf — PDF, liste export'larıyla AYNI generic tablo renderer'ı.
            var fmt = req.Query["format"].ToString().Trim().ToLowerInvariant();
            return fmt switch
            {
                "csv" => Results.File(ex.Csv(t.Headers, t.Rows), "text/csv", $"{rapor}.csv"),
                "pdf" => Results.File(pdf.Table(t.Sheet, t.Headers, t.Rows), "application/pdf", $"{rapor}.pdf"),
                _ => Results.File(ex.Xlsx(t.Sheet, t.Headers, t.Rows),
                    "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"{rapor}.xlsx")
            };
        });

        return app;
    }

    private static string? NullIfEmpty(string s) => string.IsNullOrWhiteSpace(s) ? null : s;

    /// <summary>Test-edilebilir katalog (KarneExportKatalog) çıktısını yerel Table'a çevirir.</summary>
    private static Table? ToTable(ExportTable? e) => e is null ? null : new(e.Sheet, e.Headers, e.Rows);

    private static Table KV(string sheet, params (string K, object? V)[] kv)
        => new(sheet, new[] { "Metrik", "Değer" }, kv.Select(x => new object?[] { x.K, x.V }).ToList());

    /// <summary>FAZ-79: referans (defter-DIŞI) kolonlar EKLENDİ ama başlıkları "(ref.)" ile işaretli ve
    /// TOPLAM satırında yalnız P&amp;L kolonları toplanır — Excel'de yanlışlıkla Gider'e eklenmesinler.
    /// <para>KDV referans kolonları HER ZAMAN dolu (kabul bulgusu d-rapor-karlilik-02): ekran bu bilgiyi bayraktan
    /// bağımsız gösteriyor; eskiden yalnız <c>kdv=dahil</c> ile dolduğu için ekranda görülen değer dosyada boştu.</para></summary>
    private static Table Profitability(KarlilikDto d, CustomerMask mask)
    {
        var rows = d.Satirlar.Select(s => new object?[]
        {
            s.Plaka, s.Sube, s.Grup, s.Segment, s.Gelir, s.Gider, s.NetKar,
            s.HesaplananKdv, s.GelirKdvDahil,
            s.Sipp, s.Otopark, s.RezKaynagi, MaskName(mask, s.CariAd), s.CariBakiye,
            s.DolulukYuzde, s.RevPacd, s.Adr,
            s.ReferansAylikMaliyet, s.ReferansFiloYonetimMaliyeti, s.ReferansToplamMaliyet, s.PotansiyelGelir
        }).ToList();
        rows.Add(new object?[]
        {
            "TOPLAM", null, null, null, d.ToplamGelir, d.ToplamGider, d.ToplamNetKar,
            d.ToplamHesaplananKdv, null,
            null, null, null, null, null, null, null, null,
            null, null, d.ToplamReferansMaliyet, d.ToplamPotansiyelGelir
        });
        return new Table("Kârlılık", new[]
        {
            "Plaka", "Şube", "Grup", "Segment", "Gelir", "Gider", "Net Kâr",
            "Hesaplanan KDV (ref.)", "Gelir KDV Dahil (ref.)",
            "SIPP (ref.)", "Otopark (ref.)", "Rez. Kaynağı (ref.)", "Cari (ref.)", "Cari Bakiye (ref.)",
            "Doluluk % (ömür, ref.)", "RevPACD (ömür, ref.)", "ADR (ömür, ref.)",
            "Ana Maliyet (ref.)", "Yönetim Maliyeti (ref.)", "Toplam Maliyet (ref.)", "Potansiyel Gelir (ref.)"
        }, rows);
    }

    private static Table ProfitabilitySummary(KarlilikOzetDto d)
    {
        var rows = d.Satirlar.Select(s => new object?[]
        {
            s.Boyut, s.AracAdet, s.Gelir, s.Gider, s.NetKar,
            s.AracBasiGelir, s.DolulukYuzde, s.PotansiyelGelir, s.ReferansToplamMaliyet
        }).ToList();
        rows.Add(new object?[] { "TOPLAM", null, d.ToplamGelir, d.ToplamGider, d.ToplamNetKar, null, null, null, null });
        return new Table($"Kârlılık ({d.BoyutAdi})", new[]
        {
            d.BoyutAdi, "Araç Adet", "Gelir", "Gider", "Net Kâr",
            "Araç Başı Gelir (ref.)", "Doluluk % (ömür, ref.)", "Potansiyel Gelir (ref.)", "Toplam Maliyet (ref.)"
        }, rows);
    }

    private static Table RevenueExpense(GelirGiderDto d)
    {
        var rows = new List<object?[]>
        {
            new object?[] { "Gelir Toplam", d.GelirToplam },
            new object?[] { "Gider Toplam", d.GiderToplam },
            new object?[] { "KDV Tahsil", d.KdvTahsil },
            new object?[] { "KDV İndirilecek", d.KdvIndirilecek },
            new object?[] { "Net Kâr", d.NetKar }
        };
        foreach (var k in d.GelirKirilim) rows.Add(new object?[] { $"Gelir: {k.SourceType}", k.Tutar });
        foreach (var k in d.GiderKirilim) rows.Add(new object?[] { $"Gider: {k.SourceType}", k.Tutar });
        return new Table("Gelir-Gider", new[] { "Kalem", "Tutar" }, rows);
    }

    /// <summary>FAZ-50 — ekrandaki kolonlarla aynı küme (tutar/döviz eklendi). Tarih YEREL GÜN
    /// olarak yazılır: ham UTC yazmak ekranda 01.03 görünen kaydı export'ta 28.02 yapıyordu.</summary>
    private static Table CashBank(LedgerAccountType account, IReadOnlyList<LedgerLineDto> lines,
        IReadOnlyDictionary<Guid, string> names, CustomerMask mask)
        => new($"{account} Defteri",
            new[] { "Tarih", "Kaynak", "Hesap", "Cari", "Evrak No", "Şube", "Kanal", "Açıklama",
                    "Tutar", "Döviz", "Borç", "Alacak", "Yürüyen Bakiye" },
            lines.Select(l => new object?[]
            { DG(l.Tarih), l.SourceType, names.GetValueOrDefault(l.HesapId ?? Guid.Empty, "—"),
              MaskName(mask, l.CariAd), l.BelgeNo, l.Sube, l.Kanal,
              l.Aciklama, l.Native, l.Doviz, l.Borc, l.Alacak, l.YuruyenBakiye }).ToList());

    /// <summary>Export tarihi = İstanbul gün+saat (ekranla aynı). Bkz. <see cref="ExportDate"/>.</summary>
    private static string DG(DateTimeOffset d) => ExportDate.Text(d, "yyyy-MM-dd HH:mm");

    /// <summary>Ekranla (ReportApi.Customer) aynı: ad, telefon ve e-posta carinin kendi anonimlik bayraklarıyla.</summary>
    private static async Task<Table> AccountBalance(
        IDbContextFactory<AppDbContext> dbf, CancellationToken ct, IReadOnlyList<CariBalanceDto> rows)
    {
        var mask = await CustomerMask.LoadAsync(dbf, rows.Select(c => c.CariId), ct);
        return new("Cari Bakiye",
            new[] { "Cari", "Telefon", "Mail Adresi", "Banka", "Döviz", "Borç", "Alacak", "Bakiye" },
            rows.Select(c => new object?[]
            {
                mask.Name(c.CariId, c.Ad), mask.Phone(c.CariId, c.Telefon), mask.Email(c.CariId, c.Email),
                c.Banka, c.Doviz, c.ToplamBorc, c.ToplamAlacak, c.Bakiye
            }).ToList());
    }

    /// <summary>Kimliksiz satırdaki cari adı: boşsa boş kalır, anonim carinin adıysa sabit etiket.</summary>
    private static string? MaskName(CustomerMask mask, string? name) => name is null ? null : mask.Name(name);

    /// <summary>FAZ-27 — pivot: ilk kolon kırılım, sonra aylar, en sonda toplam. Ay kolonları
    /// VERİDEN değil pencereden gelir; boş ay da kolon olarak yazılır (ekranla aynı küme).</summary>
    private static Table ComparativeAnalysis(RentACar.Application.Reporting.KarsilastirmaliAnalizDto d)
    {
        var headers = new List<string> { d.Kirilim };
        headers.AddRange(d.AyAnahtarlari);
        headers.Add("Toplam");

        var rows = d.Satirlar.Select(s =>
        {
            var h = new List<object?> { s.Kirilim };
            h.AddRange(d.AyAnahtarlari.Select(a => (object?)s.Month(a)));
            h.Add(s.Toplam);
            return h.ToArray();
        }).ToList();

        if (d.Satirlar.Count > 0)
        {
            var total = new List<object?> { "Toplam" };
            total.AddRange(d.AyAnahtarlari.Select(a => (object?)d.MonthTotal(a)));
            total.Add(d.GenelToplam);
            rows.Add(total.ToArray());
        }

        return new Table($"Karşılaştırmalı Analiz ({d.Tablo} / {d.VeriTuru})", headers.ToArray(), rows);
    }

    private static async Task<Table> Aging(
        IDbContextFactory<AppDbContext> dbf, CancellationToken ct, IReadOnlyList<AgingRowDto> rows)
    {
        var mask = await CustomerMask.LoadAsync(dbf, rows.Select(a => a.CariId), ct);
        return new("Yaşlandırma", new[] { "Cari", "0-30", "31-60", "61-90", "90+", "Toplam" },
            rows.Select(a => new object?[] { mask.Name(a.CariId, a.Ad), a.B0_30, a.B31_60, a.B61_90, a.B90Plus, a.Toplam })
                .ToList());
    }

    private static Table Occupancy(DolulukDto d)
        => KV("Doluluk", ("Araç Sayısı", d.AracSayisi), ("Dönem Gün", d.DonemGun),
            ("Araç-Gün Kapasite", d.AracGun), ("Kira-Gün", d.KiraGun), ("Doluluk %", d.DolulukYuzde));

    private static Table Fleet(FleetUtilizationDto d)
        => KV("Filo", ("Toplam", d.Toplam), ("Müsait", d.Musait), ("Kirada", d.Kirada),
            ("Serviste", d.Serviste), ("Pasif", d.Pasif), ("Satıldı", d.Satildi), ("Aktif Kira", d.AktifKira));

    private static Table Service(IReadOnlyList<ServiceCostSummaryDto> rows)
        => new("Servis Özet", new[] { "Plaka", "Tip", "Toplam", "Adet" },
            rows.Select(s => new object?[] { s.Plaka, s.Tip.ToString(), s.Toplam, s.Adet }).ToList());

    private static Table PeriodicService(IReadOnlyList<PeriyodikServisRow> rows)
        => new("Periyodik Servis", new[] { "Plaka", "Güncel KM", "Sonraki Bakım KM", "Kalan KM", "Kaynak" },
            rows.Select(r => new object?[] { r.Plaka, r.GuncelKm, r.SonrakiBakimKm, r.KalanKm, r.Kaynak }).ToList());

    private static Table KmDetail(IReadOnlyList<KmDetayRow> rows)
        => new("KM Detay", new[] { "Sözleşme", "Plaka", "Çıkış KM", "Dönüş KM", "Katedilen", "Limit", "Fazla KM", "Fazla Bedel" },
            rows.Select(r => new object?[] { r.SozlesmeNo, r.Plaka, r.CikisKm, r.DonusKm, r.KatedilenKm, r.KmLimit, r.FazlaKm, r.FazlaKmBedeli }).ToList());

    private static Table ReservationSource(IReadOnlyList<RezervasyonKaynakRow> rows)
        => new("Rezervasyon Kaynak", new[] { "Kaynak", "Adet", "Toplam Gün", "Toplam Ciro" },
            rows.Select(r => new object?[] { r.Kaynak, r.Adet, r.ToplamGun, r.ToplamCiro }).ToList());

    private static Table InvoicePeriod(IReadOnlyList<FaturaDonemRow> rows, CustomerMask mask)
        => new("Fatura Dönem", new[] { "No", "Tarih", "Vade", "Cari", "Toplam", "Durum", "İade" },
            rows.Select(r => new object?[]
            { r.No, r.Tarih, r.VadeTarihi, MaskName(mask, r.Cari), r.GenelToplam, r.Durum, r.IadeMi ? "Evet" : "Hayır" }).ToList());

    /// <summary>FAZ-53 — kira faturalama durumu. Tarihler ekrandakiyle AYNI biçimde (belge günü).</summary>
    private static Table RentalInvoiceStatus(IReadOnlyList<KiraFaturaDurumRow> rows, CustomerMask mask)
        => new("Kira Faturalama Durumu",
            new[] { "Kayıt No", "Plaka", "Cari", "Baş. Tarih", "Bit. Tarih", "Kira Durumu",
                    "Çıkış Ofisi", "Faturalanan", "Fatura Adet", "Faturalanan Tutar" },
            rows.Select(r => new object?[]
            {
                r.SozlesmeNo, r.Plaka, MaskName(mask, r.Cari),
                ExportDate.Day(r.BasTar), ExportDate.Day(r.BitTar), r.Durum,
                r.Ofis, r.Faturalanan ? "Evet" : "Hayır", r.FaturaAdet, r.FaturalananTutar
            }).ToList());

    private static Table VehicleStatusTracking(IReadOnlyList<AracDurumTakipRow> rows)
        => new("Araç Durum Takip", new[] { "Gün", "Toplam", "Dolu", "Bakım", "Boş" },
            rows.Select(r => new object?[] { ExportDate.Day(r.Gun), r.ToplamArac, r.Dolu, r.Bakim, r.Bos }).ToList());

    /// <summary>FAZ-12 — ekrandaki araç süzgeci (gün ve araç görünümü ORTAK kullanır).</summary>
    private static AracDurumTakipFilter VehicleTrackingFilter(HttpRequest req) => new()
    {
        Sube = NullIfEmpty(req.Query["sube"].ToString()),
        AracSahibi = NullIfEmpty(req.Query["aracSahibi"].ToString()),
        Grup = NullIfEmpty(req.Query["grup"].ToString()),
        Sipp = NullIfEmpty(req.Query["sipp"].ToString()),
        Plaka = NullIfEmpty(req.Query["plaka"].ToString())
    };

    private static Table VehicleStatusTrackingVehicle(IReadOnlyList<AracDurumTakipAracRow> rows)
        => new("Araç Durum Takip (Araç)",
            new[] { "Plaka", "SIPP", "Grup", "Şube", "Araç Sahibi", "Aralık Gün", "Dolu Gün", "Bakım Gün", "Baf Gün", "Boş Gün" },
            rows.Select(r => new object?[]
            { r.Plaka, r.Sipp, r.Grup, r.Sube, r.AracSahibi, r.ToplamGun, r.DoluGun, r.BakimGun, r.BafGun, r.BosGun }).ToList());

    private static Table VehicleDailyStatus(IReadOnlyList<AracGunlukDurumRow> rows, CustomerMask mask)
    {
        var list = rows.Select(r => new object?[]
        {
            r.Plaka, r.Sipp, r.Grup, r.AracSahibi, r.CikisOfisi, r.SozlesmeNo, MaskName(mask, r.Musteri),
            ExportDate.Day(r.BasTar), ExportDate.Day(r.BitTar), r.Gun,
            r.GunlukKira, r.GunlukHizmet, r.GunlukToplam
        }).ToList();
        if (list.Count > 0)
            list.Add(new object?[] { "TOPLAM", null, null, null, null, null, null, null, null, null,
                rows.Sum(r => r.GunlukKira), rows.Sum(r => r.GunlukHizmet), rows.Sum(r => r.GunlukToplam) });
        return new Table("Araç Günlük Durum",
            new[] { "Plaka", "SIPP", "Araç Grubu", "Araç Sahibi", "Çıkış Ofisi", "Sözleşme", "Müşteri",
                "Baş. Tar.", "Bitiş Tar.", "Gün", "Günlük Kira", "Günlük Hizmet", "Günlük Toplam" },
            list);
    }

    /// <summary>FAZ-12 Bölüm C — araç × hizmet pivotu; sütunlar veriden gelir (dinamik başlık).</summary>
    private static Table AddOnVehiclePivot(EkHizmetAracPivotDto d)
    {
        var headers = new List<string> { "Plaka", "Grup", "SIPP" };
        headers.AddRange(d.Kolonlar);
        headers.Add("Toplam");

        var rows = d.Satirlar.Select(s =>
        {
            var cell = new List<object?> { s.Plaka, s.Grup, s.Sipp };
            cell.AddRange(s.Hucreler.Cast<object?>());
            cell.Add(s.Toplam);
            return cell.ToArray();
        }).ToList();

        if (rows.Count > 0)
        {
            var total = new List<object?> { "TOPLAM", null, null };
            total.AddRange(d.KolonToplam.Cast<object?>());
            total.Add(d.GenelToplam);
            rows.Add(total.ToArray());
        }
        return new Table("Ek Hizmet (Araç)", headers, rows);
    }

    private static Table Daily(GunlukFaaliyetDto d)
        => KV("Günlük Faaliyet", ("Yeni Rezervasyon", d.YeniRezervasyon), ("Yeni Kira", d.YeniKira),
            ("Çıkış", d.Cikis), ("Dönüş", d.Donus), ("Tahsilat Adet", d.TahsilatAdet),
            ("Tahsilat Tutar", d.TahsilatTutar), ("Fatura Adet", d.FaturaAdet), ("Fatura Tutar", d.FaturaTutar));

    private static Table Vat(KdvListesiDto d)
    {
        var rows = d.Satirlar.Select(s => new object?[] { s.Oran, s.Net, s.Kdv, s.Brut, s.FaturaAdet }).ToList();
        rows.Add(new object?[] { "TOPLAM", d.ToplamNet, d.ToplamKdv, d.ToplamBrut, d.FaturaAdet });
        return new Table("KDV Listesi", new[] { "Oran", "Net", "KDV", "Brüt", "Fatura Adet" }, rows);
    }

    /// <summary>
    /// FAZ-53 — KDV geniş format. Satış ve alış AYRI toplam satırı alır (tek "TOPLAM" satırı
    /// hesaplanan ve indirilecek KDV'yi birbirine karıştırırdı); en sonda Net KDV satırı.
    /// </summary>
    private static Table VatWide(KdvGenisDto d, CustomerMask mask)
    {
        var rows = d.Satirlar.Select(r => new object?[]
        {
            r.Tur, r.No, ExportDate.Day(r.Tarih), MaskName(mask, r.Cari), r.Durum,
            r.Net20, r.Kdv20, r.Net10, r.Kdv10, r.Net1, r.Kdv1, r.Net0,
            r.DigerNet, r.DigerKdv, r.ToplamNet, r.ToplamKdv
        }).ToList();
        rows.Add(new object?[] { "TOPLAM SATIŞ", null, null, null, null,
            null, null, null, null, null, null, null, null, null, d.SatisNet, d.SatisKdv });
        rows.Add(new object?[] { "TOPLAM ALIŞ", null, null, null, null,
            null, null, null, null, null, null, null, null, null, d.AlisNet, d.AlisKdv });
        rows.Add(new object?[] { d.NetKdv >= 0 ? "ÖDENECEK KDV" : "DEVREDEN KDV", null, null, null, null,
            null, null, null, null, null, null, null, null, null, null, d.NetKdv });
        if (d.AtlananDovizliAlis > 0)
            rows.Add(new object?[] { $"UYARI: {d.AtlananDovizliAlis} dövizli gelen e-Fatura kur alanı olmadığı için dahil edilmedi",
                null, null, null, null, null, null, null, null, null, null, null, null, null, null, null });
        return new Table("KDV Geniş",
            new[] { "Tür", "Belge No", "Tarih", "Cari", "Durum",
                    "%20 Matrah", "%20 KDV", "%10 Matrah", "%10 KDV", "%1 Matrah", "%1 KDV", "%0 Matrah",
                    "Diğer Matrah", "Diğer KDV", "Toplam Matrah", "Toplam KDV" },
            rows);
    }

    private static Table AddOn(EkHizmetRaporDto d)
    {
        var rows = d.Satirlar.Select(s => new object?[] { s.Ad, s.ToplamMiktar, s.Net, s.Kdv, s.Brut, s.KiraAdet }).ToList();
        rows.Add(new object?[] { "TOPLAM", null, d.ToplamNet, d.ToplamKdv, d.ToplamBrut, d.KiraAdet });
        return new Table("Ek Hizmet", new[] { "Ad", "Miktar", "Net", "KDV", "Brüt", "Kira Adet" }, rows);
    }

    private static Table CollectionInvoice(TahsilatFaturaDto d)
        => KV("Tahsilat-Fatura", ("Fatura Adet", d.FaturaAdet), ("Fatura Toplam", d.FaturaToplam),
            ("Tahsilat Adet", d.TahsilatAdet), ("Tahsilat Toplam", d.TahsilatToplam), ("Fark", d.Fark));
}
