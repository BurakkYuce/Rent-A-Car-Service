using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using RentACar.Application.DocumentTemplates;
using RentACar.Domain.Entities;

namespace RentACar.Web.Reports;

/// <summary>
/// PDF export (roadmap F4): kira sözleşmesi + fatura PDF'i (QuestPDF). Community lisansı kod-içi set edilir
/// (kimliksiz; runtime key/credential GEREKMEZ). Sunum katmanı; veri servis/repo'dan.
/// </summary>
public sealed class PdfExportService
{
    static PdfExportService() => QuestPDF.Settings.License = LicenseType.Community;

    // Ekspertiz araç şeması — orijinal sözleşmeden gömülü görsel (çıkış+dönüş, gösterge+ekipman+araç tek karede).
    private static readonly byte[] AppraisalSchema = LoadEmbedded("ekspertiz-sema.png");
    private static byte[] LoadEmbedded(string suffix)
    {
        var asm = typeof(PdfExportService).Assembly;
        var name = asm.GetManifestResourceNames().First(n => n.EndsWith(suffix, StringComparison.OrdinalIgnoreCase));
        using var s = asm.GetManifestResourceStream(name)!;
        using var ms = new MemoryStream();
        s.CopyTo(ms);
        return ms.ToArray();
    }

    // Çerçeve/renkler — canlı referans sistem sözleşme paritesi (yoğun ızgara).
    private const string Line = "#4b5563";
    private const string LabelBg = "#f1f5f9";

