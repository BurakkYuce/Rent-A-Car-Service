namespace RentACar.Application.TenantSettings;

public static partial class SitePaletteKeys
{
    /// <summary>Palette cards of the theme "tabela": the same values as PublicSite's <c>TabelaPalettes</c> (structural test).
    /// A property, not a field: field initializers of a partial class have no defined order across files.</summary>
    private static IReadOnlyList<SitePaletteOption> Tabela =>
    [
        new("otoyol", "Otoyol", "#eaf3f8", "#14212a", "#00703c", "#f7c600", "#0d1418"),
        new("devlet", "Devlet yolu", "#eaf2f9", "#131f2e", "#0b4ea2", "#f7c600", "#0c1219"),
        new("turistik", "Turistik", "#f4f2ee", "#271c14", "#6f4320", "#e0a526", "#15110d"),
        new("sehirici", "Şehir içi", "#dfeaf0", "#14181c", "#1d3a52", "#c8102e", "#0e1316"),
    ];
}
