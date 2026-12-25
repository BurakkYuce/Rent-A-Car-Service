namespace RentACar.PublicSite.Components.Themes.Tabela;

/// <summary>
/// Palettes of the theme "tabela".
/// Road sign colours. Text stands on the sign (<c>--scene-sign</c>), so its contrast is measured on <c>--scene-sign-ink</c>.
/// The FIRST one is the default; the fallbacks in tema-tabela.css and the rows in <c>SitePaletteKeys.Tabela.cs</c> carry the
/// same values (structural tests).
/// </summary>
public static class TabelaPalettes
{
    /// <summary>Extra colours, printed as <c>--scene-*</c>. A "-ink" name is text on the colour it is named after: that pair
    /// is measured (4.5:1) for every palette in both schemes.</summary>
    private static Dictionary<string, string> Scene(string sign, string signInk)
        => new() { ["sign"] = sign, ["sign-ink"] = signInk };

    public static readonly SitePalette Otoyol = new("otoyol", "Otoyol",
        new SchemeColors("#eaf3f8", "#ffffff", "#14212a", "#00703c", "#f7c600")
        {
            Extras = Scene(sign: "#00703c", signInk: "#ffffff"),
        },
        new SchemeColors("#0d1418", "#151f25", "#e8eef0", "#4fbd86", "#f7c600")
        {
            Extras = Scene(sign: "#005c31", signInk: "#ffffff"),
        });

    public static readonly SitePalette Devlet = new("devlet", "Devlet yolu",
        new SchemeColors("#eaf2f9", "#ffffff", "#131f2e", "#0b4ea2", "#f7c600")
        {
            Extras = Scene(sign: "#0b4ea2", signInk: "#ffffff"),
        },
        new SchemeColors("#0c1219", "#141d28", "#e6edf5", "#84b3f0", "#f7c600")
        {
            Extras = Scene(sign: "#093f83", signInk: "#ffffff"),
        });

    public static readonly SitePalette Turistik = new("turistik", "Turistik",
        new SchemeColors("#f4f2ee", "#ffffff", "#271c14", "#6f4320", "#e0a526")
        {
            Extras = Scene(sign: "#6f4320", signInk: "#ffffff"),
        },
        new SchemeColors("#15110d", "#201a15", "#f0eae3", "#dba878", "#e0a526")
        {
            Extras = Scene(sign: "#5a3619", signInk: "#ffffff"),
        });

    public static readonly SitePalette SehirIci = new("sehirici", "Şehir içi",
        new SchemeColors("#dfeaf0", "#f7fafb", "#14181c", "#1d3a52", "#c8102e")
        {
            Extras = Scene(sign: "#ffffff", signInk: "#14181c"),
        },
        new SchemeColors("#0e1316", "#171e22", "#e9eef1", "#9fc0d8", "#f07a8a")
        {
            Extras = Scene(sign: "#e4e8ea", signInk: "#14181c"),
        });

    public static readonly IReadOnlyList<SitePalette> All = [Otoyol, Devlet, Turistik, SehirIci];
}
