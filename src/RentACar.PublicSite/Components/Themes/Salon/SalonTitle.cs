using RentACar.Application.Fleet;

namespace RentACar.PublicSite.Components.Themes.Salon;

/// <summary>The car's name, set very large, and the words <see cref="ListingTitle"/> takes off its end.</summary>
public sealed record SalonTitle(string Name, string? Rest)
{
    /// <summary>Type size follows the length: css reads the number of letters (<c>--n</c>) and the longest word (<c>--w</c>).</summary>
    public string Fit => FitOf(Name);

    public static string FitOf(string text)
        => $"--n:{text.Length};--w:{text.Replace("-", "- ").Split(' ').Max(w => w.Length)}"; // browsers break after a hyphen

    public static SalonTitle From(string title, IReadOnlyList<FeatureItem> features)
    {
        var (name, rest) = ListingTitle.Split(title, features);
        return new(name, rest);
    }
}
