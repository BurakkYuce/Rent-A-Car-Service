using RentACar.Application.TenantSettings;

namespace RentACar.PublicSite.Components.Themes.Tabela;

/// <summary>Registration of the theme "tabela": components, css file, fonts and palettes. <see cref="SiteThemes.All"/>
/// only lists it, so work on one theme touches no shared file.</summary>
public static class TabelaTheme
{
    /// <summary>One family for everything, as on the road: Overpass descends from the letters of motorway signs. The lira
    /// sign (U+20BA) is in latin-ext, Turkish letters are in both files.</summary>
    private static readonly IReadOnlyList<ThemeFont> Fonts =
    [
        new("Overpass", "400 900", "fonts/overpass-latin-ext.woff2", SiteThemes.LatinExt),
        new("Overpass", "400 900", "fonts/overpass-latin.woff2", SiteThemes.Latin),
    ];

    public static readonly SiteTheme Theme = new(SiteThemeKeys.Tabela, "Tabela",
        "Otoyol levhaları gibi: sınıflar ve fiyatlar mesafe okur gibi okunur. Havalimanı ve şehirler arası çalışan firma için.",
        "css/tema-tabela.css",
        [.. Fonts.Select(f => f.File)],
        typeof(TabelaCard), typeof(TabelaHeader), typeof(TabelaFooter),
        typeof(TabelaHome), typeof(TabelaFleet), typeof(TabelaDetailHero))
    {
        Fonts = Fonts,
        Palettes = TabelaPalettes.All,
    };
}
