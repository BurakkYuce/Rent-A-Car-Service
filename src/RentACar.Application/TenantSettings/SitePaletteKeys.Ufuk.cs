namespace RentACar.Application.TenantSettings;

public static partial class SitePaletteKeys
{
    /// <summary>Palette cards of the theme "ufuk": the same values as PublicSite's <c>UfukPalettes</c> (structural test).
    /// A property, not a field: field initializers of a partial class have no defined order across files.</summary>
    private static IReadOnlyList<SitePaletteOption> Ufuk =>
    [
        new("ege", "Ege", "#f4fafc", "#10303c", "#14718f", "#f3ab24", "#0c1c26"),
        new("gunbatimi", "Gün batımı", "#fdf6f0", "#33182b", "#7a2e56", "#f08a4b", "#1c1018"),
        new("karadeniz", "Karadeniz", "#f3f7f4", "#14291f", "#1f6b47", "#d9a441", "#0c1712"),
        new("kapadokya", "Kapadokya", "#fbf4f2", "#2a2342", "#3f3a8c", "#e58a5b", "#14111f"),
    ];
}
