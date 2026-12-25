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
    /// is measured (4.5:1) for every palette in both schemes. Sun, sea, land, sand and road are also section grounds.</summary>
    private static Dictionary<string, string> Scene(string ink, string onDeep, string sunInk, string sky, string skyLow, string sun,
        string sea, string hillFar, string hill, string land, string sand, string road, string line, string wall, string car)
        => new()
        {
            ["sky"] = sky, ["sky-ink"] = ink, ["sky-low"] = skyLow,
            ["sun"] = sun, ["sun-ink"] = sunInk,
            ["sea"] = sea, ["sea-ink"] = onDeep,
            ["hill-far"] = hillFar, ["hill"] = hill,
            ["land"] = land, ["land-ink"] = onDeep,
            ["sand"] = sand, ["sand-ink"] = ink,
            ["road"] = road, ["road-ink"] = onDeep,
            ["line"] = line, ["wall"] = wall, ["car"] = car,
        };

    public static readonly SitePalette Ege = new("ege", "Ege",
        new SchemeColors("#f4fafc", "#ffffff", "#10303c", "#14718f", "#f3ab24")
        {
            Extras = Scene(ink: "#10303c", onDeep: "#ffffff", sunInk: "#10303c", sky: "#cfe8f0", skyLow: "#e6f2ee", sun: "#f3ab24",
                sea: "#14718f", hillFar: "#8fb9c0", hill: "#6f9a63", land: "#4a7a42", sand: "#f1dcae", road: "#3b4a50",
                line: "#fbf6e6", wall: "#fffaf0", car: "#e4572e"),
        },
        new SchemeColors("#0c1c26", "#132935", "#e4f0f4", "#6cc0d8", "#f3ab24")
        {
            Extras = Scene(ink: "#e4f0f4", onDeep: "#e4f0f4", sunInk: "#10303c", sky: "#0f2532", skyLow: "#1a3947", sun: "#f4ecd2",
                sea: "#0b3a4d", hillFar: "#1d4150", hill: "#1c4038", land: "#13302a", sand: "#2c3f41", road: "#0a151b",
                line: "#8fa3a8", wall: "#33505a", car: "#c9472a"),
        });

    public static readonly SitePalette GunBatimi = new("gunbatimi", "Gün batımı",
        new SchemeColors("#fdf6f0", "#ffffff", "#33182b", "#7a2e56", "#f08a4b")
        {
            Extras = Scene(ink: "#33182b", onDeep: "#ffffff", sunInk: "#33182b", sky: "#fbd3b6", skyLow: "#fde6cf", sun: "#f0703a",
                sea: "#8e4166", hillFar: "#cf9fb0", hill: "#8a4f74", land: "#5f3152", sand: "#f6c79a", road: "#43323c",
                line: "#fdf0e0", wall: "#fff3e6", car: "#f3b23c"),
        },
        new SchemeColors("#1c1018", "#281823", "#f6e8ee", "#e79bbd", "#f08a4b")
        {
            Extras = Scene(ink: "#f6e8ee", onDeep: "#f6e8ee", sunInk: "#33182b", sky: "#2a1522", skyLow: "#42203a", sun: "#f4ecd2",
                sea: "#5a2443", hillFar: "#5c3550", hill: "#4a243e", land: "#301629", sand: "#432936", road: "#12090f",
                line: "#b095a3", wall: "#5d3d50", car: "#d8962c"),
        });

    public static readonly SitePalette Karadeniz = new("karadeniz", "Karadeniz",
        new SchemeColors("#f3f7f4", "#ffffff", "#14291f", "#1f6b47", "#d9a441")
        {
            Extras = Scene(ink: "#14291f", onDeep: "#ffffff", sunInk: "#14291f", sky: "#d5e3dc", skyLow: "#eaf1ec", sun: "#e9c46a",
                sea: "#3a7680", hillFar: "#9dbcae", hill: "#4f8a68", land: "#245a3d", sand: "#dddfbd", road: "#3c4742",
                line: "#f6f5e8", wall: "#f7f3e6", car: "#c8402f"),
        },
        new SchemeColors("#0c1712", "#14221b", "#e3efe8", "#74c79b", "#d9a441")
        {
            Extras = Scene(ink: "#e3efe8", onDeep: "#e3efe8", sunInk: "#14291f", sky: "#12211a", skyLow: "#1c342a", sun: "#efe9d2",
                sea: "#154850", hillFar: "#2a5040", hill: "#1f4735", land: "#143022", sand: "#2c3b32", road: "#070d0a",
                line: "#8ea69a", wall: "#3a5548", car: "#ad3a2c"),
        });

    /// <summary>No sea here: UfukHero draws a valley for this key, and "sea" is the plum of its shaded rocks.</summary>
    public static readonly SitePalette Kapadokya = new("kapadokya", "Kapadokya",
        new SchemeColors("#fbf4f2", "#ffffff", "#2a2342", "#3f3a8c", "#e58a5b")
        {
            Extras = Scene(ink: "#2a2342", onDeep: "#ffffff", sunInk: "#2a2342", sky: "#f6d3cf", skyLow: "#fbe6dc", sun: "#f2a65a",
                sea: "#7d4a63", hillFar: "#dcb3b0", hill: "#cf8f6e", land: "#9a5a43", sand: "#f3d6b3", road: "#463f4d",
                line: "#fdf3e8", wall: "#fff2e4", car: "#2f9c95"),
        },
        new SchemeColors("#14111f", "#1e1a2d", "#ece9f6", "#aaa4ec", "#e58a5b")
        {
            Extras = Scene(ink: "#ece9f6", onDeep: "#ece9f6", sunInk: "#2a2342", sky: "#1b1730", skyLow: "#2c2447", sun: "#f4ecd2",
                sea: "#382036", hillFar: "#553f5e", hill: "#4e3545", land: "#35232f", sand: "#4a394b", road: "#0b0910",
                line: "#a79fb8", wall: "#5a4a5c", car: "#23807a"),
        });

    public static readonly IReadOnlyList<SitePalette> All = [Ege, GunBatimi, Karadeniz, Kapadokya];
}
