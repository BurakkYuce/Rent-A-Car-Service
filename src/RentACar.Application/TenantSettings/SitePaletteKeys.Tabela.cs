namespace RentACar.Application.TenantSettings;

public static partial class SitePaletteKeys
{
    /// <summary>Palette cards of the theme "tabela": the same values as PublicSite's <c>TabelaPalettes</c> (structural test).
    /// A property, not a field: field initializers of a partial class have no defined order across files.</summary>
    private static IReadOnlyList<SitePaletteOption> Tabela =>
    [
        new("otoyol", "Otoyol", "#ffffff", "#0d1116", "#00753a", "#ffcc00", "#12171d"),
        new("devlet", "Devlet yolu", "#ffffff", "#0d1116", "#0a4fc4", "#ffcc00", "#12171d"),
        new("havalimani", "Havalimanı", "#ffffff", "#0d0d0f", "#ffcc00", "#0d0d0f", "#111319"),
        new("sehirici", "Şehir içi", "#ffffff", "#0d1116", "#ffffff", "#d5102b", "#12171d"),
    ];
}