    /// <summary>Kira sözleşmesi PDF'i — canlı YÜCE RENT sözleşmesinin BİREBİR düzeni (çerçeveli 4-sütun ızgara
    /// + çift ekspertiz araç şeması + iki dilli hukuki metin + 3 imza). HTML-print ile aynı SozlesmeView'den
    /// (içerik tek kaynak). Değişkenler kiraya bağlı — her sözleşme aynı şablon, sadece veri değişir.</summary>
    public byte[] Contract(RentACar.Application.Bookings.SozlesmeView s) =>
        Document.Create(doc =>
        {
            doc.Page(p =>
            {
                p.Size(PageSizes.A4);
                p.Margin(24);
                p.DefaultTextStyle(t => t.FontSize(8).FontColor("#111827"));
                var pb = string.Equals(RentACar.Application.ExchangeRates.ExchangeRateService.NormalizeCode(s.Doviz), "TRY",
                    StringComparison.OrdinalIgnoreCase) ? "TL" : (s.Doviz ?? "TL");
                string DT(DateTimeOffset? d) => d is { } x ? ExportDate.Text(x, "dd.MM.yyyy") : "";
                string Sa(DateTimeOffset? d) => d is { } x ? ExportDate.Text(x, "HH:mm") : "";
                static string Dots(int n) => new('.', n);

                // Marka-özel şablon metinleri: token'lar ({BelgeNo}/{Tarih}/{Firma*}) burada konur.
                // Şablon bölümü null → koddaki varsayılan (BelgeSablonVarsayilan) → şablonsuz çıktı aynı.
                var tk = new Dictionary<string, string?>
                {
                    ["FirmaUnvan"] = s.FirmaUnvan, ["FirmaMarka"] = s.FirmaMarka, ["FirmaVergiNo"] = s.FirmaVergiNo,
                    ["BelgeNo"] = s.SozlesmeNo, ["Tarih"] = DT(s.BasTar)
                };
                string Text(string? template, string defaultValue) => TemplateToken.Apply(template ?? defaultValue, tk) ?? defaultValue;

                // ---- ÜST BAŞLIK ----
                p.Header().Row(r =>
                {
                    r.RelativeItem().Column(c =>
                    {
                        if (s.FirmaLogo is { Length: > 0 } logo)
                            c.Item().PaddingBottom(3).Height(38).AlignLeft().Image(logo).FitHeight(); // PR-C firma logosu
                        c.Item().Text(Text(s.SablonBaslik, DocumentTemplateDefaults.ContractTitle)).FontSize(11).Bold();
                        if (s.FirmaTel is not null) c.Item().Text($"OFİS TEL : {s.FirmaTel}").FontSize(8).SemiBold();
                        if (s.FirmaMobilTel is not null) c.Item().Text($"MOBİL TEL : {s.FirmaMobilTel}").FontSize(8).SemiBold();
                        if (s.FirmaAdres is not null) c.Item().Text(s.FirmaAdres).FontSize(8).SemiBold();
                        if (s.FirmaUnvan is not null) c.Item().Text(s.FirmaUnvan).FontSize(8).SemiBold();
                    });
                    r.ConstantItem(180).Column(c =>
                    {
                        // Sağ üst: ticari MARKA (yoksa hukuki ünvan).
                        c.Item().AlignRight().Text((s.FirmaMarka ?? s.FirmaUnvan ?? "RENT A CAR").ToUpperInvariant()).FontSize(11).Bold();
                        if (s.FirmaVergiNo is not null)
                            c.Item().AlignRight().Text($"{s.FirmaVergiDairesi} VD. {s.FirmaVergiNo}").FontSize(8).SemiBold();
                        c.Item().PaddingTop(4).AlignRight().Text(s.SozlesmeNo).FontSize(14).Bold();
                    });
                });

                p.Content().PaddingTop(6).Column(col =>
                {
                    // ========== ANA IZGARA — SOL müşteri / SAĞ araç BAĞIMSIZ tablolar ==========
                    // (referans: uzun alanlar [Adres/Fatura Adresi] sol sütunda boy alır, sağ sütun uzamaz).
                    col.Item().Row(r =>
                    {
                        r.RelativeItem(48).Table(t =>
                        {
                            t.ColumnsDefinition(c => { c.RelativeColumn(1.15f); c.RelativeColumn(1.85f); });
                            void L(string lbl, string? val, float minH = 0)
                            {
                                t.Cell().Element(LabelCell).Text(lbl);
                                t.Cell().Element(minH > 0 ? c => ValCell(c).MinHeight(minH) : ValCell).Text(val ?? "");
                            }
                            L("Adı Soyadı", s.MusteriAd);
                            L("T.C. / Pasaport No", s.TcKimlik);
                            L("Adres", s.MusteriAdres, 32);          // uzun → boy
                            L("Telefon", s.MusteriTel);
                            L("E-Mail", s.MusteriEmail);
                            L("Fatura Adresi", null, 24);            // uzun → boy
                            L("V. Dairesi / No", null);
                            L("1. Kullanıcı Tc", s.TcKimlik);
                            L("Ad Soyad", s.MusteriAd);
                            L("Ehliyet No / İl", $"{s.EhliyetNo} {s.EhliyetYeri}".Trim());
                            L("Verildiği Tarih", DT(s.EhliyetTarihi));
                            L("Doğum Tarihi", DT(s.DogumTarihi));
                            L("2. Sürücü Ad Soyad", s.IkinciSurucuAd);
                            L("2. Ehliyet / Doğum", s.IkinciSurucuAd is null ? null
                                : $"{s.IkinciEhliyetNo} {s.IkinciEhliyetYeri} {DT(s.IkinciDogumTarihi)}".Trim());
                        });
                        r.ConstantItem(6);
                        // SAĞ: 4-sütun yoğun ızgara — araç bilgisi | mali (referans paritesi, tüm alanlar).
                        r.RelativeItem(52).Table(t =>
                        {
                            t.ColumnsDefinition(c => { c.RelativeColumn(1f); c.RelativeColumn(1.3f); c.RelativeColumn(1f); c.RelativeColumn(1f); });
                            void Lb(string x) => t.Cell().Element(LabelCell).Text(x);
                            void Vl(string? x) => t.Cell().Element(ValCell).Text(x ?? "");
                            void Row(string get, string? av, string ml, string? mv) { Lb(get); Vl(av); Lb(ml); Vl(mv); }
                            string M(decimal? d) => d is { } x ? $"{x:N2} {pb}" : "";

                            // Referans (YÜCE RENT) satır SIRASI birebir: araç sol / mali sağ. Marka-Model ve
                            // Çıkış-Dönüş-Yapılan Km AYRI satır; mali kolon hedef sırasıyla (Gün Sayısı→Hazırlayan).
                            // Değeri olmayan alanlar (Fazla Saat/Kasko/Ödeme Şekli/Hasarlı/Rez/Dosya) hedefte de boş.
                            Row("Kiralandığı Yer", $"{s.CikisOfisi ?? ""} {DT(s.BasTar)} {Sa(s.BasTar)}".Trim(), "Gün Sayısı", s.Gun.ToString());
                            Row("Döneceği Tarih", $"{DT(s.BitTar)} {Sa(s.BitTar)}".Trim(), "Fazla Saat", null);
                            Row("Döndüğü Yer", $"{s.DonusOfisi ?? ""} {DT(s.GercekDonusTar)} {Sa(s.GercekDonusTar)}".Trim(), "Drop", M(s.DropUcreti));
                            Row("Plaka", s.Plaka, "Kasko", null);
                            Row("Marka", s.Marka, "Depozit", M(s.Depozito));
                            Row("Model", $"{s.Tip}{(s.ModelYili is null ? "" : $" ({s.ModelYili})")}".Trim(), "Ödeme Şekli", null);
                            Row("Çıkış Km", s.CikisKm?.ToString(), "Tahsilat", M(s.Tahsilat));
                            Row("Dönüş Km", s.DonusKm?.ToString(), "Kalan", M(s.Bakiye));
                            Row("Yapılan Km", s.KullanilanKm?.ToString(), "G. TOPLAM", M(s.GenelToplam));
                            Row("Araç Grup", s.Grup, "Hazırlayan", s.TeslimAlanAd);
                            Row("Hasarlı Araç", null, "", null);
                            Row("Rez Kaynağı", null, "", null);
                            Row("Dosya No", null, "", null);
                        });
                    });

                    // ========== AÇIKLAMA (tam genişlik) ==========
                    // Operatörün serbest metni ÖNCE (hedef paritesi: MUAFİYET/AŞIM KM/TOTAL KM gibi kritik
                    // notlar bu banttadır) — eskiden hiç basılmıyordu; sonra hesaplanmış ek bilgiler.
                    var open = new List<string>();
                    if (!string.IsNullOrWhiteSpace(s.Aciklama)) open.Add(s.Aciklama.Trim());
                    if (s.KmHediye is int kh && kh > 0) open.Add($"KM Hediye: {kh}");
                    if (s.BitisSebebi is not null) open.Add($"Bitiş Sebebi: {s.BitisSebebi}");
                    if (s.HediyeGun is int hg && hg > 0) open.Add($"Hediye {hg} gün (faturalanan {s.FaturalananGun})");
                    if (s.HaftaSonuFark is decimal hs && hs > 0) open.Add($"Hafta sonu +{hs:N2}");
                    if (s.IskontoTutar is decimal isk && isk > 0) open.Add($"İskonto −{isk:N2}");
                    if (s.EkHizmetler.Count > 0) open.Add($"Ek Hizmet: {string.Join(", ", s.EkHizmetler.Select(e => $"{e.Ad} {e.Toplam:N2}"))}");
                    col.Item().BorderHorizontal(0.75f).BorderColor(Line).Background(LabelBg).MinHeight(26).PaddingHorizontal(4).PaddingVertical(3)
                        .Text($"Açıklama : {(open.Count == 0 ? "" : string.Join("  ·  ", open))}").FontSize(8);
                    col.Item().Border(0.75f).BorderColor(Line).PaddingHorizontal(4).PaddingVertical(2)
                        .Text($"Günlük {s.GunlukUcret:N2}   ·   Kira {s.Tutar:N2}   ·   KM Limit {(s.KmLimit == 0 ? "sınırsız" : s.KmLimit.ToString())} / Aşım {s.FazlaKmUcret:N2}   ·   Fazla KM {s.FazlaKmBedeli:N2}   ·   Yakıt {s.YakitBedeli:N2}   ·   Uzatma {s.UzatmaBedeli:N2}   ·   Ek Hizmet {s.EkHizmetToplam:N2}   ({pb})").FontSize(8);

                    // ========== ÇİFT EKSPERTİZ (orijinal araç şeması görseli — çıkış+dönüş tek karede) ==========
                    // PR-18: `UseOriginalImage()` ŞART. QuestPDF varsayılanda görseli JPEG'e YENİDEN
                    // KODLUYOR; bu bir ÇİZGİ ÇİZİMİ (etiketli kutular, "Avadanlık/Trafik Seti", E/F
                    // yakıt göstergesi) olduğu için lossy kodlama metin çevresinde halka/bulanıklık
                    // üretir — personelin üstüne hasar işaretlediği form okunmaz hale gelirdi.
                    // Varlığın kendisi küçültüldüğü için (2000x647 RGBA 807 KB → 1040x336 gri 93 KB,
                    // bkz. scripts/optimize-ekspertiz-sema.py) yeniden kodlamaya GEREK de yok:
                    // baytlar olduğu gibi gömülüyor → sözleşme PDF'i 1,05 MB'dan ~150 KB'a düşüyor.
                    // Logoya DOKUNULMUYOR (PR-A kuralları; marka kalitesi orada önemli).
                    col.Item().PaddingTop(2).Border(0.75f).BorderColor(Line)
                        .Image(AppraisalSchema).UseOriginalImage().FitWidth();

                    // ========== HUKUKİ METİN (iki dilli) ==========
                    col.Item().PaddingTop(2).Row(r =>
                    {
                        r.RelativeItem().Border(0.75f).BorderColor(Line).Padding(4)
                            .Text(Text(s.SablonHukukiSol, DocumentTemplateDefaults.ContractLegalLeft)).FontSize(7);
                        r.RelativeItem().BorderVertical(0.75f).BorderRight(0.75f).BorderColor(Line).Padding(4)
                            .Text(Text(s.SablonHukukiSag, DocumentTemplateDefaults.ContractLegalRight)).FontSize(7);
                    });

                    // ========== EK KOŞULLAR (FAZ 4.4 — kira-özel şartlar; varsa basılır) ==========
                    if (!string.IsNullOrWhiteSpace(s.EkKosullar))
                        col.Item().PaddingTop(2).Border(0.75f).BorderColor(Line).Padding(4).Column(extra =>
                        {
                            extra.Item().Text("EK KOŞULLAR / ADDITIONAL TERMS").FontSize(7.5f).Bold();
                            extra.Item().Text(s.EkKosullar!).FontSize(7);
                        });

                    // ========== KREDİ KARTI + KART SAHİBİ + İMZA (referans YÜCE RENT birebir) ==========
                    // Elle doldurulan BOŞ alanlar — PCI: kart verisi sistemde TUTULMAZ, sözleşmede fizikî alınır.
                    col.Item().PaddingTop(2).Border(0.75f).BorderColor(Line).Row(r =>
                    {
                        r.RelativeItem(1.15f).Padding(5).Column(c =>
                        {
                            c.Item().PaddingBottom(5).Text($"Kart No : {Dots(24)}").FontSize(7.5f);
                            c.Item().PaddingBottom(5).Text($"CVV No : {Dots(24)}").FontSize(7.5f);
                            c.Item().PaddingBottom(5).Text($"Banka / Cinsi : {Dots(20)}").FontSize(7.5f);
                            c.Item().Text($"Son Kullanma Tarihi : {Dots(15)}").FontSize(7.5f);
                        });
                        r.RelativeItem(1f).BorderLeft(0.75f).BorderColor(Line).Padding(5).Column(c =>
                        {
                            c.Item().PaddingBottom(3).Text("Kart Sahibinin").FontSize(7.5f).Bold();
                            c.Item().PaddingBottom(5).Text($"Adı Soyadı : {Dots(16)}").FontSize(7.5f);
                            c.Item().PaddingBottom(5).Text($"Telefonu : {Dots(16)}").FontSize(7.5f);
                            // FAZ-80: imza satırı şablon anahtarına bağlı. Kart bilgisi (üstteki
                            // alanlar) ETKİLENMEZ — o PCI gereği fizikî alınan ayrı bir bilgi.
                            if (s.SablonImzaAlaniGoster)
                                c.Item().Text($"İmza : {Dots(18)}").FontSize(7.5f);
                        });
                        // Müşteri ıslak imza bloğu: elektronik onaylı sözleşmede tamamen atlanır
                        // (boş bir imza kutusu basmak belgeyi "imzasız" gösterirdi).
                        if (s.SablonImzaAlaniGoster)
                            r.RelativeItem(1f).BorderLeft(0.75f).BorderColor(Line).Padding(5).Column(c =>
                            {
                                c.Item().Text("AD SOYAD - NAME SURNAME").FontSize(7.5f).Bold();
                                c.Item().PaddingTop(2).Text(s.MusteriAd).FontSize(8);
                                c.Item().Height(22);
                                c.Item().Text("İMZA - SİGNATURE").FontSize(7.5f).Bold();
                            });
                    });
                });

                // Marka-özel alt bilgi (şablonda tanımlıysa; yoksa footer basılmaz — mevcut düzen korunur).
                if (!string.IsNullOrWhiteSpace(s.SablonAltBilgi))
                    p.Footer().PaddingTop(4).AlignCenter().Text(Text(s.SablonAltBilgi, "")).FontSize(8).FontColor(Line);
            });
        }).GeneratePdf();

