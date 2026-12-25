using System.Globalization;
using System.Net;
using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using RentACar.Application.Branches;
using RentACar.Application.SiteContent;
using RentACar.Application.SiteDesign;
using RentACar.Application.Vehicles;
using RentACar.Application.WebSite;
using RentACar.Domain.Entities;
using RentACar.Domain.Enums;
using RentACar.Infrastructure.Persistence;
using RentACar.IntegrationTests.Infrastructure;
using RentACar.PublicSite.Components.Themes;
using SkiaSharp;

namespace RentACar.IntegrationTests;

/// <summary>What a customer trips over between the search and the sent request. Expected values are worked out by hand
/// (1.500 a day), never taken from the site's own code.</summary>
[Collection("postgres")]
public sealed class PublicSiteVisitorFlowTests(PostgresFixture fx)
{
    private static readonly TimeZoneInfo IstanbulZone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Istanbul");

    private static DateOnly Day(int offset)
        => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, IstanbulZone).DateTime).AddDays(offset);

    private static string Iso(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>First <paramref name="day"/> at least a week from now.</summary>
    private static DateOnly Next(DayOfWeek day) => Enumerable.Range(7, 7).Select(Day).First(d => d.DayOfWeek == day);

    private async Task<Guid> SeedTenantAsync()
    {
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(fx.OwnerConnectionString).Options,
            NullTenantContext.Instance, NullCurrentUser.Instance);
        var t = new Tenant { Code = "vf" + Guid.NewGuid().ToString("N")[..10], Name = "Visitor", IsActive = true };
        db.Tenants.Add(t);
        await db.SaveChangesAsync();
        return t.Id;
    }

    private static byte[] Picture(int width, int height)
    {
        using var bmp = new SKBitmap(width, height);
        using (var c = new SKCanvas(bmp)) c.Clear(SKColors.SteelBlue);
        using var img = SKImage.FromBitmap(bmp);
        using var data = img.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    /// <summary>One published car, 1.500 a day with VAT.</summary>
    private static async Task<string> SeedCarAsync(TestHost host, Guid tenant, string model = "Egea", string? branch = null)
    {
        using var s = host.ScopeFor(tenant);
        var id = await s.ServiceProvider.GetRequiredService<VehicleService>().CreateAsync(new VehicleInput
        {
            Plaka = "35VF" + Guid.NewGuid().ToString("N")[..4].ToUpperInvariant(), Marka = "Fiat", Tip = model, Sube = branch,
            Vites = Transmission.Manuel, Yakit = FuelType.Dizel, ModelYili = 2023, Durum = VehicleStatus.Musait, GrupBilincliBos = true,
        });
        await s.ServiceProvider.GetRequiredService<VehiclePhotoService>().AddAsync(id, Picture(1600, 1200));
        var listings = s.ServiceProvider.GetRequiredService<WebListingService>();
        var listing = await listings.StepOneSignatureAsync([(await listings.PoolAsync()).Single(k => k.Araclar.Any(v => v.Id == id)).Imza]);
        await listings.StepTwoAsync(listing, 1500m, null, null, true);
        await listings.StepThreeAsync(listing, [new OzellikSatiri("Marka", "Fiat")]);
        return (await listings.GetAsync(listing))!.Ilan.Slug;
    }

    private static async Task SeedBranchAsync(TestHost host, Guid tenant, string code, string name, string? hours = null)
    {
        using var s = host.ScopeFor(tenant);
        await s.ServiceProvider.GetRequiredService<BranchService>().CreateAsync(new BranchInput { Kod = code, Ad = name, CalismaSaatleri = hours, Aktif = true });
    }

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, params (string Key, string Value)[] fields)
    {
        var page = await client.GetStringAsync("/rezervasyon-talebi");
        var token = Regex.Match(Regex.Match(page, "<input[^>]*__RequestVerificationToken[^>]*>").Value, "value=\"([^\"]+)\"").Groups[1].Value;
        return await client.PostAsync("/rezervasyon-talebi/gonder", new FormUrlEncodedContent(
            [new("__RequestVerificationToken", WebUtility.HtmlDecode(token)), .. fields.Select(f => new KeyValuePair<string, string>(f.Key, f.Value))]));
    }

    [Fact]
    public async Task Refused_request_keeps_what_was_typed_and_shows_it_to_nobody_else()
    {
        var (tenant, other) = (await SeedTenantAsync(), await SeedTenantAsync());
        using var factory = new PublicSiteFactory(fx, tenant);
        var client = factory.Client();
        using var r = await SendAsync(client, ("adSoyad", "Ayşe \"A\" Yılmaz"), ("telefon", "0541 678 90 12"), ("email", "ayse@example.com"),
            ("not", "Uçak 14:20 <iner>"), ("bas", Iso(Day(12))), ("bit", Iso(Day(10))));
        var back = r.Headers.Location!.OriginalString;
        Assert.StartsWith("/rezervasyon-talebi?hata=tarih_sirasi", back);
        Assert.DoesNotContain("0541", Uri.UnescapeDataString(back)); // personal data never travels in the address
        Assert.DoesNotContain("Ay", Uri.UnescapeDataString(back));

        var html = await client.GetStringAsync(back);
        foreach (var typed in new[] { "Ayşe \"A\" Yılmaz", "0541 678 90 12", "ayse@example.com", "Uçak 14:20 <iner>" })
            Assert.Contains(typed, WebUtility.HtmlDecode(html));
        Assert.DoesNotContain("<iner>", html); // printed as text

        Assert.DoesNotContain("0541", await factory.Client().GetStringAsync(back));           // another browser
        Assert.DoesNotContain("0541", await client.GetStringAsync("/rezervasyon-talebi")); // without the refusal
        var key = Assert.Single(r.Headers.GetValues("Set-Cookie"), c => c.StartsWith("talep-taslak=", StringComparison.Ordinal));
        Assert.Contains("httponly", key, StringComparison.OrdinalIgnoreCase);
        using var foreign = new PublicSiteFactory(fx, other);
        using var ask = new HttpRequestMessage(HttpMethod.Get, back);
        ask.Headers.Add("Cookie", key.Split(';')[0]);
        Assert.DoesNotContain("0541", await (await foreign.Client().SendAsync(ask)).Content.ReadAsStringAsync());
    }

    /// <summary>3 days at 1.500 = 4.500.</summary>
    [Fact]
    public async Task Page_after_sending_repeats_the_car_the_days_and_the_total()
    {
        var tenant = await SeedTenantAsync();
        using var host = new TestHost(fx.AppConnectionString);
        var slug = await SeedCarAsync(host, tenant);
        using var factory = new PublicSiteFactory(fx, tenant);
        var client = factory.Client();
        using var r = await SendAsync(client, ("adSoyad", "Ayşe Yılmaz"), ("telefon", "0541 678 90 12"), ("ilan", slug),
            ("bas", Iso(Day(10))), ("bit", Iso(Day(13))), ("basSaat", "10:00"), ("bitSaat", "10:00"));
        var next = r.Headers.Location!.OriginalString;
        Assert.StartsWith("/talep-alindi?", next);
        Assert.DoesNotContain("0541", next);
        var html = WebUtility.HtmlDecode(await client.GetStringAsync(next));
        Assert.Contains("Talebiniz alındı", html);
        Assert.Contains("₺4.500", html);
        Assert.Contains("3 gün toplam", html);
    }

    /// <summary>10:00 to 14:00 three days later: 3 days and 4 hours are charged as 4 days (3 hours or more count).</summary>
    [Theory]
    [InlineData("10:00", "3 gün", false)]
    [InlineData("14:00", "4 gün", true)]
    public async Task Search_answer_says_why_a_day_was_added(string returnTime, string days, bool explained)
    {
        var tenant = await SeedTenantAsync();
        using var host = new TestHost(fx.AppConnectionString);
        await SeedCarAsync(host, tenant);
        using var factory = new PublicSiteFactory(fx, tenant);
        var html = WebUtility.HtmlDecode(await factory.Client().GetStringAsync(
            $"/musaitlik?bas={Iso(Day(10))}&bit={Iso(Day(13))}&basSaat=10:00&bitSaat={returnTime}"));
        Assert.Contains(days, html);
        Assert.Equal(explained, html.Contains("bir gün eklendi", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Branch_without_a_free_car_points_to_the_other_branches()
    {
        var tenant = await SeedTenantAsync();
        using var host = new TestHost(fx.AppConnectionString);
        await SeedBranchAsync(host, tenant, "ALS", "Alsancak");
        await SeedBranchAsync(host, tenant, "BOR", "Bornova");
        await SeedCarAsync(host, tenant, branch: "Alsancak");
        using var factory = new PublicSiteFactory(fx, tenant);
        var stay = $"bas={Iso(Day(10))}&bit={Iso(Day(13))}";
        var html = WebUtility.HtmlDecode(await factory.Client().GetStringAsync($"/musaitlik?{stay}&sube=Bornova"));
        Assert.Contains("Bornova şubesinde bu tarihlerde müsait araç yok", html);
        Assert.Contains("diğer şubelerimizde 1 araç müsait", html);
        Assert.Contains($"href=\"/musaitlik?{stay}\"", html);
    }

    /// <summary>Hours are entered as "Hafta içi 09:00-18:00".</summary>
    [Theory]
    [InlineData(DayOfWeek.Saturday, "10:00", true)]
    [InlineData(DayOfWeek.Tuesday, "03:30", true)]
    [InlineData(DayOfWeek.Tuesday, "18:00", false)]
    [InlineData(DayOfWeek.Tuesday, "09:00", false)]
    public async Task Search_and_form_warn_when_the_office_is_closed_at_the_chosen_time(DayOfWeek day, string time, bool warned)
    {
        var tenant = await SeedTenantAsync();
        using var host = new TestHost(fx.AppConnectionString);
        await SeedBranchAsync(host, tenant, "BOR", "Bornova", "Hafta içi 09:00-18:00");
        var slug = await SeedCarAsync(host, tenant, branch: "Bornova");
        using var factory = new PublicSiteFactory(fx, tenant);
        var start = Next(day);
        var stay = $"bas={Iso(start)}&bit={Iso(start.AddDays(7))}&basSaat={time}&bitSaat={time}&sube=Bornova";
        foreach (var path in new[] { $"/musaitlik?{stay}", $"/rezervasyon-talebi?ilan={slug}&{stay}" })
            Assert.Equal(warned, WebUtility.HtmlDecode(await factory.Client().GetStringAsync(path)).Contains("Bornova kapalı", StringComparison.Ordinal));
    }

    /// <summary>Unknown or round-the-clock hours never produce a warning.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData("7/24")]
    [InlineData("Randevu ile")]
    [InlineData("Her gün 20:00-04:00")] // open past midnight: 03:30 is inside
    public void Unknown_hours_do_not_warn(string? hours)
    {
        var at = new DateTimeOffset(Next(DayOfWeek.Tuesday).ToDateTime(new TimeOnly(3, 30)), TimeSpan.FromHours(3));
        Assert.Null(BranchOffices.ClosedNotice([new Branch { Ad = "Bornova", CalismaSaatleri = hours }], "Bornova", (at, at.AddDays(1), true)));
    }

    [Fact]
    public async Task Hidden_section_leaves_the_top_menu_but_its_page_stays_reachable()
    {
        var tenant = await SeedTenantAsync();
        using var host = new TestHost(fx.AppConnectionString);
        using (var s = host.ScopeFor(tenant))
        {
            await s.ServiceProvider.GetRequiredService<SiteContentService>().SaveFaqAsync(new SssInput(null, "Depozito var mı?", "Evet.", 1, true));
        }
        using var factory = new PublicSiteFactory(fx, tenant);
        var client = factory.Client();
        string Header(string html) => Regex.Match(html, "data-slot=\"header\".*?<main", RegexOptions.Singleline).Value;
        Assert.Contains("/sss", Header(await client.GetStringAsync("/")));

        using (var s = host.ScopeFor(tenant))
        {
            var svc = s.ServiceProvider.GetRequiredService<SiteDesignService>();
            var design = await svc.GetAsync();
            await svc.SaveAsync(design with { Sections = [.. design.Sections.Select(x => x.Kind == SiteSectionKind.Faq ? x with { Visible = false } : x)] },
                await svc.VersionAsync());
        }
        var home = await client.GetStringAsync("/");
        Assert.DoesNotContain("/sss", Header(home));
        Assert.Contains("href=\"/sss\"", home); // footer
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/sss")).StatusCode);
    }

    /// <summary>1600x1200 upload: the site serves at most 1000x750, also under the old address, and stores it for photos
    /// uploaded before the medium size existed.</summary>
    [Fact]
    public async Task Site_never_serves_the_uploaded_photo_itself()
    {
        var tenant = await SeedTenantAsync();
        using var host = new TestHost(fx.AppConnectionString);
        await SeedCarAsync(host, tenant);
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(fx.OwnerConnectionString).Options,
            new FixedTenant(tenant), NullCurrentUser.Instance);
        await db.Database.OpenConnectionAsync();
        await db.Database.ExecuteSqlAsync($"SELECT set_config('app.tenant_id', {tenant.ToString()}, false)");
        var photo = await db.VehiclePhotos.AsNoTracking().SingleAsync();
        Assert.NotNull(photo.MediumBytes); // made while uploading
        await db.VehiclePhotos.ExecuteUpdateAsync(s => s.SetProperty(p => p.MediumBytes, (byte[]?)null));

        using var factory = new PublicSiteFactory(fx, tenant);
        foreach (var path in new[] { $"/foto/{photo.Id}", $"/foto/{photo.Id}/medium" })
        {
            using var r = await factory.Client().GetAsync(path);
            Assert.Equal("image/jpeg", r.Content.Headers.ContentType?.MediaType);
            using var bmp = SKBitmap.Decode(await r.Content.ReadAsByteArrayAsync());
            Assert.Equal((1000, 750), (bmp.Width, bmp.Height));
        }
        Assert.NotNull((await db.VehiclePhotos.AsNoTracking().SingleAsync()).MediumBytes);
        using var foreign = new PublicSiteFactory(fx, await SeedTenantAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await foreign.Client().GetAsync($"/foto/{photo.Id}/medium")).StatusCode);
    }

    /// <summary>One photo query per page, whatever the number of cars.</summary>
    [Fact]
    public async Task Photo_queries_do_not_grow_with_the_fleet()
    {
        var tenant = await SeedTenantAsync();
        using var host = new TestHost(fx.AppConnectionString);
        var slug = await SeedCarAsync(host, tenant);
        foreach (var model in new[] { "Doblo", "Panda", "Tipo" }) await SeedCarAsync(host, tenant, model);
        var calls = new List<string>();
        using var factory = new PublicSiteFactory(fx, tenant, configureServices: s =>
        {
            var real = s.Last(d => d.ServiceType == typeof(IVehiclePhotoRepository)).ImplementationType!;
            s.Replace(ServiceDescriptor.Scoped(sp => Recorder.Wrap((IVehiclePhotoRepository)ActivatorUtilities.CreateInstance(sp, real), calls)));
        });
        foreach (var path in new[] { "/", $"/musaitlik?bas={Iso(Day(10))}&bit={Iso(Day(13))}", $"/araclar/{slug}" })
        {
            calls.Clear();
            Assert.Contains("Panda", await factory.Client().GetStringAsync(path));
            Assert.Equal([nameof(IVehiclePhotoRepository.ListIdsByVehicleAsync)], calls);
        }
    }

    private sealed record FixedTenant(Guid Id) : RentACar.Domain.Common.ITenantContext { public Guid? TenantId => Id; }

    /// <summary>Records which repository methods a page calls.</summary>
    public class Recorder : DispatchProxy
    {
        private IVehiclePhotoRepository _inner = null!;
        private List<string> _calls = null!;

        public static IVehiclePhotoRepository Wrap(IVehiclePhotoRepository inner, List<string> calls)
        {
            var proxy = Create<IVehiclePhotoRepository, Recorder>();
            ((Recorder)(object)proxy)._inner = inner;
            ((Recorder)(object)proxy)._calls = calls;
            return proxy;
        }

        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            _calls.Add(method!.Name);
            return method.Invoke(_inner, args);
        }
    }
}
