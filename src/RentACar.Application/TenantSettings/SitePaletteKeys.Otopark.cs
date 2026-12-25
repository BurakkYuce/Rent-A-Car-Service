namespace RentACar.Application.TenantSettings;

public static partial class SitePaletteKeys
{
    /// <summary>Palette cards of the theme "otopark": the same values as PublicSite's <c>OtoparkPalettes</c> (structural test).
    /// A property, not a field: field initializers of a partial class have no defined order across files.</summary>
    private static IReadOnlyList<SitePaletteOption> Otopark =>
    [
        new("mavi", "Mavi", "#eceff2", "#14181d", "#0d54da", "#ffd23f", "#101318"),
        new("yesil", "Yeşil", "#ecf0ed", "#131a16", "#0a7a43", "#ffd23f", "#0f1411"),
        new("turuncu", "Turuncu", "#f1efed", "#1c1613", "#c94700", "#2b2f36", "#15110f"),
        new("pembe", "Pembe", "#f2eef0", "#1c1318", "#d0156e", "#2b2f36", "#151013"),
    ];
}
