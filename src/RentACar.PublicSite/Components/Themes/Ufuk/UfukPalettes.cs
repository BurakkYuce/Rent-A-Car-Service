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
        new SchemeColors("#ffffff", "#ffffff", "#0b1b3a", "#0052e0", "#ffd400")
        {
            Extras = Scene(ink: "#0b1b3a", onDeep: "#ffffff", sunInk: "#0b1b3a", sky: "#7fd8ff", skyLow: "#c9f0ff", sun: "#ffd400",
                sea: "#0052e0", hillFar: "#3fc3b0", hill: "#12b36b", land: "#007a4d", sand: "#ffe04d", road: "#1b2440",
                line: "#ffffff", wall: "#ffffff", car: "#ff4326"),
        },
        new SchemeColors("#071029", "#0f1b3d", "#eaf2ff", "#6fb3ff", "#ffd400")
        {
            Extras = Scene(ink: "#eaf2ff", onDeep: "#eaf2ff", sunInk: "#0b1b3a", sky: "#0a1a4d", skyLow: "#14307a", sun: "#ffffff",
                sea: "#06309a", hillFar: "#0f5a6e", hill: "#0b5a46", land: "#06382e", sand: "#1a2f73", road: "#050a1a",
                line: "#b8c6ea", wall: "#3a59b0", car: "#ff4326"),
        });

    public static readonly SitePalette GunBatimi = new("gunbatimi", "Gün batımı",
        new SchemeColors("#ffffff", "#ffffff", "#2b0a3d", "#b3126b", "#ffc400")
        {
            Extras = Scene(ink: "#2b0a3d", onDeep: "#ffffff", sunInk: "#2b0a3d", sky: "#ff9cc8", skyLow: "#ffc9e0", sun: "#ffc400",
                sea: "#6a1bb8", hillFar: "#e8589f", hill: "#c2187a", land: "#7a0f6e", sand: "#ff8fbb", road: "#2a1040",
                line: "#ffffff", wall: "#ffffff", car: "#ffc400"),
        },
        new SchemeColors("#17051f", "#260b33", "#fbeaff", "#ff8ac4", "#ffc400")
        {
            Extras = Scene(ink: "#fbeaff", onDeep: "#fbeaff", sunInk: "#2b0a3d", sky: "#3a0a55", skyLow: "#6b1273", sun: "#ffffff",
                sea: "#3a0f7a", hillFar: "#7a1f70", hill: "#5f0f5c", land: "#3f0a45", sand: "#6b1260", road: "#0d0214",
                line: "#d9b3e6", wall: "#8a3aa0", car: "#ffc400"),
        });

    public static readonly SitePalette Karadeniz = new("karadeniz", "Karadeniz",
        new SchemeColors("#ffffff", "#ffffff", "#04261f", "#007a5a", "#d4ff3a")
        {
            Extras = Scene(ink: "#04261f", onDeep: "#ffffff", sunInk: "#04261f", sky: "#8df0e0", skyLow: "#cbfaf1", sun: "#ffe600",
                sea: "#006d8f", hillFar: "#36cfa0", hill: "#00a86b", land: "#00694a", sand: "#c4f25a", road: "#0c2b2b",
                line: "#ffffff", wall: "#ffffff", car: "#ff2f5b"),
        },
        new SchemeColors("#021713", "#07261f", "#e2fff6", "#4fe0b0", "#d4ff3a")
        {
            Extras = Scene(ink: "#e2fff6", onDeep: "#e2fff6", sunInk: "#04261f", sky: "#04332e", skyLow: "#075a4c", sun: "#ffffff",
                sea: "#00465e", hillFar: "#0b6b55", hill: "#065440", land: "#033a2c", sand: "#0e5540", road: "#010d0b",
                line: "#a5d9c9", wall: "#1f7d66", car: "#ff2f5b"),
        });

    /// <summary>No sea here: UfukHero draws a valley for this key, and "sea" is the violet of its shaded rocks.</summary>
    public static readonly SitePalette Kapadokya = new("kapadokya", "Kapadokya",
        new SchemeColors("#ffffff", "#ffffff", "#1c0f4d", "#5b2ee5", "#ff5a4a")
        {
            Extras = Scene(ink: "#1c0f4d", onDeep: "#ffffff", sunInk: "#1c0f4d", sky: "#c4b5ff", skyLow: "#e5deff", sun: "#ff8a7a",
                sea: "#4a1fc0", hillFar: "#a58cff", hill: "#8a5cff", land: "#5b2ee5", sand: "#ffb3d9", road: "#1f1350",
                line: "#ffffff", wall: "#ffffff", car: "#00c2b2"),
        },
        new SchemeColors("#0d0726", "#19103f", "#f0ecff", "#b3a0ff", "#ff7a6b")
        {
            Extras = Scene(ink: "#f0ecff", onDeep: "#f0ecff", sunInk: "#1c0f4d", sky: "#1b0f5c", skyLow: "#35209c", sun: "#ffffff",
                sea: "#2b1480", hillFar: "#4630a8", hill: "#3a1f9c", land: "#24106b", sand: "#4a1f73", road: "#070314",
                line: "#c3b8f0", wall: "#5a45b8", car: "#00c2b2"),
        });

    public static readonly IReadOnlyList<SitePalette> All = [Ege, GunBatimi, Karadeniz, Kapadokya];
}
