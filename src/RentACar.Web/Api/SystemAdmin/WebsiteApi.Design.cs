using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using RentACar.Application.Authorization;
using RentACar.Application.Common;
using RentACar.Application.SiteDesign;
using RentACar.Application.TenantSettings;
using RentACar.Domain.Entities;
using RentACar.Web.Api.Reservations;
using RentACar.Web.Identity;

namespace RentACar.Web.Api.SystemAdmin;

public static partial class WebsiteApi
{
    /// <summary>8 MB image plus the multipart overhead.</summary>
    private const long SectionImageRequestLimit = SiteDesignService.MaxImageBytes + 100_000;

    private static void MapDesign(RouteGroupBuilder v1)
    {
        var g = v1.MapGroup("/site-design").WithTags(SystemApiCommon.WebsiteTag)
            .RequirePermission(Permission.ManageUsers).RequireWebsiteModule();

        g.MapGet("", async (SiteDesignService s, CancellationToken ct) => TypedResults.Ok(await DesignAsync(s, ct)));

        g.MapPut("", async Task<Ok<SiteDesignDto>> (SiteDesignRequest i, SiteDesignService s, CancellationToken ct) =>
        {
            if (await s.VersionAsync(ct) is not null) SystemApiCommon.RequireVersion(i.Surum);
            await s.SaveAsync(ToDesign(i), SystemApiCommon.Clean(i.Surum), ct);
            return TypedResults.Ok(await DesignAsync(s, ct));
        });

        // Unsaved sections for the preview link; the live site stays as it is.
        g.MapPost("/draft", async Task<Ok<SiteDesignDraftDto>> (SiteDesignRequest i, SiteDesignService s, CancellationToken ct)
            => TypedResults.Ok(new SiteDesignDraftDto(await s.SaveDraftAsync(ToDesign(i), ct))));

        // ---- section image: stored at once and leaves the design version alone (as the logo does).
        g.MapPost("/images/{kind}", async Task<Ok<SiteSectionImageDto>> (string kind, IFormFile? dosya, SiteDesignService s, CancellationToken ct) =>
        {
            var section = SectionKind(kind, "dosya");
            if (dosya is null || dosya.Length == 0) throw new ValidationException("Görsel dosyası seçilmedi.", "dosya");
            if (dosya.Length > SiteDesignService.MaxImageBytes) throw new ValidationException("Görsel en fazla 8 MB olabilir.", "dosya");
            using var ms = new MemoryStream();
            await dosya.CopyToAsync(ms, ct);
            await s.SetImageAsync(section, ms.ToArray(), ct);
            return TypedResults.Ok(new SiteSectionImageDto((await s.GetAsync(ct)).Sections.Single(r => r.Kind == section).ImageVersion));
        }).DisableAntiforgery().WithMetadata(new RequestSizeLimitAttribute(SectionImageRequestLimit));

        g.MapDelete("/images/{kind}", async Task<NoContent> (string kind, SiteDesignService s, CancellationToken ct) =>
        {
            await s.SetImageAsync(SectionKind(kind, "dosya"), null, ct);
            return TypedResults.NoContent();
        });

        g.MapGet("/images/{kind}", async Task<Results<FileContentHttpResult, ProblemHttpResult>> (string kind, SiteDesignService s, CancellationToken ct)
            => await s.ImageAsync(SectionKind(kind, "kind"), ct) is { } image
                ? TypedResults.File(image.Bytes, "image/jpeg") : SystemApiCommon.NotFound("Görsel yüklü değil."))
            .CoverResponse();
    }

    private static SiteDesign ToDesign(SiteDesignRequest i)
        => new(i.SiteTemasi, i.SitePaleti, i.SiteVurguRengi,
            [.. (i.Sections ?? []).Select(x => new SiteSectionRow(SectionKind(x.Kind, "sections"), 0, x.Visible, x.Title, x.Text, null))]);

    private static SiteSectionKind SectionKind(string? value, string field)
        => F5Shared.EnumAdi<SiteSectionKind>(value, field) ?? throw new ValidationException("Bölüm türü zorunludur.", field);

    /// <summary>Palette catalogue (<see cref="SitePaletteKeys"/>); constant, built once.</summary>
    private static readonly IReadOnlyList<SiteThemePalettesDto> SitePaletteCatalog =
    [
        .. SiteThemeKeys.All.Select(theme => new SiteThemePalettesDto(theme,
            [.. SitePaletteKeys.For(theme).Select(p => new SitePaletteOptionDto(p.Key, p.Name, p.Background, p.Ink, p.Primary,
                p.Accent, p.NightBackground))])),
    ];

    /// <summary>The version is read BEFORE the fields: a write in between leaves the client with the old one and its PUT gets a 409.</summary>
    private static async Task<SiteDesignDto> DesignAsync(SiteDesignService s, CancellationToken ct)
    {
        var version = await s.VersionAsync(ct);
        var d = await s.GetAsync(ct);
        return new SiteDesignDto(d.Theme, d.Palette, d.Color, SitePaletteCatalog,
            [.. d.Sections.Select(r =>
            {
                var def = SiteSectionCatalog.For(r.Kind);
                return new SiteSectionDto(r.Kind.ToString(), r.Visible, r.Title, r.Text, def.DefaultTitle, def.DefaultText,
                    def.MaxText, def.AllowsImage, r.ImageVersion);
            })],
            await s.HostAsync(ct), version);
    }
}
