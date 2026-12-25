using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RentACar.Application.Fleet;
using RentACar.Application.PublicSite;
using RentACar.Application.Vehicles;
using RentACar.Application.WebSite;
using RentACar.Domain.Entities;
using RentACar.Domain.Enums;
using RentACar.Infrastructure.Persistence;
using RentACar.IntegrationTests.Infrastructure;

namespace RentACar.IntegrationTests;

/// <summary>
/// PR-14 — halka açık site İLAN bazlı. Bu dosya, emekli edilen üç dosyanın (FleetShowcaseServiceTests,
/// PublicAvailabilityTests, YayinKapisiTests) yerine geçer: vitrin artık SINIF değil ilan gösteriyor
/// ve fiyat <c>RentalQuoteEngine</c>'den DEĞİL ilandan geliyor (kullanıcı kararı).
///
/// Bağımsız oracle: fiyat beklentileri ELLE kurulur ("haftalık 9.000 girdim, 10 günde günlük 1.285,71
/// olmalı" = 9000/7), servisin kendi hesabından türetilmez.
///
/// Ziyaretçi bağlamı <c>role: null</c> — PublicTenantContext'in gerçek şekli.
/// </summary>
[Collection("postgres")]
public sealed class VitrinIlanTests(PostgresFixture fx)
{
    private static readonly byte[] TinyPng = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAoAAAAICAIAAABPmPnhAAAAFElEQVR4nGM8YWTEgBsw4ZEb0tIAKaUBPDvSacQAAAAASUVORK5CYII=");

    /// <summary>Yayına hazır bir ilan kurar: araç(lar) + foto + sihirbazın üç adımı.</summary>
    private async Task<(Guid IlanId, string Slug, List<Guid> AracIdler)> SetupListingAsync(
        TestHost host, Guid t, int vehicleCount = 1, decimal daily = 1500m,
        decimal? weekly = null, decimal? monthly = null, bool vatIncluded = true,
        bool photo = true, string brand = "Fiat", string tip = "Egea")
    {
        using var s = host.ScopeFor(t);
        var vehicles = s.ServiceProvider.GetRequiredService<VehicleService>();
        var photos = s.ServiceProvider.GetRequiredService<VehiclePhotoService>();
        var listings = s.ServiceProvider.GetRequiredService<WebListingService>();

        var vehicleIds = new List<Guid>();
        for (var i = 0; i < vehicleCount; i++)
        {
            var id = await vehicles.CreateAsync(new VehicleInput
            {
                Plaka = "34VI" + Guid.NewGuid().ToString("N")[..4].ToUpperInvariant(),
                Marka = brand, Tip = tip, Vites = Transmission.Manuel, Yakit = FuelType.Dizel,
                ModelYili = 2023, Durum = VehicleStatus.Musait, GrupBilincliBos = true,
            });
            vehicleIds.Add(id);
            if (photo && i == 0) await photos.AddAsync(id, TinyPng); // FOTO YALNIZ İLKİNDE
        }

        var signature = (await listings.PoolAsync()).Single(k => k.Araclar.Count == vehicleCount).Imza;
        var listingId = await listings.StepOneSignatureAsync([signature]);
        await listings.StepTwoAsync(listingId, daily, weekly, monthly, vatIncluded);
        await listings.StepThreeAsync(listingId, [new OzellikSatiri("Marka", brand), new OzellikSatiri("Gizli", "x", Gorunur: false)]);
        return (listingId, (await listings.GetAsync(listingId))!.Ilan.Slug, vehicleIds);
    }

    private static FleetShowcaseService Showcase(TestHost host, Guid t, out IServiceScope scope)
    {
        scope = host.ScopeFor(t, role: null);
        return scope.ServiceProvider.GetRequiredService<FleetShowcaseService>();
    }

    // ---- Yayın kapısı ----

    [Fact]
    public async Task Yayindaki_ilan_vitrinde_gorunur()
    {
        using var host = new TestHost(fx.AppConnectionString);
        var t = Guid.NewGuid();
        var (_, slug, _) = await SetupListingAsync(host, t, vehicleCount: 3);

        var svc = Showcase(host, t, out var scope); using (scope)
        {
            var card = Assert.Single(await svc.ListShowcaseGroupsAsync());
            Assert.Equal("Fiat Egea Manuel Dizel", card.Baslik);
            Assert.Equal(slug, card.Slug);
            Assert.Equal(3, card.VehicleCount);
            Assert.Equal(1500m, card.GunlukFiyat);
            Assert.NotNull(card.CoverPhotoId);
        }
    }

