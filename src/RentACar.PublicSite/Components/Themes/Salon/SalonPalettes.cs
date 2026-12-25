namespace RentACar.PublicSite.Components.Themes.Salon;

/// <summary>
/// Palettes of the theme "salon".
/// Leather colours: the wall is dark in BOTH schemes (<c>DarkInLightMode</c>), one tone deeper at night. No second accent: buttons carry the second leather colour.
/// The FIRST one is the default; the fallbacks in tema-salon.css and the rows in <c>SitePaletteKeys.Salon.cs</c> carry the
/// same values (structural tests).
/// </summary>
public static class SalonPalettes
{
    public static readonly SitePalette Bordo = new("bordo", "Bordo",
        new SchemeColors("#4a0f1c", "#5a1826", "#f8ebe7", "#f2cfc6"),
        new SchemeColors("#330a13", "#42111c", "#f5e6e2", "#f2cfc6")) { DarkInLightMode = true };

    public static readonly SitePalette Yesil = new("yesil", "Yeşil",
        new SchemeColors("#0f3d2e", "#184a39", "#eef4ec", "#f0dfa8"),
        new SchemeColors("#0a2a20", "#12372b", "#e8f0e7", "#f0dfa8")) { DarkInLightMode = true };

    public static readonly SitePalette Petrol = new("petrol", "Petrol",
        new SchemeColors("#0d3b47", "#164955", "#e9f4f6", "#cfe9f0"),
        new SchemeColors("#082831", "#10353f", "#e2eff2", "#cfe9f0")) { DarkInLightMode = true };

    public static readonly SitePalette Taba = new("taba", "Taba",
        new SchemeColors("#4b2a17", "#5b3520", "#f8efe7", "#c9dff0"),
        new SchemeColors("#331c0f", "#422617", "#f4e9e0", "#c9dff0")) { DarkInLightMode = true };

    public static readonly IReadOnlyList<SitePalette> All = [Bordo, Yesil, Petrol, Taba];
}
