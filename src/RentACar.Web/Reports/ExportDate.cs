using System.Globalization;
using RentACar.Infrastructure.Persistence;

namespace RentACar.Web.Reports;

/// <summary>
/// Export ve PDF tarih biçimleyicisi — TEK kural, TEK yer.
///
/// <para><b>Kural: İSTANBUL TAKVİM GÜNÜ</b> (<see cref="TenantDay.Slice"/>). Anlar DB'de UTC durur: 01.03 00:00
/// İstanbul = 28.02 21:00 UTC. Ham UTC ile ya da sunucunun kendi dilimiyle (üretim sunucusu UTC) yazılınca belge
/// "28.02", ekran "01.03" gösterir — <b>bir gün geri</b> hatası.</para>
///
/// <para><b>Neden ayrı bir tip:</b> kural bir dönem iki biçimleyiciye bölünmüştü ve ham olan tek tek export'larda
/// gün kaydırıyordu. <c>tz</c> parametresi yalnız TEST içindir; üretim çağrıları vermez.</para>
/// </summary>
public static class ExportDate
{
    /// <summary>Tarihi takvim günü olarak <c>yyyy-MM-dd</c> yazar; <c>null</c> → <c>null</c>.</summary>
    public static string? Day(DateTimeOffset? d, TimeZoneInfo? tz = null)
        => d is { } v ? Text(v, "yyyy-MM-dd", tz) : null;

    /// <summary>PDF ve metin hücreleri için: anı dilime çevirip verilen biçimde yazar.</summary>
    public static string Text(DateTimeOffset d, string format, TimeZoneInfo? tz = null)
        => Cell(d, tz).ToString(format, CultureInfo.InvariantCulture);

    /// <summary>Excel hücresi için gün-saat (metin değil, gerçek tarih hücresi).</summary>
    public static DateTime Cell(DateTimeOffset d, TimeZoneInfo? tz = null)
        => TimeZoneInfo.ConvertTime(d, tz ?? TenantDay.Slice).DateTime;
}
