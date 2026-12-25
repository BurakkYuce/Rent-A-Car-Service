namespace RentACar.Application.TenantSettings;

public static partial class SitePaletteKeys
{
    /// <summary>Palette cards of the theme "ufuk": the same values as PublicSite's <c>UfukPalettes</c> (structural test).
    /// A property, not a field: field initializers of a partial class have no defined order across files.</summary>
    private static IReadOnlyList<SitePaletteOption> Ufuk =>
    [
        new("ege", "Ege", "#ffffff", "#0b1b3a", "#0052e0", "#ffd400", "#071029"),
        new("gunbatimi", "Gün batımı", "#ffffff", "#2b0a3d", "#b3126b", "#ffc400", "#17051f"),
        new("karadeniz", "Karadeniz", "#ffffff", "#04261f", "#007a5a", "#d4ff3a", "#021713"),
        new("kapadokya", "Kapadokya", "#ffffff", "#1c0f4d", "#5b2ee5", "#ff5a4a", "#0d0726"),
    ];
}
