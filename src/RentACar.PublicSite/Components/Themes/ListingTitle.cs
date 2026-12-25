using System.Globalization;
using RentACar.Application.Fleet;

namespace RentACar.PublicSite.Components.Themes;

/// <summary>For themes that set a car's name large and the rest of the listing title small.</summary>
public static class ListingTitle
{
    private static readonly CompareInfo Tr = CultureInfo.GetCultureInfo("tr-TR").CompareInfo;

    /// <summary>"Fiat Egea Manuel Dizel" becomes "Fiat Egea" and "Manuel Dizel": words at the END of the title that are the
    /// listing's transmission or fuel. The first word always stays in the name; a title without such words stays whole.</summary>
    public static (string Name, string? Trim) Split(string title, IReadOnlyList<FeatureItem> features)
    {
        var said = new[] { "vites", "yakit" }.Select(k => FleetFilter.ValueOf(features, k)).OfType<string>().ToList();
        var words = title.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var cut = words.Length;
        while (cut > 1 && said.Any(v => Tr.Compare(v, words[cut - 1], CompareOptions.IgnoreCase) == 0)) cut--;
        return cut == words.Length ? (title, null) : (string.Join(' ', words[..cut]), string.Join(' ', words[cut..]));
    }
}
