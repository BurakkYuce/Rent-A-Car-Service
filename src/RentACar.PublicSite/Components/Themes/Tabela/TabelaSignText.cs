using System.Globalization;
using RentACar.Application.Fleet;

namespace RentACar.PublicSite.Components.Themes.Tabela;

/// <summary>One line of the price sign: a destination (class or model), its lowest daily price and where the line leads.</summary>
public sealed record PriceRow(string Name, decimal Price, string Href);

/// <summary>Cars that share an overhead sign. No name: no sign. <paramref name="Href"/> opens the list of this class only.</summary>
public sealed record Lane(string? Name, string? Href, IReadOnlyList<ListingCard> Cards);

/// <summary>How a listing is written on a sign.</summary>
public static class TabelaSignText
{
    /// <summary>A fleet up to this size needs no signs over its lanes.</summary>
    private const int SmallFleet = 4;

    /// <summary>The last lane: cars without a class.</summary>
    public const string OtherClasses = "Diğer";

    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

    /// <summary>Transmission, fuel and seats that the title does not say already ("5 kişilik").</summary>
    public static IEnumerable<string> SpecsOutsideTitle(ListingCard card)
        => new[] { "vites", "yakit", "koltuk" }.Select(k => FleetFilter.ValueOf(card.AllFeatures, k)).OfType<string>()
            .Where(v => Tr.CompareInfo.IndexOf(card.Baslik, v, CompareOptions.IgnoreCase) < 0);

    /// <summary>
    /// The price sign lists what is "nearest" first: the cheapest line on top. Vehicle classes when the fleet has at least
    /// two and at least half of the cars carry one (the line opens the filtered list), otherwise models (the line opens the
    /// cheapest listing of that model): two classed cars must not hide the price of all the others.
    /// </summary>
    public static IReadOnlyList<PriceRow> Prices(IReadOnlyList<ListingCard> cards, int max)
    {
        var classes = Cheapest(cards, ClassOf);
        var byClass = classes.Count > 1 && MostHaveClass(cards);
        var groups = byClass ? classes : Cheapest(cards, c => ListingTitle.Split(c.Baslik, c.AllFeatures).Name);
        return [.. groups.Take(max).Select(g => new PriceRow(g.Name, g.Card.GunlukFiyat,
            byClass ? ClassHref(g.Name) : g.Card.DetailUrl))];
    }

    /// <summary>
    /// The fleet in lanes, cheapest first: vehicle classes when at least half of the cars carry one, otherwise steps of the
    /// daily price. The lane of the car the visitor came from (it has a badge) goes first. Inside a lane the page's order stays.
    /// </summary>
    public static IReadOnlyList<Lane> Lanes(IReadOnlyList<ListingCard> cards)
    {
        if (cards.Count <= SmallFleet) return cards.Count == 0 ? [] : [new(null, null, cards)];
        var lanes = (MostHaveClass(cards) ? Classes(cards) : PriceSteps(cards))
            .OrderBy(l => l.Cards.All(c => c.Badge is null)).ToList();
        if (!cards.Any(c => c.Priority)) return lanes;
        var first = lanes[0].Cards[0]; // the photo printed first is the one that must not load lazily
        return [.. lanes.Select(l => l with { Cards = [.. l.Cards.Select(c => c with { Priority = ReferenceEquals(c, first) })] })];
    }

    private static IEnumerable<Lane> Classes(IReadOnlyList<ListingCard> cards)
        => cards.GroupBy(c => ClassOf(c) ?? "", StringComparer.Create(Tr, ignoreCase: true))
            .OrderBy(g => g.Key.Length == 0).ThenBy(g => g.Min(c => c.GunlukFiyat))
            .Select(g => g.Key.Length == 0 ? new Lane(OtherClasses, null, [.. g]) : new Lane(g.Key, ClassHref(g.Key), [.. g]));

