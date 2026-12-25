using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RentACar.Application.Common;
using RentACar.Application.Customers;
using RentACar.Application.ExchangeRates;
using RentACar.Application.Finance;
using RentACar.Application.Periods;
using RentACar.Application.Reporting;
using RentACar.Domain.Enums;
using RentACar.Infrastructure.Persistence;
using RentACar.IntegrationTests.Infrastructure;

namespace RentACar.IntegrationTests;

/// <summary>
/// roadmap I3 — depozito al/iade/mahsup (PARA). BAĞIMSIZ ORACLE: al 1000 → depozito 1000; mahsup 400 →
/// depozito 600 / cari −400; iade 600 → depozito 0. İade tutulanı aşamaz; dönem-kilidi; idempotency.
/// </summary>
[Collection("postgres")]
public sealed class DepozitoTests(PostgresFixture fx)
{
    private static async Task<Guid> Account(IServiceProvider sp)
        => await sp.GetRequiredService<CustomerService>().CreateAsync(new CustomerInput { Tip = CustomerType.Bireysel, Ad = "Depozito Cari" });

    [Fact]
    public async Task Al_mahsup_iade_yasam_dongusu()
    {
        using var host = new TestHost(fx.AppConnectionString);
        using var scope = host.ScopeFor(Guid.NewGuid());
        var sp = scope.ServiceProvider;
        var account = await Account(sp);
        var dep = sp.GetRequiredService<DepositService>();
        var cash = sp.GetRequiredService<CashService>();

        await dep.GetAsync(account, 1000m, LedgerAccountType.Kasa);
        Assert.Equal(1000m, await dep.GetBalanceAsync(account));   // tutulan depozito
        Assert.Equal(0m, await cash.GetAccountBalanceAsync(account)); // al cari'ye dokunmaz

        await dep.OffsetAsync(account, 400m);
        Assert.Equal(600m, await dep.GetBalanceAsync(account));     // 1000 − 400
        Assert.Equal(-400m, await cash.GetAccountBalanceAsync(account)); // cari alacaklandı (borç azaldı)

        await dep.RefundAsync(account, 600m, LedgerAccountType.Kasa);
        Assert.Equal(0m, await dep.GetBalanceAsync(account));       // tüm depozito iade
    }

    [Fact]
    public async Task Iade_tutulani_asamaz()
    {
        using var host = new TestHost(fx.AppConnectionString);
        using var scope = host.ScopeFor(Guid.NewGuid());
        var sp = scope.ServiceProvider;
        var account = await Account(sp);
        var dep = sp.GetRequiredService<DepositService>();
        await dep.GetAsync(account, 500m, LedgerAccountType.Kasa);
        await Assert.ThrowsAsync<RentACar.Application.Common.ValidationException>(
            () => dep.RefundAsync(account, 600m, LedgerAccountType.Kasa)); // tutulan 500
    }

    [Fact]
    public async Task Donem_kilidi_engeller()
    {
        using var host = new TestHost(fx.AppConnectionString);
        using var scope = host.ScopeFor(Guid.NewGuid());
        var sp = scope.ServiceProvider;
        var account = await Account(sp);
        await sp.GetRequiredService<PeriodLockService>().LockAsync(new DateTimeOffset(2099, 1, 1, 0, 0, 0, TimeSpan.Zero));
        await Assert.ThrowsAsync<RentACar.Application.Common.ValidationException>(
            () => sp.GetRequiredService<DepositService>().GetAsync(account, 100m, LedgerAccountType.Kasa));
    }

