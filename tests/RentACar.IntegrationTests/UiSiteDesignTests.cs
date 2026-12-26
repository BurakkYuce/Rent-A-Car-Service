using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using RentACar.Infrastructure.Persistence;
using RentACar.IntegrationTests.Infrastructure;
using static RentACar.IntegrationTests.SystemApiTestKit;

namespace RentACar.IntegrationTests;

/// <summary>
/// <c>/api/ui/v1/site-design</c> on the REAL web pipeline: theme, palette and colour (moved from the settings screen),
/// sections, images, permission, module and version. Expected values are written by hand.
/// </summary>
[Collection("web")]
public sealed class UiSiteDesignTests(WebFixture fx)
{
    private const string Url = V1 + "/site-design";
    private readonly SystemApiTestKit _kit = new(fx);

    /// <summary>Company with the website module; written BEFORE the first request (TenantStatusCache).</summary>
    private async Task<Env> SetupAsync(bool module = true, bool settingsRow = true)
    {
        var e = await _kit.SetupAsync(settingsRow);
        if (!module) return e;
        var opts = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(fx.Pg.OwnerConnectionString).Options;
        await using var db = new AppDbContext(opts, NullTenantContext.Instance, NullCurrentUser.Instance);
        await db.Tenants.Where(t => t.Id == e.TenantId).ExecuteUpdateAsync(s => s.SetProperty(t => t.WebSitesiModulu, true));
        return e;
    }

    /// <summary>Full PUT body built from a GET response, then changed by <paramref name="change"/>.</summary>
    private static JsonObject Body(JsonElement design, Action<JsonObject>? change = null)
    {
        var body = new JsonObject
        {
            ["siteTemasi"] = design.GetProperty("siteTemasi").GetString(),
            ["sitePaleti"] = design.GetProperty("sitePaleti").GetString(),
            ["siteVurguRengi"] = design.GetProperty("siteVurguRengi").GetString(),
            ["surum"] = design.GetProperty("surum").GetString(),
            ["sections"] = new JsonArray([.. design.GetProperty("sections").EnumerateArray().Select(b => new JsonObject
            {
                ["kind"] = b.GetProperty("kind").GetString(),
                ["visible"] = b.GetProperty("visible").GetBoolean(),
                ["title"] = b.GetProperty("title").GetString(),
                ["text"] = b.GetProperty("text").GetString(),
            })]),
        };
        change?.Invoke(body);
        return body;
    }

    private static async Task<JsonElement> GetAsync(Session s) => await Json(await s.C.GetAsync(Url));

    private static Task<HttpResponseMessage> PutAsync(Session s, JsonElement current, Action<JsonObject>? change = null)
        => Send(s, HttpMethod.Put, Url, Body(current, change));

    private static MultipartFormDataContent Upload(byte[] content)
    {
        var f = new ByteArrayContent(content);
        f.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        return new MultipartFormDataContent { { f, "dosya", "a.png" } };
    }

