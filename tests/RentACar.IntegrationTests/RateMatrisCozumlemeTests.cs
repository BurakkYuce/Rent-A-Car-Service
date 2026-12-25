using Microsoft.Extensions.DependencyInjection;
using RentACar.Application.Pricing;
using RentACar.Application.RateMatrices;
using RentACar.Application.Reporting;
using RentACar.Application.VehicleGroups;
using RentACar.Domain.Entities;
using RentACar.Domain.Enums;
using RentACar.IntegrationTests.Infrastructure;

namespace RentACar.IntegrationTests;

/// <summary>
/// Rate matrix resolution (a price read that affects money). INDEPENDENT ORACLE: hand-built scenarios. WEB/Merkez/EKO
/// Gun3=90 → 3 days total 270; specific beats wildcard; tier (10 days, no weekly → Gun7; same rule as the engine);
/// approved only; date window; narrowest-window tie-break; cross-tenant isolation.
/// </summary>
[Collection("postgres")]
public sealed class RateMatrisCozumlemeTests(PostgresFixture fx)
{
    private static readonly DateTimeOffset D = new(2026, 7, 15, 0, 0, 0, TimeSpan.Zero);

    private static RateMatrixInput T(string code, string? channel = null, string? branch = null, string? group = null,
        TariffApprovalStatus approval = TariffApprovalStatus.Onayli, decimal? g1 = null, decimal? g3 = null, decimal? g7 = null,
        DateTimeOffset? start = null, DateTimeOffset? bit = null, string? money = null)
        => new()
        {
            Kod = code, Ad = code, Kanal = channel, Sube = branch, AracGrupKod = group, OnayDurumu = approval, Aktif = true,
            Gun1 = g1, Gun3 = g3, Gun7 = g7, BasTar = start, BitTar = bit, ParaBirimi = money
        };

    [Fact]
    public async Task Kademe_gunluk_ve_toplam_fiyat()
    {
        using var host = new TestHost(fx.AppConnectionString);
        using var scope = host.ScopeFor(Guid.NewGuid());
        var svc = scope.ServiceProvider.GetRequiredService<RateMatrixService>();
        await svc.CreateAsync(T("WEB-EKO", "WEB", "Merkez", "EKO", g1: 100, g3: 90, g7: 70));

        var s = await svc.ResolveAsync(new RateMatrisSorgu("WEB", "Merkez", "EKO", D, 3));
        Assert.NotNull(s);
        Assert.Equal(90m, s!.GunlukFiyat);   // Gün3 kademesi
        Assert.Equal(270m, s.ToplamFiyat);   // 3 × 90 (oracle)
    }

    [Fact]
    public async Task Spesifik_jokeri_yener_ve_joker_diger_sorguyu_kapsar()
    {
        using var host = new TestHost(fx.AppConnectionString);
        using var scope = host.ScopeFor(Guid.NewGuid());
        var svc = scope.ServiceProvider.GetRequiredService<RateMatrixService>();
        await svc.CreateAsync(T("JOKER", null, null, null, g3: 200));                 // her şeye uyar
        await svc.CreateAsync(T("WEB-EKO", "WEB", "Merkez", "EKO", g3: 90));           // spesifik

        var specific = await svc.ResolveAsync(new RateMatrisSorgu("WEB", "Merkez", "EKO", D, 3));
        Assert.Equal("WEB-EKO", specific!.Kod);  // 3 alan eşleşen spesifik kazandı
        Assert.Equal(90m, specific.GunlukFiyat);

        var wildcardPath = await svc.ResolveAsync(new RateMatrisSorgu("ACENTA", "Ankara", "LUX", D, 3));
        Assert.Equal("JOKER", wildcardPath!.Kod);    // spesifik uymuyor → joker
        Assert.Equal(200m, wildcardPath.GunlukFiyat);
    }

    [Fact]
    public async Task Kademe_clamp_ve_gecersiz_gun()
    {
        using var host = new TestHost(fx.AppConnectionString);
        using var scope = host.ScopeFor(Guid.NewGuid());
        var svc = scope.ServiceProvider.GetRequiredService<RateMatrixService>();
        await svc.CreateAsync(T("EKO", "WEB", g1: 100, g7: 70)); // Gün3 YOK

        Assert.Equal(100m, (await svc.ResolveAsync(new RateMatrisSorgu("WEB", null, null, D, 1)))!.GunlukFiyat);  // 1→Gün1
        Assert.Equal(70m, (await svc.ResolveAsync(new RateMatrisSorgu("WEB", null, null, D, 10)))!.GunlukFiyat);  // 10→Gün7
        Assert.Equal(100m, (await svc.ResolveAsync(new RateMatrisSorgu("WEB", null, null, D, 3)))!.GunlukFiyat);  // Gun3 empty → nearest lower tier (Gun1), like the engine
        Assert.Null(await svc.ResolveAsync(new RateMatrisSorgu("WEB", null, null, D, 0)));                        // 0 gün → null
    }

