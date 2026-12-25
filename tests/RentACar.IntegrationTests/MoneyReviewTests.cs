using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RentACar.Application.Bookings;
using RentACar.Application.Common;
using RentACar.Application.Customers;
using RentACar.Application.ExchangeRates;
using RentACar.Application.Finance;
using RentACar.Application.FinancialAccounts;
using RentACar.Application.Pricing;
using RentACar.Application.RateMatrices;
using RentACar.Application.TenantSettings;
using RentACar.Application.VehicleGroups;
using RentACar.Application.Vehicles;
using RentACar.Domain.Common;
using RentACar.Domain.Entities;
using RentACar.Domain.Enums;
using RentACar.Infrastructure.Persistence;
using RentACar.IntegrationTests.Infrastructure;

namespace RentACar.IntegrationTests;

/// <summary>Findings of the independent money review, kept as tests. Expected values are set by hand.</summary>
[Collection("postgres")]
public sealed class MoneyReviewTests(PostgresFixture fx)
{
    private static Task RateAsync(IServiceProvider sp, string code, decimal rate)
        => sp.GetRequiredService<FixedExchangeRateService>().UpsertAsync(new FixedExchangeRateInput { Kod = code, Kur = rate, Aktif = true });

    private static async Task<List<AccountLedgerEntry>> DepositRowsAsync(IServiceProvider sp, Guid customer)
    {
        await using var db = await sp.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();
        return await db.AccountLedgerEntries.AsNoTracking()
            .Where(e => e.AccountType == LedgerAccountType.Depozito && e.AccountRef == customer).ToListAsync();
    }

    /// <summary>Row pair the old code wrote: an outflow at the day's rate (it only compared TRY values).</summary>
    private static async Task OldRefundAsync(IServiceProvider sp, Guid customer, decimal amount, decimal rate)
    {
        await using var db = await sp.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();
        var id = Guid.NewGuid();
        AccountLedgerEntry Row(LedgerAccountType type, Guid? reference, LedgerDirection direction) => new()
        {
            EntryDateUtc = DateTimeOffset.UtcNow, AccountType = type, AccountRef = reference, Direction = direction,
            Amount = new Money(amount, "EUR", rate), SourceType = "DepozitoIade", SourceId = id, Description = "old refund"
        };
        db.AccountLedgerEntries.AddRange(
            Row(LedgerAccountType.Depozito, customer, LedgerDirection.Debit), Row(LedgerAccountType.Kasa, null, LedgerDirection.Credit));
        await db.SaveChangesAsync();
    }

    /// <summary>First deposit 100 EUR @40 fully closed with a 4,000 TRY refund (allowed). Later the customer leaves another
    /// 100 EUR: those 100 EUR, and only those, must be refundable, and nothing may stay held.</summary>
    [Theory]
    [InlineData(30)]
    [InlineData(50)]
    public async Task New_fx_deposit_after_a_closed_try_refund_is_refundable_in_full(int newRate)
    {
        using var host = new TestHost(fx.AppConnectionString);
        using var scope = host.ScopeFor(Guid.NewGuid());
        var sp = scope.ServiceProvider;
        var customer = await TestCustomer.NewAsync(sp);
        var dep = sp.GetRequiredService<DepositService>();
        await RateAsync(sp, "EUR", 40m);
        await dep.GetAsync(customer, 100m, LedgerAccountType.Kasa, "EUR");
        await dep.RefundAsync(customer, 4000m, LedgerAccountType.Kasa);
        Assert.Equal(0m, await dep.GetBalanceAsync(customer));

        await RateAsync(sp, "EUR", newRate);
        await dep.GetAsync(customer, 100m, LedgerAccountType.Kasa, "EUR");
        await dep.RefundAsync(customer, 100m, LedgerAccountType.Kasa, "EUR");

        Assert.Equal(0m, await dep.GetBalanceAsync(customer));
    }

