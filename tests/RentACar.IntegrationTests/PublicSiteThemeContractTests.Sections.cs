using System.Net;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using RentACar.Application.Blog;
using RentACar.Application.SiteDesign;
using RentACar.Application.TenantSettings;
using RentACar.Domain.Entities;
using RentACar.IntegrationTests.Infrastructure;

namespace RentACar.IntegrationTests;

/// <summary>
/// Contract between themes and the site design: EVERY theme prints ALL titles and texts written by the company, in the
/// company's order and encoded; a hidden section is neither on the page nor in the JSON-LD. A new theme must pass this.
/// </summary>
public sealed partial class PublicSiteThemeContractTests
{
    /// <summary>The company's order: the reverse of the default, written by hand.</summary>
    private static readonly SiteSectionKind[] ReversedOrder =
    [
        SiteSectionKind.Contact, SiteSectionKind.Faq, SiteSectionKind.Blog, SiteSectionKind.Branches, SiteSectionKind.Reviews,
        SiteSectionKind.About, SiteSectionKind.Terms, SiteSectionKind.HowItWorks, SiteSectionKind.Fleet, SiteSectionKind.Announcement,
    ];

    /// <summary>Company with data for every section: listings, questions and branches (SeedContentAsync) plus facts, rating
    /// and a post; hand-written title and text for each section, images for Welcome and About.</summary>
    private async Task SeedDesignAsync(Guid tenant, params SiteSectionKind[] hidden)
    {
        using var host = new TestHost(fx.AppConnectionString);
        using var s = host.ScopeFor(tenant);
        var sp = s.ServiceProvider;
        await sp.GetRequiredService<ITenantSettingsRepository>().UpsertAsync(x =>
        {
            x.SiteMinYas = 21;
            x.SiteGooglePuani = 4.8m;
            x.SiteGoogleProfilUrl = "https://maps.app.goo.gl/ornek";
        });
        await sp.GetRequiredService<BlogService>().CreateAsync(new BlogInput { Baslik = "Yol rehberi", Icerik = "Gövde.", Durum = BlogPostDurum.Yayinda });
        var design = sp.GetRequiredService<SiteDesignService>();
        var look = await design.GetAsync();
        await design.SaveAsync(look with
        {
            Sections =
            [
                new(SiteSectionKind.Welcome, 0, true, "Karşılama <b>başlığı</b>", "Karşılama alt metni", null),
                .. ReversedOrder.Select(k => new SiteSectionRow(k, 0, !hidden.Contains(k), $"{k} <script>başlık</script>", $"{k} metni\nikinci satır", null)),
            ],
        }, await design.VersionAsync());
        await design.SetImageAsync(SiteSectionKind.Welcome, SiteDesignTests.Png(1200, 800));
        await design.SetImageAsync(SiteSectionKind.About, SiteDesignTests.Png(1200, 800));
    }

