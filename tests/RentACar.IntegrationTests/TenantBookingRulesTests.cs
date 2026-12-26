using Microsoft.Extensions.DependencyInjection;
using RentACar.Application.Bookings;
using RentACar.Application.Common;
using RentACar.Application.TenantSettings;
using RentACar.Application.Vehicles;
using RentACar.Domain.Enums;
using RentACar.IntegrationTests.Infrastructure;

namespace RentACar.IntegrationTests;

/// <summary>
/// The minimum / maximum rental days and "reservation approval required" settings are enforced (they used to be saved but
/// never read). Scenario: at least 3, at most 10 days.
/// </summary>
[Collection("postgres")]
public sealed class TenantBookingRulesTests(PostgresFixture fx)
{
    private static readonly DateTimeOffset Start = TestZaman.DaysLater(3);

    private static BookingInput Booking(Guid customer, Guid vehicle, int days) => new()
    { MusteriId = customer, VehicleId = vehicle, BasTar = Start, BitTar = Start.AddDays(days), GunlukUcret = 100m };

    private static async Task SaveAsync(IServiceProvider sp, Action<TenantSettingsModel> change)
    {
        var settings = sp.GetRequiredService<TenantSettingsService>();
        var model = await settings.GetAsync();
        change(model);
        await settings.SaveAsync(model);
    }

    [Theory]
    [InlineData(2, "en az 3 gün")]
    [InlineData(11, "en çok 10 gün")]
    public async Task Reservation_and_rental_outside_the_day_limits_are_refused(int days, string expected)
    {
        using var host = new TestHost(fx.AppConnectionString);
        using var scope = host.ScopeFor(Guid.NewGuid());
        var sp = scope.ServiceProvider;
        await SaveAsync(sp, m => { m.MinKiraGun = 3; m.MaxKiraGun = 10; });
        var customer = await TestCustomer.NewAsync(sp);
        var vehicle = await sp.GetRequiredService<VehicleService>().CreateAsync(new VehicleInput { Plaka = "34 FK 01" });

        var rental = await Assert.ThrowsAsync<ValidationException>(
            () => sp.GetRequiredService<RentalService>().CreateDirectAsync(Booking(customer, vehicle, days)));
        var reservation = await Assert.ThrowsAsync<ValidationException>(
            () => sp.GetRequiredService<ReservationService>().CreateAsync(Booking(customer, vehicle, days)));

        Assert.Contains(expected, rental.Message);
        Assert.Contains(expected, reservation.Message);
        Assert.Equal("bitTar", rental.Alan);
    }

    [Theory]
    [InlineData(3)]
    [InlineData(10)]
    public async Task Limit_days_are_accepted(int days)
    {
        using var host = new TestHost(fx.AppConnectionString);
        using var scope = host.ScopeFor(Guid.NewGuid());
        var sp = scope.ServiceProvider;
        await SaveAsync(sp, m => { m.MinKiraGun = 3; m.MaxKiraGun = 10; });
        var customer = await TestCustomer.NewAsync(sp);
        var vehicle = await sp.GetRequiredService<VehicleService>().CreateAsync(new VehicleInput { Plaka = "34 FK 02" });

        Assert.NotEqual(Guid.Empty, await sp.GetRequiredService<RentalService>().CreateDirectAsync(Booking(customer, vehicle, days)));
    }

    /// <summary>A reservation older than the rule can still be edited and converted; only moving its dates outside the rule is refused.
    /// When extending a rental the minimum no longer matters, the maximum does.</summary>
    [Fact]
    public async Task Booking_older_than_the_rule_is_not_locked()
    {
        using var host = new TestHost(fx.AppConnectionString);
        using var scope = host.ScopeFor(Guid.NewGuid());
        var sp = scope.ServiceProvider;
        var customer = await TestCustomer.NewAsync(sp);
        var vehicle = await sp.GetRequiredService<VehicleService>().CreateAsync(new VehicleInput { Plaka = "34 FK 03" });
        var reservations = sp.GetRequiredService<ReservationService>();
        var id = await reservations.CreateAsync(Booking(customer, vehicle, 1));
        await SaveAsync(sp, m => m.MinKiraGun = 3);

        var note = Booking(customer, vehicle, 1);
        note.Aciklama = "not";
        Assert.True(await reservations.UpdateAsync(id, note));
        await Assert.ThrowsAsync<ValidationException>(() => reservations.UpdateAsync(id, Booking(customer, vehicle, 2)));
        var rental = await reservations.ConvertToRentalAsync(id);

        await SaveAsync(sp, m => m.MaxKiraGun = 5);
        var rentals = sp.GetRequiredService<RentalService>();
        Assert.True(await rentals.ExtendAsync(rental, Start.AddDays(2)));
        await Assert.ThrowsAsync<ValidationException>(() => rentals.ExtendAsync(rental, Start.AddDays(6)));
    }

    [Fact]
    public async Task Unapproved_reservation_cannot_be_converted_when_approval_is_required()
    {
        using var host = new TestHost(fx.AppConnectionString);
        using var scope = host.ScopeFor(Guid.NewGuid());
        var sp = scope.ServiceProvider;
        await SaveAsync(sp, m => m.RezOnayZorunlu = true);
        var customer = await TestCustomer.NewAsync(sp);
        var vehicle = await sp.GetRequiredService<VehicleService>().CreateAsync(new VehicleInput { Plaka = "34 FK 04" });
        var reservations = sp.GetRequiredService<ReservationService>();
        var id = await reservations.CreateAsync(Booking(customer, vehicle, 3));

        var ex = await Assert.ThrowsAsync<ValidationException>(() => reservations.ConvertToRentalAsync(id));
        Assert.Contains("onay", ex.Message);
        Assert.Equal(ReservationStatus.Rezerv, (await reservations.GetAsync(id))!.Durum);

        Assert.True(await reservations.ConfirmAsync(id));
        Assert.NotEqual(Guid.Empty, await reservations.ConvertToRentalAsync(id));
    }
}
