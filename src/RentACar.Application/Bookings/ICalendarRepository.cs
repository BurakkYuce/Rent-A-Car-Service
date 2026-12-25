using RentACar.Application.Authorization;

namespace RentACar.Application.Bookings;

public interface ICalendarRepository
{
    /// <summary>
    /// [from,to) ile kesişen doluluk çubukları: aktif rezervasyonlar (Rezerv/Onaylı) +
    /// aktif kiralar (Kirada). Şube kapsamı liste ekranlarıyla aynı kuraldır.
    /// </summary>
    Task<IReadOnlyList<OccupancySpanDto>> GetOccupancyAsync(
        DateTimeOffset from, DateTimeOffset to, BranchScope.BranchFilter scope = default, CancellationToken ct = default);
}
