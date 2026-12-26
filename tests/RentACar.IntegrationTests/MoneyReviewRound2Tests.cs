using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RentACar.Application.Bookings;
using RentACar.Application.Common;
using RentACar.Application.ExchangeRates;
using RentACar.Application.Finance;
using RentACar.Application.InvoicePeriods;
using RentACar.Application.Vehicles;
using RentACar.Domain.Common;
using RentACar.Domain.Entities;
using RentACar.Domain.Enums;
using RentACar.Infrastructure.Persistence;
using RentACar.IntegrationTests.Infrastructure;

namespace RentACar.IntegrationTests;

/// <summary>Second and third adversarial money review. Expected values are set by hand from the scenario, never read from the code.</summary>
[Collection("postgres")]
public sealed class MoneyReviewRound2Tests(PostgresFixture fx)
{
    private static DateTimeOffset At(int year, int month, int day, int hour = 0)
        => new DateTimeOffset(year, month, day, hour, 0, 0, TimeSpan.FromHours(3)).ToUniversalTime();

    private static Task RateAsync(IServiceProvider sp, string code, decimal rate)
        => sp.GetRequiredService<FixedExchangeRateService>().UpsertAsync(new FixedExchangeRateInput { Kod = code, Kur = rate, Aktif = true });

    private static async Task<T> DbAsync<T>(IServiceProvider sp, Func<AppDbContext, Task<T>> read)
    {
        await using var db = await sp.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();
        return await read(db);
    }

    private static async Task<string> TryAsync(Func<Task> action)
        => (await Record.ExceptionAsync(action))?.Message ?? "ok";

    private static AccountLedgerEntry Row(LedgerDirection direction, decimal amount, string currency, decimal rate, int minute) => new()
    {
        EntryDateUtc = At(2026, 1, 1).AddMinutes(minute), AccountType = LedgerAccountType.Depozito, Direction = direction,
        Amount = new Money(amount, currency, rate), SourceType = "Depozito", SourceId = Guid.NewGuid(), Description = "row"
    };

    // ------------------------------------------------------------------ deposits

    /// <summary>One deposit at one rate, then a TRY refund. What the program itself says is still held must be refundable,
    /// and the only rate the deposit was ever taken at must be accepted when typed.</summary>
    [Fact]
    public void Held_amount_is_refundable_and_keeps_the_only_taking_rate()
    {
        var (cases, refused, rateMoved, example) = (0, 0, 0, "");
        foreach (var amount in new[] { 50m, 100m, 200m, 250m, 300m, 1000m, 5000m })
        foreach (var rate in new[] { 30m, 40m, 42.35m, 47.1234m })
        foreach (var tryRefund in new[] { 100m, 500m, 1000m, 1250m })
        {
            if (tryRefund >= amount * rate) continue;
            cases++;
            var (held, booked) = DepositHoldings.Held(
                [Row(LedgerDirection.Credit, amount, "EUR", rate, 0), Row(LedgerDirection.Debit, tryRefund, "TRY", 1m, 1)], "EUR");
            var kept = amount * rate - tryRefund;
            if (held * booked > kept) { refused++; example = $"{amount} EUR@{rate} - {tryRefund} TRY: held {held}@{booked} = {held * booked} > {kept}"; }
            if (booked != rate) rateMoved++;
        }
        Assert.True(refused == 0 && rateMoved == 0, $"{cases} cases: full refund refused {refused}, rate moved {rateMoved}; {example}");
    }

    [Fact]
    public async Task Remaining_deposit_after_a_try_refund_can_be_refunded_in_full()
    {
        using var host = new TestHost(fx.AppConnectionString);
        using var scope = host.ScopeFor(Guid.NewGuid());
        var sp = scope.ServiceProvider;
        var customer = await TestCustomer.NewAsync(sp);
        var dep = sp.GetRequiredService<DepositService>();
        await RateAsync(sp, "EUR", 30m);
        await dep.GetAsync(customer, 100m, LedgerAccountType.Kasa, "EUR");
        await dep.RefundAsync(customer, 1000m, LedgerAccountType.Kasa);

        // By hand: 3,000 - 1,000 = 2,000 TRY = 66.6666… EUR at 30, rounded down to 4 decimals.
        Assert.Equal("İşlem tutarı (66.67 EUR) tutulan depozitoyu (66.6666 EUR) aşamaz.".Replace(',', '.'),
            (await TryAsync(() => dep.RefundAsync(customer, 66.67m, LedgerAccountType.Kasa, "EUR"))).Replace(',', '.'));
        Assert.Equal("ok", await TryAsync(() => dep.RefundAsync(customer, 10m, LedgerAccountType.Kasa, "EUR", 30m)));
        Assert.Equal("ok", await TryAsync(() => dep.RefundAsync(customer, 56.6666m, LedgerAccountType.Kasa, "EUR")));
        Assert.Equal(0m, await dep.GetBalanceAsync(customer));

        // The remainder of 0.002 TRY does not touch the next deposit.
        await dep.GetAsync(customer, 100m, LedgerAccountType.Kasa, "EUR");
        Assert.Equal("ok", await TryAsync(() => dep.RefundAsync(customer, 100m, LedgerAccountType.Kasa, "EUR")));
    }

