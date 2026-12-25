namespace RentACar.PublicSite.Components.Themes.Salon;

/// <summary>
/// Palettes of the theme "salon".
/// Leather colours: the wall is dark in BOTH schemes (<c>DarkInLightMode</c>), one tone deeper at night. No second accent:
/// buttons and thread carry the second leather colour. <c>--scene-wall-1..4</c> are the walls of the other rooms: every car
/// on the home page stands in front of the next one, so a panel that slides over another is always seen.
/// <c>--scene-leather</c> is the second leather (thread, closing panel). It repeats the primary colour because a company may
/// replace that one: its colour then sits on the buttons, while seams and panels stay in the set.
/// The FIRST palette is the default; the fallbacks in tema-salon.css and the rows in <c>SitePaletteKeys.Salon.cs</c> carry
/// the same values (structural tests).
/// </summary>
public static class SalonPalettes
{
    public static readonly SitePalette Bordo = new("bordo", "Bordo",
        new SchemeColors("#4a0f1c", "#5a1826", "#f8ebe7", "#f2cfc6") { Extras = Scene("#f2cfc6", "#4a0f1c", "#f8ebe7", "#6e1826", "#3b1a34", "#5f2d1b", "#5b1c3e") },
        new SchemeColors("#330a13", "#42111c", "#f5e6e2", "#f2cfc6") { Extras = Scene("#f2cfc6", "#4a0f1c", "#f5e6e2", "#4e111b", "#291225", "#432013", "#40142b") })
        { DarkInLightMode = true };

    public static readonly SitePalette Yesil = new("yesil", "Yeşil",
        new SchemeColors("#0f3d2e", "#184a39", "#eef4ec", "#f0dfa8") { Extras = Scene("#f0dfa8", "#0f3d2e", "#eef4ec", "#1c5638", "#4d311b", "#113f48", "#3d451d") },
        new SchemeColors("#0a2a20", "#12372b", "#e8f0e7", "#f0dfa8") { Extras = Scene("#f0dfa8", "#0f3d2e", "#e8f0e7", "#133c27", "#362213", "#0c2c32", "#2a3014") })
        { DarkInLightMode = true };

    public static readonly SitePalette Petrol = new("petrol", "Petrol",
        new SchemeColors("#0d3b47", "#164955", "#e9f4f6", "#cfe9f0") { Extras = Scene("#cfe9f0", "#0d3b47", "#e9f4f6", "#135468", "#29305c", "#0f4c42", "#46293f") },
        new SchemeColors("#082831", "#10353f", "#e2eff2", "#cfe9f0") { Extras = Scene("#cfe9f0", "#0d3b47", "#e2eff2", "#0d3b49", "#1c2140", "#0a352e", "#311c2c") })
        { DarkInLightMode = true };

    public static readonly SitePalette Taba = new("taba", "Taba",
        new SchemeColors("#4b2a17", "#5b3520", "#f8efe7", "#c9dff0") { Extras = Scene("#c9dff0", "#4b2a17", "#f8efe7", "#6f401f", "#24374a", "#612718", "#403c1f") },
        new SchemeColors("#331c0f", "#422617", "#f4e9e0", "#c9dff0") { Extras = Scene("#c9dff0", "#4b2a17", "#f4e9e0", "#4e2c15", "#192633", "#441b10", "#2c2915") })
        { DarkInLightMode = true };

    public static readonly IReadOnlyList<SitePalette> All = [Bordo, Yesil, Petrol, Taba];

    private static Dictionary<string, string> Scene(string leather, string leatherInk, string ink, params string[] walls)
    {
        var colors = new Dictionary<string, string> { ["leather"] = leather, ["leather-ink"] = leatherInk };
        for (var i = 0; i < walls.Length; i++)
        {
            colors[$"wall-{i + 1}"] = walls[i];
            colors[$"wall-{i + 1}-ink"] = ink;
        }
        return colors;
    }
}