    [Theory]
    [MemberData(nameof(ThemeKeys))]
    public async Task Every_theme_prints_all_sections_encoded_in_the_companys_order(string key)
    {
        var tenant = await SeedTenantAsync(key);
        await SeedContentAsync(tenant);
        await SeedDesignAsync(tenant);
        using var factory = new PublicSiteFactory(fx, tenant);
        var client = factory.Client();
        var raw = await client.GetStringAsync("/");
        var html = ScriptBlock().Replace(raw, "");

        // Company text is NOT HTML: it is markup nowhere (no "<script>" is left once the script blocks are cut out).
        Assert.DoesNotContain("<script>", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<b>başlığı", raw);
        var text = WebUtility.HtmlDecode(html);
        Assert.Contains("Karşılama <b>başlığı</b>", text);
        Assert.Contains("Karşılama alt metni", text);
        Assert.Single(Regex.Matches(html, @"<h1[\s>]"));

        var last = text.IndexOf("</h1>", StringComparison.Ordinal);
        foreach (var kind in ReversedOrder)
        {
            var id = kind.ToString().ToLowerInvariant();
            var at = text.IndexOf($"id=\"{id}\"", StringComparison.Ordinal);
            Assert.True(at > last, $"{key}: {kind} is missing or out of order");
            last = at;
            Assert.True(text.IndexOf($"{kind} <script>başlık</script>", at, StringComparison.Ordinal) > at, $"{key}: {kind} title missing");
            Assert.True(text.IndexOf($"{kind} metni", at, StringComparison.Ordinal) > at, $"{key}: {kind} text missing");
        }

        // Both images are printed, their addresses work and are cached for long.
        foreach (var kind in new[] { "welcome", "about" })
        {
            var url = Regex.Match(text, $@"/marka/image/{kind}\?v=[0-9a-f]+").Value;
            Assert.True(url.Length > 0, $"{key}: {kind} image not printed");
            using var r = await client.GetAsync(url);
            Assert.Equal((HttpStatusCode.OK, "image/jpeg"), (r.StatusCode, r.Content.Headers.ContentType?.MediaType));
            Assert.Contains("immutable", r.Headers.CacheControl!.ToString());
        }
    }

    [Theory]
    [MemberData(nameof(ThemeKeys))]
    public async Task Hidden_section_is_absent_from_page_jsonld_and_image_endpoint(string key)
    {
        var tenant = await SeedTenantAsync(key);
        await SeedContentAsync(tenant);
        var hidden = new[]
        {
            SiteSectionKind.Faq, SiteSectionKind.Fleet, SiteSectionKind.About, SiteSectionKind.Contact, SiteSectionKind.Terms,
        };
        await SeedDesignAsync(tenant, hidden);
        using var factory = new PublicSiteFactory(fx, tenant);
        var client = factory.Client();
        var html = await client.GetStringAsync("/");

        foreach (var kind in hidden)
        {
            Assert.DoesNotContain($"id=\"{kind.ToString().ToLowerInvariant()}\"", html);
            Assert.DoesNotContain($"{kind} metni", html);
        }
        Assert.DoesNotContain("\"@type\":\"Question\"", html);
        // Every in-page link has its target on the page.
        foreach (Match m in Regex.Matches(html, @"href=""/?#([\w-]+)"""))
            Assert.Contains($"id=\"{m.Groups[1].Value}\"", html);

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/marka/image/about")).StatusCode);
        // The closing band is hidden on the availability page too; the FAQ page stays (only the home page section is hidden).
        Assert.DoesNotContain("cta-bant", await client.GetStringAsync("/musaitlik"));
        Assert.Contains("Soru 5?", WebUtility.HtmlDecode(await client.GetStringAsync("/sss")));
    }

    [Fact]
    public async Task Section_image_is_served_per_company_and_supports_conditional_requests()
    {
        var tenant = await SeedTenantAsync(null);
        await SeedDesignAsync(tenant);
        using var factory = new PublicSiteFactory(fx, tenant);
        var client = factory.Client();

        using var stale = await client.GetAsync("/marka/image/welcome/small?v=old");
        Assert.Equal(HttpStatusCode.OK, stale.StatusCode);
        Assert.Equal("public, max-age=300", stale.Headers.CacheControl!.ToString());
        var conditional = new HttpRequestMessage(HttpMethod.Get, "/marka/image/welcome");
        conditional.Headers.IfNoneMatch.Add(stale.Headers.ETag!);
        Assert.Equal(HttpStatusCode.NotModified, (await client.SendAsync(conditional)).StatusCode);

        foreach (var missing in new[] { "/marka/image/fleet", "/marka/image/unknown", "/marka/image/0" })
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(missing)).StatusCode);

        using var other = new PublicSiteFactory(fx, await SeedTenantAsync(null));
        Assert.Equal(HttpStatusCode.NotFound, (await other.Client().GetAsync("/marka/image/welcome")).StatusCode);
    }
}
