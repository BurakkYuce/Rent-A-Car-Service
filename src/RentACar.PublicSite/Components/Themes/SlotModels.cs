using RentACar.Application.Blog;
using RentACar.Application.Common;
using RentACar.Application.Fleet;
using RentACar.Application.SiteContent;
using RentACar.Domain.Entities;

namespace RentACar.PublicSite.Components.Themes;

/// <summary>Menü/alt bilgi bağlantısı. (Ad `NavLink` DEĞİL: Blazor'ın Routing.NavLink bileşeniyle çakışır.)</summary>
public sealed record SiteLink(string Href, string Label);

/// <summary>Seçilen kiralama aralığı (Card slotunun isteğe bağlı <c>Dates</c> parametresi).</summary>
public sealed record StayDates(DateTimeOffset Start, DateTimeOffset End, int Days);

/// <summary>The stay as it stands in the address (<c>bas</c>, <c>bit</c>, <c>basSaat</c>, <c>bitSaat</c>, <c>sube</c>), unchecked.</summary>
public sealed record StayQuery(string? Start, string? End, string? StartTime, string? EndTime, string? Branch);

/// <summary>What the chosen days cost on ONE listing (listing page and request form); print it with <c>StayTotal</c>. It is a
/// price, not a promise that a car is free (T1).</summary>
public sealed record StayPrice(StayDates Dates, decimal Total)
{
    /// <summary>Null when the address carries no valid stay or one that began before today.</summary>
    public static StayPrice? For(FleetShowcaseDetail listing, string? start, string? end, string? startTime, string? endTime)
    {
        if (SiteDate.Stay(start, end, startTime, endTime) is not { } stay
            || DateOnly.FromDateTime(stay.Start.Date) < SiteDate.Today(DateTimeOffset.UtcNow)) return null;
        var (days, total) = FleetShowcaseService.PriceOfStay(listing, stay.Start, stay.End);
        return total > 0m ? new(new(stay.Start, stay.End, days), total) : null;
    }
}

/// <summary>
/// Card slotunun <c>Card</c> parametresi — ilan kartının TEMADAN BAĞIMSIZ verisi. Sayfa kurar, tema yalnız basar.
/// <see cref="Days"/>/<see cref="Total"/> null ise ziyaretçi tarih seçmemiştir: "müsait" DENMEZ, günlük fiyat
/// gösterilir (T1). <see cref="GunlukFiyat"/> tarih seçiliyse o gün sayısının kademesine düşen günlük karşılıktır.
/// Domain alanını birebir yansıtan adlar (<c>Baslik</c>, <c>GunlukFiyat</c>, <c>KdvDahil</c>, <c>AylikToplam</c>)
/// Türkçe kalır; görünüm modeli adları İngilizce.
/// </summary>
public sealed record ListingCard(
    string Slug, string Baslik, Guid? CoverPhotoId, string? YearRange,
    decimal GunlukFiyat, bool KdvDahil, IReadOnlyList<FeatureItem> Features, int VehicleCount,
    int? Days, decimal? Total, string QuoteUrl,
    /// <summary>Köşe etiketi (ör. "Baktığınız araç"); null → basılmaz.</summary>
    string? Badge = null,
    /// <summary>İlk ekrandaki ilk kart: görsel tembel değil, yüksek öncelik (LCP).</summary>
    bool Priority = false)
{
    /// <summary>Listing page; the search results add the chosen stay (<see cref="QuoteLink.Detail"/>).</summary>
    public string DetailUrl { get; init; } = $"/araclar/{Slug}";

    /// <summary>"WhatsApp'tan sor" (araç + seçilen tarihlerle hazır mesaj, <see cref="WhatsAppAsk"/>); null → basılmaz.</summary>
    public string? WhatsAppLink { get; init; }

    /// <summary>Görünür özelliklerin TAMAMI (<see cref="Features"/> kart çipleridir: başlıkta geçen değer atılmış).
    /// Süzgeç (<see cref="FleetFilter"/>) ve "Manuel, Dizel, 5 kişilik" gibi teknik satır buna bakar.</summary>
    public IReadOnlyList<FeatureItem> AllFeatures { get; init; } = [];

    /// <summary>İlanın 30 günlük toplamı (girilmişse; ana sayfa ve tarihsiz liste). Tarihli aramada null — o zaman
    /// <see cref="Total"/> seçilen günlerin toplamıdır.</summary>
    public decimal? AylikToplam { get; init; }

    public static ListingCard From(FleetShowcaseCard c, string quoteUrl, string? badge = null, bool priority = false)
        => new(c.Slug, c.Baslik, c.CoverPhotoId, c.YearRange, c.GunlukFiyat, c.KdvDahil, c.Features, c.VehicleCount,
            null, null, quoteUrl, badge, priority) { AllFeatures = c.AllFeatures ?? c.Features, AylikToplam = c.AylikToplam };

    public static ListingCard From(PublicAvailabilityResult r, string quoteUrl, string? badge = null, bool priority = false)
        => new(r.Slug, r.Baslik, r.CoverPhotoId, r.YearRange, r.GunlukFiyat, r.KdvDahil, r.Features, r.VehicleCount,
            r.Days, r.Total, quoteUrl, badge, priority) { AllFeatures = r.AllFeatures ?? r.Features };
}