    private static IContainer LabelCell(IContainer c) => c.Border(0.5f).BorderColor(Line).Background(LabelBg).PaddingHorizontal(3).PaddingVertical(2.5f);
    private static IContainer ValCell(IContainer c) => c.Border(0.5f).BorderColor(Line).PaddingHorizontal(3).PaddingVertical(2.5f);

    /// <summary>Generic tablo PDF'i — TÜM liste/rapor export'larının ortak PDF çıktısı (Excel/CSV ile AYNI
    /// veri; başlık + sütun başlıkları + satırlar). Landscape A4 (geniş tablolar için), tip-duyarlı hücre
    /// biçimleme (decimal→N2, tarih→dd.MM.yyyy, bool→Evet/Hayır). Uçlar ?format=pdf ile bunu çağırır.</summary>
    public byte[] Table(string title, IReadOnlyList<string> headers, IReadOnlyList<object?[]> rows) =>
        Document.Create(doc =>
        {
            doc.Page(p =>
            {
                p.Size(PageSizes.A4.Landscape());
                p.Margin(20);
                p.DefaultTextStyle(t => t.FontSize(7).FontColor("#111827"));

                p.Header().PaddingBottom(6).Column(c =>
                {
                    c.Item().Text(title).FontSize(13).Bold();
                    c.Item().Text($"{rows.Count} kayıt · {ExportDate.Text(DateTimeOffset.UtcNow, "dd.MM.yyyy HH:mm")}").FontSize(7).FontColor("#6b7280");
                });

                p.Content().Table(tbl =>
                {
                    tbl.ColumnsDefinition(cd => { foreach (var _ in headers) cd.RelativeColumn(); });
                    tbl.Header(h =>
                    {
                        foreach (var head in headers)
                            h.Cell().Background(LabelBg).Border(0.5f).BorderColor(Line).Padding(3).Text(head).Bold();
                    });
                    foreach (var row in rows)
                        foreach (var cell in row)
                            tbl.Cell().Border(0.5f).BorderColor(Line).Padding(3).Text(Fmt(cell));
                });

                p.Footer().AlignRight().Text(x => { x.Span("Sayfa "); x.CurrentPageNumber(); x.Span(" / "); x.TotalPages(); });
            });
        }).GeneratePdf();

