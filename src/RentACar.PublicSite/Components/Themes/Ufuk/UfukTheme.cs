using RentACar.Application.TenantSettings;

namespace RentACar.PublicSite.Components.Themes.Ufuk;

/// <summary>Registration of the theme "ufuk": components, css file, fonts and palettes. <see cref="SiteThemes.All"/>
/// only lists it, so work on one theme touches no shared file.</summary>
public static class UfukTheme
{
    /// <summary>Latin plus the Turkish letters and the lira sign in ONE file, so a Turkish page loads two fonts in all.</summary>
    private const string Turkish = "U+0020-007E,U+00A0-00FF,U+011E-011F,U+0130-0131,U+015E-015F,U+20BA,U+2013-2014,U+2018-201E,U+2026,U+2212";

    /// <summary>"Ufuk Display" is Paytone One, a heavy and friendly poster face, cut down to these letters (its licence reserves
    /// the original name for unmodified files). Mulish carries the text. The latin-ext files hold the remaining letters and
    /// are fetched only by a page that uses one.</summary>
    private static readonly IReadOnlyList<ThemeFont> Fonts =
    [
        new("Ufuk Display", "400", "fonts/ufuk-display-latin-ext.woff2", SiteThemes.LatinExt),
        new("Ufuk Display", "400", "fonts/ufuk-display-latin.woff2", Turkish),
        new("Mulish", "400 800", "fonts/mulish-latin-ext.woff2", SiteThemes.LatinExt),
        new("Mulish", "400 800", "fonts/mulish-latin.woff2", Turkish),
    ];

    public static readonly SiteTheme Theme = new(SiteThemeKeys.Ufuk, "Ufuk",
        "Kesintisiz bir yolculuk: ana sayfa gün doğumundan geceye uzanan tek bir yol, fotoğraf olmadan da dolu görünür. Sahil ve tatil bölgesindeki firma için.",
        "css/tema-ufuk.css",
        ["fonts/ufuk-display-latin.woff2", "fonts/mulish-latin.woff2"],
        typeof(UfukCard), typeof(UfukHeader), typeof(UfukFooter),
        typeof(UfukHome), typeof(UfukFleet), typeof(UfukDetailHero))
    {
        Fonts = Fonts,
        Palettes = UfukPalettes.All,
    };
}
