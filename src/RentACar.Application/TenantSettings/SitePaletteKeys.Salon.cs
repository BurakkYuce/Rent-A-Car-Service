namespace RentACar.Application.TenantSettings;

public static partial class SitePaletteKeys
{
    /// <summary>Palette cards of the theme "salon": the same values as PublicSite's <c>SalonPalettes</c> (structural test).
    /// A property, not a field: field initializers of a partial class have no defined order across files.</summary>
    private static IReadOnlyList<SitePaletteOption> Salon =>
    [
        new("bordo", "Bordo", "#4a0f1c", "#f8ebe7", "#f2cfc6", null, "#330a13"),
        new("yesil", "Yeşil", "#0f3d2e", "#eef4ec", "#f0dfa8", null, "#0a2a20"),
        new("petrol", "Petrol", "#0d3b47", "#e9f4f6", "#cfe9f0", null, "#082831"),
        new("taba", "Taba", "#4b2a17", "#f8efe7", "#c9dff0", null, "#331c0f"),
    ];
}