    // Generic tablo hücresi biçimleyici (tip-duyarlı).
    private static string Fmt(object? c) => c switch
    {
        null => "",
        decimal d => d.ToString("N2"),
        DateTimeOffset dto => ExportDate.Text(dto, "dd.MM.yyyy"),
        DateTime dt => dt.ToString("dd.MM.yyyy"),
        bool b => b ? "Evet" : "Hayır",
        _ => c.ToString() ?? ""
    };

    // PR-C: markalı fatura (firma başlığı + logo TenantSettings'ten; hard-coded "Fatura"/"RentPro" kaldırıldı).
    // Marka-özel şablon (opsiyonel): başlık + alt bilgi override (null → koddaki varsayılan; çıktı aynı).
    public byte[] Invoice(Invoice inv, PdfMarka brand, string? customerName, SablonMetin? template = null) =>
        Document.Create(doc =>
        {
            doc.Page(p =>
            {
                p.Size(PageSizes.A4);
                p.Margin(40);
                p.DefaultTextStyle(t => t.FontSize(9).FontColor("#111827"));
                var date = ExportDate.Text(inv.Tarih, "dd.MM.yyyy");
                var tk = BrandTokens(brand, inv.No, date);
                var title = TemplateToken.Apply(template?.Baslik, tk)
                    ?? (inv.IadeMi ? "İADE FATURASI" : DocumentTemplateDefaults.InvoiceTitle);
                var footer = TemplateToken.Apply(template?.AltBilgi, tk)
                    ?? $"{brand.Marka ?? brand.Unvan ?? ""} — {inv.No}";
                p.Header().Element(h => BrandHeader(h, brand, title, inv.No,
                    $"Tarih: {date}" + (inv.VadeTarihi is { } v ? $"  ·  Vade: {ExportDate.Text(v, "dd.MM.yyyy")}" : "")));
                p.Content().PaddingVertical(12).Column(col =>
                {
                    col.Spacing(5);
                    if (!string.IsNullOrWhiteSpace(customerName)) col.Item().Text($"Sayın: {customerName}").SemiBold();
                    col.Item().PaddingTop(6).Text("Kalemler").SemiBold();
                    foreach (var l in inv.Lines)
                        col.Item().Text($"  • {l.Aciklama}   ×{l.Miktar:N2}   (KDV %{l.KdvOrani * 100:N0})   = {l.SatirToplam:N2}");
                    col.Item().PaddingTop(8).AlignRight().Text($"Net: {inv.NetTutar:N2}     KDV: {inv.KdvTutar:N2}");
                    col.Item().AlignRight().Text($"Genel Toplam: {inv.GenelToplam:N2} {inv.Currency}").FontSize(12).Bold();
                });
                p.Footer().AlignCenter().Text(footer).FontSize(8).FontColor(Line);
            });
        }).GeneratePdf();

