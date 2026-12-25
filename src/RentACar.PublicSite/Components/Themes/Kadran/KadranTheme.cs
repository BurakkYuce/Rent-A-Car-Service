using RentACar.Application.TenantSettings;

namespace RentACar.PublicSite.Components.Themes.Kadran;

/// <summary>Registration of the theme "kadran": components, css file, fonts and palettes. <see cref="SiteThemes.All"/>
/// only lists it, so work on one theme touches no shared file.</summary>
public static class KadranTheme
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

    public static readonly SiteTheme Theme = new(SiteThemeKeys.Kadran, "Kadran",
        "Özel galeri gibi: koyu, renkli duvarlar ve her ekranda tek araç. Üst segment filo ve uzun dönem kiralama için.",
        "css/tema-kadran.css",
        [.. Fonts.Select(f => f.File)],
        typeof(KadranCard), typeof(KadranHeader), typeof(KadranFooter),
        typeof(KadranHome), typeof(KadranFleet), typeof(KadranDetailHero))
    {
        Fonts = Fonts,
        Palettes = KadranPalettes.All,
    };
}
