using RentACar.Application.TenantSettings;

namespace RentACar.PublicSite.Components.Themes.Salon;

/// <summary>Registration of the theme "salon": components, css file, fonts and palettes. <see cref="SiteThemes.All"/>
/// only lists it, so work on one theme touches no shared file.</summary>
public static class SalonTheme
{
    /// <summary>Bodoni Moda has one weight and an optical size axis (hairlines get thinner as the type grows). It has no
    /// lira sign: that glyph comes from Albert Sans, the next family in <c>--font-display</c>.</summary>
    private static readonly IReadOnlyList<ThemeFont> Fonts =
    [
        new("Bodoni Moda", "500", "fonts/bodoni-moda-latin-ext.woff2", SiteThemes.LatinExt),
        new("Bodoni Moda", "500", "fonts/bodoni-moda-latin.woff2", SiteThemes.Latin),
        new("Albert Sans", "400 600", "fonts/albert-sans-latin-ext.woff2", SiteThemes.LatinExt),
        new("Albert Sans", "400 600", "fonts/albert-sans-latin.woff2", SiteThemes.Latin),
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
