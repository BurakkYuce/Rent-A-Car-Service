using System.Globalization;
using RentACar.Infrastructure.Persistence;

namespace RentACar.Web.Reports;

/// <summary>
/// Date formatter for exports and PDFs: one rule, one place.
///
/// <para><b>Rule: Istanbul calendar day</b> (<see cref="TenantDay.Slice"/>). Instants are stored in UTC: 01.03 00:00
/// Istanbul = 28.02 21:00 UTC. Raw UTC or the server's own zone (production runs in UTC) would print "28.02" while
/// the screen shows "01.03", one day early.</para>
///
/// <para>The <c>tz</c> parameter exists for TESTS only; production calls omit it.</para>
/// </summary>
public static class ExportDate
{
    /// <summary>Calendar day as <c>yyyy-MM-dd</c>; <c>null</c> → <c>null</c>.</summary>
    public static string? Day(DateTimeOffset? d, TimeZoneInfo? tz = null)
        => d is { } v ? Text(v, "yyyy-MM-dd", tz) : null;

    /// <summary>For PDFs and text cells: converts the instant to the zone and applies the format.</summary>
    public static string Text(DateTimeOffset d, string format, TimeZoneInfo? tz = null)
        => Cell(d, tz).ToString(format, CultureInfo.InvariantCulture);

    /// <summary>Date-time for an Excel cell (a real date cell, not text).</summary>
    public static DateTime Cell(DateTimeOffset d, TimeZoneInfo? tz = null)
        => TimeZoneInfo.ConvertTime(d, tz ?? TenantDay.Slice).DateTime;
}