    /// <summary>The on-screen query must show the daily rate that will be written to the rental. Expected values come by hand from the tariff.</summary>
    [Theory]
    [InlineData(1, 100)]
    [InlineData(3, 100)]   // Gun3 empty → Gun1
    [InlineData(7, 70)]
    [InlineData(8, 60)]    // 8-29 days → weekly
    [InlineData(29, 60)]
    [InlineData(30, 50)]   // 30+ days → monthly
    [InlineData(45, 50)]
    public async Task Query_and_quote_engine_give_the_same_daily_rate(int days, int expected)
    {
        using var host = new TestHost(fx.AppConnectionString);
        using var scope = host.ScopeFor(Guid.NewGuid());
        var sp = scope.ServiceProvider;
        await sp.GetRequiredService<VehicleGroupService>().CreateAsync(new VehicleGroupInput { Kod = "EKO", Ad = "Ekonomik" });
        var input = T("EKO-STD", group: "EKO", g1: 100, g7: 70);
        input.GunHaftalik = 60;
        input.GunAylik = 50;
        await sp.GetRequiredService<RateMatrixService>().CreateAsync(input);

        var query = await sp.GetRequiredService<RateMatrixService>().ResolveAsync(new RateMatrisSorgu(null, null, "EKO", D, days));
        var quote = await sp.GetRequiredService<RentalQuoteEngine>().QuoteAsync(
            new QuoteRequest { AracGrupKod = "EKO", BasTar = D, BitTar = D.AddDays(days) });

        Assert.Equal(expected, query!.GunlukFiyat);
        Assert.Equal((decimal)expected * days, query.ToplamFiyat);
        Assert.Equal(expected, quote.GunlukUcret);
    }

    [Fact]
    public async Task Query_also_drops_rows_whose_maximum_duration_is_exceeded()
    {
        using var host = new TestHost(fx.AppConnectionString);
        using var scope = host.ScopeFor(Guid.NewGuid());
        var svc = scope.ServiceProvider.GetRequiredService<RateMatrixService>();
        var limited = T("SHORT", "WEB", g1: 40, g7: 40);
        limited.KiraSuresi = 5;
        await svc.CreateAsync(limited);
        await svc.CreateAsync(T("GENEL", null, g1: 90, g7: 90));

        Assert.Equal("SHORT", (await svc.ResolveAsync(new RateMatrisSorgu("WEB", null, null, D, 5)))!.Kod);   // limit is inclusive
        Assert.Equal("GENEL", (await svc.ResolveAsync(new RateMatrisSorgu("WEB", null, null, D, 6)))!.Kod);
    }

    [Fact]
    public void Potential_revenue_rate_is_unaffected_by_the_query_change()
    {
        RateMatrix Row(string code, decimal? g1, decimal? g7, int? maxDays = null) => new()
        {
            Kod = code, Ad = code, AracGrupKod = "EKO", Aktif = true, OnayDurumu = TariffApprovalStatus.Onayli,
            Gun1 = g1, Gun7 = g7, KiraSuresi = maxDays
        };

        // A row with a maximum duration still counts; a row without Gun7 does not (the report shows "Hesaplanmadı").
        Assert.Equal(70m, PotentialRevenueCalculation.DailyTariff([Row("A", 100, 70, maxDays: 5)], "EKO", null, D));
        Assert.Null(PotentialRevenueCalculation.DailyTariff([Row("B", 100, null)], "EKO", null, D));
    }