    [Fact]
    public async Task Sections_round_trip_in_order_with_defaults_and_version_conflict()
    {
        var admin = await _kit.LoginAsync(await SetupAsync(), Who.Admin);
        var first = await GetAsync(admin);
        var sections = first.GetProperty("sections").EnumerateArray().ToList();
        Assert.Equal(
            ["Welcome", "Announcement", "Fleet", "HowItWorks", "Terms", "About", "Reviews", "Branches", "Blog", "Faq", "Contact"],
            sections.Select(b => b.GetProperty("kind").GetString()));
        Assert.Equal(["Welcome", "About"], sections.Where(b => b.GetProperty("allowsImage").GetBoolean()).Select(b => b.GetProperty("kind").GetString()));
        Assert.Equal((300, 4000), (sections[0].GetProperty("maxText").GetInt32(), sections[1].GetProperty("maxText").GetInt32()));
        Assert.Equal("Filomuz", sections[2].GetProperty("defaultTitle").GetString());

        // Fleet goes last, Blog is hidden, About gets a text.
        var saved = await Json(await PutAsync(admin, first, b =>
        {
            var list = b["sections"]!.AsArray();
            var cars = list[2]!; list.RemoveAt(2); list.Add(cars);
            list.Single(x => (string?)x!["kind"] == "Blog")!["visible"] = false;
            list.Single(x => (string?)x!["kind"] == "About")!["text"] = "1998'den beri <b>buradayız</b>";
        }));
        var after = (await GetAsync(admin)).GetProperty("sections").EnumerateArray().ToList();
        Assert.Equal("Fleet", after[^1].GetProperty("kind").GetString());
        Assert.False(after.Single(b => b.GetProperty("kind").GetString() == "Blog").GetProperty("visible").GetBoolean());
        Assert.Equal("1998'den beri <b>buradayız</b>", after.Single(b => b.GetProperty("kind").GetString() == "About").GetProperty("text").GetString());

        // Stale version 409, no version 400; field errors point at the section's field.
        await Problem(await PutAsync(admin, first), HttpStatusCode.Conflict, "cakisma");
        await Problem(await PutAsync(admin, saved, b => b["surum"] = null), HttpStatusCode.BadRequest, "dogrulama", "surum");
        await Problem(await PutAsync(admin, saved, b => b["sections"]![0]!["title"] = new string('a', 121)), HttpStatusCode.BadRequest, "dogrulama", "sections.Welcome.title");
        await Problem(await PutAsync(admin, saved, b => b["sections"]!.AsArray().RemoveAt(0)), HttpStatusCode.BadRequest, "dogrulama", "sections");
        await Problem(await PutAsync(admin, saved, b => b["sections"] = null), HttpStatusCode.BadRequest, "dogrulama", "sections");
        await Problem(await PutAsync(admin, saved, b => b["sections"]![0]!["kind"] = "0"), HttpStatusCode.BadRequest, "dogrulama", "sections");

        var other = await _kit.LoginAsync(await SetupAsync(), Who.Admin);
        Assert.Equal("Fleet", (await GetAsync(other)).GetProperty("sections")[2].GetProperty("kind").GetString());
    }

    [Fact]
    public async Task First_save_works_without_settings_row()
    {
        var admin = await _kit.LoginAsync(await SetupAsync(settingsRow: false), Who.Admin);
        var first = await GetAsync(admin);
        Assert.Equal(JsonValueKind.Null, first.GetProperty("surum").ValueKind);
        var saved = await Json(await PutAsync(admin, first, b => b["siteTemasi"] = "kadran"));
        Assert.Equal("kadran", saved.GetProperty("siteTemasi").GetString());
        Assert.Equal(JsonValueKind.String, saved.GetProperty("surum").ValueKind);
    }

    [Theory]
    [InlineData(Who.Manager)]
    [InlineData(Who.OperatorA)]
    [InlineData(Who.Accounting)]
    public async Task Only_user_managers_reach_design(Who who)
    {
        var s = await _kit.LoginAsync(await SetupAsync(), who);
        await Problem(await s.C.GetAsync(Url), HttpStatusCode.Forbidden, "yetki_yok");
        await Problem(await Send(s, HttpMethod.Put, Url, new { sections = Array.Empty<object>() }), HttpStatusCode.Forbidden, "yetki_yok");
        await Problem(await Send(s, HttpMethod.Post, Url + "/images/Welcome", Upload(SiteDesignTests.Png(10, 10))), HttpStatusCode.Forbidden, "yetki_yok");
    }

