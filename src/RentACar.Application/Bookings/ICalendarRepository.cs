using RentACar.Application.Authorization;

namespace RentACar.Application.Bookings;

public interface ICalendarRepository
{
    /// <summary>
    /// Occupancy spans overlapping [from,to): active reservations (Rezerv/Onaylı) +
    /// active rentals (Kirada). Branch scope follows the same rule as the list screens.
    /// </summary>
    Task<IReadOnlyList<OccupancySpanDto>> GetOccupancyAsync(
        DateTimeOffset from, DateTimeOffset to, BranchScope.BranchFilter scope = default, CancellationToken ct = default);
}
