namespace RentACar.PublicSite.Components.Themes.Otopark;

/// <summary>
/// Palettes of the theme "otopark".
/// Painted floor (<c>--scene-floor</c>) and light concrete. The floor gets DARKER at night (lights off), which the brand colour would not do.
/// The FIRST one is the default; the fallbacks in tema-otopark.css and the rows in <c>SitePaletteKeys.Otopark.cs</c> carry the
/// same values (structural tests).
/// </summary>
public static class OtoparkPalettes
{
    /// <summary>Extra colours, printed as <c>--scene-*</c>: the floor and the car paints. A "-ink" name is text on the colour it
    /// is named after: that pair is measured (4.5:1) for every palette in both schemes.</summary>
    private static Dictionary<string, string> Day(string floor) => new()
    {
        ["floor"] = floor, ["floor-ink"] = "#ffffff",
        ["car-white"] = "#e6eaee", ["car-silver"] = "#b9c0c8", ["car-grey"] = "#5b626c", ["car-black"] = "#2a2e35",
        ["car-red"] = "#d3262c", ["car-orange"] = "#f07f1f", ["car-yellow"] = "#f5c22b", ["car-green"] = "#2e8b57",
        ["car-blue"] = "#3f8fe0", ["car-navy"] = "#27396b",
        ["glass"] = "#1c2a36", ["lamp"] = "#fff07a", ["tail"] = "#ff4b45",
    };

    /// <summary>The same car park with the lights off: paints a third darker, lines stay white, lamps glow.</summary>
    private static Dictionary<string, string> Night(string floor) => new()
    {
        ["floor"] = floor, ["floor-ink"] = "#ffffff",
        ["car-white"] = "#aeb5c0", ["car-silver"] = "#868d99", ["car-grey"] = "#434a54", ["car-black"] = "#1d2027",
        ["car-red"] = "#9c1b25", ["car-orange"] = "#d95a00", ["car-yellow"] = "#d6ac00", ["car-green"] = "#216443",
        ["car-blue"] = "#2c66a6", ["car-navy"] = "#1d2a52",
        ["glass"] = "#0e151d", ["lamp"] = "#fff07a", ["tail"] = "#ff4b45",
    };

    public static readonly SitePalette Mor = new("mor", "Mor",
        new SchemeColors("#ffffff", "#ffffff", "#101014", "#5b1fe0", "#ffe600") { Extras = Day("#5b1fe0") },
        new SchemeColors("#0f0826", "#1b1140", "#ffffff", "#b79bff", "#ffe600") { Extras = Night("#30108a") });

    public static readonly SitePalette Mavi = new("mavi", "Mavi",
        new SchemeColors("#ffffff", "#ffffff", "#101014", "#0b45f5", "#ffe600") { Extras = Day("#0b45f5") },
        new SchemeColors("#060d26", "#0e1940", "#ffffff", "#8fb0ff", "#ffe600") { Extras = Night("#0a2a9c") });

    public static readonly SitePalette Yesil = new("yesil", "Yeşil",
        new SchemeColors("#ffffff", "#ffffff", "#101014", "#00804a", "#ffe600") { Extras = Day("#00804a") },
        new SchemeColors("#04150e", "#0a2419", "#ffffff", "#4fe0a0", "#ffe600") { Extras = Night("#005232") });

    public static readonly SitePalette Pembe = new("pembe", "Pembe",
        new SchemeColors("#ffffff", "#ffffff", "#101014", "#d6006c", "#ffe600") { Extras = Day("#d6006c") },
        new SchemeColors("#1c0412", "#2e0a1f", "#ffffff", "#ff8cc2", "#ffe600") { Extras = Night("#8f0049") });

    public static readonly IReadOnlyList<SitePalette> All = [Mor, Mavi, Yesil, Pembe];
}