    /// <summary>100 EUR @40 is refunded as 114 USD @35 (3,990 TRY, allowed). Later 120 USD @30 is taken: the customer's own
    /// 120 USD must be refundable and every posted rate must be positive.</summary>
    [Fact]
    public async Task Deposit_refunded_in_a_third_currency_does_not_poison_a_later_deposit_in_that_currency()
    {
        using var host = new TestHost(fx.AppConnectionString);
        using var scope = host.ScopeFor(Guid.NewGuid());
        var sp = scope.ServiceProvider;
        var customer = await TestCustomer.NewAsync(sp);
        var dep = sp.GetRequiredService<DepositService>();
        await RateAsync(sp, "EUR", 40m);
        await RateAsync(sp, "USD", 35m);
        await dep.GetAsync(customer, 100m, LedgerAccountType.Kasa, "EUR");
        await dep.RefundAsync(customer, 114m, LedgerAccountType.Kasa, "USD");
        await RateAsync(sp, "USD", 30m);
        await dep.GetAsync(customer, 120m, LedgerAccountType.Kasa, "USD");

        var small = await Record.ExceptionAsync(() => dep.RefundAsync(customer, 6m, LedgerAccountType.Kasa, "USD"));
        var rest = await Record.ExceptionAsync(() => dep.RefundAsync(customer, 114m, LedgerAccountType.Kasa, "USD"));

        var rates = string.Join(", ", (await DepositRowsAsync(sp, customer)).Select(e => $"{e.Direction} {e.Amount}"));
        Assert.True(small is null && rest is null && (await DepositRowsAsync(sp, customer)).All(e => e.Amount.Rate > 0m),
            $"6 USD: {small?.Message ?? "ok"} | 114 USD: {rest?.Message ?? "ok"} | rows: {rates}");
    }

    /// <summary>Data from before the change: 100 EUR @40 (+ optionally 1,000 TRY) held, part of it refunded at 50.</summary>
    [Theory]
    [InlineData(1000, 95, 5, true, 50)] // 5,000 − 4,750 = 250 held; 5 EUR × 40 = 200 leaves 50
    [InlineData(0, 80, 20, false, 0)]   // 4,000 − 4,000 = 0 held: nothing left to refund
    public async Task Outflow_after_an_old_refund_at_another_rate_uses_the_taking_rate(
        int tryDeposit, int oldRefund, int remaining, bool accepted, int left)
    {
        using var host = new TestHost(fx.AppConnectionString);
        using var scope = host.ScopeFor(Guid.NewGuid());
        var sp = scope.ServiceProvider;
        var customer = await TestCustomer.NewAsync(sp);
        var dep = sp.GetRequiredService<DepositService>();
        await RateAsync(sp, "EUR", 40m);
        await dep.GetAsync(customer, 100m, LedgerAccountType.Kasa, "EUR");
        if (tryDeposit > 0) await dep.GetAsync(customer, tryDeposit, LedgerAccountType.Kasa);
        await OldRefundAsync(sp, customer, oldRefund, 50m);

        var refund = await Record.ExceptionAsync(() => dep.RefundAsync(customer, remaining, LedgerAccountType.Kasa, "EUR"));

        Assert.Equal(accepted, refund is null);
        Assert.Equal(left, await dep.GetBalanceAsync(customer));
        Assert.All(await DepositRowsAsync(sp, customer), e => Assert.True(e.Amount.Rate > 0m));
    }

    /// <summary>A refund is booked at the rate of the deposit, so the day's rate must not be needed.</summary>
    [Fact]
    public async Task Refund_does_not_need_a_daily_rate()
    {
        using var host = new TestHost(fx.AppConnectionString);
        using var scope = host.ScopeFor(Guid.NewGuid());
        var sp = scope.ServiceProvider;
        var customer = await TestCustomer.NewAsync(sp);
        var dep = sp.GetRequiredService<DepositService>();
        await dep.GetAsync(customer, 100m, LedgerAccountType.Kasa, "SEK", 4m);

        await dep.RefundAsync(customer, 100m, LedgerAccountType.Kasa, "SEK");

        Assert.Equal(0m, await dep.GetBalanceAsync(customer));
    }