    // PR-C: yeni belge türü — tahsilat/ödeme makbuzu (CashTransaction'dan; markalı).
    // Marka-özel şablon (opsiyonel): başlık + alt bilgi override (Tahsilat/Ödeme ayrımı, şablon başlık boşsa korunur).
    public byte[] CollectionReceipt(CashTransaction tx, PdfMarka brand, string? customerName, SablonMetin? template = null) =>
        Document.Create(doc =>
        {
            doc.Page(p =>
            {
                p.Size(PageSizes.A5.Landscape());
                p.Margin(30);
                p.DefaultTextStyle(t => t.FontSize(10).FontColor("#111827"));
                var receiptType = tx.Tip == RentACar.Domain.Enums.CashTransactionType.Tahsilat ? "TAHSİLAT MAKBUZU" : "ÖDEME MAKBUZU";
                var date = ExportDate.Text(tx.Tarih, "dd.MM.yyyy");
                var tk = BrandTokens(brand, tx.No, date);
                var title = TemplateToken.Apply(template?.Baslik, tk) ?? receiptType;
                var footer = TemplateToken.Apply(template?.AltBilgi, tk) ?? $"{brand.Marka ?? brand.Unvan ?? ""} — {tx.No}";
                p.Header().Element(h => BrandHeader(h, brand, title, tx.No, $"Tarih: {date}"));
                p.Content().PaddingVertical(16).Column(col =>
                {
                    col.Spacing(8);
                    var yon = tx.Tip == RentACar.Domain.Enums.CashTransactionType.Tahsilat ? "alınmıştır" : "ödenmiştir";
                    col.Item().Text($"Sayın {customerName ?? "-"},").SemiBold();
                    col.Item().Text($"Aşağıdaki tutar {tx.KarsiHesap} hesabından {yon}.");
                    col.Item().PaddingTop(6).Border(0.75f).BorderColor(Line).Padding(8).Row(r =>
                    {
                        r.RelativeItem().Text("Tutar").SemiBold();
                        r.ConstantItem(180).AlignRight().Text($"{tx.Amount.Amount:N2} {tx.Amount.Currency}").FontSize(14).Bold();
                    });
                    if (!string.IsNullOrWhiteSpace(tx.Aciklama)) col.Item().Text($"Açıklama: {tx.Aciklama}").FontSize(9);
                    col.Item().PaddingTop(24).Row(r =>
                    {
                        r.RelativeItem().AlignCenter().Text("Teslim Eden").FontSize(9);
                        r.RelativeItem().AlignCenter().Text("Teslim Alan").FontSize(9);
                    });
                });
                p.Footer().AlignCenter().Text(footer).FontSize(8).FontColor(Line);
            });
        }).GeneratePdf();

