namespace RentACar.PublicSite.Components.Themes.Tabela;

/// <summary>
/// Palettes of the theme "tabela": the sign families of Turkish roads, each under its own sky. Green motorway signs in a clear
/// noon sky, blue state road signs at sunrise, yellow airport signs at the blue hour, white city signs on red.
/// The MAIN colour is the colour of the signs, so a company that brings its own colour gets its own signs. The accent is the
/// booking button. The FIRST palette is the default; the fallbacks in tema-tabela.css and the rows in
/// <c>SitePaletteKeys.Tabela.cs</c> carry the same values (structural tests).
/// </summary>
public static class TabelaPalettes
{
    /// <summary>
    /// Extra colours, printed as <c>--scene-*</c>. A "-ink" name is text on the colour it is named after: that pair is
    /// measured (4.5:1) for every palette in both schemes. Only the sky differs between palettes: the blue of a minimum,
    /// the red of a limit and the yellow of a temporary sign are the same on every road. "noon" is the sky behind a
    /// company's own colour: the palette's sky was chosen for the palette's signs.
    /// </summary>
    private static Dictionary<string, string> Day(string sky, string skyInk) => new()
    {
        ["sky"] = sky, ["sky-ink"] = skyInk, ["noon"] = "#38acff", ["noon-ink"] = "#0b1016",
        ["asphalt"] = "#20262d", ["asphalt-ink"] = "#ffffff",
        ["steel"] = "#8c9aa6", ["steel-light"] = "#dde5ec", ["steel-dark"] = "#4d5b67",
        ["plate"] = "#ffffff", ["plate-ink"] = "#0d1116",
        ["least"] = "#0b4ec2", ["least-ink"] = "#ffffff", ["limit"] = "#d5102b",
        ["temporary"] = "#ffcc00", ["temporary-ink"] = "#0d1116",
    };

    /// <summary>The same road at night: sky and asphalt fall back, the signs stay lit.</summary>
    private static Dictionary<string, string> Night(string sky) => new()
    {
        ["sky"] = sky, ["sky-ink"] = "#ffffff", ["noon"] = "#06285a", ["noon-ink"] = "#ffffff",
        ["asphalt"] = "#090c10", ["asphalt-ink"] = "#ffffff",
        ["steel"] = "#4e5c69", ["steel-light"] = "#8595a3", ["steel-dark"] = "#27313a",
        ["plate"] = "#f4f7fa", ["plate-ink"] = "#0d1116",
        ["least"] = "#1259d6", ["least-ink"] = "#ffffff", ["limit"] = "#e01a36",
        ["temporary"] = "#ffcc00", ["temporary-ink"] = "#0d1116",
    };

    public static readonly SitePalette Otoyol = new("otoyol", "Otoyol",
        new SchemeColors("#ffffff", "#ffffff", "#0d1116", "#00753a", "#ffcc00") { BgAlt = "#eef2f6", Extras = Day("#38acff", "#0b1016") },
        new SchemeColors("#12171d", "#1a2129", "#f3f6f9", "#00803f", "#ffcc00") { BgAlt = "#1f2730", Extras = Night("#06285a") });

    public static readonly SitePalette Devlet = new("devlet", "Devlet yolu",
        new SchemeColors("#ffffff", "#ffffff", "#0d1116", "#0a4fc4", "#ffcc00") { BgAlt = "#eef2f6", Extras = Day("#ffc107", "#0b1016") },
        new SchemeColors("#12171d", "#1a2129", "#f3f6f9", "#1259d6", "#ffcc00") { BgAlt = "#1f2730", Extras = Night("#050f33") });

    public static readonly SitePalette Havalimani = new("havalimani", "Havalimanı",
        new SchemeColors("#ffffff", "#ffffff", "#0d0d0f", "#ffcc00", "#0d0d0f") { BgAlt = "#eef0f5", AccentInk = "#ffcc00", Extras = Day("#1f4bff", "#ffffff") },
        new SchemeColors("#111319", "#1a1d26", "#f3f5f9", "#ffcc00", "#0d0d0f") { BgAlt = "#20242f", AccentInk = "#ffcc00", Extras = Night("#0d1f7a") });

    public static readonly SitePalette SehirIci = new("sehirici", "Şehir içi",
        new SchemeColors("#ffffff", "#ffffff", "#0d1116", "#ffffff", "#d5102b") { BgAlt = "#eef2f6", Extras = Day("#e3142e", "#ffffff") },
        new SchemeColors("#12171d", "#1a2129", "#f3f6f9", "#14181e", "#e01a36") { BgAlt = "#1f2730", Extras = Night("#a80d24") });

    public static readonly IReadOnlyList<SitePalette> All = [Otoyol, Devlet, Havalimani, SehirIci];
}
