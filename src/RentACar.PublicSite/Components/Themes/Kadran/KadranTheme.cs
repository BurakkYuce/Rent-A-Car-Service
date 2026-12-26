using RentACar.Application.TenantSettings;

namespace RentACar.PublicSite.Components.Themes.Kadran;

/// <summary>Registration of the theme "kadran": components, css file, fonts and palettes. <see cref="SiteThemes.All"/>
/// only lists it, so work on one theme touches no shared file.</summary>
public static class KadranTheme
{
    /// <summary>Anybody (numerals and headings, width axis 100-150 set with <c>font-variation-settings</c>) and Saira (text).
    /// Both are subsets: Latin-1 plus the Turkish letters and the lira sign; other letters fall back to the system font.</summary>
    private static readonly IReadOnlyList<ThemeFont> Fonts =
    [
        new("Anybody", "600 800", "fonts/anybody-latin-ext.woff2", SiteThemes.LatinExt),
        new("Anybody", "600 800", "fonts/anybody-latin.woff2", SiteThemes.Latin),
        new("Saira", "400 700", "fonts/saira-latin-ext.woff2", SiteThemes.LatinExt),
        new("Saira", "400 700", "fonts/saira-latin.woff2", SiteThemes.Latin),
    ];

    public static readonly SiteTheme Theme = new(SiteThemeKeys.Kadran, "Kadran",
        "Gösterge paneli: en düşük fiyatlar büyük kadranda, araçlar vites kolunda, koşullar göstergelerde. Hız ve netlik isteyen firma için.",
        "css/tema-kadran.css",
        [.. Fonts.Select(f => f.File)],
        typeof(KadranCard), typeof(KadranHeader), typeof(KadranFooter),
        typeof(KadranHome), typeof(KadranFleet), typeof(KadranDetailHero))
    {
        Fonts = Fonts,
        Palettes = KadranPalettes.All,
    };
}
