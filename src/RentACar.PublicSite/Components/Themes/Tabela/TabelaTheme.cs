using RentACar.Application.TenantSettings;

namespace RentACar.PublicSite.Components.Themes.Tabela;

/// <summary>Registration of the theme "tabela": components, css file, fonts and palettes. <see cref="SiteThemes.All"/>
/// only lists it, so work on one theme touches no shared file.</summary>
public static class TabelaTheme
{
    /// <summary>Starting fonts, shared by all four themes until the design brings its own. The lira sign (U+20BA) is in
    /// latin-ext, Turkish letters are in both files.</summary>
    private static readonly IReadOnlyList<ThemeFont> Fonts =
    [
        new("Plus Jakarta Sans", "700 800", "fonts/plus-jakarta-sans-latin-ext.woff2", SiteThemes.LatinExt),
        new("Plus Jakarta Sans", "700 800", "fonts/plus-jakarta-sans-latin.woff2", SiteThemes.Latin),
        new("Public Sans", "400 600", "fonts/public-sans-latin-ext.woff2", SiteThemes.LatinExt),
        new("Public Sans", "400 600", "fonts/public-sans-latin.woff2", SiteThemes.Latin),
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
