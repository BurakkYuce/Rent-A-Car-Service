using RentACar.Application.TenantSettings;
using RentACar.PublicSite.Components.Themes.Otopark;
using RentACar.PublicSite.Components.Themes.Kadran;
using RentACar.PublicSite.Components.Themes.Tabela;
using RentACar.PublicSite.Components.Themes.Ufuk;

namespace RentACar.PublicSite.Components.Themes;

/// <summary>Temanın kendi barındırılan yazı tipi dosyası (woff2). App.razor @font-face'i PARMAK İZLİ adresle
/// (<c>@Assets</c>) basar — css içindeki düz <c>url()</c> parmak izi alamazdı ve önyüklenen dosya iki kez inerdi.</summary>
/// <param name="Family">font-family adı.</param>
/// <param name="Weight">font-weight (tek değer ya da "100 900" aralığı).</param>
/// <param name="File">wwwroot'a göre yol, ör. "fonts/onest-latin.woff2".</param>
/// <param name="UnicodeRange">unicode-range (latin ya da latin-ext alt kümesi).</param>
public sealed record ThemeFont(string Family, string Weight, string File, string UnicodeRange);

/// <summary>
/// Bir site teması. Sayfalar veri mantığını PAYLAŞIR; SLOTLAR temaya göre değişir
/// (<c>&lt;DynamicComponent Type=…&gt;</c>). Parametre imzaları SABİT — bkz. Components/Themes/README.md.
/// </summary>
/// <param name="Key">Kalıcı anahtar (<see cref="SiteThemeKeys"/>).</param>
/// <param name="Name">ERP'de ve önizlemede görünen ad.</param>
/// <param name="Description">Bir cümlelik açıklama (ERP radyo kartı).</param>
/// <param name="CssPath">wwwroot'a göre tema css'i, ör. "css/tema-ufuk.css".</param>
/// <param name="FontPreloads">Önyüklenecek yazı tipi dosyaları (<see cref="Fonts"/>'taki File değerlerinden).</param>
/// <param name="Card">İlan kartı slotu bileşeni.</param>
/// <param name="Header">Üst bar slotu bileşeni.</param>
/// <param name="Footer">Alt bilgi slotu bileşeni.</param>
/// <param name="Home">Ana sayfa gövdesi slotu (<see cref="HomeModel"/>).</param>
/// <param name="Fleet">İlan koleksiyonu slotu (<see cref="FleetModel"/>).</param>
/// <param name="DetailHero">İlan detayının üst bölümü slotu (<see cref="DetailHeroModel"/>).</param>
public sealed record SiteTheme(string Key, string Name, string Description, string CssPath,
    IReadOnlyList<string> FontPreloads, Type Card, Type Header, Type Footer,
    Type Home, Type Fleet, Type DetailHero)
{
    /// <summary>Temanın @font-face listesi (latin + latin-ext). Boşsa tema sistem yazı tipi kullanır.</summary>
    public IReadOnlyList<ThemeFont> Fonts { get; init; } = [];

    /// <summary>Hazır renk setleri (en az bir). İLK set varsayılan: firma set seçmediyse ya da kayıtlı set bu temaya
    /// ait değilse o basılır. Tarayıcı çubuğu rengi (<c>theme-color</c>) de setin zemininden gelir.</summary>
    public required IReadOnlyList<SitePalette> Palettes { get; init; }

    /// <summary>Varsayılan set (<see cref="Palettes"/>'in ilki).</summary>
    public SitePalette DefaultPalette => Palettes[0];
}

/// <summary>List of the themes. Each theme describes itself in its own folder (<c>Ufuk/UfukTheme.cs</c>: components, css,
/// fonts, palettes); a new one needs that folder, its css file, a key in <see cref="SiteThemeKeys"/> and a row in
/// <see cref="All"/>.</summary>
public static class SiteThemes
{
    /// <summary>Google Fonts / fontsource alt küme aralıkları. ₺ (U+20BA) latin-ext'te; ı (U+0131) latin'de.</summary>
    public const string Latin =
        "U+0000-00FF,U+0131,U+0152-0153,U+02BB-02BC,U+02C6,U+02DA,U+02DC,U+0304,U+0308,U+0329,U+2000-206F,"
        + "U+20AC,U+2122,U+2191,U+2193,U+2212,U+2215,U+FEFF,U+FFFD";
    public const string LatinExt =
        "U+0100-02BA,U+02BD-02C5,U+02C7-02CC,U+02CE-02D7,U+02DD-02FF,U+0304,U+0308,U+0329,U+1D00-1DBF,"
        + "U+1E00-1E9F,U+1EF2-1EFF,U+2020,U+20A0-20AB,U+20AD-20C0,U+2113,U+2C60-2C7F,U+A720-A7FF";

    public static readonly IReadOnlyList<SiteTheme> All = [UfukTheme.Theme, TabelaTheme.Theme, KadranTheme.Theme, OtoparkTheme.Theme];

    /// <summary>Anahtardan tema; eski anahtar yeni karşılığına (<see cref="SiteThemeKeys.LegacyAliases"/>),
    /// boş/bilinmeyen → varsayılan (<see cref="SiteThemeKeys.Default"/>).</summary>
    public static SiteTheme Resolve(string? key)
        => All.First(t => t.Key == (SiteThemeKeys.Normalize(key) ?? SiteThemeKeys.Default));

    /// <summary>Önizleme parametresi geçerli bir tema adı mı — eski anahtar da geçerli (geçersiz ad yok sayılır).</summary>
    public static bool IsKnown(string? key) => SiteThemeKeys.Normalize(key) is not null;
}