/// <summary>Fleet slotunun basıldığı yer. Veri her yerde aynı biçimdedir; tema yerleşimi buna göre seçebilir
/// (ör. ana sayfada yatay şerit, müsaitlikte ızgara, benzer araçlarda kısa liste).</summary>
public enum FleetPlacement
{
    /// <summary>Ana sayfanın filo bölümü (tarihsiz, başlıklı).</summary>
    Home,
    /// <summary>/musaitlik sonucu — tarihli (Dates dolu) ya da tarihsiz filo gezintisi.</summary>
    Availability,
    /// <summary>İlan detayındaki "Filodaki diğer araçlar" (başlık sayfada).</summary>
    Similar,
    /// <summary>404 sayfasındaki kısa filo listesi (başlık sayfada).</summary>
    NotFound,
}

/// <summary>Sonuç özeti ("3 araç müsait" + açıklama). <paramref name="Live"/> → <c>role="status"</c> (arama
/// sonucu ekran okuyucuya duyurulur).</summary>
public sealed record FleetSummary(string Headline, string Description, bool Live = false);

/// <summary>Koleksiyon boşken gösterilen durum: başlık, bir cümle, çıkış bağlantıları. Metin sayfadan gelir ve
/// vaat içermez (T1). <paramref name="Live"/> → <c>role="status"</c>.</summary>
public sealed record FleetEmptyState(string Title, string Text, IReadOnlyList<SiteLink> Links, bool Live = false);

/// <summary>
/// Fleet slotunun modeli — ilan koleksiyonunun TEMADAN BAĞIMSIZ verisi. Sayfa kurar (kart verisi, teklif
/// bağlantısı, işaret, öncelik, özet metni); tema yalnız sunar: ızgara, liste, şerit.
/// The CALLER always prints the section heading. With no cards and a null <see cref="Empty"/> the slot prints NOTHING (T2).
/// </summary>
/// <param name="Cards">Basılacak ilanlar (sıra sayfanınki; ilk ekrandaki ilk kart <c>Priority</c>).</param>
/// <param name="Placement">Basıldığı yer.</param>
public sealed record FleetModel(IReadOnlyList<ListingCard> Cards, FleetPlacement Placement)
{
    /// <summary>Seçilen aralık (tüm kartlar için aynı); null → tarihsiz gezinti, "müsait" DENMEZ (T1).</summary>
    public StayDates? Dates { get; init; }
    /// <summary>Kartların üstündeki sonuç özeti; yalnız kart varken basılır.</summary>
    public FleetSummary? Summary { get; init; }
    /// <summary>Özetin altındaki bilgi notu (ör. "X bu tarihlerde müsait değil"); yalnız kart varken basılır.</summary>
    public string? Notice { get; init; }
    /// <summary>Kart yokken gösterilecek durum; null → hiçbir şey basılmaz.</summary>
    public FleetEmptyState? Empty { get; init; }
    /// <summary>Firmanın "kiralamadan önce" beyanları (<see cref="FleetBranding.Facts"/>: depozito, km, yaş …) — tema
    /// isterse kartlarda/özette basar; null ya da alan boşsa basılmaz (T2). Ana sayfa ve müsaitlik doldurur.</summary>
    public SiteFacts? Facts { get; init; }
    /// <summary>Filter of the availability page (class, transmission, fuel, seats). Every theme prints it with
    /// <c>FleetFilterForm</c>, also when <see cref="Cards"/> is empty, so a filter from the address can be cleared. The
    /// PAGE filters: <see cref="Cards"/> is already the result.</summary>
    public FleetFilterModel? Filter { get; init; }
}

