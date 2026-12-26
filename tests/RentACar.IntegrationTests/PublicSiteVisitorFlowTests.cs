using System.Globalization;
using System.Net;
using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using RentACar.Application.Bookings;
using RentACar.Application.Branches;
using RentACar.Application.Customers;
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
    private static async Task<string> SeedCarAsync(TestHost host, Guid tenant, string model = "Egea", string? branch = null,
        decimal? week = null, decimal? month = null)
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
        await listings.StepTwoAsync(listing, 1500m, week, month, true);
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

        using var host = new TestHost(fx.AppConnectionString);
        using var sent = await SendAsync(client, ("adSoyad", "Ayşe Yılmaz"), ("telefon", "0541 678 90 12"),
            ("ilan", await SeedCarAsync(host, tenant)), ("bas", Iso(Day(10))), ("bit", Iso(Day(12))));
        Assert.StartsWith("/talep-alindi", sent.Headers.Location!.OriginalString);
        Assert.DoesNotContain("0541", await client.GetStringAsync(back)); // forgotten once a request was accepted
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

    /// <summary>An old shared link must not promise free cars for days that are over.</summary>
    [Fact]
    public async Task Search_for_past_days_says_so_instead_of_listing_free_cars()
    {
        var tenant = await SeedTenantAsync();
        using var host = new TestHost(fx.AppConnectionString);
        var slug = await SeedCarAsync(host, tenant);
        using var factory = new PublicSiteFactory(fx, tenant);
        var client = factory.Client();
        var stay = $"bas={Iso(Day(-10))}&bit={Iso(Day(-7))}&basSaat=10:00&bitSaat=10:00";
        var html = WebUtility.HtmlDecode(await client.GetStringAsync($"/musaitlik?{stay}"));
        Assert.Contains("Alış zamanı geçmiş olamaz", html);
        Assert.DoesNotContain("araç müsait", html);
        Assert.Contains($"/araclar/{slug}", html); // the fleet stays on the page
        Assert.DoesNotContain("₺4.500", WebUtility.HtmlDecode(await client.GetStringAsync($"/araclar/{slug}?{stay}")));
    }

    [Fact]
    public async Task Search_with_every_car_taken_advises_other_dates()
    {
        var tenant = await SeedTenantAsync();
        using var host = new TestHost(fx.AppConnectionString);
        await SeedCarAsync(host, tenant);
        using (var s = host.ScopeFor(tenant))
        {
            var sp = s.ServiceProvider;
            var customer = await sp.GetRequiredService<CustomerService>().CreateAsync(new CustomerInput { Tip = CustomerType.Bireysel, Ad = "Ada", Soyad = "M" });
            var car = (await sp.GetRequiredService<VehicleService>().ListAsync()).Single().Id;
            await sp.GetRequiredService<ReservationService>().CreateAsync(new BookingInput
            {
                MusteriId = customer, VehicleId = car, GunlukUcret = 1500m,
                BasTar = DateTimeOffset.UtcNow.AddDays(9), BitTar = DateTimeOffset.UtcNow.AddDays(15),
            });
        }
        using var factory = new PublicSiteFactory(fx, tenant);
        var html = WebUtility.HtmlDecode(await factory.Client().GetStringAsync($"/musaitlik?bas={Iso(Day(11))}&bit={Iso(Day(13))}"));
        Assert.Contains("Bu tarihlerde müsait araç yok", html);
        Assert.DoesNotContain("Şu anda sitede yayınlanmış araç yok", html);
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

    /// <summary>Several ranges, unreadable parts and nights that run into a closed day.</summary>
    [Theory]
    [InlineData("Hafta içi 09:00-12:30, 13:30-18:00", DayOfWeek.Tuesday, 15, false)]
    [InlineData("Hafta içi 09:00-12:30, Hafta içi 13:30-18:00", DayOfWeek.Tuesday, 13, true)]
    [InlineData("Hafta içi 09:00-18:00, Cumartesi ve Pazar 10:00-16:00", DayOfWeek.Saturday, 12, false)] // "ve" is not understood
    [InlineData("Cumartesi 18:00-02:00, Pazar kapalı", DayOfWeek.Sunday, 1, false)]
    [InlineData("Cumartesi 18:00-02:00, Pazar kapalı", DayOfWeek.Sunday, 3, true)]
    [InlineData("09:00-18:00, Pazar kapalı", DayOfWeek.Sunday, 12, true)]
    [InlineData("Her gün 08:00-24:00", DayOfWeek.Friday, 23, false)]
    public void Closed_only_when_the_hours_say_so(string hours, DayOfWeek day, int hour, bool warned)
    {
        var at = new DateTimeOffset(Next(day).ToDateTime(new TimeOnly(hour, 0)), TimeSpan.FromHours(3));
        Assert.Equal(warned, BranchOffices.ClosedNotice([new Branch { Ad = "Bornova", CalismaSaatleri = hours }], "Bornova", (at, at.AddDays(7), true)) is not null);
    }

    /// <summary>1.500 a day, 9.000 a week, 25.000 a month. Seven days cost 7 x 1.500 = 10.500: the weekly price starts at the
    /// eighth day (9.000 / 7 = 1.285,71) and the monthly one at the thirtieth (25.000 / 30 = 833,33).</summary>
    [Fact]
    public async Task Price_rows_and_total_of_a_stay_do_not_contradict_each_other()
    {
        var tenant = await SeedTenantAsync();
        using var host = new TestHost(fx.AppConnectionString);
        var slug = await SeedCarAsync(host, tenant, week: 9000m, month: 25000m);
        using var factory = new PublicSiteFactory(fx, tenant);
        var html = WebUtility.HtmlDecode(await factory.Client().GetStringAsync($"/araclar/{slug}?bas={Iso(Day(10))}&bit={Iso(Day(17))}"));
        Assert.Contains("₺10.500", html);
        Assert.Matches(@"(?s)₺1\.500.*?8–29 gün, günlük.*?₺1\.285,71.*?30 gün ve üzeri, günlük.*?₺833,33", html);
        Assert.DoesNotContain("₺9.000", html);
    }

    /// <summary>The first day of the calendar has no Istanbul time in a DateTimeOffset.</summary>
    [Fact]
    public async Task Impossible_dates_are_ignored_instead_of_breaking_the_page()
    {
        var tenant = await SeedTenantAsync();
        using var host = new TestHost(fx.AppConnectionString);
        var slug = await SeedCarAsync(host, tenant);
        using var factory = new PublicSiteFactory(fx, tenant);
        var client = factory.Client();
        const string stay = "bas=0001-01-01&bit=2026-12-30&basSaat=01:00&bitSaat=10:00";
        foreach (var path in new[] { $"/araclar/{slug}?{stay}", $"/musaitlik?{stay}", $"/rezervasyon-talebi?ilan={slug}&{stay}", $"/talep-alindi?ilan={slug}&{stay}" })
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(path)).StatusCode);
        using var r = await SendAsync(client, ("adSoyad", "Ayşe Yılmaz"), ("telefon", "0541 678 90 12"), ("ilan", slug),
            ("bas", "0001-01-01"), ("bit", "2026-12-30"), ("basSaat", "01:00"), ("bitSaat", "10:00"));
        Assert.StartsWith("/rezervasyon-talebi?hata=", r.Headers.Location!.OriginalString);
    }

    /// <summary>Unsaved texts: visible only with the draft's id, for an hour, on this company's site.</summary>
    [Fact]
    public async Task Preview_shows_unsaved_texts_and_the_live_site_stays_as_it_is()
    {
        var tenant = await SeedTenantAsync();
        using var host = new TestHost(fx.AppConnectionString);
        await SeedCarAsync(host, tenant);
        Guid draft;
        using (var s = host.ScopeFor(tenant))
        {
            var svc = s.ServiceProvider.GetRequiredService<SiteDesignService>();
            var design = await svc.GetAsync();
            await svc.SaveDraftAsync(design); // a second draft replaces it
            draft = await svc.SaveDraftAsync(design with
            {
                Sections = [.. design.Sections.Select(x => x.Kind switch
                {
                    SiteSectionKind.Welcome => x with { Title = "Taslak başlık" },
                    SiteSectionKind.Fleet => x with { Visible = false },
                    _ => x,
                })],
            });
            Assert.Null(await svc.VersionAsync()); // nothing was saved
            await Assert.ThrowsAsync<RentACar.Application.Common.ValidationException>(() => svc.SaveDraftAsync(design with { Theme = "mavi" }));
        }
        using (var s = host.ScopeFor(tenant, role: UserRole.Operator))
            await Assert.ThrowsAsync<RentACar.Application.Common.NoPermissionException>(
                () => s.ServiceProvider.GetRequiredService<SiteDesignService>().SaveDraftAsync(new SiteDesign(null, null, null, [])));

        using var factory = new PublicSiteFactory(fx, tenant);
        var client = factory.Client();
        using var preview = await client.GetAsync($"/?taslak={draft}");
        var html = WebUtility.HtmlDecode(await preview.Content.ReadAsStringAsync());
        Assert.Contains("Taslak başlık", html);
        Assert.DoesNotContain("id=\"fleet\"", html);
        Assert.Contains("noindex", preview.Headers.GetValues("X-Robots-Tag").Single());

        var live = WebUtility.HtmlDecode(await client.GetStringAsync("/"));
        Assert.DoesNotContain("Taslak başlık", live);
        Assert.Contains("id=\"fleet\"", live);

        using var foreign = new PublicSiteFactory(fx, await SeedTenantAsync());
        Assert.DoesNotContain("Taslak başlık", WebUtility.HtmlDecode(await foreign.Client().GetStringAsync($"/?taslak={draft}")));

        await using var db = await OwnerDbAsync(tenant);
        Assert.Equal(draft, (await db.SiteDesignDrafts.AsNoTracking().SingleAsync()).Id);
        await db.SiteDesignDrafts.ExecuteUpdateAsync(x => x.SetProperty(d => d.CreatedAtUtc, DateTimeOffset.UtcNow.AddMinutes(-61)));
        Assert.DoesNotContain("Taslak başlık", WebUtility.HtmlDecode(await client.GetStringAsync($"/?taslak={draft}")));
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
        await using var db = await OwnerDbAsync(tenant);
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

        // A file that cannot be resized is not shown at all; before, the upload itself went out.
        await db.VehiclePhotos.ExecuteUpdateAsync(s => s.SetProperty(p => p.MediumBytes, (byte[]?)null)
            .SetProperty(p => p.ThumbBytes, (byte[]?)null).SetProperty(p => p.Bytes, new byte[] { 1, 2, 3 }));
        foreach (var path in new[] { $"/foto/{photo.Id}", $"/foto/{photo.Id}/medium", $"/foto/{photo.Id}/thumb" })
            Assert.Equal(HttpStatusCode.NotFound, (await factory.Client().GetAsync(path)).StatusCode);
    }

    private async Task<AppDbContext> OwnerDbAsync(Guid tenant)
    {
        var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(fx.OwnerConnectionString).Options,
            new FixedTenant(tenant), NullCurrentUser.Instance);
        await db.Database.OpenConnectionAsync();
        await db.Database.ExecuteSqlAsync($"SELECT set_config('app.tenant_id', {tenant.ToString()}, false)");
        return db;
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