    /// <summary>Minimum 3 days: a 1-day booking must not become a rental through a quotation.</summary>
    [Fact]
    public async Task Quotation_is_no_way_around_the_day_limits()
    {
        using var host = new TestHost(fx.AppConnectionString);
        using var scope = host.ScopeFor(Guid.NewGuid());
        var sp = scope.ServiceProvider;
        var settings = sp.GetRequiredService<TenantSettingsService>();
        var model = await settings.GetAsync();
        (model.MinKiraGun, model.MaxKiraGun) = (3, 10);
        await settings.SaveAsync(model);
        var customer = await TestCustomer.NewAsync(sp);
        var vehicle = await sp.GetRequiredService<VehicleService>().CreateAsync(new VehicleInput { Plaka = "34 PR 01" });
        var start = TestZaman.DaysLater(3);

        QuotationInput Quote(int days) => new()
        { MusteriId = customer, VehicleId = vehicle, BasTar = start, BitTar = start.AddDays(days), GunlukUcret = 100m };

        var ex = await Assert.ThrowsAsync<ValidationException>(() => sp.GetRequiredService<QuotationService>().CreateAsync(Quote(1)));
        Assert.Equal("bitTar", ex.Alan);
        await sp.GetRequiredService<QuotationService>().CreateAsync(Quote(3));
    }

    /// <summary>"Approval comes only from a manager and is stored on the contract": an operator's flag must never be stored as approval.</summary>
    [Fact]
    public async Task Operator_flag_is_not_stored_as_a_risk_approval()
    {
        using var host = new TestHost(fx.AppConnectionString);
        var tenant = Guid.NewGuid();
        using var admin = host.ScopeFor(tenant);
        var sp = admin.ServiceProvider;
        var vehicle = await sp.GetRequiredService<VehicleService>().CreateAsync(new VehicleInput { Plaka = "34 PR 02" });
        var customer = await sp.GetRequiredService<CustomerService>().CreateAsync(new CustomerInput
        { Tip = CustomerType.Bireysel, Ad = "Under", Soyad = "Limit", RiskLimiti = 100m });
        var start = TestZaman.DaysLater(3);
        var reservation = await sp.GetRequiredService<ReservationService>().CreateAsync(new BookingInput
        { MusteriId = customer, VehicleId = vehicle, BasTar = start, BitTar = start.AddDays(2), GunlukUcret = 100m });

        using var op = host.ScopeFor(tenant, Guid.NewGuid(), "op", UserRole.Operator);
        var rental = await op.ServiceProvider.GetRequiredService<ReservationService>().ConvertToRentalAsync(reservation, riskApproved: true);

        Assert.False((await sp.GetRequiredService<RentalService>().GetAsync(rental))!.RiskOnay);
    }

    /// <summary>Old account without a type but with Kasa movements: money operations ask for the type to be set, so setting it
    /// to the type its movements already use must be possible.</summary>
    [Fact]
    public async Task Old_account_without_a_type_can_be_completed_with_the_type_of_its_movements()
    {
        using var host = new TestHost(fx.AppConnectionString);
        using var scope = host.ScopeFor(Guid.NewGuid());
        var sp = scope.ServiceProvider;
        var accounts = sp.GetRequiredService<FinancialAccountService>();
        var customer = await TestCustomer.NewAsync(sp);
        var id = await accounts.CreateAsync(new FinancialAccountInput { Kod = "OLD", Ad = "Old", Tur = "Kasa", Aktif = true });
        CashInput Collect() => new() { CariId = customer, Tutar = 100m, Hesap = LedgerAccountType.Kasa, HesapId = id };
        await sp.GetRequiredService<CashService>().CollectAsync(Collect());
        await using (var db = await sp.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync())
            await db.FinancialAccounts.Where(a => a.Id == id).ExecuteUpdateAsync(s => s.SetProperty(a => a.Tur, (string?)null));
        var refused = await Assert.ThrowsAsync<ValidationException>(() => sp.GetRequiredService<CashService>().CollectAsync(Collect()));
        Assert.Contains("türü belirsiz", refused.Message);

        Assert.True(await accounts.UpdateAsync(id, new FinancialAccountInput { Kod = "OLD", Ad = "Old", Tur = "Kasa", Aktif = true }));
    }

