using RentACar.Domain.Common;

namespace RentACar.Domain.Entities;

/// <summary>
/// Home page sections of a company's website: a FIXED list, not a page builder. The number is both the permanent identity
/// and the default order; the lower-cased name is used in anchors and image addresses (<c>#fleet</c>). Add new kinds LAST.
/// </summary>
public enum SiteSectionKind
{
    /// <summary>Top of the page: always first and always visible.</summary>
    Welcome = 0,
    Announcement = 1,
    Fleet = 2,
    HowItWorks = 3,
    Terms = 4,
    About = 5,
    Reviews = 6,
    Branches = 7,
    Blog = 8,
    Faq = 9,
    Contact = 10,
}

/// <summary>
/// The company's own settings for one home page section (at most one row per tenant and kind). No row means the section is
/// shown with its defaults, so a company that never opened the screen still has a complete site.
///
/// <para>Texts are PLAIN TEXT (no HTML or Markdown; the site encodes them). Empty title or text = the default one.</para>
/// </summary>
public class SiteSection : ITenantOwned, IAuditable
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }

    public SiteSectionKind Kind { get; set; }

    /// <summary>Place on the home page (smallest first).</summary>
    public int SortOrder { get; set; }
    public bool IsVisible { get; set; } = true;

    public string? Title { get; set; }

    /// <summary>Subtitle for Welcome, body for About/Announcement, an explanation under the title for the others.</summary>
    public string? Text { get; set; }

    /// <summary>JPEG scaled down on the server (long edge at most 2000 px); the original file is not kept.</summary>
    public byte[]? ImageBytes { get; set; }

    /// <summary>Phone size (long edge at most 900 px).</summary>
    public byte[]? SmallImageBytes { get; set; }

    /// <summary>When the image was uploaded; the version part of its address, so a new image refreshes caches.</summary>
    public DateTimeOffset? ImageUploadedAtUtc { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? UpdatedAtUtc { get; set; }
}