    // Denetim O10a — negatif/sıfır tutar ve kur guard'ları: hepsi ValidationException,
    // depozito bakiyesi 0 KALIR (hiçbir kayıt sızmadı).
    [Fact]
    public async Task Negatif_veya_sifir_tutar_ve_kur_reddedilir()
    {
        using var host = new TestHost(fx.AppConnectionString);
        using var scope = host.ScopeFor(Guid.NewGuid());
        var sp = scope.ServiceProvider;
        var account = await Account(sp);
        var dep = sp.GetRequiredService<DepositService>();

        await Assert.ThrowsAsync<RentACar.Application.Common.ValidationException>(
            () => dep.GetAsync(account, 0m, LedgerAccountType.Kasa));            // tutar = 0
        await Assert.ThrowsAsync<RentACar.Application.Common.ValidationException>(
            () => dep.GetAsync(account, -100m, LedgerAccountType.Kasa));         // tutar < 0
        await Assert.ThrowsAsync<RentACar.Application.Common.ValidationException>(
            () => dep.GetAsync(account, 100m, LedgerAccountType.Kasa, "USD", 0m));   // kur = 0
        await Assert.ThrowsAsync<RentACar.Application.Common.ValidationException>(
            () => dep.GetAsync(account, 100m, LedgerAccountType.Kasa, "USD", -35m)); // kur < 0

        Assert.Equal(0m, await dep.GetBalanceAsync(account)); // hiçbir şey yazılmadı
    }

    private static Task RateAsync(IServiceProvider sp, decimal rate)
        => sp.GetRequiredService<FixedExchangeRateService>().UpsertAsync(new FixedExchangeRateInput { Kod = "EUR", Kur = rate, Aktif = true });

    /// <summary>100 EUR taken at 40 is refunded as 100 EUR whatever the rate is: never more, and after the full refund both
    /// the currency and the TRY value are zero.</summary>
    [Theory]
    [InlineData(45)] // rate went up: the customer's own 100 EUR used to be refused because 4,500 > 4,000
    [InlineData(35)] // rate went down: 114 EUR used to be refundable
    public async Task Fx_deposit_is_refunded_in_the_same_currency_amount_when_the_rate_changes(int newRate)
    {
        using var host = new TestHost(fx.AppConnectionString);
        using var scope = host.ScopeFor(Guid.NewGuid());
        var sp = scope.ServiceProvider;
        var account = await Account(sp);
        var dep = sp.GetRequiredService<DepositService>();
        await RateAsync(sp, 40m);
        await dep.GetAsync(account, 100m, LedgerAccountType.Kasa, "EUR");
        await RateAsync(sp, newRate);

        await Assert.ThrowsAsync<ValidationException>(() => dep.RefundAsync(account, 101m, LedgerAccountType.Kasa, "EUR"));
        await dep.RefundAsync(account, 40m, LedgerAccountType.Kasa, "EUR");
        Assert.Equal(2400m, await dep.GetBalanceAsync(account)); // 60 EUR left × 40
        await dep.RefundAsync(account, 60m, LedgerAccountType.Kasa, "EUR");

        Assert.Equal(0m, await dep.GetBalanceAsync(account));
        await Assert.ThrowsAsync<ValidationException>(() => dep.RefundAsync(account, 1m, LedgerAccountType.Kasa, "EUR"));
    }

    /// <summary>Currency taken at different rates leaves at the average: (100×40 + 50×41) / 150 = 40.333… The rounding
    /// remainder leaves no ghost balance in the deposit list.</summary>
    [Fact]
    public async Task Deposit_taken_at_different_rates_is_zero_after_a_full_refund()
    {
        using var host = new TestHost(fx.AppConnectionString);
        using var scope = host.ScopeFor(Guid.NewGuid());
        var sp = scope.ServiceProvider;
        var account = await Account(sp);
        var dep = sp.GetRequiredService<DepositService>();
        await RateAsync(sp, 40m);
        await dep.GetAsync(account, 100m, LedgerAccountType.Kasa, "EUR");
        await RateAsync(sp, 41m);
        await dep.GetAsync(account, 50m, LedgerAccountType.Kasa, "EUR");

        await dep.RefundAsync(account, 150m, LedgerAccountType.Kasa, "EUR");

        Assert.Equal(0m, await dep.GetBalanceAsync(account));
        Assert.DoesNotContain(account, (await dep.GetBalancesAsync()).Keys);
    }

