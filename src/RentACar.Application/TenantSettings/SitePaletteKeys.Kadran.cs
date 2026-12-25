namespace RentACar.Application.TenantSettings;

public static partial class SitePaletteKeys
{
    /// <summary>Palette cards of the theme "kadran": the same values as PublicSite's <c>KadranPalettes</c> (structural test).
    /// A property, not a field: field initializers of a partial class have no defined order across files.</summary>
    private static IReadOnlyList<SitePaletteOption> Kadran =>
    [
        new("sari", "Sarı", "#ffffff", "#111114", "#ffd200", "#e4002b", "#0b0b0f"),
        new("kirmizi", "Kırmızı", "#ffffff", "#111114", "#d6001c", "#ffe000", "#0b0b0f"),
        new("kobalt", "Kobalt", "#ffffff", "#111114", "#0a33ff", "#ffe000", "#0b0b0f"),
        new("beyaz", "Beyaz", "#ffffff", "#111114", "#111114", "#e4002b", "#0b0b0f"),
    ];
}
