namespace RentACar.PublicSite.Components.Themes.Ufuk;

/// <summary>
/// Palettes of the theme "ufuk".
/// Bright poster colours. The scene tokens (<c>--scene-*</c>) paint the landscape: at night the same place with a moon instead of the sun.
/// The FIRST one is the default; the fallbacks in tema-ufuk.css and the rows in <c>SitePaletteKeys.Ufuk.cs</c> carry the
/// same values (structural tests).
/// </summary>
public static class UfukPalettes
{
    /// <summary>Extra colours, printed as <c>--scene-*</c>. A "-ink" name is text on the colour it is named after: that pair
    /// is measured (4.5:1) for every palette in both schemes.</summary>
    private static Dictionary<string, string> Scene(string sky, string skyInk, string sun, string sea, string hillFar, string hill, string road)
        => new() { ["sky"] = sky, ["sky-ink"] = skyInk, ["sun"] = sun, ["sea"] = sea, ["hill-far"] = hillFar, ["hill"] = hill, ["road"] = road };

    public static readonly SitePalette Ege = new("ege", "Ege",
        new SchemeColors("#f4fafc", "#ffffff", "#10303c", "#14718f", "#f3ab24")
        {
            Extras = Scene(sky: "#cfe8f0", skyInk: "#10303c", sun: "#f3ab24", sea: "#14718f", hillFar: "#8fb3a0", hill: "#5b8a4c", road: "#3b4a50"),
        },
        new SchemeColors("#0c1c26", "#132935", "#e4f0f4", "#6cc0d8", "#f3ab24")
        {
            Extras = Scene(sky: "#0f2532", skyInk: "#e4f0f4", sun: "#f4ecd2", sea: "#0b3a4d", hillFar: "#1b3a40", hill: "#17352a", road: "#070f14"),
        });

    public static readonly SitePalette GunBatimi = new("gunbatimi", "Gün batımı",
        new SchemeColors("#fdf6f0", "#ffffff", "#33182b", "#7a2e56", "#f08a4b")
        {
            Extras = Scene(sky: "#fbd3b6", skyInk: "#33182b", sun: "#f0703a", sea: "#a34a6b", hillFar: "#b98aa3", hill: "#6d3a5c", road: "#43323c"),
        },
        new SchemeColors("#1c1018", "#281823", "#f6e8ee", "#e79bbd", "#f08a4b")
        {
            Extras = Scene(sky: "#2a1522", skyInk: "#f6e8ee", sun: "#f4ecd2", sea: "#4a1f38", hillFar: "#3d2234", hill: "#2d1626", road: "#100a0e"),
        });

    public static readonly SitePalette Karadeniz = new("karadeniz", "Karadeniz",
        new SchemeColors("#f3f7f4", "#ffffff", "#14291f", "#1f6b47", "#d9a441")
        {
            Extras = Scene(sky: "#d5e3dc", skyInk: "#14291f", sun: "#e9c46a", sea: "#3f7d86", hillFar: "#8fb09d", hill: "#2f6b4a", road: "#3c4742"),
        },
        new SchemeColors("#0c1712", "#14221b", "#e3efe8", "#74c79b", "#d9a441")
        {
            Extras = Scene(sky: "#12211a", skyInk: "#e3efe8", sun: "#efe9d2", sea: "#123b40", hillFar: "#1d3a2c", hill: "#142c20", road: "#070d0a"),
        });

    public static readonly SitePalette Kapadokya = new("kapadokya", "Kapadokya",
        new SchemeColors("#fbf4f2", "#ffffff", "#2a2342", "#3f3a8c", "#e58a5b")
        {
            Extras = Scene(sky: "#f6d3cf", skyInk: "#2a2342", sun: "#f2a65a", sea: "#7f77b8", hillFar: "#d9ab94", hill: "#b9785c", road: "#463f4d"),
        },
        new SchemeColors("#14111f", "#1e1a2d", "#ece9f6", "#aaa4ec", "#e58a5b")
        {
            Extras = Scene(sky: "#1b1730", skyInk: "#ece9f6", sun: "#f4ecd2", sea: "#2b2658", hillFar: "#3a2a34", hill: "#2c1f27", road: "#0b0910"),
        });

    public static readonly IReadOnlyList<SitePalette> All = [Ege, GunBatimi, Karadeniz, Kapadokya];
}