    /// <summary>100 EUR @40 closed with 4,000 TRY, then 100 EUR @50 taken: at most 100 EUR may leave.</summary>
    [Fact]
    public async Task No_more_fx_can_leave_than_was_left_after_a_closed_try_refund()
    {
        using var host = new TestHost(fx.AppConnectionString);
        using var scope = host.ScopeFor(Guid.NewGuid());
        var sp = scope.ServiceProvider;
        var customer = await TestCustomer.NewAsync(sp);
        var dep = sp.GetRequiredService<DepositService>();
        await RateAsync(sp, "EUR", 40m);
        await dep.GetAsync(customer, 100m, LedgerAccountType.Kasa, "EUR");
        await dep.RefundAsync(customer, 4000m, LedgerAccountType.Kasa);
        await RateAsync(sp, "EUR", 50m);
        await dep.GetAsync(customer, 100m, LedgerAccountType.Kasa, "EUR");

        await Assert.ThrowsAsync<ValidationException>(() => dep.RefundAsync(customer, 111m, LedgerAccountType.Kasa, "EUR"));
    }

    /// <summary>100 EUR @40 refunded as 114 USD @35, then 120 USD @30 taken. Keeping 6 USD as income must raise income, and
    /// offsetting 6 USD must lower the debt. Uses only the current code (no old data).</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Forfeit_and_offset_never_post_with_the_opposite_sign(bool forfeit)
    {
        using var host = new TestHost(fx.AppConnectionString);
        using var scope = host.ScopeFor(Guid.NewGuid());
        var sp = scope.ServiceProvider;
        var customer = await TestCustomer.NewAsync(sp);
        var dep = sp.GetRequiredService<DepositService>();
        await RateAsync(sp, "EUR", 40m);
        await RateAsync(sp, "USD", 35m);
        await dep.GetAsync(customer, 100m, LedgerAccountType.Kasa, "EUR");
        await dep.RefundAsync(customer, 114m, LedgerAccountType.Kasa, "USD");
        await RateAsync(sp, "USD", 30m);
        await dep.GetAsync(customer, 120m, LedgerAccountType.Kasa, "USD");

        if (forfeit)
        {
            await dep.ForfeitAsync(customer, 6m, "USD");
            var income = (await sp.GetRequiredService<RentACar.Application.Reporting.ReportService>().GetRevenueExpenseAsync()).GelirToplam;
            Assert.True(income > 0m, $"income {income}");
        }
        else
        {
            await dep.OffsetAsync(customer, 6m, "USD");
            var debt = await sp.GetRequiredService<CashService>().GetAccountBalanceAsync(customer);
            Assert.True(debt < 0m, $"customer balance {debt} (positive = owes us)");
        }
    }

    /// <summary>A refund nobody holds the currency for still needs a rate: no silent zero-rate posting.</summary>
    [Fact]
    public async Task Refund_in_a_currency_without_a_rate_is_refused_when_none_is_held()
    {
        using var host = new TestHost(fx.AppConnectionString);
        using var scope = host.ScopeFor(Guid.NewGuid());
        var sp = scope.ServiceProvider;
        var customer = await TestCustomer.NewAsync(sp);
        var dep = sp.GetRequiredService<DepositService>();
        await dep.GetAsync(customer, 1000m, LedgerAccountType.Kasa);

        var ex = await Assert.ThrowsAsync<ValidationException>(() => dep.RefundAsync(customer, 10m, LedgerAccountType.Kasa, "SEK"));

        Assert.Equal("kur", ex.Alan);
        Assert.Equal(1000m, await dep.GetBalanceAsync(customer));
    }

