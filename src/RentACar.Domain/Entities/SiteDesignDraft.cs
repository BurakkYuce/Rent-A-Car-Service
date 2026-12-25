using RentACar.Domain.Common;

namespace RentACar.Domain.Entities;

/// <summary>
/// Unsaved home page sections for the "preview without saving" button: at most one per tenant, readable for an hour by whoever
/// has its random id. The live site never reads it on its own.
/// </summary>
public class SiteDesignDraft : ITenantOwned
{
    /// <summary>Random; the secret part of the preview address.</summary>
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }

    /// <summary>The validated section rows as JSON (order, visibility, title, text; no image).</summary>
    public string Sections { get; set; } = "[]";
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
}
