using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RentACar.Application.Bookings;
using RentACar.Application.Common;
using RentACar.Application.Customers;
using RentACar.Application.ServiceRecords;
using RentACar.Application.Vehicles;
using RentACar.Application.VehicleSales;
using RentACar.Domain.Enums;
using RentACar.Infrastructure.Persistence;
using RentACar.IntegrationTests.Infrastructure;

namespace RentACar.IntegrationTests;

/// <summary>
/// Sale vs rental: a rented vehicle cannot be sold; a sold vehicle cannot be rented or sent to service, and (old data)
/// closing the open rental of a sold vehicle does not make it available again.
/// </summary>
[Collection("postgres")]
public sealed class SoldVehicleRentalTests(PostgresFixture fx)
{
    private static readonly DateTimeOffset Start =
        new DateTimeOffset(DateTime.UtcNow.Date, TimeSpan.Zero).AddDays(-2).AddHours(9);

    private static async Task<(Guid Vehicle, Guid Customer)> SeedAsync(IServiceProvider sp, string plate)
        => (await sp.GetRequiredService<VehicleService>().CreateAsync(new VehicleInput { Plaka = plate }),
            await sp.GetRequiredService<CustomerService>().CreateAsync(
                new CustomerInput { Tip = CustomerType.Bireysel, Ad = "Satış", Soyad = "Testi" }));

    private static Task<Guid> RentAsync(IServiceProvider sp, Guid vehicle, Guid customer)
        => sp.GetRequiredService<RentalService>().CreateDirectAsync(new BookingInput
        { MusteriId = customer, VehicleId = vehicle, BasTar = Start, BitTar = Start.AddDays(3), GunlukUcret = 100m });

    private static Task<Guid> SellAsync(IServiceProvider sp, Guid vehicle, Guid customer)
        => sp.GetRequiredService<VehicleSaleService>().CreateAsync(
            new VehicleSaleInput { VehicleId = vehicle, AliciCariId = customer, SatisNet = 1000m, KdvOrani = 0.20m });

    private static async Task<VehicleStatus> StatusAsync(IServiceProvider sp, Guid vehicle)
    {
        await using var db = await sp.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();
        return await db.Vehicles.AsNoTracking().Where(v => v.Id == vehicle).Select(v => v.Durum).SingleAsync();
    }

    /// <summary>Contradictory data from before the rule: a vehicle with an open rental marked as sold.</summary>
    private static async Task ForceSoldAsync(IServiceProvider sp, Guid vehicle)
    {
        await using var db = await sp.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();
        await db.Vehicles.Where(v => v.Id == vehicle).ExecuteUpdateAsync(s => s.SetProperty(v => v.Durum, VehicleStatus.Satildi));
    }

    [Theory]
    [InlineData(false)] // contract open, vehicle not delivered yet
    [InlineData(true)]  // vehicle is with the customer
    public async Task Vehicle_with_an_open_rental_cannot_be_sold_and_nothing_is_posted(bool delivered)
    {
        using var host = new TestHost(fx.AppConnectionString);
        using var scope = host.ScopeFor(Guid.NewGuid());
        var sp = scope.ServiceProvider;
        var (vehicle, customer) = await SeedAsync(sp, "34 SK 01");
        var rental = await RentAsync(sp, vehicle, customer);
        if (delivered) await sp.GetRequiredService<RentalService>().DeliverAsync(rental, 100, 8);
        var before = await StatusAsync(sp, vehicle);

        var ex = await Assert.ThrowsAsync<ValidationException>(() => SellAsync(sp, vehicle, customer));

        Assert.Contains("açık kira sözleşmesi", ex.Message);
        Assert.Equal(before, await StatusAsync(sp, vehicle));
        Assert.Empty(await sp.GetRequiredService<VehicleSaleService>().ListAsync());
        await using var db = await sp.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();
        Assert.False(await db.AccountLedgerEntries.AnyAsync(e => e.SourceType == "AracSatis"));
    }

    [Fact]
    public async Task Vehicle_can_be_sold_after_the_rental_closes()
    {
        using var host = new TestHost(fx.AppConnectionString);
        using var scope = host.ScopeFor(Guid.NewGuid());
        var sp = scope.ServiceProvider;
        var (vehicle, customer) = await SeedAsync(sp, "34 SK 02");
        var rental = await RentAsync(sp, vehicle, customer);
        Assert.True(await sp.GetRequiredService<RentalService>().CancelAsync(rental));

        await SellAsync(sp, vehicle, customer);

        Assert.Equal(VehicleStatus.Satildi, await StatusAsync(sp, vehicle));
    }