    [Fact]
    public async Task Fotosuz_ilan_vitrine_GIRMEZ()
    {
        using var host = new TestHost(fx.AppConnectionString);
        var t = Guid.NewGuid();
        await SetupListingAsync(host, t, photo: false);

        var svc = Showcase(host, t, out var scope); using (scope)
            Assert.Empty(await svc.ListShowcaseGroupsAsync());
    }

    [Fact]
    public async Task Taslak_ilan_vitrine_GIRMEZ()
    {
        using var host = new TestHost(fx.AppConnectionString);
        var t = Guid.NewGuid();
        using (var s = host.ScopeFor(t))
        {
            var vehicles = s.ServiceProvider.GetRequiredService<VehicleService>();
            var id = await vehicles.CreateAsync(new VehicleInput
            { Plaka = "34TSL001", Marka = "Fiat", Tip = "Egea", Durum = VehicleStatus.Musait, GrupBilincliBos = true });
            await s.ServiceProvider.GetRequiredService<VehiclePhotoService>().AddAsync(id, TinyPng);
            var listings = s.ServiceProvider.GetRequiredService<WebListingService>();
            var listingId = await listings.StepOneSignatureAsync([(await listings.PoolAsync()).Single().Imza]);
            await listings.StepTwoAsync(listingId, 1500m, null, null, true); // adım-3 YAPILMADI → Taslak
        }

        var svc = Showcase(host, t, out var scope); using (scope)
            Assert.Empty(await svc.ListShowcaseGroupsAsync());
    }

    [Fact]
    public async Task Pasife_alinan_ilan_vitrinden_DUSER()
    {
        using var host = new TestHost(fx.AppConnectionString);
        var t = Guid.NewGuid();
        var (listingId, _, vehicleIds) = await SetupListingAsync(host, t);

        using (var s = host.ScopeFor(t))
            await s.ServiceProvider.GetRequiredService<WebListingService>().SetStatusAsync(listingId, WebIlanDurum.Pasif);

        var svc = Showcase(host, t, out var scope); using (scope)
            Assert.Empty(await svc.ListShowcaseGroupsAsync());
    }

    [Fact]
    public async Task SATILAN_arac_vitrinde_SAYILMAZ()
    {
        using var host = new TestHost(fx.AppConnectionString);
        var t = Guid.NewGuid();
        var (_, _, vehicleIds) = await SetupListingAsync(host, t, vehicleCount: 2);

        // FOTOSUZ olan ikinci aracı sat (kapak aracı ilkidir) — kart kalmalı ama adet 1'e düşmeli.
        using (var s = host.ScopeFor(t))
        {
            var vehicles = s.ServiceProvider.GetRequiredService<VehicleService>();
            var sold = (await vehicles.GetAsync(vehicleIds[1]))!;
            await vehicles.UpdateAsync(sold.Id, new VehicleInput
            {
                Plaka = sold.Plaka, Marka = sold.Marka, Tip = sold.Tip,
                Vites = sold.Vites, Yakit = sold.Yakit,
                Durum = VehicleStatus.Satildi, GrupBilincliBos = true,
            });
        }

        var svc = Showcase(host, t, out var scope); using (scope)
            Assert.Equal(1, Assert.Single(await svc.ListShowcaseGroupsAsync()).VehicleCount);
    }

    /// <summary>
    /// Görünürlük kapısı DETAY sayfasında sınanır: kart yalnız ilk üç çipi bastığı için ayrıca
    /// "başlıkta geçeni tekrar etme" ayıklamasından da geçer (bkz.
    /// <see cref="Kart_cipleri_BASLIKTA_gecen_degeri_tekrar_etmez"/>) — kapıyı orada ölçmek iki
    /// ayrı kuralı tek iddiada karıştırırdı.
    /// </summary>
    [Fact]
    public async Task Yalnizca_GORUNUR_ozellikler_siteye_cikar()
    {
        using var host = new TestHost(fx.AppConnectionString);
        var t = Guid.NewGuid();
        var (_, slug, _) = await SetupListingAsync(host, t);

        var svc = Showcase(host, t, out var scope); using (scope)
        {
            var detail = await svc.GetListingDetailAsync(slug);
            Assert.NotNull(detail);
            Assert.Contains(detail!.Features, o => o.Etiket == "Marka");
            Assert.DoesNotContain(detail.Features, o => o.Etiket == "Gizli"); // personel kapatmıştı
        }
    }

