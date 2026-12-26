using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using RentACar.Application.Authorization;
using RentACar.Domain.Enums;
using RentACar.Infrastructure.Persistence;

namespace RentACar.Web.Calendar;

/// <summary>
/// Kimliksiz iCal (.ics) feed üreticisi. Cookie yok → istek scope'unda tenant context yok → RLS default-deny.
/// Bu yüzden izolasyon ELLE: token→user (Users RLS-free platform tablosu) → user.TenantId → SystemTenantContext
/// + GUC (VadeBildirimJob deseni) → tenant-owned veri EF-filter + RLS ile o tenant'a kapalı okunur. Token 32-byte
/// CSPRNG olduğundan tahmin edilemez (feed müşteri adı/plaka içerir). Pasif kullanıcı/tenant → null (404).
/// </summary>
public sealed class CalendarFeedService(IConfiguration config)
{
    public async Task<string?> BuildAsync(string token, CancellationToken ct = default)
    {
        var appConn = config.GetConnectionString("Default")
            ?? throw new InvalidOperationException("ConnectionStrings:Default eksik.");
        var options = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(appConn).Options;

        // 1) token → user (Users platform tablosu, RLS-free; anonim NullTenantContext ile okunur).
        Guid tenantId;
        string currentUser;
        BranchScope.BranchFilter scope; // an operator's feed is branch-scoped, exactly like the app
        await using (var db0 = new AppDbContext(options, NullTenantContext.Instance, NullCurrentUser.Instance))
        {
            var user = await db0.Users.AsNoTracking().IgnoreQueryFilters()
                .FirstOrDefaultAsync(u => u.CalendarToken == token && u.IsActive, ct);
            if (user is null) return null;
            var tenantActive = await db0.Tenants.AsNoTracking()
                .Where(t => t.Id == user.TenantId).Select(t => t.IsActive).FirstOrDefaultAsync(ct);
            if (!tenantActive) return null; // kapatılmış tenant'ın feed'i de durur
            tenantId = user.TenantId;
            currentUser = user.DisplayName;
            scope = BranchScope.EffectiveFilter(user.Rol, user.AtanmisSube, user.AtanmisSubeId);
        }

        // 2) tenant verisi — SystemTenantContext (EF filter) + set_config GUC (RLS). Çift izolasyon.
        var sys = new SystemTenantContext { TenantId = tenantId };
        await using var db = new AppDbContext(options, sys, sys);
        await TenantGuc.OpenAsync(db, tenantId, ct); // raw-context GUC açılışı (tek doğru yol)

        var vehicles = await db.Vehicles.AsNoTracking().Select(v => new { v.Id, v.Plaka, v.Sube, v.SubeId }).ToListAsync(ct);
        var plate = vehicles.ToDictionary(v => v.Id, v => v.Plaka);
        // When branch-scoped, vehicle due events cover only that branch's vehicles (same rule as the vehicle list).
        var branchVehicles = scope.Unrestricted ? null : vehicles.Where(v => BranchScope.InScope(scope, v.SubeId, v.Sube)).Select(v => v.Id).ToHashSet();
        var name = await db.Customers.AsNoTracking().ToDictionaryAsync(c => c.Id, c => c.DisplayName ?? "", ct);
        string P(Guid id) => plate.GetValueOrDefault(id, "?");
        string A(Guid id) => name.GetValueOrDefault(id, "?");
        bool VehicleInScope(Guid id) => branchVehicles is null || branchVehicles.Contains(id);

        var now = DateTimeOffset.UtcNow;
        var lowerBound = now.AddDays(-120); // son 120 gün + gelecek (feed boyutu makul; geçmiş vade de görünür)
        var stamp = Utc(now);
        var sb = new StringBuilder(4096);
        sb.Append("BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:-//RentPro//Takvim//TR\r\nCALSCALE:GREGORIAN\r\nMETHOD:PUBLISH\r\n");
        sb.Append("X-WR-CALNAME:").Append(Esc("RentPro — " + currentUser)).Append("\r\n");

        void Timed(string uid, DateTimeOffset start, string summary)
            => sb.Append("BEGIN:VEVENT\r\nUID:").Append(uid).Append("@rentpro\r\nDTSTAMP:").Append(stamp)
                 .Append("\r\nDTSTART:").Append(Utc(start)).Append("\r\nDTEND:").Append(Utc(start.AddMinutes(30)))
                 .Append("\r\nSUMMARY:").Append(Esc(summary)).Append("\r\nEND:VEVENT\r\n");
        void AllDay(string uid, DateTimeOffset date, string summary)
            => sb.Append("BEGIN:VEVENT\r\nUID:").Append(uid).Append("@rentpro\r\nDTSTAMP:").Append(stamp)
                 .Append("\r\nDTSTART;VALUE=DATE:").Append(TenantDay.Day(date).ToString("yyyyMMdd", CultureInfo.InvariantCulture))
                 .Append("\r\nSUMMARY:").Append(Esc(summary)).Append("\r\nEND:VEVENT\r\n");

        // Must stay identical to BranchScope.InScope (same filter as the BookingRepository lists).
        var (branchId, branchName) = (scope.SubeId, scope.SubeAd);
        // Rezervasyon çıkış + dönüş (Rezerv/Onayli). Şube kapsamı: çıkış ofisi (uygulama listeleriyle aynı kural).
        foreach (var r in await db.Reservations.AsNoTracking()
            .Where(r => (r.Durum == ReservationStatus.Rezerv || r.Durum == ReservationStatus.Onayli) && r.BitTar >= lowerBound
                        && (scope.Unrestricted || (branchId != null && r.CikisSubeId == branchId)
                            || ((branchId == null || r.CikisSubeId == null) && branchName != null && r.CikisOfisi != null && r.CikisOfisi.Trim() == branchName)))
            .ToListAsync(ct))
        {
            Timed($"rez-{r.Id}-cikis", r.BasTar, $"Çıkış: {P(r.VehicleId)} — {A(r.MusteriId)}");
            Timed($"rez-{r.Id}-donus", r.BitTar, $"Dönüş: {P(r.VehicleId)} — {A(r.MusteriId)}");
        }
        // Aktif kira dönüşü (Kirada, henüz dönmemiş). Şube kapsamı: çıkış ofisi.
        foreach (var r in await db.Rentals.AsNoTracking()
            .Where(r => r.Durum == RentalStatus.Kirada && r.GercekDonusTar == null
                        && (scope.Unrestricted || (branchId != null && r.CikisSubeId == branchId)
                            || ((branchId == null || r.CikisSubeId == null) && branchName != null && r.CikisOfisi != null && r.CikisOfisi.Trim() == branchName))).ToListAsync(ct))
            Timed($"kira-{r.Id}-donus", r.BitTar, $"Dönüş (kira): {P(r.VehicleId)} — {A(r.MusteriId)}");

        // Vade: sigorta (Trafik/Kasko), muayene, MTV (ödenmemiş). Şube kapsamı: aracın şubesi.
        foreach (var p in await db.InsurancePolicies.AsNoTracking().Where(p => p.Bitis >= lowerBound).ToListAsync(ct))
            if (VehicleInScope(p.VehicleId))
                AllDay($"sig-{p.Id}", p.Bitis, $"{p.Tip} bitiş: {P(p.VehicleId)}");
        foreach (var m in await db.InspectionRecords.AsNoTracking().Where(x => x.Bitis >= lowerBound).ToListAsync(ct))
            if (VehicleInScope(m.VehicleId))
                AllDay($"muay-{m.Id}", m.Bitis, $"Muayene bitiş: {P(m.VehicleId)}");
        foreach (var t in await db.MtvRecords.AsNoTracking().Where(x => !x.Odendi && x.Vade >= lowerBound).ToListAsync(ct))
            if (VehicleInScope(t.VehicleId))
                AllDay($"mtv-{t.Id}", t.Vade, $"MTV vade: {P(t.VehicleId)}");
        // Ceza vade (iptal/ödenmemiş olanlar). Şube kapsamında araçsız ceza gösterilmez.
        foreach (var c in await db.Penalties.AsNoTracking()
            .Where(x => x.Durum != PenaltyStatus.Iptal && x.Durum != PenaltyStatus.Odendi && x.VadeTarihi >= lowerBound).ToListAsync(ct))
            if (c.VehicleId is Guid cvId ? VehicleInScope(cvId) : scope.Unrestricted)
                AllDay($"ceza-{c.Id}", c.VadeTarihi, $"Ceza vade: {P(c.VehicleId ?? Guid.Empty)}");
        // Fatura ödeme vadesi — FİNANSAL: şube-kapsamlı Operatör feed'inde GÖSTERİLMEZ (O4: uygulamada da
        // Operatör finans tutarı görmez; feed yan kapı olmasın).
        if (scope.Unrestricted)
            foreach (var f in await db.Invoices.AsNoTracking().Where(x => x.VadeTarihi != null && x.VadeTarihi >= lowerBound).ToListAsync(ct))
                AllDay($"fat-{f.Id}", f.VadeTarihi!.Value, $"Fatura ödeme: {(f.GenelToplam * f.Kur).ToString("N0", CultureInfo.GetCultureInfo("tr-TR"))} TL"); // döviz faturada TL karşılığı (×Kur)

        sb.Append("END:VCALENDAR\r\n");
        return sb.ToString();
    }

    private static string Utc(DateTimeOffset d) => d.UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
    private static string Esc(string s) =>
        s.Replace("\\", "\\\\").Replace(";", "\\;").Replace(",", "\\,").Replace("\r", "").Replace("\n", "\\n");
}
