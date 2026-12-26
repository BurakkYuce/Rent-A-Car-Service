namespace RentACar.PublicSite.Components.Themes.Otopark;

/// <summary>
/// Palettes of the theme "otopark". The floor of every page IS the primary colour (<c>--brand-fill</c>), so a company's own
/// colour takes over the whole site; tema-otopark.css darkens it at night. Both schemes therefore carry the same primary.
/// The FIRST one is the default; the fallbacks in tema-otopark.css and the rows in <c>SitePaletteKeys.Otopark.cs</c> carry the
/// same values (structural tests).
/// </summary>
public static class OtoparkPalettes
{
    /// <summary>Car paints and lamps, printed as <c>--scene-*</c>, the same in every palette.</summary>
    private static readonly Dictionary<string, string> Day = new()
    {
        ["car-white"] = "#f2f5f8", ["car-silver"] = "#c3cbd4", ["car-grey"] = "#5f6875", ["car-black"] = "#23262e",
        ["car-red"] = "#e5232e", ["car-orange"] = "#ff7a00", ["car-yellow"] = "#ffcf00", ["car-green"] = "#0f9d58",
        ["car-blue"] = "#1f8ae0", ["car-navy"] = "#1d3a8f",
        ["glass"] = "#14202b", ["lamp"] = "#fff07a", ["tail"] = "#ff2f3a",
    };

    /// <summary>The same cars with the lights of the car park off.</summary>
    private static readonly Dictionary<string, string> Night = new()
    {
        ["car-white"] = "#c9d0da", ["car-silver"] = "#949dab", ["car-grey"] = "#4c5562", ["car-black"] = "#1b1e25",
        ["car-red"] = "#c41824", ["car-orange"] = "#ee6a00", ["car-yellow"] = "#f2c200", ["car-green"] = "#0c8248",
        ["car-blue"] = "#1a72ba", ["car-navy"] = "#1a3380",
        ["glass"] = "#0d161f", ["lamp"] = "#fff07a", ["tail"] = "#ff2f3a",
    };

    public static readonly SitePalette Mor = new("mor", "Mor",
        new SchemeColors("#ffffff", "#ffffff", "#101014", "#5b1fe0", "#ffe600") { Extras = Day },
        new SchemeColors("#0f0826", "#1b1140", "#ffffff", "#5b1fe0", "#ffe600") { Extras = Night });

    public static readonly SitePalette Mavi = new("mavi", "Mavi",
        new SchemeColors("#ffffff", "#ffffff", "#101014", "#0b45f5", "#ffe600") { Extras = Day },
        new SchemeColors("#060d26", "#0e1940", "#ffffff", "#0b45f5", "#ffe600") { Extras = Night });

    public static readonly SitePalette Yesil = new("yesil", "Yeşil",
        new SchemeColors("#ffffff", "#ffffff", "#101014", "#00804a", "#ffe600") { Extras = Day },
        new SchemeColors("#04150e", "#0a2419", "#ffffff", "#00804a", "#ffe600") { Extras = Night });

    public static readonly SitePalette Pembe = new("pembe", "Pembe",
        new SchemeColors("#ffffff", "#ffffff", "#101014", "#d6006c", "#ffe600") { Extras = Day },
        new SchemeColors("#1c0412", "#2e0a1f", "#ffffff", "#d6006c", "#ffe600") { Extras = Night });

    public static readonly IReadOnlyList<SitePalette> All = [Mor, Mavi, Yesil, Pembe];
}