    /// <summary>
    /// KART çipleri, değeri BAŞLIKTA zaten geçen özellikleri tekrar etmez.
    ///
    /// <para><b>Neden kural var:</b> sihirbaz özellikleri araç kaydından tohumluyor
    /// (Marka/Model/Vites/Yıl/Renk) ve başlık da aynı alanlardan kuruluyordu. Canlı denemede
    /// "Fiat Egea Manuel" başlıklı kartın çipleri "Fiat · Egea · Manuel" çıkıyordu: kart yalnız
    /// ilk üç çipi bastığı için ziyaretçiye YENİ hiçbir bilgi kalmıyor, yıl/renk/bagaj kesiliyordu.</para>
    ///
    /// <para>Bağımsız oracle: başlık "Fiat Egea Manuel Dizel"; "Fiat" ve "Dizel" ELENMELİ,
    /// "BEYAZ" ve "510 litre" KALMALI. DETAY sayfası ise tam listeyi sürdürür.</para>
    /// </summary>
    [Fact]
    public async Task Kart_cipleri_BASLIKTA_gecen_degeri_tekrar_etmez()
    {
        using var host = new TestHost(fx.AppConnectionString);
        var t = Guid.NewGuid();
        var (listingId, slug, _) = await SetupListingAsync(host, t);

        using (var s = host.ScopeFor(t))
            await s.ServiceProvider.GetRequiredService<WebListingService>().StepThreeAsync(listingId,
            [
                new OzellikSatiri("Marka", "Fiat"),      // başlıkta VAR  → çipe girmez
                new OzellikSatiri("Yakıt", "Dizel"),     // başlıkta VAR  → çipe girmez
                new OzellikSatiri("Renk", "BEYAZ"),      // başlıkta YOK  → çipte kalır
                new OzellikSatiri("Bagaj", "510 litre")  // başlıkta YOK  → çipte kalır
            ]);

        var svc = Showcase(host, t, out var scope); using (scope)
        {
            var card = Assert.Single(await svc.ListShowcaseGroupsAsync());
            Assert.Equal("Fiat Egea Manuel Dizel", card.Baslik);
            var chips = card.Features.Select(o => o.Deger).ToList();
            Assert.Equal(["BEYAZ", "510 litre"], chips);

            // Detay TAM listeyi gösterir — ayıklama yalnız karta özel.
            var detail = await svc.GetListingDetailAsync(slug);
            Assert.Equal(4, detail!.Features.Count);
            Assert.Contains(detail.Features, o => o.Deger == "Fiat");
        }
    }

    /// <summary>
    /// Aynı ayıklama MÜSAİTLİK sonucu kartlarında da geçerli (ikisi de KART yüzeyi) — biri
    /// ayıklayıp diğeri ayıklamasaydı ziyaretçi aynı aracı iki sayfada iki farklı çip setiyle görürdü.
    /// </summary>
    [Fact]
    public async Task Musaitlik_kartlari_da_ayni_cip_kuralini_uygular()
    {
        using var host = new TestHost(fx.AppConnectionString);
        var t = Guid.NewGuid();
        var (listingId, _, _) = await SetupListingAsync(host, t);

        using (var s = host.ScopeFor(t))
            await s.ServiceProvider.GetRequiredService<WebListingService>().StepThreeAsync(listingId,
            [
                new OzellikSatiri("Marka", "Fiat"),
                new OzellikSatiri("Renk", "BEYAZ")
            ]);

        var svc = Showcase(host, t, out var scope); using (scope)
        {
            var start = DateTimeOffset.UtcNow.AddDays(30);
            var result = Assert.Single(await svc.SearchAvailabilityAsync(start, start.AddDays(3), null));
            Assert.Equal(["BEYAZ"], result.Features.Select(o => o.Deger));
        }
    }

    // ---- Detay + adres geçişi ----

