using System.Net;
using Microsoft.Extensions.DependencyInjection;
using RentACar.Application.Branches;
using RentACar.Application.Fleet;
using RentACar.Application.TenantSettings;
using RentACar.Domain.Entities;
using RentACar.IntegrationTests.Infrastructure;
using RentACar.PublicSite.Components.Themes;

namespace RentACar.IntegrationTests;

/// <summary>
/// What the company states about itself (deposit, distance, age, insurance, cancellation, rating, founding year, branch
/// hours): every theme prints it when it is filled in and prints NO element for an empty field (T2). Expected texts and
/// hours are written by hand, not taken from the formatter.
/// </summary>
public sealed partial class PublicSiteThemeContractTests
{
    private static Branch Hours(string? shortText, string? weekly = null)
        => new() { Ad = "X", Kod = "X", CalismaSaatleri = shortText, HaftalikCalismaSaatleri = weekly };

    [Theory]
    [InlineData("09:00-18:00", null, DayOfWeek.Sunday, "09:00–18:00")]
    [InlineData("Her gün 08:00-21:00", null, DayOfWeek.Tuesday, "08:00–21:00")]
    [InlineData("Hafta içi 08:30-19:00, Cumartesi 09:00-17:00", null, DayOfWeek.Monday, "08:30–19:00")]
    [InlineData("Hafta içi 08:30-19:00, Cumartesi 09:00-17:00", null, DayOfWeek.Saturday, "09:00–17:00")]
    [InlineData("Hafta içi 08:30-19:00, Cumartesi 09:00-17:00", null, DayOfWeek.Sunday, null)]
    [InlineData("Mo-Sa 09:00-19:00", null, DayOfWeek.Wednesday, "09:00–19:00")]
    [InlineData("Mo-Sa 09:00-19:00", null, DayOfWeek.Sunday, null)]
    [InlineData("Mo,We 9.00-18.00", null, DayOfWeek.Wednesday, "09:00–18:00")]
    [InlineData("Mo,We 9.00-18.00", null, DayOfWeek.Tuesday, null)]
    [InlineData("10:00-20:00", "Pazartesi: 09:00-18:00\nPazar kapalı", DayOfWeek.Monday, "09:00–18:00")]
    [InlineData("10:00-20:00", "Pazartesi: 09:00-18:00\nPazar kapalı", DayOfWeek.Tuesday, "10:00–20:00")]
    [InlineData("10:00-20:00", "Pazartesi: 09:00-18:00\nPazar kapalı", DayOfWeek.Sunday, null)]
    [InlineData("Pzt-Cuma 08:00-17:30", null, DayOfWeek.Friday, "08:00–17:30")]
    [InlineData("7/24 açık", null, DayOfWeek.Sunday, "24 saat")]
    [InlineData("Her gün 09:00-18:00, Pazar kapalı", null, DayOfWeek.Sunday, null)]
    [InlineData("Her gün 09:00-18:00, Pazar kapalı", null, DayOfWeek.Monday, "09:00–18:00")]
    [InlineData("09:00-18:00, Pazar günleri kapalı", null, DayOfWeek.Sunday, null)]
    [InlineData("09:00-18:00, Pazar günleri kapalı", null, DayOfWeek.Monday, "09:00–18:00")]
    [InlineData("09:00-18:00, Cumartesi günü 10:00-14:00", null, DayOfWeek.Saturday, "10:00–14:00")]
    [InlineData("09:00-18:00, resmi tatillerde kapalı", null, DayOfWeek.Monday, null)] // today may be one
    [InlineData("Randevu ile", null, DayOfWeek.Monday, null)]
    [InlineData("25:00-26:00", null, DayOfWeek.Monday, null)]
    [InlineData(null, null, DayOfWeek.Monday, null)]
    public void Bugunku_calisma_saati_yalniz_kesin_okunabildiginde(string? shortText, string? weekly, DayOfWeek day, string? expected)
        => Assert.Equal(expected, BranchOffices.TodayHours(Hours(shortText, weekly), day));

