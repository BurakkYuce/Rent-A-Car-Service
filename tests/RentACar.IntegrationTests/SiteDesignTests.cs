using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RentACar.Application.Common;
using RentACar.Application.Fleet;
using RentACar.Application.SiteDesign;
using RentACar.Domain.Entities;
using RentACar.Domain.Enums;
using RentACar.Infrastructure.Persistence;
using RentACar.IntegrationTests.Infrastructure;
using RentACar.PublicSite.Components.Themes;
using SkiaSharp;

namespace RentACar.IntegrationTests;

/// <summary>
/// Site design service (<c>racar_app</c>, RLS): order, visibility and texts of the sections, images, isolation, audit log.
/// INDEPENDENT ORACLE: section order, texts and sizes are written by hand in the test.
/// </summary>
[Collection("postgres")]
public sealed class SiteDesignTests(PostgresFixture fx)
{
    private static readonly SiteSectionKind[] DefaultOrder =
    [
        SiteSectionKind.Welcome, SiteSectionKind.Announcement, SiteSectionKind.Fleet, SiteSectionKind.HowItWorks,
        SiteSectionKind.Terms, SiteSectionKind.About, SiteSectionKind.Reviews, SiteSectionKind.Branches,
        SiteSectionKind.Blog, SiteSectionKind.Faq, SiteSectionKind.Contact,
    ];

    private static SiteSectionRow Row(SiteSectionKind kind, bool visible = true, string? title = null, string? text = null)
        => new(kind, 0, visible, title, text, null);

    private static SiteDesign Design(IEnumerable<SiteSectionRow> rows, string? theme = null, string? palette = null, string? color = null)
        => new(theme, palette, color, [.. rows]);