    [Fact]
    public async Task Detay_SLUG_ile_acilir_yayinlanmamis_ilan_NULL()
    {
        using var host = new TestHost(fx.AppConnectionString);
        var t = Guid.NewGuid();
        var (listingId, slug, _) = await SetupListingAsync(host, t);

        var svc = Showcase(host, t, out var scope); using (scope)
        {
            Assert.NotNull(await svc.GetListingDetailAsync(slug));
            Assert.Equal(slug, await svc.SlugByIdAsync(listingId)); // eski GUID linki 301 için çözülür
            Assert.Null(await svc.GetListingDetailAsync("olmayan-slug"));
        }

        using (var s = host.ScopeFor(t))
            await s.ServiceProvider.GetRequiredService<WebListingService>().SetStatusAsync(listingId, WebIlanDurum.Pasif);

        var svc2 = Showcase(host, t, out var scope2); using (scope2)
        {
            Assert.Null(await svc2.GetListingDetailAsync(slug));   // 404 → eski link içerik AÇMAZ
            Assert.Null(await svc2.SlugByIdAsync(listingId));     // yönlendirme de yapılmaz → vitrine düşer
        }
    }

    [Fact]
    public async Task Ayni_baslikli_ilanlar_FARKLI_slug_alir()
    {
        using var host = new TestHost(fx.AppConnectionString);
        var t = Guid.NewGuid();
        using var s = host.ScopeFor(t);
        var vehicles = s.ServiceProvider.GetRequiredService<VehicleService>();
        var listings = s.ServiceProvider.GetRequiredService<WebListingService>();

        var ids = new List<Guid>();
        for (var i = 1; i <= 3; i++)
            ids.Add(await vehicles.CreateAsync(new VehicleInput
            {
                Plaka = $"34SLG{i:000}", Marka = "Fiat", Tip = "Egea", Vites = Transmission.Manuel,
                Yakit = FuelType.Dizel, Durum = VehicleStatus.Musait, GrupBilincliBos = true,
            }));

        await listings.StepOneAsync(ids, together: false); // "ayrı" mod: 3 ilan, AYNI başlık

        // Blog'dan farklı: çakışma hata DEĞİL, otomatik son-ek. Aksi halde "ayrı" mod hiç çalışmazdı.
        var slugs = new List<string>();
        foreach (var row in await listings.ListAsync())
            slugs.Add((await listings.GetAsync(row.Id))!.Ilan.Slug);

        Assert.Equal(3, slugs.Distinct().Count());
        Assert.Contains("fiat-egea-manuel-dizel", slugs);
        Assert.Contains("fiat-egea-manuel-dizel-2", slugs);
    }

    // ---- Fiyat: gün kademeleri (TUZAK-2) ----

    [Theory]
    [InlineData(3, 1500)]     // 1–7 gün → günlük fiyat
    [InlineData(10, 1285.71)] // 8–29 gün → haftalık TOPLAM / 7  = 9000/7
    [InlineData(35, 1066.67)] // 30+ gün → aylık TOPLAM / 30      = 32000/30
    public async Task Gun_kademesi_TOPLAM_alanlarindan_gunluge_cevrilir(int day, decimal expectedDaily)
    {
        using var host = new TestHost(fx.AppConnectionString);
        var t = Guid.NewGuid();
        await SetupListingAsync(host, t, daily: 1500m, weekly: 9000m, monthly: 32000m);

        var svc = Showcase(host, t, out var scope); using (scope)
        {
            var start = DateTimeOffset.UtcNow.AddDays(1);
            var r = Assert.Single(await svc.SearchAvailabilityAsync(start, start.AddDays(day), null));

            // ELLE ORACLE: alanlar TOPLAM'dır (RateMatrix.GunHaftalik gibi GÜNLÜK ücret DEĞİL) —
            // karıştırılsaydı fiyat ~7 kat yanlış çıkardı.
            Assert.Equal(day, r.Days);
            Assert.Equal(expectedDaily, r.GunlukFiyat);
            Assert.Equal(Math.Round(expectedDaily * day, 2), r.Total);
        }
    }

    [Fact]
    public async Task Ust_kademe_bossa_bir_alta_DUSER()
    {
        using var host = new TestHost(fx.AppConnectionString);
        var t = Guid.NewGuid();
        await SetupListingAsync(host, t, daily: 1500m, weekly: 9000m, monthly: null); // aylık YOK

        var svc = Showcase(host, t, out var scope); using (scope)
        {
            var start = DateTimeOffset.UtcNow.AddDays(1);
            var r = Assert.Single(await svc.SearchAvailabilityAsync(start, start.AddDays(35), null));
            Assert.Equal(1285.71m, r.GunlukFiyat); // 35 gün ama aylık yok → haftalıktan (9000/7)
        }
    }

