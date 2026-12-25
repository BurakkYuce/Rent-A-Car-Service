using System.Collections.Specialized;
using System.Globalization;

namespace RentACar.PublicSite;

/// <summary>
/// "Teklif iste" adresi — kart ve detay AYNI kuraldan kurar (eskiden yalnız /musaitlik'te vardı).
/// PR-8/14: talep formuna bağlam taşır: İLAN + tarihler + ziyaretçinin GÖRDÜĞÜ fiyat (snapshot).
/// Fiyat yalnız bilgi amaçlı taşınır; sunucu fiyatı ilandan yeniden okur (sorgudaki değer süstür).
/// Fiyat InvariantCulture ile yazılır — tr-TR virgülü sorguda yanlış ayrıştırılırdı.
/// </summary>
public static class QuoteLink
{
    public static string Build(string slug, string? start = null, string? end = null, string? branch = null,
        decimal? dailyPrice = null, string? startTime = null, string? endTime = null)
    {
        var q = System.Web.HttpUtility.ParseQueryString(string.Empty);
        q["ilan"] = slug; // slug: form ilanı yeniden çözer (yayından kalkmışsa fiyat/başlık taşınmaz)
        AddStay(q, start, end, branch, startTime, endTime);
        if (dailyPrice is { } p) q["fiyat"] = p.ToString(CultureInfo.InvariantCulture);
        return "/rezervasyon-talebi?" + q;
    }

    /// <summary>Back to the form after a refused request: the reason as a CODE, the car and the days stay chosen.</summary>
    public static string Retry(string code, string? slug, string? start, string? end, string? branch, string? startTime, string? endTime)
    {
        var q = System.Web.HttpUtility.ParseQueryString(string.Empty);
        q["hata"] = code;
        if (!string.IsNullOrWhiteSpace(slug)) q["ilan"] = slug;
        AddStay(q, start, end, branch, startTime, endTime);
        return "/rezervasyon-talebi?" + q;
    }

    /// <summary>Page after a sent request; it repeats the car and the days, never what the visitor typed about themselves.</summary>
    public static string Received(string? slug, string? start, string? end, string? branch, string? startTime, string? endTime)
    {
        var q = System.Web.HttpUtility.ParseQueryString(string.Empty);
        if (!string.IsNullOrWhiteSpace(slug)) q["ilan"] = slug;
        AddStay(q, start, end, branch, startTime, endTime);
        return "/talep-alindi" + (q.Count > 0 ? "?" + q : "");
    }

    /// <summary>Address of the listing page. It carries the chosen stay, so the visitor never types the dates twice.</summary>
    public static string Detail(string slug, string? start, string? end, string? branch, string? startTime, string? endTime)
    {
        var q = System.Web.HttpUtility.ParseQueryString(string.Empty);
        AddStay(q, start, end, branch, startTime, endTime);
        return $"/araclar/{slug}" + (q.Count > 0 ? "?" + q : "");
    }

    private static void AddStay(NameValueCollection q, string? start, string? end, string? branch, string? startTime, string? endTime)
    {
        if (!string.IsNullOrWhiteSpace(start)) q["bas"] = start;
        if (!string.IsNullOrWhiteSpace(end)) q["bit"] = end;
        // Saat yalnız İKİSİ de geçerliyse taşınır (/musaitlik ile aynı kural); tek saat formda varsayılana düşerdi.
        if (SiteDate.ParseTime(startTime) is not null && SiteDate.ParseTime(endTime) is not null)
        {
            q["basSaat"] = startTime;
            q["bitSaat"] = endTime;
        }
        if (!string.IsNullOrWhiteSpace(branch)) q["sube"] = branch;
    }
}
