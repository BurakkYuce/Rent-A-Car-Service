using RentACar.Application.TenantSettings;

namespace RentACar.PublicSite.Components.Themes.Salon;

/// <summary>Registration of the theme "salon": components, css file, fonts and palettes. <see cref="SiteThemes.All"/>
/// only lists it, so work on one theme touches no shared file.</summary>
public static class SalonTheme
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

    public static readonly SiteTheme Theme = new(SiteThemeKeys.Salon, "Salon",
        "Özel galeri gibi: koyu, renkli duvarlar ve her ekranda tek araç. Üst segment filo ve uzun dönem kiralama için.",
        "css/tema-salon.css",
        [.. Fonts.Select(f => f.File)],
        typeof(SalonCard), typeof(SalonHeader), typeof(SalonFooter),
        typeof(SalonHome), typeof(SalonFleet), typeof(SalonDetailHero))
    {
        Fonts = Fonts,
        Palettes = SalonPalettes.All,
    };
}
