using Microsoft.EntityFrameworkCore;
using Npgsql;
using RentACar.Application.Common;
using RentACar.Application.SiteDesign;
using RentACar.Domain.Entities;
using Settings = RentACar.Domain.Entities.TenantSettings;

namespace RentACar.Infrastructure.Persistence.Repositories;

/// <summary>Home page sections. Tenant isolation comes from the central query filter and RLS; nothing is filtered by hand.</summary>
public sealed class SiteDesignRepository(IDbContextFactory<AppDbContext> factory) : ISiteDesignRepository
{
    public async Task<IReadOnlyList<SiteSectionRow>> ListSectionsAsync(CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        // Image bytes are NOT selected: every home page request would carry hundreds of KB.
        return await db.SiteSections.AsNoTracking()
            .Select(s => new SiteSectionRow(s.Kind, s.SortOrder, s.IsVisible, s.Title, s.Text, s.ImageUploadedAtUtc))
            .ToListAsync(ct);
    }

    public Task SaveAsync(Action<Settings> applyLook, IReadOnlyList<SiteSectionRow> sections, string? expectedVersion,
        CancellationToken ct = default)
        // The settings row lock also serialises the sections: two saves cannot be in this block at once.
        => TenantSettingsRepository.UpsertVersionedAsync(factory, async (db, settings) =>
        {
            applyLook(settings);
            // Tracked entities, because ExecuteUpdate would skip the audit log; unchanged rows are not written.
            var existing = await db.SiteSections.ToDictionaryAsync(s => s.Kind, ct);
            foreach (var row in sections)
            {
                if (!existing.TryGetValue(row.Kind, out var s))
                    db.SiteSections.Add(s = new SiteSection { Kind = row.Kind });
                s.SortOrder = row.Order;
                s.IsVisible = row.Visible;
                s.Title = row.Title;
                s.Text = row.Text;
                if (db.Entry(s).State == EntityState.Modified) s.UpdatedAtUtc = DateTimeOffset.UtcNow;
            }
        }, expectedVersion, ct);

    public async Task SetImageAsync(SiteSectionKind kind, byte[]? image, byte[]? small, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var s = await db.SiteSections.FirstOrDefaultAsync(x => x.Kind == kind, ct);
        if (s is null)
        {
            if (image is null) return;
            db.SiteSections.Add(s = new SiteSection { Kind = kind, SortOrder = (int)kind });
        }
        s.ImageBytes = image;
        s.SmallImageBytes = small;
        s.ImageUploadedAtUtc = image is null ? null : DateTimeOffset.UtcNow;
        s.UpdatedAtUtc = DateTimeOffset.UtcNow;
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // A concurrent first save created the row in the meantime.
            throw new ConcurrentModificationException(ConcurrentModificationException.RecordMessage);
        }
    }

    public async Task<SiteSectionImage?> ImageAsync(SiteSectionKind kind, bool small, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var row = await db.SiteSections.AsNoTracking()
            .Where(s => s.Kind == kind && s.ImageUploadedAtUtc != null)
            .Select(s => new { Bytes = small ? s.SmallImageBytes : s.ImageBytes, s.ImageUploadedAtUtc })
            .FirstOrDefaultAsync(ct);
        return row is { Bytes: { Length: > 0 } bytes, ImageUploadedAtUtc: { } stamp } ? new SiteSectionImage(bytes, stamp) : null;
    }

    public async Task<Guid> SaveDraftAsync(string sections, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var draft = new SiteDesignDraft { Sections = sections };
        db.SiteDesignDrafts.RemoveRange(await db.SiteDesignDrafts.ToListAsync(ct));
        db.SiteDesignDrafts.Add(draft);
        await db.SaveChangesAsync(ct);
        return draft.Id;
    }

    public async Task<string?> DraftAsync(Guid id, DateTimeOffset notBefore, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.SiteDesignDrafts.AsNoTracking().Where(d => d.Id == id && d.CreatedAtUtc >= notBefore)
            .Select(d => d.Sections).FirstOrDefaultAsync(ct);
    }
}