    /// <summary>A resent refund is the same operation even if the rate changed meanwhile; a different typed rate is refused.</summary>
    [Fact]
    public async Task Fx_refund_resend_and_typed_rate()
    {
        using var host = new TestHost(fx.AppConnectionString);
        using var scope = host.ScopeFor(Guid.NewGuid());
        var sp = scope.ServiceProvider;
        var account = await Account(sp);
        var dep = sp.GetRequiredService<DepositService>();
        await RateAsync(sp, 40m);
        await dep.GetAsync(account, 100m, LedgerAccountType.Kasa, "EUR");
        await RateAsync(sp, 45m);

        var ex = await Assert.ThrowsAsync<ValidationException>(() => dep.RefundAsync(account, 50m, LedgerAccountType.Kasa, "EUR", 45m));
        Assert.Equal("kur", ex.Alan);
        await dep.RefundAsync(account, 50m, LedgerAccountType.Kasa, "EUR", 40m); // typing the booked rate is allowed

        var key = Guid.NewGuid();
        await dep.RefundAsync(account, 50m, LedgerAccountType.Kasa, "EUR", operationKey: key);
        await RateAsync(sp, 47m);
        await dep.RefundAsync(account, 50m, LedgerAccountType.Kasa, "EUR", operationKey: key); // same operation
        Assert.Equal(0m, await dep.GetBalanceAsync(account));
        await Assert.ThrowsAsync<DuplicateOperationException>(
            () => dep.RefundAsync(account, 49m, LedgerAccountType.Kasa, "EUR", operationKey: key)); // different content
    }

    /// <summary>Forfeit and offset use the booked rate too: 100 EUR @40 → 60 EUR forfeit = 2,400 income, 40 EUR offset = 1,600 credit.</summary>
    [Fact]
    public async Task Fx_forfeit_and_offset_use_the_booked_rate()
    {
        using var host = new TestHost(fx.AppConnectionString);
        using var scope = host.ScopeFor(Guid.NewGuid());
        var sp = scope.ServiceProvider;
        var account = await Account(sp);
        var dep = sp.GetRequiredService<DepositService>();
        await RateAsync(sp, 40m);
        await dep.GetAsync(account, 100m, LedgerAccountType.Kasa, "EUR");
        await RateAsync(sp, 45m);

        await dep.ForfeitAsync(account, 60m, "EUR");
        await dep.OffsetAsync(account, 40m, "EUR");

        Assert.Equal(2400m, (await sp.GetRequiredService<ReportService>().GetRevenueExpenseAsync()).GelirToplam);
        Assert.Equal(-1600m, await sp.GetRequiredService<CashService>().GetAccountBalanceAsync(account));
        Assert.Equal(0m, await dep.GetBalanceAsync(account));
        await using var db = await sp.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();
        Assert.Equal(40m, (await db.DepozitoIratlar.AsNoTracking().SingleAsync()).Kur);
    }

    /// <summary>An FX deposit can still be refunded in TRY up to its TRY value (existing rule): 100 EUR @40 → at most 4,000 TRY.</summary>
    [Fact]
    public async Task Fx_deposit_can_be_refunded_in_try()
    {
        using var host = new TestHost(fx.AppConnectionString);
        using var scope = host.ScopeFor(Guid.NewGuid());
        var sp = scope.ServiceProvider;
        var account = await Account(sp);
        var dep = sp.GetRequiredService<DepositService>();
        await RateAsync(sp, 40m);
        await dep.GetAsync(account, 100m, LedgerAccountType.Kasa, "EUR");

        await Assert.ThrowsAsync<ValidationException>(() => dep.RefundAsync(account, 4001m, LedgerAccountType.Kasa));
        await dep.RefundAsync(account, 4000m, LedgerAccountType.Kasa);
        Assert.Equal(0m, await dep.GetBalanceAsync(account));
        await Assert.ThrowsAsync<ValidationException>(() => dep.RefundAsync(account, 1m, LedgerAccountType.Kasa, "EUR"));
    }

    [Fact]
    public async Task Idempotency_anahtar()
    {
        using var host = new TestHost(fx.AppConnectionString);
        using var scope = host.ScopeFor(Guid.NewGuid());
        var sp = scope.ServiceProvider;
        var account = await Account(sp);
        var dep = sp.GetRequiredService<DepositService>();
        var key = Guid.NewGuid();
        await dep.GetAsync(account, 1000m, LedgerAccountType.Kasa, operationKey: key);
        await dep.GetAsync(account, 1000m, LedgerAccountType.Kasa, operationKey: key); // çift-submit
        Assert.Equal(1000m, await dep.GetBalanceAsync(account)); // çiftlenmedi
    }
}