    /// <summary>200 EUR at the TCMB rate 47.1234, then 1,250 TRY back: 47.1234 is still the only rate this deposit ever had.</summary>
    [Fact]
    public async Task Typed_taking_rate_is_accepted_after_a_try_refund()
    {
        using var host = new TestHost(fx.AppConnectionString);
        using var scope = host.ScopeFor(Guid.NewGuid());
        var sp = scope.ServiceProvider;
        var customer = await TestCustomer.NewAsync(sp);
        var dep = sp.GetRequiredService<DepositService>();
        await dep.GetAsync(customer, 200m, LedgerAccountType.Kasa, "EUR", 47.1234m);
        await dep.RefundAsync(customer, 1250m, LedgerAccountType.Kasa);

        Assert.Equal("ok", await TryAsync(() => dep.RefundAsync(customer, 1m, LedgerAccountType.Kasa, "EUR", 47.1234m)));
    }

    /// <summary>100.55 EUR x 47.1234 = 4,738.25787: the screen shows 4,738.26 held, so 4,738.26 TRY must be refundable.</summary>
    [Fact]
    public async Task Shown_deposit_balance_is_refundable_in_try()
    {
        using var host = new TestHost(fx.AppConnectionString);
        using var scope = host.ScopeFor(Guid.NewGuid());
        var sp = scope.ServiceProvider;
        var customer = await TestCustomer.NewAsync(sp);
        var dep = sp.GetRequiredService<DepositService>();
        await dep.GetAsync(customer, 100.55m, LedgerAccountType.Kasa, "EUR", 47.1234m);
        Assert.Equal(4738.26m, await dep.GetBalanceAsync(customer));

        Assert.Equal("ok", await TryAsync(() => dep.RefundAsync(customer, 4738.26m, LedgerAccountType.Kasa)));
    }

    /// <summary>100 EUR @40 and 100 USD @30 held; the USD part is paid back as 3,000 TRY. 4,000 TRY stays held, exactly the EUR part.</summary>
    [Fact]
    public async Task Try_refund_of_one_currency_leaves_the_other_currency_refundable()
    {
        using var host = new TestHost(fx.AppConnectionString);
        using var scope = host.ScopeFor(Guid.NewGuid());
        var sp = scope.ServiceProvider;
        var customer = await TestCustomer.NewAsync(sp);
        var dep = sp.GetRequiredService<DepositService>();
        await RateAsync(sp, "EUR", 40m);
        await RateAsync(sp, "USD", 30m);
        await dep.GetAsync(customer, 100m, LedgerAccountType.Kasa, "EUR");
        await dep.GetAsync(customer, 100m, LedgerAccountType.Kasa, "USD");
        await dep.RefundAsync(customer, 3000m, LedgerAccountType.Kasa);
        Assert.Equal(4000m, await dep.GetBalanceAsync(customer));

        Assert.Equal("ok", await TryAsync(() => dep.RefundAsync(customer, 100m, LedgerAccountType.Kasa, "EUR")));
    }

    /// <summary>The customer never left a deposit, so nothing may leave the cash box as a deposit refund.</summary>
    [Theory]
    [InlineData("USD", 4999, 0.000001)]
    [InlineData("USD", 1000, 0.0000001)]
    [InlineData("TRY", 0.0049, null)]
    public async Task No_deposit_means_no_refund(string currency, double amount, double? rate)
    {
        using var host = new TestHost(fx.AppConnectionString);
        using var scope = host.ScopeFor(Guid.NewGuid());
        var sp = scope.ServiceProvider;
        var customer = await TestCustomer.NewAsync(sp);
        var dep = sp.GetRequiredService<DepositService>();

        var result = await TryAsync(() => dep.RefundAsync(customer, (decimal)amount, LedgerAccountType.Kasa, currency, (decimal?)rate));

        var rows = await DbAsync(sp, db => db.AccountLedgerEntries.AsNoTracking()
            .Where(e => e.AccountType == LedgerAccountType.Depozito && e.AccountRef == customer).ToListAsync());
        Assert.True(rows.Count == 0, $"{result}; written: {string.Join(", ", rows.Select(r => $"{r.Amount.Amount} {r.Amount.Currency} @{r.Amount.Rate}"))}");
    }

