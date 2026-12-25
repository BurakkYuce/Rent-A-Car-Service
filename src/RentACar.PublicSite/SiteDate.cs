using System.Globalization;

namespace RentACar.PublicSite;

/// <summary>Sitenin "bugün"ü — İSTANBUL günü (UTC değil: gece yarısından sonraki üç saatte UTC hâlâ dünü
/// gösterir). Tarih alanlarının <c>min</c> değeri buradan: geçmiş bir tarihe rezervasyon alınmıyor.</summary>
public static class SiteDate
{
    private static readonly TimeZoneInfo Istanbul = TimeZoneInfo.FindSystemTimeZoneById("Europe/Istanbul");

    /// <summary>Arama formunun varsayılan alış/iade saati.</summary>
    public const string DefaultTime = "10:00";

    /// <summary>Varsayılan kiralama süresi (gün): alış yarın, iade üç gün sonra.</summary>
    public const int DefaultDays = 3;

    /// <summary>"yyyy-MM-dd" (HTML date alanı biçimi).</summary>
    public static string TodayIso => Today(DateTimeOffset.UtcNow).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>İstanbul'da bugünün haftanın günü ("bugün açık" satırı için).</summary>
    public static DayOfWeek TodayDayOfWeek => Today(DateTimeOffset.UtcNow).DayOfWeek;

    /// <summary>Verilen andaki İstanbul günü.</summary>
    public static DateOnly Today(DateTimeOffset now) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, Istanbul).DateTime);

    /// <summary>"yyyy-MM-dd" → gün; biçimsizse null. Years outside 2000–2100 are not days either: their Istanbul time can fall
    /// outside what <see cref="DateTimeOffset"/> holds.</summary>
    public static DateOnly? ParseDay(string? s)
        => DateOnly.TryParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) && d.Year is >= 2000 and <= 2100 ? d : null;

    /// <summary>"HH:mm" → saat; biçimsizse null (HTML time alanı bu biçimi gönderir).</summary>
    public static TimeOnly? ParseTime(string? s)
        => TimeOnly.TryParseExact(s, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) ? t : null;

    /// <summary>Saat alanı DOLU ama biçimsiz mi (ör. "10.00")? Boş alan eski davranıştır (saatsiz), biçimsiz değer
    /// sessizce düşerse talep/arama sitede gösterilen fiyattan saptığı için reddedilir (PR #412 adversarial L1).</summary>
    public static bool IsMalformedTime(string? s) => !string.IsNullOrWhiteSpace(s) && ParseTime(s) is null;

    /// <summary>İstanbul'daki gün + saat → mutlak an (ofset İstanbul'un o andaki ofseti).</summary>
    public static DateTimeOffset At(DateOnly day, TimeOnly time)
    {
        var local = day.ToDateTime(time);
        return new DateTimeOffset(local, Istanbul.GetUtcOffset(local));
    }

    /// <summary>
    /// Arama formunun dolu gelen tarihleri: girilen değer korunur; boşsa alış = yarın (İstanbul), iade = alış +
    /// <see cref="DefaultDays"/>. Biçimsiz alış tarihi de yarına düşer (form zaten geçersiz değeri basamaz).
    /// </summary>
    public static (string Start, string End) FormDates(string? startDay, string? endDay, DateTimeOffset now)
    {
        var start = ParseDay(startDay) ?? Today(now).AddDays(1);
        var end = ParseDay(endDay) ?? start.AddDays(DefaultDays);
        return (Iso(start), Iso(end));
    }

    /// <summary>
    /// The stay in an address (<c>bas</c>, <c>bit</c>, <c>basSaat</c>, <c>bitSaat</c>), Istanbul offset; null when a day is
    /// missing or malformed or the end is not after the start. The times count only when BOTH are valid.
    /// </summary>
    public static (DateTimeOffset Start, DateTimeOffset End, bool HasTime)? Stay(string? startDay, string? endDay, string? startTime, string? endTime)
    {
        if (ParseDay(startDay) is not { } from || ParseDay(endDay) is not { } to) return null;
        var timed = ParseTime(startTime) is not null && ParseTime(endTime) is not null;
        var (start, end) = (At(from, timed ? ParseTime(startTime)!.Value : default), At(to, timed ? ParseTime(endTime)!.Value : default));
        return end > start ? (start, end, timed) : null;
    }

    private static string Iso(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
