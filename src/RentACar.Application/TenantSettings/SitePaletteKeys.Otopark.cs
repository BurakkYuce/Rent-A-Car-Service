namespace RentACar.Application.TenantSettings;

public static partial class SitePaletteKeys
{
    /// <summary>Palette cards of the theme "otopark": the same values as PublicSite's <c>OtoparkPalettes</c> (structural test).
    /// A property, not a field: field initializers of a partial class have no defined order across files.</summary>
    private static IReadOnlyList<SitePaletteOption> Otopark =>
    [
        new("mor", "Mor", "#ffffff", "#101014", "#5b1fe0", "#ffe600", "#0f0826"),
        new("mavi", "Mavi", "#ffffff", "#101014", "#0b45f5", "#ffe600", "#060d26"),
        new("yesil", "Yeşil", "#ffffff", "#101014", "#00804a", "#ffe600", "#04150e"),
        new("pembe", "Pembe", "#ffffff", "#101014", "#d6006c", "#ffe600", "#1c0412"),
    ];
}
