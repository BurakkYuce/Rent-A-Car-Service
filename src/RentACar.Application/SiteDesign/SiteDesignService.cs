using System.Text.Json;
using System.Text.RegularExpressions;
using RentACar.Application.Authorization;
using RentACar.Application.Common;
using RentACar.Application.TenantSettings;
using RentACar.Domain.Common;
using RentACar.Domain.Entities;

namespace RentACar.Application.SiteDesign;

/// <summary>Everything on the site design screen: the look and the sections, in order.</summary>
public sealed record SiteDesign(string? Theme, string? Palette, string? Color, IReadOnlyList<SiteSectionRow> Sections);

/// <summary>
/// Design of a company's website: theme, palette, main colour (<c>TenantSettings.Site*</c>) and the home page sections
/// (<see cref="SiteSection"/>).
///
/// <para><b>Permission:</b> writes and admin reads need <see cref="Permission.ManageUsers"/> and the <c>"web-sitesi"</c>
/// screen code, the same gate the theme had on the settings screen. <see cref="PublicSectionsAsync"/> and
/// <see cref="PublicImageAsync"/> have no guard: anonymous visitors read them, isolation is RLS.</para>
/// </summary>
public sealed partial class SiteDesignService(
    ISiteDesignRepository repository, ITenantSettingsRepository settings, ITenantSettingsVersionStore versions,
    ITenantDomainRepository domains, ITenantContext tenant, ICurrentUser currentUser, ScreenPermissionService screens)
{
    /// <summary>Large enough for a phone photo; only the scaled-down version is stored.</summary>
    public const int MaxImageBytes = 8 * 1024 * 1024;
    private const int LargeEdge = 2000;
    private const int SmallEdge = 900;
    private static readonly TimeSpan DraftLifetime = TimeSpan.FromHours(1);

    [GeneratedRegex("^#[0-9A-Fa-f]{6}$")]
    private static partial Regex HexColor();

    private async Task GuardAsync(CancellationToken ct)
    {
        PermissionGuard.Require(currentUser, Permission.ManageUsers);
        await screens.EnsureScreenAccessAsync("web-sitesi", Permission.ManageUsers, ct);
    }

    public async Task<string?> VersionAsync(CancellationToken ct = default)
    {
        await GuardAsync(ct);
        return await versions.VersionAsync(ct);
    }

    public async Task<SiteDesign> GetAsync(CancellationToken ct = default)
    {
        await GuardAsync(ct);
        var s = await settings.GetAsync(ct);
        return new SiteDesign(s?.SiteTemasi, s?.SitePaleti, s?.SiteVurguRengi, await SectionsAsync(ct));
    }

    /// <summary>The site's active host (for the preview link); null when no site is set up.</summary>
    public async Task<string?> HostAsync(CancellationToken ct = default)
    {
        await GuardAsync(ct);
        return tenant.TenantId is { } id ? await domains.GetActiveHostAsync(id, ct) : null;
    }

    /// <summary>
    /// Full replacement: every section comes exactly once and its place in the list is its order. Welcome is always first
    /// and visible, whatever was sent. Images are NOT changed here (<see cref="SetImageAsync"/>).
    /// </summary>
    public async Task SaveAsync(SiteDesign design, string? expectedVersion, CancellationToken ct = default)
    {
        await GuardAsync(ct);
        var valid = Validated(design);
        await repository.SaveAsync(s =>
        {
            s.SiteTemasi = valid.Theme;
            s.SitePaleti = valid.Palette;
            s.SiteVurguRengi = valid.Color;
        }, valid.Sections, expectedVersion, ct);
    }

    /// <summary>Keeps the unsaved sections for the preview link and returns the draft's random id; the site does not change.</summary>
    public async Task<Guid> SaveDraftAsync(SiteDesign design, CancellationToken ct = default)
    {
        await GuardAsync(ct);
        return await repository.SaveDraftAsync(JsonSerializer.Serialize(Validated(design).Sections), ct);
    }

    private static SiteDesign Validated(SiteDesign design)
    {
        var kinds = design.Sections.Select(s => s.Kind).ToList();
        if (kinds.Count != SiteSectionCatalog.All.Count || kinds.Distinct().Count() != kinds.Count
            || kinds.Any(k => !Enum.IsDefined(k)))
            throw new ValidationException("Bölüm listesi eksik ya da yinelenen bölüm içeriyor; sayfayı yenileyip yeniden deneyin.", "sections");

        var theme = string.IsNullOrWhiteSpace(design.Theme) ? null
            : SiteThemeKeys.Normalize(design.Theme)
              ?? throw new ValidationException($"Site teması geçersiz. Geçerli değerler: {string.Join(", ", SiteThemeKeys.All)}.", "siteTemasi");
        if (!string.IsNullOrWhiteSpace(design.Palette) && !SitePaletteKeys.BelongsTo(theme, design.Palette))
            throw new ValidationException("Site paleti bu temaya ait değil. Geçerli değerler: "
                                          + string.Join(", ", SitePaletteKeys.For(theme).Select(p => p.Key)) + ".", "sitePaleti");
        var color = Clean(design.Color)?.ToLowerInvariant();
        if (color is not null && !HexColor().IsMatch(color))
            throw new ValidationException("Site ana rengi geçerli bir renk kodu olmalı (#rrggbb).", "siteVurguRengi");

        // Welcome moves to the front; the others keep their relative order (OrderBy is stable).
        var rows = design.Sections.OrderBy(s => s.Kind == SiteSectionKind.Welcome ? 0 : 1)
            .Select((s, i) => Validated(s) with { Order = i, Visible = s.Visible || s.Kind == SiteSectionKind.Welcome })
            .ToList();

        return new SiteDesign(theme, SitePaletteKeys.Normalize(design.Palette), color, rows);
    }

    /// <summary>
    /// Uploads or removes an image. The type is read from the CONTENT (PNG/JPEG/WebP); only a scaled-down JPEG is stored
    /// and the original file, with its EXIF location, is dropped.
    /// </summary>
    public async Task SetImageAsync(SiteSectionKind kind, byte[]? bytes, CancellationToken ct = default)
    {
        await GuardAsync(ct);
        if (!Enum.IsDefined(kind) || !SiteSectionCatalog.For(kind).AllowsImage)
            throw new ValidationException("Bu bölüme görsel yüklenemez.", "dosya");
        if (bytes is not { Length: > 0 })
        {
            await repository.SetImageAsync(kind, null, null, ct);
            return;
        }
        if (bytes.Length > MaxImageBytes) throw new ValidationException("Görsel en fazla 8 MB olabilir.", "dosya");
        if (ImageValidation.Detect(bytes) == ImageKind.Unknown) throw new ValidationException(ImageValidation.UnsupportedType, "dosya");
        var large = ImageProcessing.TryCreateThumbnail(bytes, LargeEdge, 82);
        var small = ImageProcessing.TryCreateThumbnail(bytes, SmallEdge, 80);
        if (large is null || small is null)
            throw new ValidationException("Görsel işlenemedi: dosya bozuk ya da ölçüleri çok büyük. Yeniden kaydedip deneyin.", "dosya");
        await repository.SetImageAsync(kind, large, small, ct);
    }

    /// <summary>Small preview for the admin screen.</summary>
    public async Task<SiteSectionImage?> ImageAsync(SiteSectionKind kind, CancellationToken ct = default)
    {
        await GuardAsync(ct);
        return await repository.ImageAsync(kind, small: true, ct);
    }

    // ---- Public reads (no guard) ----

    /// <summary>Welcome and the VISIBLE sections, in order. The site drops sections without data (it has the data).</summary>
    public async Task<IReadOnlyList<SiteSectionRow>> PublicSectionsAsync(CancellationToken ct = default)
        => [.. (await SectionsAsync(ct)).Where(s => s.Visible)];

    /// <summary>The same with the texts, order and visibility of a preview draft; an unknown or expired draft changes nothing.</summary>
    public async Task<IReadOnlyList<SiteSectionRow>> PublicSectionsAsync(Guid? draft, CancellationToken ct = default)
    {
        var saved = await SectionsAsync(ct);
        if (draft is not { } id || await repository.DraftAsync(id, DateTimeOffset.UtcNow - DraftLifetime, ct) is not { } json)
            return [.. saved.Where(s => s.Visible)];
        var images = saved.ToDictionary(s => s.Kind, s => s.ImageStamp);
        return [.. JsonSerializer.Deserialize<List<SiteSectionRow>>(json)!.Where(s => s.Visible)
            .Select(s => s with { ImageStamp = images.GetValueOrDefault(s.Kind) })];
    }

    public Task<SiteSectionImage?> PublicImageAsync(SiteSectionKind kind, bool small, CancellationToken ct = default)
        => repository.ImageAsync(kind, small, ct);

    /// <summary>Stored rows plus defaults for sections without one. A kind added later (higher number) falls to the end.</summary>
    private async Task<IReadOnlyList<SiteSectionRow>> SectionsAsync(CancellationToken ct)
    {
        var rows = (await repository.ListSectionsAsync(ct)).ToDictionary(r => r.Kind);
        return [.. SiteSectionCatalog.All
            .Select(d => rows.GetValueOrDefault(d.Kind) ?? new SiteSectionRow(d.Kind, (int)d.Kind, true, null, null, null))
            .OrderBy(r => r.Order).ThenBy(r => r.Kind)];
    }

    private static SiteSectionRow Validated(SiteSectionRow s)
    {
        var field = s.Kind.ToString();
        var title = Clean(s.Title);
        var text = Clean(s.Text)?.Replace("\r\n", "\n");
        if (title?.Length > SiteSectionCatalog.MaxTitle)
            throw new ValidationException($"Başlık en çok {SiteSectionCatalog.MaxTitle} karakter olabilir.", $"sections.{field}.title");
        var max = SiteSectionCatalog.For(s.Kind).MaxText;
        if (text?.Length > max)
            throw new ValidationException($"Metin en çok {max} karakter olabilir.", $"sections.{field}.text");
        return s with { Title = title, Text = text };
    }

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
