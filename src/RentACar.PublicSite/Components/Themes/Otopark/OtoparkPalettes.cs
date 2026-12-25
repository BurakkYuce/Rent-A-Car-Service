namespace RentACar.PublicSite.Components.Themes.Otopark;

/// <summary>
/// Palettes of the theme "otopark".
/// Painted floor (<c>--scene-floor</c>) and light concrete. The floor gets DARKER at night (lights off), which the brand colour would not do.
/// The FIRST one is the default; the fallbacks in tema-otopark.css and the rows in <c>SitePaletteKeys.Otopark.cs</c> carry the
/// same values (structural tests).
/// </summary>
public static class OtoparkPalettes
{
    /// <summary>Extra colours, printed as <c>--scene-*</c>. A "-ink" name is text on the colour it is named after: that pair
    /// is measured (4.5:1) for every palette in both schemes.</summary>
    private static Dictionary<string, string> Scene(string floor, string floorInk)
        => new() { ["floor"] = floor, ["floor-ink"] = floorInk };

    public static readonly SitePalette Mavi = new("mavi", "Mavi",
        new SchemeColors("#f0f2f4", "#ffffff", "#14181d", "#1747d1", "#ffd23f")
        {
            Extras = Scene(floor: "#1747d1", floorInk: "#ffffff"),
        },
        new SchemeColors("#101318", "#191d24", "#eaedf1", "#8ba8f7", "#ffd23f")
        {
            Extras = Scene(floor: "#10286f", floorInk: "#ffffff"),
        });

    public static readonly SitePalette Yesil = new("yesil", "Yeşil",
        new SchemeColors("#f0f3f1", "#ffffff", "#131a16", "#0b6b3a", "#ffd23f")
        {
            Extras = Scene(floor: "#0b6b3a", floorInk: "#ffffff"),
        },
        new SchemeColors("#0f1411", "#181f1b", "#e9efeb", "#6ccb97", "#ffd23f")
        {
            Extras = Scene(floor: "#073f23", floorInk: "#ffffff"),
        });

    public static readonly SitePalette Turuncu = new("turuncu", "Turuncu",
        new SchemeColors("#f4f2f0", "#ffffff", "#1c1613", "#b83a00", "#2b2f36")
        {
            Extras = Scene(floor: "#b83a00", floorInk: "#ffffff"),
        },
        new SchemeColors("#15110f", "#1f1a17", "#f1ebe8", "#ff9a6b", "#ffd23f")
        {
            Extras = Scene(floor: "#6e2300", floorInk: "#ffffff"),
        });

    public static readonly SitePalette Pembe = new("pembe", "Pembe",
        new SchemeColors("#f5f1f3", "#ffffff", "#1c1318", "#b3125f", "#2b2f36")
        {
            Extras = Scene(floor: "#b3125f", floorInk: "#ffffff"),
        },
        new SchemeColors("#151013", "#1f181c", "#f2eaee", "#f58dbd", "#ffd23f")
        {
            Extras = Scene(floor: "#6b0b39", floorInk: "#ffffff"),
        });

    public static readonly IReadOnlyList<SitePalette> All = [Mavi, Yesil, Turuncu, Pembe];
}
