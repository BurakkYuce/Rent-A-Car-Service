using RentACar.PublicSite.Components.Themes;

namespace RentACar.IntegrationTests;

/// <summary>
/// Owner's rule for the company websites: no beige, cream, sand, tan, brown or warm grey, in no palette and not in dark mode
/// either. A warm hue is allowed only when it is vivid (yellow, orange, red).
/// </summary>
public sealed class SitePaletteNoBeigeTests
{
    [Fact]
    public void No_palette_colour_is_beige_cream_brown_or_warm_grey()
    {
        var muted = from theme in SiteThemes.All
                    from palette in theme.Palettes
                    from scheme in new[] { ("light", palette.Light), ("dark", palette.Dark) }
                    from colour in Colours(scheme.Item2)
                    where IsMutedWarm(colour.Value)
                    select $"{theme.Key}/{palette.Key}/{scheme.Item1} {colour.Key} {colour.Value}";
        Assert.Empty(muted);
    }

    [Theory]
    [InlineData("#f1dcae", true)]  // sand
    [InlineData("#fffaf0", true)]  // cream
    [InlineData("#f1efed", true)]  // warm grey
    [InlineData("#6f4320", true)]  // brown
    [InlineData("#7a2b00", true)]  // orange turned dark
    [InlineData("#ffd200", false)] // yellow
    [InlineData("#ff4326", false)] // orange red
    [InlineData("#b30017", false)] // red
    [InlineData("#f0f2f5", false)] // cool grey
    [InlineData("#ffffff", false)]
    public void Rule_tells_muted_from_vivid(string hex, bool muted) => Assert.Equal(muted, IsMutedWarm(hex));

    private static IEnumerable<KeyValuePair<string, string>> Colours(SchemeColors s)
        => new (string, string?)[]
            {
                ("bg", s.Bg), ("surface", s.Surface), ("ink", s.Ink), ("primary", s.Primary), ("accent", s.Accent), ("bg-alt", s.BgAlt),
                ("surface-raised", s.SurfaceRaised), ("ink-muted", s.InkMuted), ("ink-subtle", s.InkSubtle), ("line", s.Line), ("line-strong", s.LineStrong),
            }.Where(c => c.Item2 is not null).Select(c => KeyValuePair.Create(c.Item1, c.Item2!)).Concat(s.Extras);

    /// <summary>OKLCH hue 35–112 (orange to yellow) with little chroma, or dark with middling chroma (brown).</summary>
    private static bool IsMutedWarm(string hex)
    {
        double Linear(int at)
        {
            var c = Convert.ToInt32(hex.Substring(at, 2), 16) / 255d;
            return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }
        var (r, g, b) = (Linear(1), Linear(3), Linear(5));
        var l = Math.Cbrt(0.4122214708 * r + 0.5363325363 * g + 0.0514459929 * b);
        var m = Math.Cbrt(0.2119034982 * r + 0.6806995451 * g + 0.1073969566 * b);
        var s = Math.Cbrt(0.0883024619 * r + 0.2817188376 * g + 0.6299787005 * b);
        var lightness = 0.2104542553 * l + 0.7936177850 * m - 0.0040720468 * s;
        var (x, y) = (1.9779984951 * l - 2.4285922050 * m + 0.4505937099 * s, 0.0259040371 * l + 0.7827717662 * m - 0.8086757660 * s);
        var chroma = Math.Sqrt(x * x + y * y);
        var hue = (Math.Atan2(y, x) * 180 / Math.PI + 360) % 360;
        return hue is > 35 and < 112 && chroma > 0.002 && (chroma < 0.1 || (lightness < 0.55 && chroma < 0.17));
    }
}
