using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RentACar.Application.CustomerInstallments;
using RentACar.Application.FleetRentals;
using RentACar.Application.InvoicePeriods;
using RentACar.Application.Reporting;
using RentACar.Application.VehicleLoans;
using RentACar.Application.Vehicles;
using RentACar.Domain.Common;
using RentACar.Domain.Entities;
using RentACar.Domain.Enums;
using RentACar.Infrastructure.Persistence;
using RentACar.IntegrationTests.Infrastructure;

namespace RentACar.IntegrationTests;

/// <summary>
/// Date-only fields arrive as Istanbul midnight, which is the PREVIOUS day in UTC (1 March 00:00 = 28 February 21:00Z).
/// Months, years and day counts must follow the Istanbul calendar. Expected dates are written by hand.
/// </summary>
[Collection("postgres")]
public sealed class LocalCalendarTests(PostgresFixture fx)
{
    /// <summary>Istanbul midnight as stored in the database (UTC).</summary>
    private static DateTimeOffset Day(int year, int month, int day)
        => new DateTimeOffset(year, month, day, 0, 0, 0, TimeSpan.FromHours(3)).ToUniversalTime();

    [Fact]
    public void Monthly_dates_keep_the_day_of_month()
    {
        var expected = new[] { Day(2026, 3, 1), Day(2026, 4, 1), Day(2026, 5, 1) };

        var loan = VehicleLoanService.Calculate(new AracKredi { KrediTutari = 300m, TaksitSayisi = 3, BaslangicTarihi = Day(2026, 3, 1) });
        Assert.Equal(expected, loan.Taksitler.Select(t => t.Vade));

        var fleet = FleetRentalService.InstallmentPlan(new FiloKiralama { BasTar = Day(2026, 3, 1), SureAy = 3, AylikUcret = 100m });
        Assert.Equal(expected, fleet.Taksitler.Select(t => t.Vade));

        var periods = InvoicePeriodPlanService.PeriodRanges(Day(2026, 3, 1), Day(2026, 6, 1));
        Assert.Equal(expected, periods.Select(p => p.Bas));
        Assert.Equal([Day(2026, 4, 1), Day(2026, 5, 1), Day(2026, 6, 1)], periods.Select(p => p.Bit));
    }

    [Fact]
    public async Task Customer_installments_at_month_end_are_clamped_and_recover()
    {
        using var host = new TestHost(fx.AppConnectionString);
        using var scope = host.ScopeFor(Guid.NewGuid());
        var sp = scope.ServiceProvider;
        var customer = await TestCustomer.NewAsync(sp);
        var installments = sp.GetRequiredService<CustomerInstallmentService>();

        await installments.GeneratePlanAsync(new InstallmentPlanInput
        { CariId = customer, ToplamTutar = 300m, TaksitSayisi = 3, IlkVade = Day(2026, 1, 31) });

        await using var db = await sp.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();
        Assert.Equal([Day(2026, 1, 31), Day(2026, 2, 28), Day(2026, 3, 31)],
            await db.MusteriTaksitleri.AsNoTracking().OrderBy(t => t.Sira).Select(t => t.Vade).ToListAsync());
    }

    [Fact]
    public void Installment_is_overdue_only_after_its_due_day()
    {
        var today = new DateTimeOffset(DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(3)).Date, TimeSpan.FromHours(3)).ToUniversalTime();
        Assert.False(new MusteriTaksit { Vade = today }.Gecikti);
        Assert.True(new MusteriTaksit { Vade = today.AddDays(-1) }.Gecikti);
    }

    /// <summary>Income on 1 May belongs to May, an expense on 1 January to the new year, and a debt from 30 days ago to 0-30.</summary>
    [Fact]
    public async Task First_day_of_month_and_year_stay_in_their_own_period()
    {
        using var host = new TestHost(fx.AppConnectionString);
        using var scope = host.ScopeFor(Guid.NewGuid());
        var sp = scope.ServiceProvider;
        var customer = await TestCustomer.NewAsync(sp);
        var vehicle = await sp.GetRequiredService<VehicleService>().CreateAsync(new VehicleInput { Plaka = "34 LC 01" });
        await using (var db = await sp.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync())
        {
            AccountLedgerEntry Row(LedgerAccountType type, Guid? account, LedgerDirection direction, decimal amount, DateTimeOffset date) => new()
            {
                AccountType = type, AccountRef = account, Direction = direction, Amount = new Money(amount, "TRY", 1m),
                EntryDateUtc = date, SourceType = "Fatura", SourceId = Guid.NewGuid()
            };
            db.AccountLedgerEntries.AddRange(
                Row(LedgerAccountType.Gelir, null, LedgerDirection.Credit, 1000m, Day(2026, 5, 1)),
                Row(LedgerAccountType.Cari, customer, LedgerDirection.Debit, 1000m, Day(2026, 5, 1)),
                Row(LedgerAccountType.Gider, vehicle, LedgerDirection.Debit, 70m, Day(2026, 1, 1)));
            await db.SaveChangesAsync();
        }
        var reports = sp.GetRequiredService<ReportService>();

        var trend = await reports.GetMonthlyRevenueExpenseTrendAsync(3, new DateTimeOffset(2026, 5, 31, 22, 0, 0, TimeSpan.Zero)); // 1 June 01:00
        Assert.Equal([Day(2026, 4, 1), Day(2026, 5, 1), Day(2026, 6, 1)], trend.Select(t => t.AyBas));
        Assert.Equal([0m, 1000m, 0m], trend.Select(t => t.Gelir));

        Assert.Equal(2026, Assert.Single((await reports.GetVehicleScorecardAsync(vehicle))!.YillikPnl).Yil);

        var aging = Assert.Single(await reports.GetAgingAsync(new DateTimeOffset(2026, 5, 31, 12, 0, 0, TimeSpan.Zero)));
        Assert.Equal(1000m, aging.B0_30);
    }
}