    [Fact]
    public void Firma_bilgisi_bos_alan_satir_ve_cip_uretmez()
    {
        Assert.Empty(SiteFactsText.Lines(null));
        Assert.Empty(SiteFactsText.Lines(new SiteFacts()));
        Assert.Empty(SiteFactsText.Chips(new SiteFacts()));
        Assert.Null(SiteFactsText.Founded(new SiteFacts()));
        // Bağlantısız puan basılmaz (servis zaten reddeder; tema da güvenmez).
        Assert.Null(SiteFactsText.Rating(new SiteFacts(GooglePuani: 4.5m)));

        var full = new SiteFacts(DepozitoTutari: 5000m, DepozitoAciklama: "Nakit olur.", GunlukKmSiniri: 300, MinYas: 21,
            MinEhliyetYili: 2, SigortaOzeti: "Kasko dahil.", IptalKosulu: "48 saat öncesine kadar ücretsiz.",
            GooglePuani: 4.8m, GoogleYorumSayisi: 1312, GoogleProfilUrl: "https://maps.app.goo.gl/x", KurulusYili: 2012);
        Assert.Equal(
            [
                new FactLine("Depozito", "₺5.000. Nakit olur."), new FactLine("Kilometre", "Günlük 300 km"),
                new FactLine("Sürücü", "En az 21 yaş, en az 2 yıllık ehliyet"), new FactLine("Sigorta", "Kasko dahil."),
                new FactLine("İptal", "48 saat öncesine kadar ücretsiz."),
            ],
            SiteFactsText.Lines(full));
        Assert.Equal(["Depozito", "Kilometre", "İptal"], SiteFactsText.Short(full).Select(l => l.Label));
        Assert.Equal(["Depozito ₺5.000", "Günlük 300 km", "En az 21 yaş"], SiteFactsText.Chips(full));
        Assert.Equal("2012 yılından beri", SiteFactsText.Founded(full));
        Assert.Equal("4,8", SiteFactsText.Rating(full));
        Assert.Equal("1.312 Google yorumu", SiteFactsText.RatingNote(full));

        var other = new SiteFacts(DepozitoTutari: 0m, KmSinirsiz: true, MinEhliyetYili: 3);
        Assert.Equal(["Depozito yok", "Sınırsız km"], SiteFactsText.Chips(other));
        Assert.Equal(
            [new FactLine("Depozito", "Alınmıyor"), new FactLine("Kilometre", "Sınırsız"), new FactLine("Sürücü", "En az 3 yıllık ehliyet")],
            SiteFactsText.Lines(other));
    }

    [Theory]
    [MemberData(nameof(ThemeKeys))]
    public async Task Every_theme_prints_the_companys_facts(string key)
    {
        var tenant = await SeedTenantAsync(key);
        var slug = await SeedContentAsync(tenant);
        using (var host = new TestHost(fx.AppConnectionString))
        using (var s = host.ScopeFor(tenant))
        {
            var svc = s.ServiceProvider.GetRequiredService<TenantSettingsService>();
            var m = await svc.GetAsync();
            m.SiteDepozitoTutari = 5000m;
            m.SiteGunlukKmSiniri = 300;
            m.SiteMinYas = 21;
            m.SiteSigortaOzeti = "Kasko dahil.";
            m.SiteIptalKosulu = "48 saat öncesine kadar ücretsiz iptal.";
            m.SiteGooglePuani = 4.8m;
            m.SiteGoogleYorumSayisi = 312;
            m.SiteGoogleProfilUrl = "https://maps.app.goo.gl/ornek";
            m.SiteKurulusYili = 2012;
            await svc.SaveAsync(m);
            await s.ServiceProvider.GetRequiredService<BranchService>().CreateAsync(new BranchInput
            {
                Kod = "ALS", Ad = "Alsancak", Il = "İzmir", Ilce = "Konak", Aktif = true, CalismaSaatleri = "Her gün 08:00-21:00",
            });
        }

        using var factory = new PublicSiteFactory(fx, tenant);
        var client = factory.Client();
        async Task<string> Text(string path) => WebUtility.HtmlDecode(ScriptBlock().Replace(await client.GetStringAsync(path), ""));

        var home = await Text("/");
        // Terms section: from its id to the next section.
        var terms = home[home.IndexOf("id=\"terms\"", StringComparison.Ordinal)..];
        terms = terms[..terms.IndexOf("</section>", StringComparison.Ordinal)];
        foreach (var fact in new[] { "5.000", "300", "21", "Kasko dahil.", "48 saat öncesine kadar ücretsiz iptal." })
            Assert.Contains(fact, terms);
        Assert.Contains("4,8", home);
        Assert.Contains("312 Google yorumu", home);
        Assert.Contains("href=\"https://maps.app.goo.gl/ornek\"", home);
        Assert.Contains("2012", home);
        Assert.Contains("Alsancak", home);
        Assert.Contains("08:00–21:00", home); // today's hours, whatever the day

        var detail = await Text($"/araclar/{slug}");
        foreach (var fact in new[] { "5.000", "Kasko dahil.", "48 saat öncesine kadar ücretsiz iptal." }) Assert.Contains(fact, detail);
    }

    [Theory]
    [MemberData(nameof(ThemeKeys))]
    public async Task No_theme_prints_an_element_for_an_empty_fact(string key)
    {
        var tenant = await SeedTenantAsync(key);
        var slug = await SeedContentAsync(tenant); // branch without hours, no facts

        using var factory = new PublicSiteFactory(fx, tenant);
        var client = factory.Client();
        foreach (var path in new[] { "/", "/musaitlik", $"/araclar/{slug}" })
        {
            var text = WebUtility.HtmlDecode(ScriptBlock().Replace(await client.GetStringAsync(path), ""));
            foreach (var absent in new[] { "id=\"terms\"", "id=\"reviews\"", "yılından beri", "Google yorum", "Depozito", "Sigorta", "Bugün ", " bugün " })
                Assert.DoesNotContain(absent, text);
        }
    }
}
