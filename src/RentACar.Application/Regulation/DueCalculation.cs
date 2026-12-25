using RentACar.Application.Periods;
using RentACar.Domain.Enums;

namespace RentACar.Application.Regulation;

/// <summary>
/// Due-date classification: pure and deterministic. Remaining days = difference in ISTANBUL calendar days
/// (the same day the message text shows); buckets: past / ≤7 / ≤30 / later.
/// </summary>
public static class DueCalculation
{
    public static (int KalanGun, DueBucket Bucket) Classify(DateTimeOffset now, DateTimeOffset expiry)
    {
        var remaining = PeriodLock.LocalDay(expiry).DayNumber - PeriodLock.LocalDay(now).DayNumber;
        var bucket = remaining < 0 ? DueBucket.Gecmis
            : remaining <= 7 ? DueBucket.YediGun
            : remaining <= 30 ? DueBucket.OtuzGun
            : DueBucket.Ileri;
        return (remaining, bucket);
    }
}
