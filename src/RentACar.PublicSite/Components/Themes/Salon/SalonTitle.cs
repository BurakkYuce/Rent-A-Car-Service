using System.Globalization;
using RentACar.Application.Fleet;

namespace RentACar.PublicSite.Components.Themes.Salon;

/// <summary>
/// A listing title is often "Mercedes-Benz C 200 Otomatik Benzin". The theme sets the car's name very large, so the words at
/// the END that only repeat the transmission or the fuel move to the small line. A title without such words stays whole.
/// </summary>
/// <param name="Name">What is set large; never empty.</param>
/// <param name="Rest">The words taken off ("Otomatik Benzin"); null when none.</param>
public sealed record SalonTitle(string Name, string? Rest)
{
    private static readonly CompareInfo Tr = CultureInfo.GetCultureInfo("tr-TR").CompareInfo;

    /// <summary>Type size follows the length: css reads the number of letters (<c>--n</c>) and the longest word (<c>--w</c>).</summary>
    public string Fit => FitOf(Name);

    public static string FitOf(string text)
        => $"--n:{text.Length};--w:{text.Replace("-", "- ").Split(' ').Max(w => w.Length)}"; // browsers break after a hyphen

    public static SalonTitle From(string title, IEnumerable<FeatureItem> features)
    {
        var list = features.ToList();
        var said = new[] { "vites", "yakit" }.Select(k => FleetFilter.ValueOf(list, k)).OfType<string>().ToList();
        var words = title.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var end = words.Length;
        while (end > 1 && said.Any(v => Tr.Compare(v, words[end - 1], CompareOptions.IgnoreCase) == 0)) end--;
        return end == words.Length ? new(title, null)
            : new(string.Join(' ', words[..end]), string.Join(' ', words[end..]));
    }
}
