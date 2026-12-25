namespace RentACar.PublicSite.Components.Themes.Kadran;

/// <summary>
/// Palettes of the theme "kadran": the coloured faces of instrument dials. The primary colour IS the page
/// (<c>--brand-fill</c>), so a company's own colour takes over the whole site; the accent is the needle and the booking
/// button. In the dark scheme the face is black and the primary colour lights the markings.
/// The FIRST palette is the default; the fallbacks in tema-kadran.css and the rows in <c>SitePaletteKeys.Kadran.cs</c> carry
/// the same values (structural tests).
/// </summary>
public static class KadranPalettes
{
    public static readonly SitePalette Sari = new("sari", "Sarı",
        new SchemeColors("#ffffff", "#ffffff", "#111114", "#ffd200", "#e4002b") { Extras = Face("#111114", "#ffffff") },
        new SchemeColors("#0b0b0f", "#17171d", "#ffffff", "#ffd200", "#e4002b") { Extras = Face("#000000", "#ffffff") });

    public static readonly SitePalette Kirmizi = new("kirmizi", "Kırmızı",
        new SchemeColors("#ffffff", "#ffffff", "#111114", "#d6001c", "#ffe000") { Extras = Face("#111114", "#ffffff") },
        new SchemeColors("#0b0b0f", "#17171d", "#ffffff", "#e8112f", "#ffe000") { Extras = Face("#000000", "#ffffff") });

    public static readonly SitePalette Kobalt = new("kobalt", "Kobalt",
        new SchemeColors("#ffffff", "#ffffff", "#111114", "#0a33ff", "#ffe000") { Extras = Face("#111114", "#ffffff") },
        new SchemeColors("#0b0b0f", "#17171d", "#ffffff", "#4d6bff", "#ffe000") { Extras = Face("#000000", "#ffffff") });

    public static readonly SitePalette Beyaz = new("beyaz", "Beyaz",
        new SchemeColors("#ffffff", "#ffffff", "#111114", "#ffffff", "#e4002b") { Extras = Face("#111114", "#ffffff") },
        new SchemeColors("#0b0b0f", "#17171d", "#ffffff", "#ffffff", "#e4002b") { Extras = Face("#000000", "#ffffff") });

    public static readonly IReadOnlyList<SitePalette> All = [Sari, Kirmizi, Kobalt, Beyaz];

    /// <summary>The black instruments (counters, displays, small gauges) and the figures on them.</summary>
    private static Dictionary<string, string> Face(string dial, string dialInk) => new() { ["dial"] = dial, ["dial-ink"] = dialInk };
}