    /// <summary>100.55 EUR x 47.1234 = 4,738.25787, closed with the shown 4,738.26 TRY (0.00213 too much). Then 50 EUR x 47.1233
    /// = 2,356.165 is left: those 50 EUR are the customer's own and must be refundable.</summary>
    [Fact]
    public async Task Cent_remainder_of_a_closed_deposit_does_not_block_the_next_one()
    {
        using var host = new TestHost(fx.AppConnectionString);
        using var scope = host.ScopeFor(Guid.NewGuid());
        var sp = scope.ServiceProvider;
        var customer = await TestCustomer.NewAsync(sp);
        var dep = sp.GetRequiredService<DepositService>();
        await dep.GetAsync(customer, 100.55m, LedgerAccountType.Kasa, "EUR", 47.1234m);
        await dep.RefundAsync(customer, 4738.26m, LedgerAccountType.Kasa);
        Assert.Equal(0m, await dep.GetBalanceAsync(customer));

        await dep.GetAsync(customer, 50m, LedgerAccountType.Kasa, "EUR", 47.1233m);
        Assert.Equal("ok", await TryAsync(() => dep.RefundAsync(customer, 50m, LedgerAccountType.Kasa, "EUR")));
    }

    // ------------------------------------------------------------------ calendar

    private static async Task<Guid> RentalAsync(IServiceProvider sp, DateTimeOffset start, DateTimeOffset end)
    {
        var vehicle = await sp.GetRequiredService<VehicleService>().CreateAsync(new VehicleInput { Plaka = "34 RT " + Random.Shared.Next(1000, 9999) });
        return await sp.GetRequiredService<RentalService>().CreateDirectAsync(new BookingInput
        { MusteriId = await TestCustomer.NewAsync(sp), VehicleId = vehicle, BasTar = start, BitTar = end, GunlukUcret = 100m });
    }

    private static Task<List<FaturaDonemi>> PeriodsAsync(IServiceProvider sp, Guid rental)
        => DbAsync(sp, db => db.FaturaDonemleri.AsNoTracking().Where(p => p.RentalId == rental).OrderBy(p => p.DonemSira).ToListAsync());

    private static string Show(IEnumerable<FaturaDonemi> periods) => string.Join(" | ", periods.Select(p =>
        $"{p.DonemSira} {p.DonemBas.ToOffset(TimeSpan.FromHours(3)):dd.MM HH}-{p.DonemBit.ToOffset(TimeSpan.FromHours(3)):dd.MM HH} {p.Durum} {p.KesilenTutar}"));

    /// <summary>1 March - 10 May (70 days x 100 = 7,000): all three periods issued, then extended to 20 May. The extra
    /// 10 days (1,000) must be waiting as a period, otherwise nobody bills them.</summary>
    [Fact]
    public async Task Extension_after_the_last_period_was_issued_plans_the_extra_days()
    {
        using var host = new TestHost(fx.AppConnectionString);
        using var scope = host.ScopeFor(Guid.NewGuid());
        var sp = scope.ServiceProvider;
        var id = await RentalAsync(sp, At(2027, 3, 1, 10), At(2027, 5, 10, 10));
        var invoices = sp.GetRequiredService<InvoiceService>();
        for (var i = 1; i <= 3; i++) await invoices.CreatePeriodInvoiceAsync(id, i);

        await sp.GetRequiredService<RentalService>().ExtendAsync(id, At(2027, 5, 20, 10));

        var last = (await PeriodsAsync(sp, id))[^1];
        Assert.Equal((4, At(2027, 5, 10, 10), At(2027, 5, 20, 10), InvoicePeriodStatus.Planlandi), (last.DonemSira, last.DonemBas, last.DonemBit, last.Durum));
        await invoices.CreatePeriodInvoiceAsync(id, 4);
        var issued = await PeriodsAsync(sp, id);
        Assert.True(issued.Sum(p => p.KesilenTutar) == 8000m && issued[^1].KesilenTutar == 1000m, Show(issued));
    }

    /// <summary>Period 3 (1 - 10 May) is being issued while the rental is extended to 20 May: the renewal waits for the invoice
    /// and then plans 10 - 20 May. Without the lock it replaced the period under the invoice.</summary>
    [Fact]
    public async Task Extension_waits_for_the_period_invoice_being_issued()
    {
        using var host = new TestHost(fx.AppConnectionString);
        var tenant = Guid.NewGuid();
        using var scope = host.ScopeFor(tenant);
        var sp = scope.ServiceProvider;
        var id = await RentalAsync(sp, At(2027, 3, 1, 10), At(2027, 5, 10, 10));
        var invoices = sp.GetRequiredService<InvoiceService>();
        await invoices.CreatePeriodInvoiceAsync(id, 1);
        await invoices.CreatePeriodInvoiceAsync(id, 2);

        Task extension;
        await using (var db = await sp.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync())
        {
            await using var issuing = await db.Database.BeginTransactionAsync();
            await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({$"fatura:{tenant}:{id}"}, 42))");
            extension = Task.Run(() => sp.GetRequiredService<RentalService>().ExtendAsync(id, At(2027, 5, 20, 10)));
            Assert.NotSame(extension, await Task.WhenAny(extension, Task.Delay(TimeSpan.FromSeconds(1))));
            Assert.Equal(1, await db.FaturaDonemleri.Where(p => p.RentalId == id && p.DonemSira == 3).ExecuteUpdateAsync(u => u
                .SetProperty(p => p.Durum, InvoicePeriodStatus.Kesildi).SetProperty(p => p.KesilenTutar, 900m)));
            await issuing.CommitAsync();
        }
        await extension;

