using System.Globalization;
using RentACar.Application.Fleet;

namespace RentACar.PublicSite.Components.Themes.Tabela;

/// <summary>One line of the price sign: a destination (class or model), its lowest daily price and where the line leads.</summary>
public sealed record PriceRow(string Name, decimal Price, string Href);

/// <summary>How a listing is written on a sign: the model large, the rest of its title small below it.</summary>
public static class TabelaSignText
{
    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

    private static bool Same(string a, string b) => Tr.CompareInfo.Compare(a, b, CompareOptions.IgnoreCase) == 0;

    /// <summary>"Fiat Egea Manuel Dizel" becomes "Fiat Egea" and "Manuel Dizel": words at the END of the title that are the
    /// listing's transmission or fuel. The first word always stays in the name.</summary>
    public static (string Model, string? Trim) SplitTitle(string title, IReadOnlyList<FeatureItem> features)
    {
        var values = new[] { "vites", "yakit" }.Select(k => FleetFilter.ValueOf(features, k)).OfType<string>().ToList();
        var words = title.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var cut = words.Length;
        while (cut > 1 && values.Any(v => Same(v, words[cut - 1]))) cut--;
        return cut == words.Length || words.Length == 0 ? (title, null)
            : (string.Join(' ', words[..cut]), string.Join(' ', words[cut..]));
    }

    /// <summary>Transmission, fuel and seats that the title does not say already ("5 kişilik").</summary>
    public static IEnumerable<string> SpecsOutsideTitle(ListingCard card)
        => new[] { "vites", "yakit", "koltuk" }.Select(k => FleetFilter.ValueOf(card.AllFeatures, k)).OfType<string>()
            .Where(v => Tr.CompareInfo.IndexOf(card.Baslik, v, CompareOptions.IgnoreCase) < 0);

    /// <summary>
    /// The price sign lists what is "nearest" first: the cheapest line on top. Vehicle classes when the fleet has at least
    /// two (the line opens the filtered list), otherwise models (the line opens the cheapest listing of that model),
    /// because most companies do not enter a class.
    /// </summary>
    public static IReadOnlyList<PriceRow> Prices(IReadOnlyList<ListingCard> cards, int max)
    {
        var classes = Cheapest(cards, c => FleetFilter.ValueOf(c.AllFeatures, "sinif"));
        var byClass = classes.Count > 1;
        var groups = byClass ? classes : Cheapest(cards, c => SplitTitle(c.Baslik, c.AllFeatures).Model);
        return [.. groups.Take(max).Select(g => new PriceRow(g.Name, g.Card.GunlukFiyat,
            byClass ? "/musaitlik?sinif=" + Uri.EscapeDataString(g.Name) : g.Card.DetailUrl))];
    }

    private static List<(string Name, ListingCard Card)> Cheapest(IEnumerable<ListingCard> cards, Func<ListingCard, string?> nameOf)
        => [.. cards.Select(c => (Name: nameOf(c), Card: c)).Where(x => x.Name is not null)
            .GroupBy(x => x.Name!, StringComparer.Create(Tr, ignoreCase: true))
            .Select(g => (Name: g.Key, g.MinBy(x => x.Card.GunlukFiyat).Card))
            .OrderBy(x => x.Card.GunlukFiyat)];
}