    internal static byte[] Png(int width, int height, SKColorType type = SKColorType.Rgba8888)
    {
        using var bmp = new SKBitmap(width, height, type, type == SKColorType.Gray8 ? SKAlphaType.Opaque : SKAlphaType.Premul);
        bmp.Erase(SKColors.Gray);
        using var image = SKImage.FromBitmap(bmp);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    [Fact]
    public async Task Company_that_never_saved_sees_all_sections_in_default_order()
    {
        using var host = new TestHost(fx.AppConnectionString);
        using var s = host.ScopeFor(Guid.NewGuid());
        var design = await s.ServiceProvider.GetRequiredService<SiteDesignService>().GetAsync();
        Assert.Equal(DefaultOrder, design.Sections.Select(x => x.Kind));
        Assert.All(design.Sections, x => Assert.True(x is { Visible: true, Title: null, Text: null, ImageStamp: null }));
        Assert.Equal((null, null, null), (design.Theme, design.Palette, design.Color));
    }

    [Fact]
    public async Task Order_visibility_and_texts_are_saved_audited_and_isolated()
    {
        using var host = new TestHost(fx.AppConnectionString);
        var tenant = Guid.NewGuid();
        using (var s = host.ScopeFor(tenant))
        {
            var svc = s.ServiceProvider.GetRequiredService<SiteDesignService>();
            // Welcome is sent last and hidden but stays first and visible; Blog is hidden, Announcement goes last.
            var rows = DefaultOrder.Where(k => k is not (SiteSectionKind.Welcome or SiteSectionKind.Announcement))
                .Select(k => Row(k, visible: k != SiteSectionKind.Blog))
                .Append(Row(SiteSectionKind.Announcement, title: "  Bayram  ", text: "Bayramda açığız.\r\n\r\nİkinci paragraf."))
                .Append(Row(SiteSectionKind.Welcome, visible: false, title: "Bodrum'da araba"));
            await svc.SaveAsync(Design(rows, theme: " TABELA ", palette: "Havalimani", color: "#C0392B"), await svc.VersionAsync());

            var saved = await svc.GetAsync();
            Assert.Equal(("tabela", "havalimani", "#c0392b"), (saved.Theme, saved.Palette, saved.Color));
            Assert.Equal((SiteSectionKind.Welcome, true, "Bodrum'da araba"),
                (saved.Sections[0].Kind, saved.Sections[0].Visible, saved.Sections[0].Title));
            Assert.Equal((SiteSectionKind.Announcement, "Bayram", "Bayramda açığız.\n\nİkinci paragraf."),
                (saved.Sections[^1].Kind, saved.Sections[^1].Title, saved.Sections[^1].Text));

            // Saving the same content again touches no section row; a text change reaches the audit log.
            await svc.SaveAsync(saved, await svc.VersionAsync());
            await svc.SaveAsync(saved with { Sections = [.. saved.Sections.Select(x => x.Kind == SiteSectionKind.Announcement ? x with { Title = "Yılbaşı" } : x)] },
                await svc.VersionAsync());
            await using var db = await s.ServiceProvider.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();
            var update = Assert.Single(await db.AuditLogs.AsNoTracking()
                .Where(a => a.EntityName == "SiteSections" && a.Action == AuditAction.Update).ToListAsync());
            Assert.Contains("Bayram", update.OldValues);
            Assert.Contains("Yılbaşı", update.NewValues);
        }

        // Visitor: no hidden section, the company's order.
        using (var visitor = host.ScopeFor(tenant, role: null))
        {
            var visible = await visitor.ServiceProvider.GetRequiredService<SiteDesignService>().PublicSectionsAsync();
            Assert.Equal(10, visible.Count);
            Assert.DoesNotContain(visible, x => x.Kind == SiteSectionKind.Blog);
            Assert.Equal((SiteSectionKind.Announcement, "Yılbaşı"), (visible[^1].Kind, visible[^1].Title));
            Assert.Equal("tabela", (await visitor.ServiceProvider.GetRequiredService<FleetShowcaseService>().GetBrandingAsync()).Theme);
        }
        using (var other = host.ScopeFor(Guid.NewGuid(), role: null))
        {
            var visible = await other.ServiceProvider.GetRequiredService<SiteDesignService>().PublicSectionsAsync();
            Assert.Equal(DefaultOrder, visible.Select(x => x.Kind));
            Assert.All(visible, x => Assert.Null(x.Title));
        }
    }

    [Fact]
    public async Task Invalid_design_is_rejected_on_its_field_and_nothing_is_written()
    {
        using var host = new TestHost(fx.AppConnectionString);
        using var s = host.ScopeFor(Guid.NewGuid());
        var svc = s.ServiceProvider.GetRequiredService<SiteDesignService>();
        var all = DefaultOrder.Select(k => Row(k)).ToList();

        async Task Rejected(SiteDesign design, string field)
            => Assert.Equal(field, (await Assert.ThrowsAsync<ValidationException>(() => svc.SaveAsync(design, null))).Alan);

        await Rejected(Design(all.Skip(1)), "sections");                                            // missing
        await Rejected(Design([.. all.Skip(1), Row(SiteSectionKind.Blog)]), "sections");            // duplicated
        await Rejected(Design([.. all.Skip(1), Row((SiteSectionKind)99)]), "sections");             // undefined
        await Rejected(Design(all, theme: "mavi"), "siteTemasi");
        await Rejected(Design(all, theme: "kadran", palette: "havalimani"), "sitePaleti");             // another theme's palette
        await Rejected(Design(all, palette: "ege</style>"), "sitePaleti");
        foreach (var bad in new[] { "kobalt", "#0b5d6", "#0b5d6bb", "0b5d6b", "#0b5d6b;}" })
            await Rejected(Design(all, color: bad), "siteVurguRengi");
        await Rejected(Design(all.Select(r => r.Kind == SiteSectionKind.Blog ? r with { Title = new string('a', 121) } : r)), "sections.Blog.title");
        await Rejected(Design(all.Select(r => r.Kind == SiteSectionKind.Welcome ? r with { Text = new string('a', 301) } : r)), "sections.Welcome.text");
        await Rejected(Design(all.Select(r => r.Kind == SiteSectionKind.About ? r with { Text = new string('a', 4001) } : r)), "sections.About.text");

        Assert.Null(await svc.VersionAsync()); // not even the settings row was created
    }

    [Theory]
    [InlineData(UserRole.Yonetici)]
    [InlineData(UserRole.Operator)]
    [InlineData(UserRole.Muhasebe)]
    public async Task Only_user_managers_can_edit(UserRole role)
    {
        using var host = new TestHost(fx.AppConnectionString);
        using var s = host.ScopeFor(Guid.NewGuid(), role: role);
        var svc = s.ServiceProvider.GetRequiredService<SiteDesignService>();
        await Assert.ThrowsAsync<NoPermissionException>(() => svc.GetAsync());
        await Assert.ThrowsAsync<NoPermissionException>(() => svc.SaveAsync(Design(DefaultOrder.Select(k => Row(k))), null));
        await Assert.ThrowsAsync<NoPermissionException>(() => svc.SetImageAsync(SiteSectionKind.Welcome, Png(10, 10)));
    }

    [Fact]
    public async Task Image_is_stored_in_two_sizes_keeps_texts_and_is_limited_to_allowed_sections()
    {
        using var host = new TestHost(fx.AppConnectionString);
        var tenant = Guid.NewGuid();
        using var s = host.ScopeFor(tenant);
        var svc = s.ServiceProvider.GetRequiredService<SiteDesignService>();

        // No section row yet: the image creates it with the default order and visibility.
        await svc.SetImageAsync(SiteSectionKind.About, Png(3000, 1500));
        Assert.Equal(DefaultOrder, (await svc.GetAsync()).Sections.Select(x => x.Kind));

        // 3000x1500: long edge 2000 gives 2000x1000, 900 gives 900x450. Both are JPEG (FF D8).
        foreach (var (small, w, h) in new[] { (false, 2000, 1000), (true, 900, 450) })
        {
            var image = await svc.PublicImageAsync(SiteSectionKind.About, small);
            using var decoded = SKBitmap.Decode(image!.Bytes);
            Assert.Equal((w, h, 0xFF, 0xD8), (decoded.Width, decoded.Height, image.Bytes[0], image.Bytes[1]));
        }

        // Saving texts keeps the image; saving an image keeps the texts and the version.
        var version = await svc.VersionAsync();
        await svc.SaveAsync(Design(DefaultOrder.Select(k => Row(k, title: k == SiteSectionKind.About ? "Biz" : null))), version);
        version = await svc.VersionAsync();
        await svc.SetImageAsync(SiteSectionKind.About, Png(40, 40));
        var row = (await svc.GetAsync()).Sections.Single(x => x.Kind == SiteSectionKind.About);
        Assert.Equal("Biz", row.Title);
        Assert.NotNull(row.ImageVersion);
        Assert.Equal(version, await svc.VersionAsync());

        foreach (var (kind, bytes) in new[]
                 {
                     (SiteSectionKind.Blog, Png(40, 40)),                              // this section takes no image
                     (SiteSectionKind.Welcome, "<svg onload=alert(1)>"u8.ToArray()), // type comes from the content
                     (SiteSectionKind.Welcome, Png(40, 40)[..40]),                   // valid signature, broken body
                     (SiteSectionKind.Welcome, Png(6500, 6500, SKColorType.Gray8)),  // small file, 42 million pixels
                     (SiteSectionKind.Welcome, new byte[8 * 1024 * 1024 + 1]),
                 })
            Assert.Equal("dosya", (await Assert.ThrowsAsync<ValidationException>(() => svc.SetImageAsync(kind, bytes))).Alan);
        Assert.Null(await svc.PublicImageAsync(SiteSectionKind.Welcome, small: false));

        using (var other = host.ScopeFor(Guid.NewGuid(), role: null))
            Assert.Null(await other.ServiceProvider.GetRequiredService<SiteDesignService>().PublicImageAsync(SiteSectionKind.About, false));

        await svc.SetImageAsync(SiteSectionKind.About, null);
        Assert.Null(await svc.PublicImageAsync(SiteSectionKind.About, small: true));
        Assert.Equal("Biz", (await svc.GetAsync()).Sections.Single(x => x.Kind == SiteSectionKind.About).Title);
    }

    /// <summary>Site side builder (no DB): a section without data is left out; step text splits into title and description.</summary>
    [Fact]
    public void Section_without_data_is_left_out_and_steps_are_split_from_text()
    {
        var rows = DefaultOrder.Select(k => Row(k)).ToList();
        var empty = HomeSections.Build(rows, null, [], hasListings: false, hasFaq: false, hasPosts: false);
        Assert.Equal([SiteSectionKind.HowItWorks, SiteSectionKind.Contact], empty.Select(x => x.Kind));

        var branding = new FleetBranding("Kıyı", null, null, null, null, null)
        {
            Facts = new SiteFacts(MinYas: 21, GooglePuani: 4.8m, GoogleProfilUrl: "https://maps.app.goo.gl/x"),
        };
        var full = HomeSections.Build(
            rows.Select(r => r.Kind is SiteSectionKind.Announcement or SiteSectionKind.About ? r with { Text = "Metin" } : r),
            branding, [new Branch { Ad = "Merkez", Il = "Muğla" }], hasListings: true, hasFaq: true, hasPosts: true);
        Assert.Equal(DefaultOrder[1..], full.Select(x => x.Kind)); // Welcome is a model of its own

        var steps = HomeSection.From(Row(SiteSectionKind.HowItWorks, text: "Ara\nTelefonla ya da WhatsApp'tan\n\nGel")).Steps;
        Assert.Equal([new HomeStep("Ara", "Telefonla ya da WhatsApp'tan"), new HomeStep("Gel", null)], steps);

        Assert.Equal("Bodrum bölgesinde araç kiralama", WelcomeArea.From(Row(SiteSectionKind.Welcome), "Bodrum").Title);
        Assert.Equal("Araç kiralama", WelcomeArea.From(Row(SiteSectionKind.Welcome), null).Title);
    }
}
