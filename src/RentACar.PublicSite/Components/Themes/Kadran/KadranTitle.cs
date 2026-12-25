using RentACar.Application.Fleet;

namespace RentACar.PublicSite.Components.Themes.Kadran;

/// <summary>The car's name, set very large, and the words <see cref="ListingTitle"/> takes off its end.</summary>
public sealed record KadranTitle(string Name, string? Rest)
{
    /// <summary>Type size follows the length: css reads the number of letters (<c>--n</c>) and the longest word (<c>--w</c>).</summary>
    public string Fit => FitOf(Name);

    public static string FitOf(string text)
        => $"--n:{text.Length};--w:{text.Replace("-", "- ").Split(' ').Max(w => w.Length)}"; // browsers break after a hyphen

    public static KadranTitle From(string title, IReadOnlyList<FeatureItem> features)
    {
        var (name, rest) = ListingTitle.Split(title, features);
        return new(name, rest);
    }
}
