namespace RentACar.PublicSite.Components.Themes.Ufuk;

/// <summary>
/// Palettes of the theme "ufuk": one day on the road, each place in its own flat poster colours. The scene tokens
/// (<c>--scene-*</c>) are the grounds of the drive from first light to night (dawn, noon, sunset, late, dusk, night, deep)
/// and the few things that stand on them; in the dark scheme the same drive happens after sunset, under a white moon.
/// The FIRST one is the default; the fallbacks in tema-ufuk.css and the rows in <c>SitePaletteKeys.Ufuk.cs</c> carry the
/// same values (structural tests).
/// </summary>
public static class UfukPalettes
{
    // Grounds that carry the light ink. The rest carries the palette's own dark ink.
    private static readonly string[] Light = ["dusk", "night", "deep", "road"];
    private static readonly string[] LightLate = ["late", "dusk", "night", "deep", "road"];
    private static readonly string[] Night = ["sky", "dawn", "noon", "sunset", "late", "dusk", "night", "deep", "road"];

    /// <summary>Extra colours, printed as <c>--scene-*</c>. A "-ink" name is text on the colour it is named after: that pair
    /// is measured (4.5:1) for every palette in both schemes.</summary>
    private static Dictionary<string, string> Scene(string ink, string light, string[] darkGrounds, string sky, string glow, string sun, string dawn,
        string noon, string sunset, string late, string dusk, string night, string deep, string road, string sea, string peak, string far,
        string line, string lamp)
    {
        var scene = new Dictionary<string, string>
        {
            ["sky"] = sky, ["glow"] = glow, ["sun"] = sun, ["dawn"] = dawn, ["noon"] = noon, ["sunset"] = sunset, ["late"] = late,
            ["dusk"] = dusk, ["night"] = night, ["deep"] = deep, ["road"] = road, ["sea"] = sea, ["peak"] = peak, ["far"] = far,
            ["line"] = line, ["lamp"] = lamp,
        };
        foreach (var ground in new[] { "sky", "sun", "dawn", "noon", "sunset", "late", "dusk", "night", "deep", "road" })
            scene[ground + "-ink"] = darkGrounds.Contains(ground) ? light : ink;
        return scene;
    }

    public static readonly SitePalette Ege = new("ege", "Ege",
        new SchemeColors("#ffffff", "#ffffff", "#0b1b3a", "#0052e0", "#ffd400")
        {
            Extras = Scene(ink: "#0b1b3a", light: "#ffffff", darkGrounds: Light,
                sky: "#ff9ec4", glow: "#ffc3db", sun: "#ffd400", dawn: "#ffd400", noon: "#6fd6ff", sunset: "#ff6a4d", late: "#ff5c9d", dusk: "#5a2fd0",
                night: "#2a1c8c", deep: "#0d1147", road: "#1b2440", sea: "#00a3d9", peak: "#5a2fd0", far: "#a98bff", line: "#ffffff", lamp: "#ffd400"),
        },
        new SchemeColors("#071029", "#0f1b3d", "#eaf2ff", "#2f69ff", "#ffd400")
        {
            Extras = Scene(ink: "#0b1b3a", light: "#eaf2ff", darkGrounds: Night,
                sky: "#241a86", glow: "#3a2cb0", sun: "#ffffff", dawn: "#006f87", noon: "#0a4fa8", sunset: "#b3195f", late: "#8a1782", dusk: "#5a2fd0",
                night: "#24187a", deep: "#080a2b", road: "#040718", sea: "#006a9e", peak: "#7a4dff", far: "#4a35c4", line: "#dbe4ff", lamp: "#ffd400"),
        });