    /// <summary>Fatura/makbuz şablon token sözlüğü ({FirmaUnvan}/{FirmaMarka}/{FirmaVergiNo}/{BelgeNo}/{Tarih}).</summary>
    private static Dictionary<string, string?> BrandTokens(PdfMarka m, string documentNo, string date) => new()
    {
        ["FirmaUnvan"] = m.Unvan, ["FirmaMarka"] = m.Marka, ["FirmaVergiNo"] = m.VergiNo,
        ["BelgeNo"] = documentNo, ["Tarih"] = date
    };

    /// <summary>Ortak markalı başlık (logo + firma solda; belge adı + no + tarih sağda). Invoice + Makbuz kullanır.</summary>
    private static void BrandHeader(IContainer h, PdfMarka m, string title, string no, string? bottomRight) =>
        h.Row(r =>
        {
            r.RelativeItem().Column(c =>
            {
                if (m.Logo is { Length: > 0 } logo) c.Item().PaddingBottom(3).Height(40).AlignLeft().Image(logo).FitHeight();
                c.Item().Text((m.Marka ?? m.Unvan ?? "").ToUpperInvariant()).FontSize(13).Bold();
                if (m.Unvan is not null && m.Marka is not null) c.Item().Text(m.Unvan).FontSize(8);
                if (m.Adres is not null) c.Item().Text(m.Adres).FontSize(8);
                if (m.Tel is not null) c.Item().Text($"Tel: {m.Tel}").FontSize(8);
                if (m.VergiNo is not null) c.Item().Text($"{m.VergiDairesi} VD. {m.VergiNo}").FontSize(8);
            });
            r.ConstantItem(180).Column(c =>
            {
                c.Item().AlignRight().Text(title).FontSize(16).Bold();
                c.Item().AlignRight().Text(no).FontSize(12).SemiBold();
                if (bottomRight is not null) c.Item().AlignRight().Text(bottomRight).FontSize(9);
            });
        });
}

/// <summary>PDF başlığı için firma marka bilgisi (TenantSettings'ten; PR-C). Logo opsiyonel byte[] (PNG/JPG).</summary>
public sealed record PdfMarka(byte[]? Logo, string? Unvan, string? Marka, string? Adres, string? Tel, string? VergiDairesi, string? VergiNo);
