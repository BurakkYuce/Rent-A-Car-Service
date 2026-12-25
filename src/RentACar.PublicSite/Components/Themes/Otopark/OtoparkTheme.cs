using RentACar.Application.TenantSettings;

namespace RentACar.PublicSite.Components.Themes.Otopark;

/// <summary>Registration of the theme "otopark": components, css file, fonts and palettes. <see cref="SiteThemes.All"/>
/// only lists it, so work on one theme touches no shared file.</summary>
public static class OtoparkTheme
{
    /// <summary>Big Shoulders (tall, narrow: floor lettering) and Hanken Grotesk, both variable. The lira sign (U+20BA) is
    /// in latin-ext, Turkish letters are in both files.</summary>
    private static readonly IReadOnlyList<ThemeFont> Fonts =
    [
        new("Big Shoulders", "600 900", "fonts/big-shoulders-latin-ext.woff2", SiteThemes.LatinExt),
        new("Big Shoulders", "600 900", "fonts/big-shoulders-latin.woff2", SiteThemes.Latin),
        new("Hanken Grotesk", "400 700", "fonts/hanken-grotesk-latin-ext.woff2", SiteThemes.LatinExt),
        new("Hanken Grotesk", "400 700", "fonts/hanken-grotesk-latin.woff2", SiteThemes.Latin),
    ];

    public static readonly SiteTheme Theme = new(SiteThemeKeys.Otopark, "Otopark",
        "Kuşbakışı otopark: boyalı zemin, beyaz park çizgileri, eğlenceli ve çok grafik. Şehir içinde, karışık filolu firma için.",
        "css/tema-otopark.css",
        [.. Fonts.Select(f => f.File)],
        typeof(OtoparkCard), typeof(OtoparkHeader), typeof(OtoparkFooter),
        typeof(OtoparkHome), typeof(OtoparkFleet), typeof(OtoparkDetailHero))
    {
        Fonts = Fonts,
        Palettes = OtoparkPalettes.All,
    };
}