    public static readonly SitePalette GunBatimi = new("gunbatimi", "Gün batımı",
        new SchemeColors("#ffffff", "#ffffff", "#2b0a3d", "#b3126b", "#ffc400")
        {
            Extras = Scene(ink: "#2b0a3d", light: "#ffffff", darkGrounds: LightLate,
                sky: "#ff8a2b", glow: "#ffb000", sun: "#ffe600", dawn: "#ffe600", noon: "#ff9ed2", sunset: "#ff5a36", late: "#c4157a", dusk: "#6a1bb8",
                night: "#3d1286", deep: "#1b0747", road: "#2a1040", sea: "#ff4f8f", peak: "#6a1bb8", far: "#ff9ed2", line: "#ffffff", lamp: "#ffe600"),
        },
        new SchemeColors("#17051f", "#260b33", "#fbeaff", "#d61a7f", "#ffc400")
        {
            Extras = Scene(ink: "#2b0a3d", light: "#fbeaff", darkGrounds: Night,
                sky: "#4a0a63", glow: "#6d1286", sun: "#ffffff", dawn: "#6a1bb8", noon: "#8f1068", sunset: "#b0201c", late: "#a01270", dusk: "#5f18a8",
                night: "#350f75", deep: "#13042e", road: "#090112", sea: "#7a1f9c", peak: "#9a3be0", far: "#7a1f90", line: "#f3d9ff", lamp: "#ffe600"),
        });

    public static readonly SitePalette Karadeniz = new("karadeniz", "Karadeniz",
        new SchemeColors("#ffffff", "#ffffff", "#04261f", "#007a5a", "#d4ff3a")
        {
            Extras = Scene(ink: "#04261f", light: "#ffffff", darkGrounds: Light,
                sky: "#7df0e6", glow: "#b9fbf4", sun: "#ffe600", dawn: "#ffe600", noon: "#8fe0ff", sunset: "#ff7a5c", late: "#ff5f86", dusk: "#006d8f",
                night: "#00485f", deep: "#022a38", road: "#0c2b2b", sea: "#00a3c7", peak: "#006d8f", far: "#36cfa0", line: "#ffffff", lamp: "#ffe600"),
        },
        new SchemeColors("#021713", "#07261f", "#e2fff6", "#00825f", "#d4ff3a")
        {
            Extras = Scene(ink: "#04261f", light: "#e2fff6", darkGrounds: Night,
                sky: "#00505e", glow: "#00707a", sun: "#ffffff", dawn: "#00695e", noon: "#00607f", sunset: "#a81f4d", late: "#7d1a5c", dusk: "#00607f",
                night: "#003f57", deep: "#011b24", road: "#000b0c", sea: "#00708c", peak: "#0092a8", far: "#00785f", line: "#d5fff2", lamp: "#ffe600"),
        });

    public static readonly SitePalette Kapadokya = new("kapadokya", "Kapadokya",
        new SchemeColors("#ffffff", "#ffffff", "#1c0f4d", "#5b2ee5", "#ff5a4a")
        {
            Extras = Scene(ink: "#1c0f4d", light: "#ffffff", darkGrounds: Light,
                sky: "#ff8f7d", glow: "#ffb3a6", sun: "#ffe03d", dawn: "#ffe03d", noon: "#c9b8ff", sunset: "#ff7ab8", late: "#ff5f7a", dusk: "#00776b",
                night: "#35189c", deep: "#170a4f", road: "#1f1350", sea: "#00c2b2", peak: "#00a396", far: "#ffb8dc", line: "#ffffff", lamp: "#ffe03d"),
        },
        new SchemeColors("#0d0726", "#19103f", "#f0ecff", "#7a4dff", "#ff7a6b")
        {
            Extras = Scene(ink: "#1c0f4d", light: "#f0ecff", darkGrounds: Night,
                sky: "#3a1a9c", glow: "#5428c4", sun: "#ffffff", dawn: "#00695e", noon: "#4a2bb8", sunset: "#a31e72", late: "#a3203f", dusk: "#00695e",
                night: "#2b1480", deep: "#0d0633", road: "#050113", sea: "#00776b", peak: "#00958a", far: "#6a45e0", line: "#e3dcff", lamp: "#ffe03d"),
        });

    public static readonly IReadOnlyList<SitePalette> All = [Ege, GunBatimi, Karadeniz, Kapadokya];
}