    private static AccountLedgerEntry Row(int day, LedgerDirection direction, decimal amount, string currency, decimal rate) => new()
    {
        EntryDateUtc = DateTimeOffset.UnixEpoch.AddDays(day), AccountType = LedgerAccountType.Depozito,
        Direction = direction, Amount = new Money(amount, currency, rate)
    };

    /// <summary>A refund dated before its deposit gives the same result as the right order.</summary>
    [Theory]
    [InlineData(1, 2)]
    [InlineData(2, 1)]
    public void Backdated_refund_leaves_the_same_holding(int depositDay, int refundDay)
    {
        var held = DepositHoldings.Held(
            [Row(depositDay, LedgerDirection.Credit, 100m, "EUR", 40m), Row(refundDay, LedgerDirection.Debit, 1000m, "TRY", 1m)], "EUR");

        Assert.Equal((75m, 40m), held); // 4,000 − 1,000 = 3,000 TRY = 75 EUR
    }

    [Fact]
    public async Task Sold_vehicle_takes_no_new_booking_but_an_older_one_stays_editable()
    {
        using var host = new TestHost(fx.AppConnectionString);
        using var scope = host.ScopeFor(Guid.NewGuid());
        var sp = scope.ServiceProvider;
        var customer = await TestCustomer.NewAsync(sp);
        var vehicle = await sp.GetRequiredService<VehicleService>().CreateAsync(new VehicleInput { Plaka = "34 PR 03" });
        var start = TestZaman.DaysLater(3);
        BookingInput Booking(string? note = null) => new()
        { MusteriId = customer, VehicleId = vehicle, BasTar = start, BitTar = start.AddDays(2), GunlukUcret = 100m, Aciklama = note };
        var reservations = sp.GetRequiredService<ReservationService>();
        var older = await reservations.CreateAsync(Booking());
        await using (var db = await sp.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync())
            await db.Vehicles.Where(v => v.Id == vehicle).ExecuteUpdateAsync(s => s.SetProperty(v => v.Durum, VehicleStatus.Satildi));

        var booking = await Assert.ThrowsAsync<ValidationException>(() => reservations.CreateAsync(Booking()));
        Assert.Equal("vehicleId", booking.Alan);
        await Assert.ThrowsAsync<ValidationException>(() => sp.GetRequiredService<QuotationService>().CreateAsync(new QuotationInput
        { MusteriId = customer, VehicleId = vehicle, BasTar = start, BitTar = start.AddDays(2), GunlukUcret = 100m }));
        Assert.True(await reservations.UpdateAsync(older, Booking("customer will get another car")));
    }

    /// <summary>A 1-day booking made before the "at least 3 days" rule can move to another day, but cannot take another length below 3.</summary>
    [Fact]
    public async Task Booking_older_than_the_day_rule_can_move_with_the_same_length()
    {
        using var host = new TestHost(fx.AppConnectionString);
        using var scope = host.ScopeFor(Guid.NewGuid());
        var sp = scope.ServiceProvider;
        var customer = await TestCustomer.NewAsync(sp);
        var vehicle = await sp.GetRequiredService<VehicleService>().CreateAsync(new VehicleInput { Plaka = "34 PR 04" });
        var start = TestZaman.DaysLater(3);
        BookingInput Booking(int shift, int days) => new()
        { MusteriId = customer, VehicleId = vehicle, BasTar = start.AddDays(shift), BitTar = start.AddDays(shift + days), GunlukUcret = 100m };
        var reservations = sp.GetRequiredService<ReservationService>();
        var id = await reservations.CreateAsync(Booking(0, 1));
        var settings = sp.GetRequiredService<TenantSettingsService>();
        var model = await settings.GetAsync();
        model.MinKiraGun = 3;
        await settings.SaveAsync(model);

        Assert.True(await reservations.UpdateAsync(id, Booking(2, 1)));
        await Assert.ThrowsAsync<ValidationException>(() => reservations.UpdateAsync(id, Booking(2, 2)));
    }
}