    [Fact]
    public async Task Aramada_fiyat_MOTORDAN_DEGIL_ilandan_gelir()
    {
        using var host = new TestHost(fx.AppConnectionString);
        var t = Guid.NewGuid();
        await SetupListingAsync(host, t, daily: 1234m);

        // Tenant'ta HİÇ tarife matrisi yok — eski modelde arama boş dönerdi ("Tarife yok").
        var svc = Showcase(host, t, out var scope); using (scope)
        {
            var start = DateTimeOffset.UtcNow.AddDays(1);
            var r = Assert.Single(await svc.SearchAvailabilityAsync(start, start.AddDays(3), null));
            Assert.Equal(1234m, r.GunlukFiyat);
        }
    }

    [Fact]
    public async Task Aramada_adet_yalniz_MUSAIT_araclari_sayar()
    {
        using var host = new TestHost(fx.AppConnectionString);
        var t = Guid.NewGuid();
        await SetupListingAsync(host, t, vehicleCount: 3);

        var svc = Showcase(host, t, out var scope); using (scope)
        {
            var start = DateTimeOffset.UtcNow.AddDays(1);
            var r = Assert.Single(await svc.SearchAvailabilityAsync(start, start.AddDays(3), null));
            Assert.Equal(3, r.VehicleCount);
        }
    }

    // ---- Talep zinciri (TUZAK-1) ----

    [Fact]
    public async Task Talep_fiyati_SUNUCUDAN_alinir_form_degerine_guvenilmez()
    {
        using var host = new TestHost(fx.AppConnectionString);
        var t = Guid.NewGuid();
        var (listingId, _, vehicleIds) = await SetupListingAsync(host, t, daily: 1500m, vatIncluded: true);

        using var s = host.ScopeFor(t, role: null);
        await s.ServiceProvider.GetRequiredService<PublicBookingRequestService>().CreateAsync(
            new PublicBookingRequestInput
            {
                AdSoyad = "Ali Veli", Telefon = "0555 000 11 22", IlanId = listingId,
                BasTar = DateTimeOffset.UtcNow.AddDays(5), BitTar = DateTimeOffset.UtcNow.AddDays(8),
            });

        using var staff = host.ScopeFor(t);
        var request = Assert.Single(await staff.ServiceProvider
            .GetRequiredService<PublicBookingRequestService>().ListAsync());

        // Fiyat girdide HİÇ YOK — servis ilandan çözdü. Ziyaretçi "fiyat=1" gönderemez.
        Assert.Equal(1500m, request.GosterilenGunlukUcretKdvDahil);
        Assert.True(request.GosterilenKdvDahil);
        Assert.Equal("Fiat Egea Manuel Dizel", request.IlanBaslik);
    }

    [Fact]
    public async Task Talep_donusunce_rezervasyon_fiyati_ILANDAN_gelir_SIFIR_DEGIL()
    {
        using var host = new TestHost(fx.AppConnectionString);
        var t = Guid.NewGuid();
        var (listingId, _, vehicleIds) = await SetupListingAsync(host, t, daily: 1500m, vatIncluded: false); // NET fiyat

        var vehicleId = vehicleIds[0];

        using (var s = host.ScopeFor(t, role: null))
            await s.ServiceProvider.GetRequiredService<PublicBookingRequestService>().CreateAsync(
                new PublicBookingRequestInput
                {
                    AdSoyad = "Ali Veli", Telefon = "0555 000 33 44", IlanId = listingId,
                    BasTar = DateTimeOffset.UtcNow.AddDays(5), BitTar = DateTimeOffset.UtcNow.AddDays(8),
                });

        using var staff = host.ScopeFor(t);
        var svc = staff.ServiceProvider.GetRequiredService<PublicBookingRequestService>();
        var requestId = (await svc.ListAsync()).Single().Id;
        var resId = await svc.ConvertAsync(requestId, vehicleId);

        // REGRESYON KİLİDİ (TUZAK-1): bu satır olmadan PricingService tarifeden çözmeye çalışır,
        // tenant'ta tarife olmadığı için 0 kalırdı → müşteri sitede 1.500 görür, sözleşmede 0 yazardı.
        // Ayrıca FiyatTuru "Otomatik" gönderilseydi manuel fiyat ZORLA sıfırlanırdı.
        // owner rolünde BYPASSRLS YOK → rezervasyon tenant kapsamlı servisten okunur.
        var res = await staff.ServiceProvider
            .GetRequiredService<RentACar.Application.Bookings.ReservationService>().GetAsync(resId);
        // NET ilan 1.500 → net-mod brüt 1.500 × 1,20 = 1.800 (bkz. KDV_haric_ilan_fiyati_... — fatura neti 1.500/gün).
        Assert.Equal(1800m, res!.GunlukUcret);
    }

