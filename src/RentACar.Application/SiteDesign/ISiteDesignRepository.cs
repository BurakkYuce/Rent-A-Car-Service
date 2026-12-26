using System.Globalization;
using RentACar.Domain.Entities;

namespace RentACar.Application.SiteDesign;

/// <summary>A stored section without its image BYTES, only the time of the upload.</summary>
public sealed record SiteSectionRow(SiteSectionKind Kind, int Order, bool Visible, string? Title, string? Text,
    DateTimeOffset? ImageStamp)
{
    /// <summary>The <c>?v=</c> part of the image address; changes with every upload. Null when there is no image.</summary>
    public string? ImageVersion => ImageStamp?.UtcTicks.ToString("x", CultureInfo.InvariantCulture);
}

public interface ISiteDesignRepository
{
    Task<IReadOnlyList<SiteSectionRow>> ListSectionsAsync(CancellationToken ct = default);

    /// <summary>
    /// Look (theme, palette, main colour; on the settings row) and section texts in ONE transaction. The version is the
    /// settings row's: every save touches that row, so one of two concurrent saves gets a 409.
    /// </summary>
    Task SaveAsync(Action<RentACar.Domain.Entities.TenantSettings> applyLook, IReadOnlyList<SiteSectionRow> sections,
        string? expectedVersion, CancellationToken ct = default);

    /// <summary>Writes the image (null deletes it). Leaves text and order alone; creates the row with defaults if missing.</summary>
    Task SetImageAsync(SiteSectionKind kind, byte[]? image, byte[]? small, CancellationToken ct = default);

    Task<SiteSectionImage?> ImageAsync(SiteSectionKind kind, bool small, CancellationToken ct = default);

    /// <summary>Replaces the tenant's preview draft and returns its random id.</summary>
    Task<Guid> SaveDraftAsync(string sections, CancellationToken ct = default);

    /// <summary>Sections of the draft; null when the id is unknown or the draft is older than <paramref name="notBefore"/>.</summary>
    Task<string?> DraftAsync(Guid id, DateTimeOffset notBefore, CancellationToken ct = default);
}

/// <summary>Section image; always a JPEG.</summary>
public sealed record SiteSectionImage(byte[] Bytes, DateTimeOffset Stamp);
