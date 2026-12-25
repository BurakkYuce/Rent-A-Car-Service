using RentACar.Application.TenantSettings;

namespace RentACar.PublicSite.Components.Themes.Ufuk;

/// <summary>Registration of the theme "ufuk": components, css file, fonts and palettes. <see cref="SiteThemes.All"/>
/// only lists it, so work on one theme touches no shared file.</summary>
public static class UfukTheme
{
    /// <summary>Josefin Sans (headings and prices) has the geometry of a travel poster; Mulish carries the text. The lira
    /// sign (U+20BA) is in latin-ext, Turkish letters are in both files.</summary>
    private static readonly IReadOnlyList<ThemeFont> Fonts =
    [
        new("Josefin Sans", "600 700", "fonts/josefin-sans-latin-ext.woff2", SiteThemes.LatinExt),
        new("Josefin Sans", "600 700", "fonts/josefin-sans-latin.woff2", SiteThemes.Latin),
        new("Mulish", "400 700", "fonts/mulish-latin-ext.woff2", SiteThemes.LatinExt),
        new("Mulish", "400 700", "fonts/mulish-latin.woff2", SiteThemes.Latin),
    ];

    public static readonly SiteTheme Theme = new(SiteThemeKeys.Ufuk, "Ufuk",
        "Yol posteri gibi: gökyüzünden yola inen çizim, fotoğraf olmadan da dolu görünür. Sahil ve tatil bölgesindeki firma için.",
        "css/tema-ufuk.css",
        [.. Fonts.Select(f => f.File)],
        typeof(UfukCard), typeof(UfukHeader), typeof(UfukFooter),
        typeof(UfukHome), typeof(UfukFleet), typeof(UfukDetailHero))
    {
        Fonts = Fonts,
        Palettes = UfukPalettes.All,
    };
}