    /// <summary>
    /// Kabul bulgusu d-web-talep-03: sitede KDV DAHİL 1.500/gün gösterilen talep rezervasyona 1.250/gün
    /// yazılıyordu. Kira zinciri (fiyat türü boş = "KDV Dahil Günlük") ücreti BRÜT işler ve fatura
    /// GenelToplam'dan net+KDV ayrıştırır → müşteriye %16,7 eksik fatura. Gösterilen fiyat, rezervasyon,
    /// kira ve fatura BİREBİR aynı brütü taşımalı.
    ///
    /// ELLE ORACLE (tenant KDV varsayılanı %20, 3 gün): brüt 3 × 1.500 = 4.500; net 4.500 / 1,20 = 3.750;
    /// KDV 750.
    /// </summary>
    [Fact]
    public async Task KDV_dahil_ilan_fiyati_rezervasyon_kira_ve_faturaya_AYNEN_gecer()
    {
        var (res, invoice) = await ConvertAndInvoiceAsync(daily: 1500m, vatIncluded: true, phone: "0555 000 55 66");

        Assert.Equal(1500m, res.GunlukUcret);
        Assert.Equal(4500m, res.Tutar);
        Assert.Equal(4500m, invoice.GenelToplam);
        Assert.Equal(3750m, invoice.NetTutar);
        Assert.Equal(750m, invoice.KdvTutar);
    }

    /// <summary>
    /// KDV HARİÇ ilan (sitede "1.500 + KDV"): kira NET-MOD ("Günlük") ile açılır, brüt = 1.500 × 1,20 = 1.800/gün.
    /// ELLE ORACLE (3 gün): brüt 5.400; net 4.500 (= 3 × 1.500, sitedeki rakam); KDV 900. Eskiden 1.500 brüt
    /// gibi işlenip net 3.750'ye düşüyordu.
    /// </summary>
    [Fact]
    public async Task KDV_haric_ilan_fiyati_net_modla_brute_cevrilir_faturada_net_ayni_kalir()
    {
        var (res, invoice) = await ConvertAndInvoiceAsync(daily: 1500m, vatIncluded: false, phone: "0555 000 77 88");

        Assert.Equal(1800m, res.GunlukUcret);
        Assert.Equal(5400m, res.Tutar);
        Assert.Equal("Toplam", res.FiyatTuru); // NET TOPLAM modu: sitedeki net toplam kuruşu kuruşuna korunur
        Assert.Equal(0.20m, res.KdvOranSnapshot);
        Assert.Equal(5400m, invoice.GenelToplam);
        Assert.Equal(4500m, invoice.NetTutar);
        Assert.Equal(900m, invoice.KdvTutar);
    }

    /// <summary>
    /// Adversarial H1 (#361): 8+ günlük talepte site HAFTALIK kademeyi gösterir (FleetShowcaseService.DailyEquivalent)
    /// ama talep 1–7 gün fiyatını saklıyordu. ELLE ORACLE: 10 gün, günlük 1.500, haftalık 9.000 (KDV dahil) →
    /// günlük eşdeğer 9.000 / 7 = 1.285,71; sitedeki toplam 10 × 1.285,71 = 12.857,10 (15.000 DEĞİL).
    /// </summary>
    [Fact]
    public async Task Haftalik_kademe_sitede_gosterilen_toplamla_rezervasyon_ve_faturaya_gecer()
    {
        var (res, invoice) = await ConvertAndInvoiceAsync(
            daily: 1500m, vatIncluded: true, phone: "0555 000 88 99", days: 10, weekly: 9000m);

        Assert.Equal(1285.71m, res.GunlukUcret);
        Assert.Equal(12857.10m, res.Tutar);
        Assert.Equal(12857.10m, invoice.GenelToplam);
    }

    /// <summary>
    /// Adversarial L1 (#361): KDV hariç ilanda günlük net önce brüte yuvarlanıp gün ile çarpılınca kuruş birikiyordu.
    /// ELLE ORACLE — faturadaki NET, sitedeki net toplamın ta kendisi olmalı:
    /// 999,99 × 3 = 2.999,97 (eski yol 2.999,98); 33,33 × 30 = 999,90 (eski yol 1.000,00).
    /// </summary>
    [Theory]
    [InlineData(999.99, 3, 2999.97)]
    [InlineData(33.33, 30, 999.90)]
    public async Task KDV_haric_ilanda_fatura_neti_sitedeki_net_toplama_esittir(double daily, int days, double expectedNet)
    {
        var (_, invoice) = await ConvertAndInvoiceAsync(
            daily: (decimal)daily, vatIncluded: false, phone: "0555 000 12 " + days.ToString("00"), days: days);

        Assert.Equal((decimal)expectedNet, invoice.NetTutar);
    }

