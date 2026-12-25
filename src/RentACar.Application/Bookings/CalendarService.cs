using RentACar.Application.Authorization;
using RentACar.Domain.Common;

namespace RentACar.Application.Bookings;

/// <summary>
/// Reservation calendar (occupancy) service, read-only. Operators see only their assigned branch, with all of its
/// pickup offices.
/// </summary>
public sealed class CalendarService(ICalendarRepository repository, ICurrentUser currentUser)
{
    private readonly ICalendarRepository _repository = repository;
    private readonly ICurrentUser _currentUser = currentUser;

    public Task<IReadOnlyList<OccupancySpanDto>> GetOccupancyAsync(
        DateTimeOffset from, DateTimeOffset to, CancellationToken ct = default)
        => _repository.GetOccupancyAsync(from, to, BranchScope.EffectiveFilter(_currentUser), ct);
}