    /// <summary>At most four steps with round limits ("₺2.000 – ₺3.000").</summary>
    private static IEnumerable<Lane> PriceSteps(IReadOnlyList<ListingCard> cards)
    {
        decimal low = cards.Min(c => c.GunlukFiyat), high = cards.Max(c => c.GunlukFiyat);
        var step = 250m;
        while (Math.Floor(high / step) - Math.Floor(low / step) >= 4) step *= 2;
        var groups = cards.GroupBy(c => Math.Floor(c.GunlukFiyat / step)).OrderBy(g => g.Key).ToList();
        return groups.Count == 1 ? [new(null, null, cards)]
            : groups.Select(g => new Lane(g.Key == 0 ? $"{PriceText.Tl(step)} altı"
                : $"{PriceText.Tl(g.Key * step)} – {PriceText.Tl((g.Key + 1) * step)}", null, [.. g]));
    }

    /// <summary>
    /// Style value of a giant heading: how wide its longest line is (in em) and how many lines it has, for a wide screen and
    /// for a phone. css turns that into the largest letters that fill the sign. The company writes up to 120 letters.
    /// </summary>
    public static string Fit(string text, double phoneHeight = 172, double wideHeight = 400)
    {
        var (wide, wideLines) = LargestLines(text, 1250, wideHeight);
        var (phone, phoneLines) = LargestLines(text, 320, phoneHeight);
        return string.Create(CultureInfo.InvariantCulture,
            $"--wide:{wide:0.##};--wide-lines:{wideLines};--phone:{phone:0.##};--phone-lines:{phoneLines}");
    }

    /// <summary>The line breaks that allow the largest letters in a box: width of the longest line, number of lines.</summary>
    private static (double Em, int Lines) LargestLines(string text, double width, double height)
    {
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(w => w.Sum(LetterWidth)).ToArray();
        double WidthOf(int from, int to) => words[from..to].Sum() + (to - from - 1) * Space;
        (double Em, int Lines) best = (Math.Max(1, WidthOf(0, words.Length)), 1);
        // Every possible line of the text is tried as the longest one; the others are filled up to its width.
        for (var from = 0; from < words.Length; from++)
        for (var to = from + 1; to <= words.Length; to++)
        {
            var limit = WidthOf(from, to);
            if (words.Max() > limit) continue;
            var (lines, start) = (1, 0);
            for (var i = 1; i < words.Length; i++)
                if (WidthOf(start, i + 1) > limit + .001) (lines, start) = (lines + 1, i);
            if (Math.Min(width / limit, height / lines) > Math.Min(width / best.Em, height / best.Lines)) best = (limit, lines);
        }
        return best;
    }

    private const double Space = .25;

    /// <summary>Advance width of a letter in em (Overpass at weight 800, rounded up to a few steps).</summary>
    private static double LetterWidth(char c) => c switch
    {
        'ı' or 'i' or 'j' or 'l' or 'I' or 'İ' or '.' or ',' or '’' or '\'' => .3,
        'f' or 't' or '1' or '-' or 'r' => .43,
        's' or 'ş' or 'z' or 'J' or 'L' or '7' => .54,
        'm' or 'W' or 'M' => .9,
        'w' or 'A' or 'H' => .76,
        >= 'A' and <= 'Z' or 'Ç' or 'Ğ' or 'Ö' or 'Ü' or '₺' => .69,
        _ => .6,
    };

    private static bool MostHaveClass(IReadOnlyList<ListingCard> cards) => cards.Count(c => ClassOf(c) is not null) * 2 >= cards.Count;

    private static string? ClassOf(ListingCard card) => FleetFilter.ValueOf(card.AllFeatures, "sinif");

    private static string ClassHref(string name) => "/musaitlik?sinif=" + Uri.EscapeDataString(name);

    private static List<(string Name, ListingCard Card)> Cheapest(IEnumerable<ListingCard> cards, Func<ListingCard, string?> nameOf)
        => [.. cards.Select(c => (Name: nameOf(c), Card: c)).Where(x => x.Name is not null)
            .GroupBy(x => x.Name!, StringComparer.Create(Tr, ignoreCase: true))
            .Select(g => (Name: g.Key, g.MinBy(x => x.Card.GunlukFiyat).Card))
            .OrderBy(x => x.Card.GunlukFiyat)];
}