    /// <summary>
    /// #361 adversarial kalıcı kilitleri (elle oracle, tenant KDV %20). P1/P2/P3 yukarıdaki testlerde.
    /// P1b — aylık kademe: 30 gün, aylık 36.000 KDV dahil → günlük 1.200, rezervasyon ve fatura 36.000.
    /// P4 — KDV hariç + haftalık kademe: 10 gün, haftalık 7.000 net → günlük net 1.000, net toplam 10.000 →
    /// brüt 12.000; faturada net 10.000 / KDV 2.000.
    /// </summary>
    [Fact]
    public async Task P1b_aylik_kademe_KDV_dahil_gosterilen_toplam_aynen_gecer()
    {
        var (res, invoice) = await ConvertAndInvoiceAsync(
            daily: 1500m, vatIncluded: true, phone: "0555 001 00 01", days: 30, monthly: 36000m);
        Assert.Equal(1200m, res.GunlukUcret);
        Assert.Equal(36000m, res.Tutar);
        Assert.Equal(36000m, invoice.GenelToplam);
    }

    [Fact]
    public async Task P4_KDV_haric_haftalik_kademe_net_toplam_faturada_aynen_kalir()
    {
        var (res, invoice) = await ConvertAndInvoiceAsync(
            daily: 1500m, vatIncluded: false, phone: "0555 001 00 04", days: 10, weekly: 7000m);
        Assert.Equal(12000m, res.Tutar);
        Assert.Equal(12000m, invoice.GenelToplam);
        Assert.Equal(10000m, invoice.NetTutar);
        Assert.Equal(2000m, invoice.KdvTutar);
    }

    /// <summary>P5 — net toplam ("Toplam") modlu site rezervasyonu DOKUNULMADAN yeniden kaydedilir: tutar ve günlük
    /// brüt DEĞİŞMEZ (çift gross-up yok). 1.500 net × 3 → brüt 5.400, günlük 1.800.</summary>
    [Fact]
    public async Task P5_toplam_modlu_rezervasyon_dokunulmadan_kaydedilince_tutar_degismez()
    {
        var (res, invoice) = await ConvertAndInvoiceAsync(
            daily: 1500m, vatIncluded: false, phone: "0555 001 00 05",
            edit: (svc, r) => svc.UpdateAsync(r.Id, EditInput(r, r.GunlukUcret)));
        Assert.Equal(1800m, res.GunlukUcret);
        Assert.Equal(5400m, res.Tutar);
        Assert.Equal("Toplam", res.FiyatTuru);
        Assert.Equal(4500m, invoice.NetTutar);
    }

    /// <summary>P6 (Medium) — "Toplam" modlu rezervasyonda formdaki "Günlük ücret" (kayıtlı günlük BRÜT) 1.700'e
    /// çekilir: tutar 3 × 1.700 = 5.100 (eskiden net toplam sayılıp 2.040). Mod "KDV Dahil Günlük"e normalize olur;
    /// fatura brüt 5.100 / net 4.250 / KDV 850.</summary>
    [Fact]
    public async Task P6_toplam_modda_gunluk_ucret_duzenlemesi_gunluk_brut_sayilir()
    {
        var (res, invoice) = await ConvertAndInvoiceAsync(
            daily: 1500m, vatIncluded: false, phone: "0555 001 00 06",
            edit: (svc, r) => svc.UpdateAsync(r.Id, EditInput(r, 1700m)));
        Assert.Equal(1700m, res.GunlukUcret);
        Assert.Equal(5100m, res.Tutar);
        Assert.Equal("KDV Dahil Günlük", res.FiyatTuru);
        Assert.Null(res.KdvOranSnapshot);
        Assert.Equal(5100m, invoice.GenelToplam);
        Assert.Equal(4250m, invoice.NetTutar);
        Assert.Equal(850m, invoice.KdvTutar);
    }