/// <summary>
/// Model of the Home slot: the theme-independent data of the home page BODY, gathered by Pages/Home.razor. WHICH sections
/// there are, their ORDER, TITLES and TEXTS belong to the company (ERP, site design screen): the theme walks
/// <see cref="Sections"/> from first to last and only decides how they look. SEO (title, meta, JSON-LD) stays on the page.
/// </summary>
/// <param name="Branding">Company details (name, contact, address, logo version, stated facts); null = neutral.</param>
/// <param name="Welcome">Welcome area (first screen).</param>
/// <param name="Sections">Sections to print, in the company's order. Hidden sections and those without data are NOT here.</param>
/// <param name="Cards">Published listings, raw (e.g. for the lowest price in the welcome area).</param>
/// <param name="Fleet">Listing collection; hand it to the Fleet slot as it is in the <c>Fleet</c> section.</param>
/// <param name="Faq">ALL published questions (for the "all questions (N)" link).</param>
/// <param name="FaqCount">Number of questions SHOWN on the home page. The FAQPage JSON-LD publishes exactly that many (SEO
/// L-4), so a theme must not change it.</param>
/// <param name="Posts">Published blog posts, newest first (the theme takes the first few).</param>
/// <param name="BranchNames">Names of the active branches (select box of the search form).</param>
/// <param name="Branches">Active branches (print them with <see cref="BranchOffices.Build"/>).</param>
/// <param name="Pages">The company's published content pages (without the legal texts; in service order).</param>
/// <param name="Area">Service area ("Esenyurt, İstanbul"); null = no area sentence (T2).</param>
/// <param name="TermsPage">Address of the rental terms page; null = no link (T2).</param>
public sealed record HomeModel(
    FleetBranding? Branding,
    WelcomeArea Welcome,
    IReadOnlyList<HomeSection> Sections,
    IReadOnlyList<FleetShowcaseCard> Cards,
    FleetModel Fleet,
    IReadOnlyList<SssSatiri> Faq,
    int FaqCount,
    IReadOnlyList<BlogListItem> Posts,
    IReadOnlyList<string> BranchNames,
    IReadOnlyList<Branch> Branches,
    IReadOnlyList<SiteLink> Pages,
    string? Area,
    string? TermsPage)
{
    /// <summary>Brand name; when empty the theme prints no company name at all.</summary>
    public string? BrandName => Branding?.BrandName;

    /// <summary>In-page address of a section ("#fleet"); null when it is not printed, then do NOT print the link.</summary>
    public string? Anchor(SiteSectionKind kind) => Sections.Any(s => s.Kind == kind) ? "#" + HomeSection.IdOf(kind) : null;
}

/// <summary>One line of the listing's price list: the daily price of a stay length ("8–29 gün, günlük"). The page works it
/// out, the theme only prints it.</summary>
public sealed record DetailRate(string Label, decimal Amount);

/// <summary>
/// DetailHero slotunun modeli — ilan detayının üst bölümü (başlık, kapak, galeri, fiyat, tarife, eylemler,
/// tarih formu). Sayfa (Pages/ListingDetail.razor) kurar. Teknik özellikler, benzer araçlar, breadcrumb, JSON-LD
/// ve meta sayfada kalır.
/// </summary>
/// <param name="Listing">İlanın tüm verisi (başlık, fotoğraflar, fiyatlar, KDV işareti, adet).</param>
/// <param name="Rates">Tarife satırları (günlük + varsa haftalık/aylık).</param>
/// <param name="QuoteUrl">Talep formu adresi.</param>
/// <param name="BranchNames">Aktif şube adları (tarih formunun seçim kutusu).</param>
public sealed record DetailHeroModel(
    FleetShowcaseDetail Listing,
    IReadOnlyList<DetailRate> Rates,
    string QuoteUrl,
    IReadOnlyList<string> BranchNames)
{
    /// <summary>"2023 model, filoda 3 araç"; null → satır basılmaz.</summary>
    public string? MetaLine { get; init; }
    /// <summary>İlana özel WhatsApp bağlantısı; null → düğme basılmaz (T2).</summary>
    public string? WhatsAppLink { get; init; }
    /// <summary>Hand it to the date form, so it opens with the chosen days.</summary>
    public StayQuery? Search { get; init; }
    /// <summary>Total of the chosen days, first thing next to the daily price; null = no dates chosen yet.</summary>
    public StayPrice? Stay { get; init; }
    /// <summary>Firma bilgisi; null → nötr.</summary>
    public FleetBranding? Branding { get; init; }

    /// <summary>"KDV dahil" / "KDV hariç" — ilanın kendi işaretinden.</summary>
    public string VatText => Listing.KdvDahil ? "KDV dahil" : "KDV hariç";
}

/// <summary>Firma iletişim bağlantıları — üst bar, alt bilgi ve alt eylem çubuğu AYNI kuraldan kurar.
/// Ofis telefonu yoksa mobil; WhatsApp numarası yoksa mobil (firmaların çoğu aynı numarayı kullanıyor).</summary>
public sealed record ContactLinks(string? Phone, string? TelLink, string? WaLink, string? Email)
{
    public static ContactLinks From(FleetBranding? b, string? brandName = null)
    {
        if (b is null) return new(null, null, null, null);
        var phone = string.IsNullOrWhiteSpace(b.Phone) ? b.MobilePhone : b.Phone;
        var name = brandName ?? b.BrandName;
        return new(phone, PhoneLink.Tel(phone),
            PhoneLink.Wa(string.IsNullOrWhiteSpace(b.WhatsApp) ? b.MobilePhone : b.WhatsApp,
                $"Merhaba, {name} araç kiralama hakkında bilgi almak istiyorum."),
            string.IsNullOrWhiteSpace(b.Email) ? null : b.Email);
    }
}
