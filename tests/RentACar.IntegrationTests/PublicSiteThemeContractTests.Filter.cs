using System.Net;
using Microsoft.Extensions.DependencyInjection;
using RentACar.Application.Fleet;
using RentACar.Application.Vehicles;
using RentACar.Application.WebSite;
using RentACar.Domain.Enums;
using RentACar.IntegrationTests.Infrastructure;
using RentACar.PublicSite.Components.Themes;

namespace RentACar.IntegrationTests;

/// <summary>
/// Filter of the availability page: a GET form without script (transmission, fuel, seats, class). The page filters, every
/// theme prints the form. Expected values come from the listings set up by hand.
/// </summary>
public sealed partial class PublicSiteThemeContractTests
{
    private static ListingCard Car(string slug, decimal daily, params (string Label, string Value)[] features)
        => new(slug, slug, null, null, daily, true, [], 1, null, null, "/t")
        {
            AllFeatures = [.. features.Select(f => new FeatureItem(f.Label, f.Value))],
        };

    private static Dictionary<string, string[]> Pick(params (string Key, string[] Values)[] picks)
    {
        var d = FleetFilter.Dimensions.ToDictionary(x => x.Key, _ => Array.Empty<string>());
        foreach (var (k, v) in picks) d[k] = v;
        return d;
    }

    [Fact]
    public void Suzgec_boyutlari_veriden_ve_secim_boyut_icinde_veya_boyutlar_arasinda_ve()
    {
        var egea = Car("egea", 1650m, ("Vites", "Manuel"), ("Yakıt", "Dizel"), ("Koltuk", "5 kişilik"));
        var clio = Car("clio", 1750m, ("VİTES", "Otomatik"), ("Yakıt", "Benzin"), ("Koltuk", "5 kişilik"));
        var tucson = Car("tucson", 3450m, ("Vites", "otomatik"), ("Yakıt Tipi", "Benzin"), ("Koltuk", "7 kişilik"), ("Renk", "Gri"));
        var all = new[] { egea, clio, tucson };

        // Boyutlar: vites (Manuel 1, Otomatik 2 — büyük/küçük harf aynı değer), yakıt (Benzin 2, Dizel 1),
        // koltuk (5 kişilik 2, 7 kişilik 1). Sınıf yok (veri yok); renk süzgeç boyutu değil.
        var facets = FleetFilter.Facets(all, Pick());
        Assert.Equal(["vites", "yakit", "koltuk"], facets.Select(f => f.Key));
        Assert.Equal([("Manuel", 1), ("Otomatik", 2)], facets[0].Options.Select(o => (o.Value, o.Count)));
        Assert.Equal([("Benzin", 2), ("Dizel", 1)], facets[1].Options.Select(o => (o.Value, o.Count)));
        Assert.Equal(["5 kişilik", "7 kişilik"], facets[2].Options.Select(o => o.Value));

        // Tek değerli boyut sunulmaz.
        Assert.Empty(FleetFilter.Facets([egea, Car("x", 1m, ("Vites", "Manuel"))], Pick()));

        bool Match(ListingCard c, params (string, string[])[] p) => FleetFilter.Matches(c, FleetFilter.Effective(all, Pick(p)));
        Assert.Equal(["clio", "tucson"], all.Where(c => Match(c, ("vites", ["OTOMATİK"]))).Select(c => c.Slug));
        Assert.Equal(["egea", "clio", "tucson"], all.Where(c => Match(c, ("vites", ["Manuel", "Otomatik"]))).Select(c => c.Slug));
        Assert.Equal(["tucson"], all.Where(c => Match(c, ("vites", ["Otomatik"]), ("koltuk", ["7 kişilik"]))).Select(c => c.Slug));
        // Tanınmayan değer yok sayılır (elle yazılmış adres listeyi boşaltmaz).
        Assert.Equal(3, all.Count(c => Match(c, ("vites", ["Yarı otomatik"]))));

        Assert.Equal("Manuel, Dizel, 5 kişilik", FleetFilter.SpecLine(egea));
        Assert.Null(FleetFilter.SpecLine(Car("y", 1m, ("Renk", "Mavi"))));
        Assert.Equal("/musaitlik?bas=2026-01-02&sube=Lara%20Ofis",
            new FleetFilterModel([], [new("bas", "2026-01-02"), new("sube", "Lara Ofis")], 0).ClearHref);
    }