    /// <summary>Düzenleme formunun tam-durum gövdesi: kayıtlı değerler + verilen günlük ücret.</summary>
    private static RentACar.Application.Bookings.BookingInput EditInput(Reservation r, decimal dailyFee) => new()
    {
        MusteriId = r.MusteriId, VehicleId = r.VehicleId, BasTar = r.BasTar, BitTar = r.BitTar,
        CikisOfisi = r.CikisOfisi, DonusOfisi = r.DonusOfisi, Kaynak = r.Kaynak, Aciklama = r.Aciklama,
        GunlukUcret = dailyFee, FiyatTuru = r.FiyatTuru,
    };

    /// <summary>Talep → rezervasyon → (isteğe bağlı düzenleme) → kira → fatura zincirini uçtan uca yürütür.</summary>
    private async Task<(Reservation Res, Invoice Invoice)> ConvertAndInvoiceAsync(
        decimal daily, bool vatIncluded, string phone, int days = 3, decimal? weekly = null, decimal? monthly = null,
        Func<RentACar.Application.Bookings.ReservationService, Reservation, Task<bool>>? edit = null)
    {
        using var host = new TestHost(fx.AppConnectionString);
        var t = Guid.NewGuid();
        var (listingId, _, vehicleIds) = await SetupListingAsync(
            host, t, daily: daily, weekly: weekly, monthly: monthly, vatIncluded: vatIncluded);

        using (var s = host.ScopeFor(t, role: null))
            await s.ServiceProvider.GetRequiredService<PublicBookingRequestService>().CreateAsync(
                new PublicBookingRequestInput
                {
                    AdSoyad = "Ali Veli", Telefon = phone, IlanId = listingId,
                    BasTar = TestZaman.DaysLater(5), BitTar = TestZaman.DaysLater(5 + days),
                });

        using var staff = host.ScopeFor(t);
        var svc = staff.ServiceProvider.GetRequiredService<PublicBookingRequestService>();
        var resId = await svc.ConvertAsync((await svc.ListAsync()).Single().Id, vehicleIds[0]);

        var reservations = staff.ServiceProvider.GetRequiredService<RentACar.Application.Bookings.ReservationService>();
        var res = (await reservations.GetAsync(resId))!;
        if (edit is not null)
        {
            Assert.True(await edit(reservations, res));
            res = (await reservations.GetAsync(resId))!;
        }
        var rentalId = await reservations.ConvertToRentalAsync(resId);

        var invoices = staff.ServiceProvider.GetRequiredService<RentACar.Application.Finance.InvoiceService>();
        var invoice = (await invoices.GetAsync(await invoices.CreateFromRentalAsync(rentalId)))!;
        return (res, invoice);
    }

    /// <summary>Yayında olmayan ilanın fiyatı talebe geçmez: ziyaretçi formdaki ilan kimliğini elle verse de
    /// yarım/pasif ilanın fiyatı sözleşmeye akamaz. Talep yine kaydolur.</summary>
    [Theory]
    [InlineData(WebIlanDurum.Pasif, null)]
    [InlineData(WebIlanDurum.Yayinda, 1500)]
    public async Task Talep_yalniz_yayindaki_ilanin_fiyatini_tasir(WebIlanDurum status, int? expected)
    {
        using var host = new TestHost(fx.AppConnectionString);
        var t = Guid.NewGuid();
        var (listingId, _, _) = await SetupListingAsync(host, t);
        using (var s = host.ScopeFor(t))
            await s.ServiceProvider.GetRequiredService<WebListingService>().SetStatusAsync(listingId, status);

        using (var s = host.ScopeFor(t, role: null))
            await s.ServiceProvider.GetRequiredService<PublicBookingRequestService>().CreateAsync(new PublicBookingRequestInput
            {
                AdSoyad = "Ali Veli", Telefon = "0555 001 00 09", IlanId = listingId,
                BasTar = TestZaman.DaysLater(5), BitTar = TestZaman.DaysLater(8),
            });

        using var staff = host.ScopeFor(t);
        var request = Assert.Single(await staff.ServiceProvider.GetRequiredService<PublicBookingRequestService>().ListAsync());
        Assert.Equal((decimal?)expected, request.GosterilenGunlukUcretKdvDahil);
    }

    // ---- İzolasyon ----

    [Fact]
    public async Task Vitrin_tenant_izoledir()
    {
        using var host = new TestHost(fx.AppConnectionString);
        var t1 = Guid.NewGuid();
        var t2 = Guid.NewGuid();
        await SetupListingAsync(host, t1);

        var svc = Showcase(host, t2, out var scope); using (scope)
            Assert.Empty(await svc.ListShowcaseGroupsAsync());
    }
}