    [Fact]
    public async Task Sold_vehicle_cannot_be_rented_directly_or_from_a_reservation()
    {
        using var host = new TestHost(fx.AppConnectionString);
        using var scope = host.ScopeFor(Guid.NewGuid());
        var sp = scope.ServiceProvider;
        var (vehicle, customer) = await SeedAsync(sp, "34 SK 03");
        var reservations = sp.GetRequiredService<ReservationService>();
        var start = Start.AddDays(10);
        var reservation = await reservations.CreateAsync(new BookingInput
        { MusteriId = customer, VehicleId = vehicle, BasTar = start, BitTar = start.AddDays(2), GunlukUcret = 100m });
        await SellAsync(sp, vehicle, customer); // a reservation does not block the sale, but it cannot be converted

        Assert.Contains("satılmış", (await Assert.ThrowsAsync<ValidationException>(() => RentAsync(sp, vehicle, customer))).Message);
        Assert.Contains("satılmış",
            (await Assert.ThrowsAsync<ValidationException>(() => reservations.ConvertToRentalAsync(reservation))).Message);
        Assert.Equal(ReservationStatus.Rezerv, (await reservations.GetAsync(reservation))!.Durum);
        Assert.Empty(await sp.GetRequiredService<RentalService>().ListAsync());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Closing_the_old_rental_of_a_sold_vehicle_keeps_it_sold(bool byReturn)
    {
        using var host = new TestHost(fx.AppConnectionString);
        using var scope = host.ScopeFor(Guid.NewGuid());
        var sp = scope.ServiceProvider;
        var (vehicle, customer) = await SeedAsync(sp, "34 SK 04");
        var rentals = sp.GetRequiredService<RentalService>();
        var rental = await RentAsync(sp, vehicle, customer);
        if (byReturn) await rentals.DeliverAsync(rental, 100, 8);
        await ForceSoldAsync(sp, vehicle);

        // The contract must be closable (no dead end on contradictory data) but the vehicle must not return to the fleet.
        Assert.True(byReturn
            ? await rentals.ReturnAsync(rental, 200, 8, DateTimeOffset.UtcNow)
            : await rentals.CancelAsync(rental));

        Assert.Equal(VehicleStatus.Satildi, await StatusAsync(sp, vehicle));
    }

    [Fact]
    public async Task Sold_vehicle_cannot_be_delivered()
    {
        using var host = new TestHost(fx.AppConnectionString);
        using var scope = host.ScopeFor(Guid.NewGuid());
        var sp = scope.ServiceProvider;
        var (vehicle, customer) = await SeedAsync(sp, "34 SK 05");
        var rental = await RentAsync(sp, vehicle, customer);
        await ForceSoldAsync(sp, vehicle);

        await Assert.ThrowsAsync<ValidationException>(() => sp.GetRequiredService<RentalService>().DeliverAsync(rental, 100, 8));

        Assert.Equal(VehicleStatus.Satildi, await StatusAsync(sp, vehicle));
        Assert.Null((await sp.GetRequiredService<RentalService>().GetAsync(rental))!.CikisKm);
    }

    [Fact]
    public async Task Sold_vehicle_cannot_start_a_service()
    {
        using var host = new TestHost(fx.AppConnectionString);
        using var scope = host.ScopeFor(Guid.NewGuid());
        var sp = scope.ServiceProvider;
        var (vehicle, customer) = await SeedAsync(sp, "34 SK 06");
        var services = sp.GetRequiredService<ServiceRecordService>();
        var record = await services.CreateAsync(new ServiceRecordInput { VehicleId = vehicle });
        await SellAsync(sp, vehicle, customer);

        await Assert.ThrowsAsync<ValidationException>(() => services.StartAsync(record));

        Assert.Equal(VehicleStatus.Satildi, await StatusAsync(sp, vehicle));
    }

    [Fact]
    public async Task Concurrent_sale_and_rental_cannot_both_succeed()
    {
        using var host = new TestHost(fx.AppConnectionString);
        var tenant = Guid.NewGuid();
        for (var i = 0; i < 8; i++)
        {
            Guid vehicle, customer;
            using (var seed = host.ScopeFor(tenant)) (vehicle, customer) = await SeedAsync(seed.ServiceProvider, $"34 SY {i:00}");
            using var a = host.ScopeFor(tenant);
            using var b = host.ScopeFor(tenant);

            var results = await Task.WhenAll(
                Attempt(() => SellAsync(a.ServiceProvider, vehicle, customer)),
                Attempt(() => RentAsync(b.ServiceProvider, vehicle, customer)));

            Assert.Equal(1, results.Count(ok => ok));
        }

        static async Task<bool> Attempt(Func<Task<Guid>> action)
        {
            try { await Task.Run(action); return true; }
            catch (ValidationException) { return false; }
        }
    }
}