    [Fact]
    public async Task Yalnizca_onayli_ve_tarih_penceresi()
    {
        using var host = new TestHost(fx.AppConnectionString);
        using var scope = host.ScopeFor(Guid.NewGuid());
        var svc = scope.ServiceProvider.GetRequiredService<RateMatrixService>();
        await svc.CreateAsync(T("BEKLE", "WEB", approval: TariffApprovalStatus.Bekliyor, g3: 50));  // onaysız
        Assert.Null(await svc.ResolveAsync(new RateMatrisSorgu("WEB", null, null, D, 3)));   // çözülmez

        await svc.CreateAsync(T("YAZ", "ACENTA", g3: 90,
            start: new(2026, 6, 1, 0, 0, 0, TimeSpan.Zero), bit: new(2026, 8, 31, 0, 0, 0, TimeSpan.Zero)));
        Assert.NotNull(await svc.ResolveAsync(new RateMatrisSorgu("ACENTA", null, null, D, 3)));                   // 15 Tem içinde
        Assert.Null(await svc.ResolveAsync(new RateMatrisSorgu("ACENTA", null, null, new(2026, 10, 1, 0, 0, 0, TimeSpan.Zero), 3))); // dışında
    }

    /// <summary>Two rows for the same scope: the quote engine takes the lower Kod, whatever the validity window or creation
    /// order, and the price query must show the same row (it used to show 1,500 while the engine wrote 1,000).</summary>
    [Theory]
    [InlineData("A-GENERAL", "B-SUMMER", 1000)]
    [InlineData("B-GENERAL", "A-SUMMER", 1500)]
    public async Task Query_and_quote_engine_pick_the_same_row_when_two_match(string generalCode, string summerCode, int expected)
    {
        using var host = new TestHost(fx.AppConnectionString);
        using var scope = host.ScopeFor(Guid.NewGuid());
        var sp = scope.ServiceProvider;
        await sp.GetRequiredService<VehicleGroupService>().CreateAsync(new VehicleGroupInput { Kod = "EKO", Ad = "Ekonomik" });
        var svc = sp.GetRequiredService<RateMatrixService>();
        await svc.CreateAsync(T(generalCode, group: "EKO", g1: 1000));
        await svc.CreateAsync(T(summerCode, group: "EKO", g1: 1500, start: D.AddDays(-30), bit: D.AddDays(30)));

        var query = await svc.ResolveAsync(new RateMatrisSorgu(null, null, "EKO", D, 3));
        var quote = await sp.GetRequiredService<RentalQuoteEngine>().QuoteAsync(
            new QuoteRequest { AracGrupKod = "EKO", BasTar = D, BitTar = D.AddDays(3) });

        Assert.Equal(expected, query!.GunlukFiyat);
        Assert.Equal(expected, quote.GunlukUcret);
    }

    [Fact]
    public async Task Para_birimi_dogru_filtreler_yabanci_sizmaz()
    {
        // Adversarial Medium: para-null sorgu YALNIZ varsayılan (null-döviz) tarifeyi çözmeli;
        // yabancı-döviz tarife recency ile sızmamalı. Özel döviz sorgusu o dövizi çözer.
        using var host = new TestHost(fx.AppConnectionString);
        using var scope = host.ScopeFor(Guid.NewGuid());
        var svc = scope.ServiceProvider.GetRequiredService<RateMatrixService>();
        await svc.CreateAsync(T("DEFAULT", "WEB", g3: 90));               // ParaBirimi null (varsayılan)
        await svc.CreateAsync(T("EURTAR", "WEB", g3: 30, money: "EUR"));   // EUR (sonra yaratıldı → daha yeni)

        var moneyNull = await svc.ResolveAsync(new RateMatrisSorgu("WEB", null, null, D, 3));
        Assert.Equal("DEFAULT", moneyNull!.Kod);   // yabancı-döviz SIZMADI (recency'ye rağmen)
        Assert.Equal(90m, moneyNull.GunlukFiyat);

        var euro = await svc.ResolveAsync(new RateMatrisSorgu("WEB", null, null, D, 3, ParaBirimi: "eur"));
        Assert.Equal("EURTAR", euro!.Kod);         // EUR sorgu → EUR tarife (case-insensitive)
        Assert.Equal(30m, euro.GunlukFiyat);
        Assert.Equal("EUR", euro.ParaBirimi);
    }

    [Fact]
    public async Task Cross_tenant_izole()
    {
        using var host = new TestHost(fx.AppConnectionString);
        using var sA = host.ScopeFor(Guid.NewGuid());
        await sA.ServiceProvider.GetRequiredService<RateMatrixService>()
            .CreateAsync(T("WEB-EKO", "WEB", g3: 90));

        using var sB = host.ScopeFor(Guid.NewGuid()); // B, A'nın tarifesini görmez
        Assert.Null(await sB.ServiceProvider.GetRequiredService<RateMatrixService>()
            .ResolveAsync(new RateMatrisSorgu("WEB", null, null, D, 3)));
    }
}