        var last = (await PeriodsAsync(sp, id))[^1];
        Assert.Equal((4, At(2027, 5, 10, 10), At(2027, 5, 20, 10), InvoicePeriodStatus.Planlandi), (last.DonemSira, last.DonemBas, last.DonemBit, last.Durum));
    }

    /// <summary>The next months keep the day of month of the start: 10 May - 1 June, then 1 - 20 June.</summary>
    [Fact]
    public void Continued_plan_returns_to_the_month_anchor()
    {
        FaturaDonemi Period(int sequence, DateTimeOffset start, DateTimeOffset end) => new() { DonemSira = sequence, DonemBas = start, DonemBit = end };
        var plan = new[]
        {
            Period(1, At(2027, 3, 1), At(2027, 4, 1)), Period(2, At(2027, 4, 1), At(2027, 5, 1)),
            Period(3, At(2027, 5, 1), At(2027, 6, 1)), Period(4, At(2027, 6, 1), At(2027, 6, 20)),
        };

        var rest = InvoicePeriodPlanService.ContinuePlan(plan,
            [Period(1, At(2027, 3, 1), At(2027, 4, 1)), Period(2, At(2027, 4, 1), At(2027, 5, 1)), Period(3, At(2027, 5, 1), At(2027, 5, 10))]);

        Assert.Equal([(4, At(2027, 5, 10), At(2027, 6, 1)), (5, At(2027, 6, 1), At(2027, 6, 20))], rest.Select(p => (p.DonemSira, p.DonemBas, p.DonemBit)));
    }

    /// <summary>Same through a plan stored by the old code: 1 March 00:00 Istanbul was 28 February in UTC, so the old plan
    /// had a third period 29-30 April. Two periods issued, then extended by one day.</summary>
    [Fact]
    public async Task Extension_of_a_rental_with_an_old_utc_plan_keeps_the_tail()
    {
        using var host = new TestHost(fx.AppConnectionString);
        using var scope = host.ScopeFor(Guid.NewGuid());
        var sp = scope.ServiceProvider;
        var id = await RentalAsync(sp, At(2027, 3, 1), At(2027, 4, 30));
        await DbAsync(sp, async db =>
        {
            var rows = await db.FaturaDonemleri.Where(p => p.RentalId == id).OrderBy(p => p.DonemSira).ToListAsync();
            Assert.Equal(2, rows.Count);
            rows[0].DonemBit = rows[1].DonemBas = At(2027, 3, 29);
            rows[1].DonemBit = At(2027, 4, 29);
            db.FaturaDonemleri.Add(new FaturaDonemi { RentalId = id, DonemSira = 3, DonemBas = At(2027, 4, 29), DonemBit = At(2027, 4, 30) });
            return await db.SaveChangesAsync();
        });
        var invoices = sp.GetRequiredService<InvoiceService>();
        for (var i = 1; i <= 2; i++) await invoices.CreatePeriodInvoiceAsync(id, i);

        await sp.GetRequiredService<RentalService>().ExtendAsync(id, At(2027, 5, 1));

        await invoices.CreatePeriodInvoiceAsync(id, 3);
        var periods = await PeriodsAsync(sp, id);
        Assert.True(periods.Count == 3 && periods.Sum(p => p.KesilenTutar) == 6100m, Show(periods)); // 61 days x 100
    }

    /// <summary>1 April 10:00 - 31 May 01:00: 60 days x 100 = 6,000, two periods of 30 local days each.</summary>
    [Fact]
    public async Task Two_equal_local_periods_get_equal_amounts()
    {
        using var host = new TestHost(fx.AppConnectionString);
        using var scope = host.ScopeFor(Guid.NewGuid());
        var sp = scope.ServiceProvider;
        var id = await RentalAsync(sp, At(2027, 4, 1, 10), At(2027, 5, 31, 1));

        var preview = await sp.GetRequiredService<InvoicePeriodPlanService>().PreviewAsync(id);

        Assert.Equal([3000m, 3000m], preview.Select(p => p.Tahakkuk));
    }
}