    /// <summary>Second published listing: Renault Clio, transmission "Otomatik", 1.800 TL a day, with a photo. Returns the slug.</summary>
    private async Task<string> SeedAutomaticListingAsync(Guid t)
    {
        using var host = new TestHost(fx.AppConnectionString);
        using var s = host.ScopeFor(t);
        var sp = s.ServiceProvider;
        var vehicleId = await sp.GetRequiredService<VehicleService>().CreateAsync(new VehicleInput
        {
            Plaka = "35KY" + Guid.NewGuid().ToString("N")[..4].ToUpperInvariant(),
            Marka = "Renault", Tip = "Clio", Vites = Transmission.Otomatik, Yakit = FuelType.Benzin,
            ModelYili = 2024, Durum = VehicleStatus.Musait, GrupBilincliBos = true,
        });
        await sp.GetRequiredService<VehiclePhotoService>().AddAsync(vehicleId, TinyPng);
        var listings = sp.GetRequiredService<WebListingService>();
        var signature = (await listings.PoolAsync()).Single(k => k.Araclar.Any(v => v.Id == vehicleId)).Imza;
        var listingId = await listings.StepOneSignatureAsync([signature]);
        await listings.StepTwoAsync(listingId, 1800m, null, null, true);
        await listings.StepThreeAsync(listingId, [new OzellikSatiri("Vites", "Otomatik")]);
        return (await listings.GetAsync(listingId))!.Ilan.Slug;
    }

    [Theory]
    [MemberData(nameof(ThemeKeys))]
    public async Task Every_theme_prints_the_filter_which_keeps_the_search_and_can_be_cleared(string key)
    {
        var tenant = await SeedTenantAsync(key);
        var manual = await SeedContentAsync(tenant);             // Fiat Egea, Manuel, 1.500 a day
        var automatic = await SeedAutomaticListingAsync(tenant); // Renault Clio, Otomatik, 1.800 a day

        using var factory = new PublicSiteFactory(fx, tenant);
        var client = factory.Client();

        var browse = WebUtility.HtmlDecode(await client.GetStringAsync("/musaitlik"));
        Assert.Contains("name=\"vites\" value=\"Manuel\"", browse);
        Assert.Contains("name=\"vites\" value=\"Otomatik\"", browse);
        Assert.Contains($"href=\"/araclar/{manual}\"", browse);
        Assert.Contains($"href=\"/araclar/{automatic}\"", browse);

        var dated = $"/musaitlik?bas={Day(30)}&bit={Day(33)}";
        var filtered = WebUtility.HtmlDecode(await client.GetStringAsync(dated + "&vites=Otomatik"));
        Assert.Contains($"href=\"/araclar/{automatic}?bas={Day(30)}&bit={Day(33)}\"", filtered); // the car keeps the chosen days
        Assert.DoesNotContain($"/araclar/{manual}", filtered);
        Assert.Contains("1 araç müsait", filtered);
        Assert.Contains("₺5.400", filtered);                                              // 1.800 × 3
        Assert.Matches(@"name=""vites"" value=""Otomatik"" checked", filtered);
        Assert.Contains($"type=\"hidden\" name=\"bas\" value=\"{Day(30)}\"", filtered); // the search is kept
        Assert.Contains($"href=\"/musaitlik?bas={Day(30)}&bit={Day(33)}\">Temizle", filtered);

        // An unknown value is ignored: both listings are there.
        var unknown = WebUtility.HtmlDecode(await client.GetStringAsync("/musaitlik?vites=Yar%C4%B1+otomatik"));
        Assert.Contains($"href=\"/araclar/{manual}\"", unknown);
        Assert.Contains($"href=\"/araclar/{automatic}\"", unknown);
    }

    /// <summary>Request page with <c>?kurumsal=1</c>: the heading changes; free text from the address is never filled in
    /// (privacy law: personal text does not belong in an address).</summary>
    [Fact]
    public async Task Corporate_request_changes_the_heading_and_takes_no_text_from_the_address()
    {
        using var factory = new PublicSiteFactory(fx, await SeedTenantAsync(null));
        var request = WebUtility.HtmlDecode(await factory.Client().GetStringAsync(
            $"/rezervasyon-talebi?bas={Day(10)}&bit={Day(40)}&kurumsal=1&not=" + Uri.EscapeDataString("5 araç İzmir")));
        Assert.Contains("<h1>Kurumsal teklif</h1>", request);
        Assert.Contains("maxlength=\"2000\"", request);
        Assert.DoesNotContain("5 araç İzmir", request);
    }
}