    [Fact]
    public async Task Company_without_website_module_gets_404()
    {
        var admin = await _kit.LoginAsync(await SetupAsync(module: false), Who.Admin);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.C.GetAsync(Url)).StatusCode);
    }

    [Fact]
    public async Task Section_image_is_uploaded_served_replaced_and_removed()
    {
        var e = await SetupAsync();
        var admin = await _kit.LoginAsync(e, Who.Admin);
        var image = Url + "/images/Welcome";
        Assert.Equal(HttpStatusCode.NotFound, (await admin.C.GetAsync(image)).StatusCode);

        var before = await GetAsync(admin);
        var first = (await Json(await Send(admin, HttpMethod.Post, image, Upload(SiteDesignTests.Png(1200, 600))))).GetProperty("imageVersion").GetString();
        Assert.False(string.IsNullOrEmpty(first));
        using (var r = await admin.C.GetAsync(image))
        {
            Assert.Equal((HttpStatusCode.OK, "image/jpeg"), (r.StatusCode, r.Content.Headers.ContentType?.MediaType));
            Assert.Null(r.Content.Headers.ContentDisposition); // shown inline, not a download
        }
        using (var anonymous = await fx.Web.Client().GetAsync(image))
        {
            Assert.Null(anonymous.Headers.Location); // no redirect that could carry this address as a return target
            await Problem(anonymous, HttpStatusCode.Unauthorized, "oturum_yok");
        }
        // The image leaves the design version alone: an open form can still be saved and the image stays.
        var saved = await Json(await PutAsync(admin, before));
        Assert.Equal(first, saved.GetProperty("sections")[0].GetProperty("imageVersion").GetString());

        await Problem(await Send(admin, HttpMethod.Post, image, Upload("<script>"u8.ToArray())), HttpStatusCode.BadRequest, "dogrulama", "dosya");
        await Problem(await Send(admin, HttpMethod.Post, Url + "/images/Blog", Upload(SiteDesignTests.Png(10, 10))), HttpStatusCode.BadRequest, "dogrulama", "dosya");
        await Problem(await Send(admin, HttpMethod.Post, Url + "/images/Unknown", Upload(SiteDesignTests.Png(10, 10))), HttpStatusCode.BadRequest, "dogrulama", "dosya");

        var other = await _kit.LoginAsync(await SetupAsync(), Who.Admin);
        Assert.Equal(HttpStatusCode.NotFound, (await other.C.GetAsync(image)).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await Send(admin, HttpMethod.Delete, image)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.C.GetAsync(image)).StatusCode);
    }

    // The palette catalogue comes with the GET; expected keys and colours are written by hand. Empty means null (the default).
    [Fact]
    public async Task Theme_palette_and_color_round_trip_with_catalog()
    {
        var admin = await _kit.LoginAsync(await SetupAsync(), Who.Admin);
        var first = await GetAsync(admin);
        var catalog = first.GetProperty("sitePaletSecenekleri").EnumerateArray()
            .ToDictionary(t => t.GetProperty("tema").GetString()!,
                t => t.GetProperty("paletler").EnumerateArray().Select(p => p.GetProperty("anahtar").GetString()).ToList());
        Assert.Equal(["ufuk", "tabela", "kadran", "otopark"], catalog.Keys);
        Assert.Equal(["ege", "gunbatimi", "karadeniz", "kapadokya"], catalog["ufuk"]);
        Assert.Equal(["otoyol", "devlet", "havalimani", "sehirici"], catalog["tabela"]);
        Assert.Equal(["sari", "kirmizi", "kobalt", "beyaz"], catalog["kadran"]);
        Assert.Equal(["mor", "mavi", "yesil", "pembe"], catalog["otopark"]);
        // The colours of a card belong to the theme's design (a structural test compares them with the site's palettes).
        var card = first.GetProperty("sitePaletSecenekleri")[0].GetProperty("paletler")[0];
        foreach (var chip in new[] { "zemin", "murekkep", "ana", "geceZemin" })
            Assert.Matches("^#[0-9a-f]{6}$", card.GetProperty(chip).GetString());

        await Json(await PutAsync(admin, first, b => { b["siteTemasi"] = "Tabela"; b["sitePaleti"] = " Havalimani "; b["siteVurguRengi"] = "#C0392B"; }));
        var saved = await GetAsync(admin);
        Assert.Equal(("tabela", "havalimani", "#c0392b"), (saved.GetProperty("siteTemasi").GetString(),
            saved.GetProperty("sitePaleti").GetString(), saved.GetProperty("siteVurguRengi").GetString()));

        // A full PUT of the settings leaves the design alone (the fields moved away from there).
        var settings = await Json(await admin.C.GetAsync(V1 + "/ayarlar"));
        Assert.False(settings.TryGetProperty("siteTemasi", out _));
        await Json(await Send(admin, HttpMethod.Put, V1 + "/ayarlar", new { firmaMarka = "Kıyı", surum = settings.GetProperty("surum").GetString() }));
        saved = await GetAsync(admin);
        Assert.Equal("tabela", saved.GetProperty("siteTemasi").GetString());

        saved = await Json(await PutAsync(admin, saved, b => { b["siteTemasi"] = ""; b["sitePaleti"] = ""; b["siteVurguRengi"] = ""; }));
        foreach (var field in new[] { "siteTemasi", "sitePaleti", "siteVurguRengi" })
            Assert.Equal(JsonValueKind.Null, saved.GetProperty(field).ValueKind);
    }

    // Invalid theme, palette or colour: 400 on its OWN field only; the message lists the valid values but not the legacy
    // keys, and nothing is stored. A legacy theme key (vitrin = kadran) also counts as its new key for palette ownership.
    [Fact]
    public async Task Invalid_theme_palette_and_color_are_bound_to_their_field()
    {
        var admin = await _kit.LoginAsync(await SetupAsync(), Who.Admin);
        var first = await GetAsync(admin);

        async Task<string> Rejected(string field, string? theme, string? palette = null, string? color = null)
        {
            var p = await Problem(await PutAsync(admin, first, b => { b["siteTemasi"] = theme; b["sitePaleti"] = palette; b["siteVurguRengi"] = color; }),
                HttpStatusCode.BadRequest, "dogrulama", field);
            Assert.Equal([field], p.GetProperty("errors").EnumerateObject().Select(x => x.Name).ToList());
            return p.GetProperty("errors").GetProperty(field).ToString();
        }

        foreach (var bad in new[] { " KONTUAR2 ", "tarife;}", new string('v', 21) }) await Rejected("siteTemasi", bad);
        var text = await Rejected("siteTemasi", "mavi");
        foreach (var key in new[] { "ufuk", "tabela", "kadran", "otopark" }) Assert.Contains(key, text);
        foreach (var legacy in new[] { "kiyas", "paket", "tarife", "kontuar", "pazar", "vitrin", "rota" }) Assert.DoesNotContain(legacy, text);

        foreach (var (theme, bad) in new (string?, string)[]
                 {
                     ("kadran", "ege"), (null, "mavi"), ("tabela", "olmayan"), ("vitrin", "havalimani"), ("ufuk", "ege;}"),
                     ("ufuk", "e ge"), ("ufuk", new string('a', 31)), ("ufuk", "ege</style>"),
                 })
            await Rejected("sitePaleti", theme, bad);
        text = await Rejected("sitePaleti", "tabela", "ege");
        foreach (var key in new[] { "otoyol", "devlet", "havalimani", "sehirici" }) Assert.Contains(key, text);

        foreach (var bad in new[] { "kirmizi", "#12345", "red;}" }) await Rejected("siteVurguRengi", null, null, bad);

        var now = await GetAsync(admin);
        Assert.Equal(first.GetProperty("surum").GetString(), now.GetProperty("surum").GetString());
    }

    // A PUT with a legacy key is NOT rejected; it is stored as the new key (SiteThemeKeys.Normalize is the only source).
    [Fact]
    public async Task Legacy_site_theme_key_is_accepted_and_stored_as_new_key()
    {
        var admin = await _kit.LoginAsync(await SetupAsync(), Who.Admin);
        var current = await GetAsync(admin);
        foreach (var (legacy, expected) in new[]
                 {
                     ("anahtar", "ufuk"), (" Kontuar ", "tabela"), ("PAZAR", "ufuk"), ("kiyas", "tabela"), ("Vitrin", "kadran"), ("paket", "kadran"),
                 })
        {
            await Json(await PutAsync(admin, current, b => b["siteTemasi"] = legacy));
            current = await GetAsync(admin);
            Assert.Equal(expected, current.GetProperty("siteTemasi").GetString());
        }
    }
}
