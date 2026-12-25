namespace RentACar.Application.TenantSettings;

public static partial class SitePaletteKeys
{
    /// <summary>Palette cards of the theme "otopark": the same values as PublicSite's <c>OtoparkPalettes</c> (structural test).
    /// A property, not a field: field initializers of a partial class have no defined order across files.</summary>
    private static IReadOnlyList<SitePaletteOption> Otopark =>
    [
        new("mavi", "Mavi", "#f0f2f4", "#14181d", "#1747d1", "#ffd23f", "#101318"),
        new("yesil", "Yeşil", "#f0f3f1", "#131a16", "#0b6b3a", "#ffd23f", "#0f1411"),
        new("turuncu", "Turuncu", "#f4f2f0", "#1c1613", "#b83a00", "#2b2f36", "#15110f"),
        new("pembe", "Pembe", "#f5f1f3", "#1c1318", "#b3125f", "#2b2f36", "#151013"),
    ];
}
