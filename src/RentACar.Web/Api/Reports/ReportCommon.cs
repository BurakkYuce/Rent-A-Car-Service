using System.Globalization;
using Microsoft.EntityFrameworkCore;
using RentACar.Application.Authorization;
using RentACar.Application.Common;
using RentACar.Domain.Common;
using RentACar.Infrastructure.Persistence;
using RentACar.Web.Identity;

namespace RentACar.Web.Api.Reports;

/// <summary>
/// F10.1 — rapor uçlarının ŞUBE KAPSAMI. Rapor servisleri (<c>ReportService</c>) kullanıcıyı tanımaz, firma geneli
/// okur; kapsam uç katmanındadır. Tek kural:
/// <list type="bullet">
/// <item><b>Firma geneli rapor</b> (defter, cari, fatura, KDV, kârlılık…): şube kapsamlı kullanıcıya 403
/// <c>yetki_yok</c>. Varsayılan matriste kapsamlı kullanıcı (Operatör) zaten ViewReports taşımaz; izin kullanıcı
/// bazında verilebildiği için kapı yine uçta durur (araç detaylı listesindeki gerekçe).</item>
/// <item><b>Şube boyutlu rapor</b> (araç durum takip, periyodik servis): kapsamlı kullanıcının şube süzgeci KENDİ
/// şubesine zorlanır; başka şube istemek 403.</item>
/// <item><b>Satır bazlı</b> (sigorta-muayene, km detay): satırlar <see cref="BranchScope.InScope"/> ile süzülür.</item>
/// </list>
/// </summary>
internal static class ReportScope
{
    public static void RequireFirmWide(ICurrentUser user) => BranchScope.RequireFirmWide(user);

    /// <summary>
    /// Şube süzgecinin etkin değeri: kapsamsız kullanıcıda istenen (boş = hepsi); kapsamlıda KENDİ şube adı.
    /// Başka şube istemek 403. Atamada yalnız FK varsa ad FK'den çözülür.
    /// </summary>
    public static async Task<string?> BranchFilterAsync(
        ICurrentUser user, string? requested, IDbContextFactory<AppDbContext> dbf, CancellationToken ct)
    {
        var f = BranchScope.EffectiveFilter(user);
        var requestedScope = string.IsNullOrWhiteSpace(requested) ? null : requested.Trim();
        if (f.Unrestricted) return requestedScope;
        var name = f.SubeAd;
        if (name is null && f.SubeId is { } id)
        {
            await using var db = await dbf.CreateDbContextAsync(ct);
            name = await db.Branches.AsNoTracking().Where(b => b.Id == id).Select(b => b.Ad).FirstOrDefaultAsync(ct);
        }
        if (name is null) throw new NoPermissionException("Şube kapsamınız çözülemedi.");
        if (requestedScope is not null && !string.Equals(requestedScope, name.Trim(), StringComparison.Ordinal))
            throw new NoPermissionException("Bu şube kapsamınız dışında.");
        return name.Trim();
    }

    /// <summary>Kira kimliklerinden kapsamdakiler (çıkış şubesi FK'si + çıkış ofisi metni — kira listesiyle aynı kural).</summary>
    public static async Task<HashSet<Guid>?> RentalsInScopeAsync(
        ICurrentUser user, IEnumerable<Guid> rentalIds, IDbContextFactory<AppDbContext> dbf, CancellationToken ct)
    {
        var f = BranchScope.EffectiveFilter(user);
        if (f.Unrestricted) return null; // null = süzme yok
        var ids = rentalIds.Distinct().ToList();
        if (ids.Count == 0) return [];
        await using var db = await dbf.CreateDbContextAsync(ct);
        var rentals = await db.Rentals.AsNoTracking().Where(r => ids.Contains(r.Id))
            .Select(r => new { r.Id, r.CikisSubeId, r.CikisOfisi }).ToListAsync(ct);
        return rentals.Where(r => BranchScope.InScope(f, r.CikisSubeId, r.CikisOfisi)).Select(r => r.Id).ToHashSet();
    }
}

/// <summary>
/// F10.1 — export BAĞLANTISI (yeni dosya ucu açılmaz). Mevcut sunucu export uçları (<c>/raporlar/export/{rapor}</c>,
/// ViewReports) ekrandaki süzgeçle aynı sorguyu alır: "gördüğün = indirdiğin". Bağlantı yalnız ViewReports taşıyan VE
/// firma geneli yetkili kullanıcıya verilir (export uçları firma geneli okur; kapsamlı kullanıcıya bağlantı sızmaz).
/// </summary>
internal static class ReportExport
{
    public static ReportExportLinks? Links(HttpContext http, ICurrentUser user, string report,
        IEnumerable<(string Key, string? Value)> query, bool pdf = false)
    {
        if (!AuthExtensions.HasPermission(http.User, Permission.ViewReports)
            || !BranchScope.EffectiveFilter(user).Unrestricted)
            return null;
        var qs = string.Concat(query.Where(q => !string.IsNullOrWhiteSpace(q.Value))
            .Select(q => $"&{q.Key}={Uri.EscapeDataString(q.Value!.Trim())}"));
        string Url(string format) => $"/raporlar/export/{report}?format={format}{qs}";
        return new ReportExportLinks(Url("excel"), Url("csv"), pdf ? Url("pdf") : null);
    }

    /// <summary>Export uçlarının tarih biçimi (<c>from</c>/<c>to</c>, yyyy-MM-dd).</summary>
    public static string? Day(DateOnly? d) => d?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static (string, string?)[] Period(ReportPeriod p) => [("from", Day(p.Bas)), ("to", Day(p.Bit))];
}

/// <summary>Export bağlantıları (Excel, CSV, varsa PDF). <c>null</c> = kullanıcıya export açık değil.</summary>
public sealed record ReportExportLinks(string Excel, string Csv, string? Pdf);

/// <summary>Satırsız rapor yanıtı: dönem + özet + export.</summary>
public sealed record ReportSummaryResult<TSummary>(ReportPeriodDto Donem, TSummary Ozet, ReportExportLinks? Export);

/// <summary>Satırlı rapor yanıtı: dönem + özet (tüm satırlar üzerinden) + sayfalı satırlar + export.</summary>
public sealed record ReportResult<TSummary, TRow>(
    ReportPeriodDto Donem, TSummary Ozet, Sayfa<TRow> Satirlar, ReportExportLinks? Export);

/// <summary>Özeti olmayan satırlı raporlar için özet yeri (satır sayısı).</summary>
public sealed record ReportCount(int Adet);
