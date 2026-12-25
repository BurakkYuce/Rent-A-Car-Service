namespace RentACar.PublicSite.Components.Themes.Tabela;

/// <summary>
/// Palettes of the theme "tabela": the sign families of Turkish roads. Motorways are green, state roads blue, airports
/// yellow with black letters, and signs inside a city white with dark letters.
/// Text stands on the sign (<c>--scene-sign</c>), so its contrast is measured on <c>--scene-sign-ink</c>.
/// The FIRST one is the default; the fallbacks in tema-tabela.css and the rows in <c>SitePaletteKeys.Tabela.cs</c> carry the
/// same values (structural tests).
/// </summary>
public static class TabelaPalettes
{
    /// <summary>
    /// Extra colours, printed as <c>--scene-*</c>. A "-ink" name is text on the colour it is named after: that pair is
    /// measured (4.5:1) for every palette in both schemes. Only the guide sign and the sky differ between palettes: the
    /// blue of a minimum, the red ring of a limit and the yellow of a temporary sign are the same on every road.
    /// </summary>
    private static Dictionary<string, string> Day(string sign, string signInk, string sky) => new()
    {
        ["sign"] = sign, ["sign-ink"] = signInk, ["sky"] = sky, ["sky-ink"] = "#14212a",
        ["steel"] = "#94a1aa", ["steel-light"] = "#d3dbe0", ["steel-dark"] = "#56636d",
        ["plate"] = "#ffffff", ["plate-ink"] = "#14181c",
        ["least"] = "#0b4ea2", ["least-ink"] = "#ffffff", ["limit"] = "#c8102e",
        ["temporary"] = "#f7c600", ["temporary-ink"] = "#14181c",
        ["back"] = "#b9c2c8", ["back-ink"] = "#1a242b",
    };

    /// <summary>The same signs in the headlights: reflective faces stay bright, sky and steel fall back.</summary>
    private static Dictionary<string, string> Night(string sign, string signInk, string sky) => new()
    {
        ["sign"] = sign, ["sign-ink"] = signInk, ["sky"] = sky, ["sky-ink"] = "#e4ebef",
        ["steel"] = "#46545e", ["steel-light"] = "#75858f", ["steel-dark"] = "#202a32",
        ["plate"] = "#eef1f2", ["plate-ink"] = "#14181c",
        ["least"] = "#0f57b0", ["least-ink"] = "#ffffff", ["limit"] = "#d3203c",
        ["temporary"] = "#f2bf00", ["temporary-ink"] = "#14181c",
        ["back"] = "#1b242b", ["back-ink"] = "#cfd8dd",
    };

    // BgAlt is the page ground with some of the palette's sky in it: the second tone of the home page.
    public static readonly SitePalette Otoyol = new("otoyol", "Otoyol",
        new SchemeColors("#eaf3f8", "#ffffff", "#14212a", "#00703c", "#f7c600") { BgAlt = "#d1e7f5", Extras = Day("#00703c", "#ffffff", "#a3d2ef") },
        new SchemeColors("#0d1418", "#151f25", "#e8eef0", "#4fbd86", "#f7c600") { BgAlt = "#132029", Extras = Night("#006b39", "#ffffff", "#0a1a2a") });

    public static readonly SitePalette Devlet = new("devlet", "Devlet yolu",
        new SchemeColors("#eaf2f9", "#ffffff", "#131f2e", "#0b4ea2", "#f7c600") { BgAlt = "#d3e7f5", Extras = Day("#0b4ea2", "#ffffff", "#bcdcf0") },
        new SchemeColors("#0c1219", "#141d28", "#e6edf5", "#84b3f0", "#f7c600") { BgAlt = "#131f2e", Extras = Night("#0f57b0", "#ffffff", "#0b1622") });

    public static readonly SitePalette Havalimani = new("havalimani", "Havalimanı",
        new SchemeColors("#ffffff", "#ffffff", "#0d0d0f", "#0d0d0f", "#ffcc00") { BgAlt = "#f0f2f5", Extras = Day("#ffcc00", "#0d0d0f", "#bfe3ff") },
        new SchemeColors("#0b0c0f", "#16181d", "#f2f4f7", "#ffcc00", "#ffcc00") { BgAlt = "#13151a", Extras = Night("#ffcc00", "#0d0d0f", "#0b1a33") });

    public static readonly SitePalette SehirIci = new("sehirici", "Şehir içi",
        new SchemeColors("#e4ebef", "#f7fafb", "#14181c", "#1d3a52", "#c8102e") { BgAlt = "#d2dde4", Extras = Day("#ffffff", "#14181c", "#b7c8d3") },
        new SchemeColors("#0e1316", "#171e22", "#e9eef1", "#9fc0d8", "#d3203c") { BgAlt = "#19232a", Extras = Night("#eef1f2", "#14181c", "#111a21") });

    public static readonly IReadOnlyList<SitePalette> All = [Otoyol, Devlet, Havalimani, SehirIci];
}
