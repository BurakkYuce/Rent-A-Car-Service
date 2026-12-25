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
        ["car-white"] = "#e6eaee", ["car-silver"] = "#b9c0c8", ["car-grey"] = "#868d96", ["car-black"] = "#2a2e35",
        ["car-red"] = "#d3262c", ["car-orange"] = "#f07f1f", ["car-yellow"] = "#f5c22b", ["car-green"] = "#2e8b57",
        ["car-blue"] = "#3f8fe0", ["car-navy"] = "#27396b", ["car-brown"] = "#8a6446",
        ["glass"] = "#1c2a36", ["lamp"] = "#fff3cf", ["tail"] = "#ff4b45",
    };

    /// <summary>The same car park with the lights off: paints a third darker, lines stay white, lamps glow.</summary>
    private static Dictionary<string, string> Night(string floor) => new()
    {
        ["floor"] = floor, ["floor-ink"] = "#ffffff",
        ["car-white"] = "#aeb5c0", ["car-silver"] = "#868d99", ["car-grey"] = "#5f6670", ["car-black"] = "#1d2027",
        ["car-red"] = "#9c1b25", ["car-orange"] = "#b85d15", ["car-yellow"] = "#bd9320", ["car-green"] = "#216443",
        ["car-blue"] = "#2c66a6", ["car-navy"] = "#1d2a52", ["car-brown"] = "#654a35",
        ["glass"] = "#0e151d", ["lamp"] = "#fff3cf", ["tail"] = "#ff4b45",
    };

    public static readonly SitePalette Mavi = new("mavi", "Mavi",
        new SchemeColors("#eceff2", "#ffffff", "#14181d", "#0d54da", "#ffd23f") { Extras = Day("#0d54da") },
        new SchemeColors("#101318", "#191d24", "#eaedf1", "#8ba8f7", "#ffd23f") { Extras = Night("#0d2f7a") });

    public static readonly SitePalette Yesil = new("yesil", "Yeşil",
        new SchemeColors("#ecf0ed", "#ffffff", "#131a16", "#0a7a43", "#ffd23f") { Extras = Day("#0a7a43") },
        new SchemeColors("#0f1411", "#181f1b", "#e9efeb", "#6ccb97", "#ffd23f") { Extras = Night("#064a29") });

    public static readonly SitePalette Turuncu = new("turuncu", "Turuncu",
        new SchemeColors("#f1efed", "#ffffff", "#1c1613", "#c94700", "#2b2f36") { Extras = Day("#c94700") },
        new SchemeColors("#15110f", "#1f1a17", "#f1ebe8", "#ff9a6b", "#ffd23f") { Extras = Night("#7a2b00") });

    public static readonly SitePalette Pembe = new("pembe", "Pembe",
        new SchemeColors("#f2eef0", "#ffffff", "#1c1318", "#d0156e", "#2b2f36") { Extras = Day("#d0156e") },
        new SchemeColors("#151013", "#1f181c", "#f2eaee", "#f58dbd", "#ffd23f") { Extras = Night("#7c0d42") });

    public static readonly IReadOnlyList<SitePalette> All = [Mavi, Yesil, Turuncu, Pembe];
}
