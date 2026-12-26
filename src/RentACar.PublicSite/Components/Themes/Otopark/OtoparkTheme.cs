using RentACar.Application.TenantSettings;

namespace RentACar.PublicSite.Components.Themes.Otopark;

/// <summary>Registration of the theme "otopark": components, css file, fonts and palettes. <see cref="SiteThemes.All"/>
/// only lists it, so work on one theme touches no shared file.</summary>
public static class OtoparkTheme
{
    /// <summary>Letters of a Turkish or English page; the rest is in the full files, which are only fetched when such a letter
    /// occurs (a later face of the same family wins for the letters it names).</summary>
    private const string Core = "U+0020-007E,U+00A0,U+00A7,U+00A9,U+00AB,U+00B0,U+00B2,U+00B4,U+00B7,U+00BB,U+00C2,U+00C4,U+00C7,U+00D6-00D7,"
        + "U+00DC,U+00E2,U+00E4,U+00E7,U+00E9,U+00EE,U+00F6,U+00FB-00FC,U+0131,U+2013-2014,U+2018-201A,U+201C-201E,U+2022,U+2026,U+20AC,U+2212";
    private const string TurkishLetters = "U+011E-011F,U+0130,U+015E-015F";
    private const string Turkish = TurkishLetters + ",U+20BA";

    /// <summary>Loaded with the page, 38 KB in all. Big Shoulders Stencil is the lettering painted on the floor (headings and
    /// prices), Big Shoulders the signs, Hanken Grotesk the text.</summary>
    private static readonly IReadOnlyList<ThemeFont> Subsets =
    [
        new("Big Shoulders Stencil", "600 900", "fonts/big-shoulders-stencil-core.woff2", Core),
        new("Big Shoulders Stencil", "600 900", "fonts/big-shoulders-stencil-tr.woff2", Turkish),
        new("Big Shoulders", "600 900", "fonts/big-shoulders-core.woff2", Core),
        new("Big Shoulders", "600 900", "fonts/big-shoulders-tr.woff2", Turkish),
        new("Hanken Grotesk", "400 700", "fonts/hanken-grotesk-core.woff2", Core),
        new("Hanken Grotesk", "400 700", "fonts/hanken-grotesk-tr.woff2", TurkishLetters),
    ];

    /// <summary>Hanken Grotesk has no lira sign: its full file must not be fetched for one.</summary>
    private static readonly IReadOnlyList<ThemeFont> Fonts =
    [
        new("Big Shoulders", "600 900", "fonts/big-shoulders-latin-ext.woff2", SiteThemes.LatinExt),
        new("Big Shoulders", "600 900", "fonts/big-shoulders-latin.woff2", SiteThemes.Latin),
        new("Hanken Grotesk", "400 700", "fonts/hanken-grotesk-latin-ext.woff2", SiteThemes.LatinExt.Replace("U+20AD-20C0", "U+20AD-20B9,U+20BB-20C0")),
        new("Hanken Grotesk", "400 700", "fonts/hanken-grotesk-latin.woff2", SiteThemes.Latin),
        .. Subsets,
    ];

    public static readonly SiteTheme Theme = new(SiteThemeKeys.Otopark, "Otopark",
        "Sitenin tamamı kuşbakışı bir otopark: zemin firmanın rengi, fiyatlar yere boyalı, araçlar yerinde. Şehir içinde, karışık filolu firma için.",
        "css/tema-otopark.css",
        [.. Subsets.Select(f => f.File)],
        typeof(OtoparkCard), typeof(OtoparkHeader), typeof(OtoparkFooter),
        typeof(OtoparkHome), typeof(OtoparkFleet), typeof(OtoparkDetailHero))
    {
        Fonts = Fonts,
        Palettes = OtoparkPalettes.All,
    };
}
