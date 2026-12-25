using RentACar.Application.TenantSettings;

namespace RentACar.PublicSite.Components.Themes.Tabela;

/// <summary>Registration of the theme "tabela": components, css file, fonts and palettes. <see cref="SiteThemes.All"/>
/// only lists it, so work on one theme touches no shared file.</summary>
public static class TabelaTheme
{
    /// <summary>One family for everything, as on the road: Overpass descends from the letters of motorway signs. The file
    /// "turkish" holds only ĞğİŞş and the lira sign (2 KB). The browser takes the LAST face that covers a letter, so the full
    /// latin-ext file is fetched only when a page has another letter in it.</summary>
    private static readonly IReadOnlyList<ThemeFont> Fonts =
    [
        new("Overpass", "400 900", "fonts/overpass-latin-ext.woff2", SiteThemes.LatinExt),
        new("Overpass", "400 900", "fonts/overpass-turkish.woff2", "U+011E-011F,U+0130,U+015E-015F,U+20BA"),
        new("Overpass", "400 900", "fonts/overpass-latin.woff2", SiteThemes.Latin),
    ];

    public static readonly SiteTheme Theme = new(SiteThemeKeys.Tabela, "Tabela",
        "Dev otoyol levhaları: her araç sınıfının kendi şeridi ve levhası var, fiyat uzaktan okunur. Havalimanı ve şehirler arası çalışan firma için.",
        "css/tema-tabela.css",
        [.. Fonts.Skip(1).Select(f => f.File)],
        typeof(TabelaCard), typeof(TabelaHeader), typeof(TabelaFooter),
        typeof(TabelaHome), typeof(TabelaFleet), typeof(TabelaDetailHero))
    {
        Fonts = Fonts,
        Palettes = TabelaPalettes.All,
    };
}
