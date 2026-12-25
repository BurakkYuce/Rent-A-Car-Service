using RentACar.Application.Common;
using RentACar.Application.Fleet;
using RentACar.Application.SiteDesign;
using RentACar.Domain.Entities;

namespace RentACar.PublicSite.Components.Themes;

/// <summary>Image uploaded by the company (ERP, site design screen). Both sizes are JPEG, long edge at most 2000 and 900 px.
/// The dimensions are unknown: the theme reserves the space with <c>aspect-ratio</c> and <c>object-fit: cover</c>.</summary>
public sealed record SiteImage(string Url, string SmallUrl)
{
    public string SrcSet => $"{SmallUrl} 900w, {Url} 2000w";

    public static SiteImage? From(SiteSectionRow row)
        => row.ImageVersion is not { } v ? null
            : new($"/marka/image/{HomeSection.IdOf(row.Kind)}?v={v}", $"/marka/image/{HomeSection.IdOf(row.Kind)}/small?v={v}");
}

/// <summary>Welcome area (first screen of the home page; holds the page's only <c>h1</c>).</summary>
/// <param name="Title">Title to print, never empty: the company's own, otherwise a sentence built from the service area.</param>
/// <param name="CustomTitle">Only what the company wrote; null lets the theme build its own default sentence.</param>
/// <param name="Subtitle">The company's subtitle; null = not printed (T2).</param>
/// <param name="Image">The company's welcome image; null = the theme must look complete WITHOUT one.</param>
public sealed record WelcomeArea(string Title, string? CustomTitle, string? Subtitle, SiteImage? Image)
{
    public static WelcomeArea From(SiteSectionRow row, string? area)
        => new(row.Title ?? (string.IsNullOrWhiteSpace(area) ? "Araç kiralama" : $"{area} bölgesinde araç kiralama"),
            row.Title, row.Text, SiteImage.From(row));
}

/// <summary>One step of the "how it works" section.</summary>
public sealed record HomeStep(string Title, string? Text);

/// <summary>
/// A home page section to print: the company did not hide it AND it has data (<see cref="HomeSections.Build"/>). The theme
/// prints title and text AS THEY ARE; the section's own data is on <see cref="HomeModel"/>.
/// </summary>
public sealed record HomeSection(SiteSectionKind Kind, string Title, string? Text, SiteImage? Image)
{
    /// <summary>Element <c>id</c> ("fleet", "howitworks"); build in-page links with <see cref="HomeModel.Anchor"/>.</summary>
    public string Id => IdOf(Kind);
    /// <summary><c>id</c> of the heading (<c>aria-labelledby</c>).</summary>
    public string TitleId => Id + "-title";
    /// <summary>The text split into paragraphs at empty lines (empty when there is no text).</summary>
    public IReadOnlyList<string> Paragraphs => ContentText.Paragraphs(Text);

    /// <summary>The text as steps: each paragraph is a step and its first line is the step's title.</summary>
    public IReadOnlyList<HomeStep> Steps => [.. Paragraphs.Select(p =>
    {
        var lines = p.Split('\n', 2, StringSplitOptions.TrimEntries);
        return new HomeStep(lines[0], lines.Length > 1 ? lines[1] : null);
    })];

    public static string IdOf(SiteSectionKind kind) => kind.ToString().ToLowerInvariant();

    /// <summary>What the company wrote, otherwise the shared default (<see cref="SiteSectionCatalog"/>).</summary>
    public static HomeSection From(SiteSectionRow row)
    {
        var def = SiteSectionCatalog.For(row.Kind);
        return new(row.Kind, row.Title ?? def.DefaultTitle ?? "", row.Text ?? def.DefaultText, SiteImage.From(row));
    }
}

/// <summary>Visible sections that HAVE DATA (T2); an empty one reaches neither the theme nor an in-page link.</summary>
public static class HomeSections
{
    public static IReadOnlyList<HomeSection> Build(IEnumerable<SiteSectionRow> visible, FleetBranding? branding,
        IReadOnlyList<Branch> branches, bool hasListings, bool hasFaq, bool hasPosts)
        => [.. visible.Where(r => r.Kind != SiteSectionKind.Welcome).Select(HomeSection.From).Where(s => s.Kind switch
        {
            SiteSectionKind.Announcement or SiteSectionKind.About or SiteSectionKind.HowItWorks => s.Paragraphs.Count > 0,
            SiteSectionKind.Fleet => hasListings,
            SiteSectionKind.Terms => s.Paragraphs.Count > 0 || SiteFactsText.Lines(branding?.Facts).Count > 0,
            SiteSectionKind.Reviews => SiteFactsText.Rating(branding?.Facts) is not null,
            SiteSectionKind.Branches => BranchOffices.Build(branches, branding, max: 1).Count > 0,
            SiteSectionKind.Blog => hasPosts,
            SiteSectionKind.Faq => hasFaq,
            SiteSectionKind.Contact => true, // every company has the car search and the contact page
            _ => false,
        })];
}
