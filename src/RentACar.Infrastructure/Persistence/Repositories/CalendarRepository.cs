using Microsoft.EntityFrameworkCore;
using RentACar.Application.Authorization;
using RentACar.Application.Bookings;
using RentACar.Domain.Enums;

namespace RentACar.Infrastructure.Persistence.Repositories;

/// <summary>
/// Takvim doluluğu (salt-okunur). Rezervasyon (Rezerv/Onaylı) + kira (Kirada) kayıtlarından
/// [from,to) ile kesişenleri tek listeye projeksiyon. Tenant izolasyonu RLS + query filter.
/// Kesişim: span.Bas &lt; to AND from &lt; span.Bit (yarı-açık aralık).
/// </summary>
public sealed class CalendarRepository(IDbContextFactory<AppDbContext> factory) : ICalendarRepository
{
    private readonly IDbContextFactory<AppDbContext> _factory = factory;

    public async Task<IReadOnlyList<OccupancySpanDto>> GetOccupancyAsync(
        DateTimeOffset from, DateTimeOffset to, BranchScope.BranchFilter scope = default, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        // Must stay identical to BranchScope.InScope (same filter as the BookingRepository lists).
        var (branchId, branchName) = (scope.SubeId, scope.SubeAd);

        var res = db.Reservations.AsNoTracking()
            .Where(r => r.Durum == ReservationStatus.Rezerv || r.Durum == ReservationStatus.Onayli)
            .Where(r => r.BasTar < to && from < r.BitTar);
        if (!scope.Unrestricted)
            res = res.Where(r => (branchId != null && r.CikisSubeId == branchId)
                || ((branchId == null || r.CikisSubeId == null) && branchName != null && r.CikisOfisi != null && r.CikisOfisi.Trim() == branchName));
        var resSpans = await res
            .Select(r => new OccupancySpanDto(
                r.VehicleId, r.ReservationNo, "Rezervasyon", r.Durum.ToString(), r.BasTar, r.BitTar))
            .ToListAsync(ct);

        var rental = db.Rentals.AsNoTracking()
            .Where(r => r.Durum == RentalStatus.Kirada)
            .Where(r => r.BasTar < to && from < r.BitTar);
        if (!scope.Unrestricted)
            rental = rental.Where(r => (branchId != null && r.CikisSubeId == branchId)
                || ((branchId == null || r.CikisSubeId == null) && branchName != null && r.CikisOfisi != null && r.CikisOfisi.Trim() == branchName));
        var rentalSpans = await rental
            .Select(r => new OccupancySpanDto(
                r.VehicleId, r.SozlesmeNo, "Kira", r.Durum.ToString(), r.BasTar, r.BitTar))
            .ToListAsync(ct);

        return [.. resSpans, .. rentalSpans];
    }
}
