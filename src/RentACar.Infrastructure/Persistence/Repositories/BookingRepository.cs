using Microsoft.EntityFrameworkCore;
using Npgsql;
using RentACar.Application.Bookings;
using RentACar.Application.Common;
using RentACar.Domain.Entities;
using RentACar.Domain.Enums;

using RentACar.Domain.Common;

namespace RentACar.Infrastructure.Persistence.Repositories;

/// <summary>
/// Rezervasyon + kira kalıcılığı. Boşluksuz sıra tahsisi ve insert AYNI transaction'da.
/// Kira insert'inde DB exclusion constraint (23P01) çakışmayı engeller → AvailabilityConflict.
/// </summary>
public sealed class BookingRepository(IDbContextFactory<AppDbContext> factory) : IBookingRepository
{
    private readonly IDbContextFactory<AppDbContext> _factory = factory;

    // ---- Rezervasyon ----

    public async Task<IReadOnlyList<Reservation>> ListReservationsAsync(RentACar.Application.Authorization.BranchScope.BranchFilter scope = default, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var q = db.Reservations.AsNoTracking();
        // C4 ŞABLON (InScope ile birebir): türetilmiş-FK-eşit VEYA ofis-metni-eşit (Ordinal).
        if (!scope.Unrestricted)
        {
            var kid = scope.SubeId; var kad = scope.SubeAd;
            q = q.Where(r => (kid != null && r.CikisSubeId == kid)
                          || ((kid == null || r.CikisSubeId == null) && kad != null && r.CikisOfisi != null && r.CikisOfisi.Trim() == kad)); // C5
        }
        return await q.OrderByDescending(r => r.CreatedAtUtc).ToListAsync(ct);
    }

    /// <summary>
    /// FAZ-48 — rezervasyon arama. Şube kapsamı SearchRentalRowsAsync ile BİREBİR aynı C4/C5
    /// şablonuyla uygulanır (kendi kopyası yazılmaz). Serbest metin araması müşteri adı/plaka
    /// içerdiğinden çözümlemeden SONRA (bellek-içi) uygulanır — kira tarafındaki desen.
    /// </summary>
    public async Task<IReadOnlyList<ReservationRow>> SearchReservationsAsync(
        ReservationFilter filter, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);

        var q = db.Reservations.AsNoTracking();
        // C4 ŞABLON (InScope ile birebir): türetilmiş-FK-eşit VEYA ofis-metni-eşit (Ordinal).
        if (!filter.Kapsam.Unrestricted)
        {
            var kid = filter.Kapsam.SubeId; var kad = filter.Kapsam.SubeAd;
            q = q.Where(r => (kid != null && r.CikisSubeId == kid)
                          || ((kid == null || r.CikisSubeId == null) && kad != null && r.CikisOfisi != null && r.CikisOfisi.Trim() == kad)); // C5
        }
        if (filter.Durum is { } d) q = q.Where(r => r.Durum == d);
        if (filter.TarihMin is { } min) q = q.Where(r => r.BasTar >= min);
        if (filter.TarihMax is { } max) q = q.Where(r => r.BasTar <= max);

        var reservations = await q.OrderByDescending(r => r.CreatedAtUtc).ToListAsync(ct);
        if (reservations.Count == 0) return [];

        var custIds = reservations.Select(r => r.MusteriId).Distinct().ToList();
        var vehIds = reservations.Select(r => r.VehicleId).Distinct().ToList();

        // PII çözülmez: DisplayName girdileri (Unvan/Ad/Soyad) ve CepTel düz-metin kolonlar.
        var accountLines = await db.Customers.AsNoTracking().Where(c => custIds.Contains(c.Id))
                .Select(c => new { c.Id, c.Tip, c.Unvan, c.Ad, c.Soyad, c.CepTel, c.AnonimAd }).ToListAsync(ct);
        var customers = accountLines.ToDictionary(c => c.Id, c => (
                Ad: new Customer { Tip = c.Tip, Unvan = c.Unvan, Ad = c.Ad, Soyad = c.Soyad }.DisplayName,
                c.CepTel));
        // F5.1 adversarial L5 — KVKK: adı anonimleştirilmiş carinin GERÇEK adı arama terimiyle eşleşmez (aksi hâlde
        // "soyadı X olan var mı" sorusu, adı gizlenen kişinin kimliğini sızdırır). Görüntü kuralı MusteriGorunumu'nda.
        var anonymousNames = accountLines.Where(c => c.AnonimAd).Select(c => c.Id).ToHashSet();
        var plates = (await db.Vehicles.AsNoTracking().Where(v => vehIds.Contains(v.Id))
                .Select(v => new { v.Id, v.Plaka }).ToListAsync(ct))
            .ToDictionary(v => v.Id, v => v.Plaka);

        var rows = reservations.Select(r =>
        {
            var account = customers.TryGetValue(r.MusteriId, out var c) ? c : (Ad: "—", CepTel: (string?)null);
            return new ReservationRow(r, account.Ad, account.CepTel, plates.GetValueOrDefault(r.VehicleId, "—"),
                anonymousNames.Contains(r.MusteriId));
        }).AsEnumerable();

        // Kaynak eşleşmesi BELLEK-İÇİ ve ORDINAL: SQL'e `lower()` olarak itmek karşılaştırmayı iki ayrı
        // kültüre (C# ToLower + PG collation) böler — Türkçe I/İ çiftinde ikisi ayrışır ve "Web Sitesi"
        // gibi bir kaynak sessizce eşleşmez. Ekranın FAZ-85'teki davranışı da tam olarak buydu.
        if (!string.IsNullOrWhiteSpace(filter.Kaynak))
        {
            var source = filter.Kaynak.Trim();
            rows = rows.Where(r => string.Equals(r.Rez.Kaynak?.Trim(), source, StringComparison.OrdinalIgnoreCase));
        }
        if (!string.IsNullOrWhiteSpace(filter.Query))
        {
            var t = filter.Query.Trim();
            // Plaka DB'de boşluksuz saklanıyor: kullanıcı "34 AA 11" yazınca da bulunsun diye terim
            // ayrıca harf/rakama indirgenip DENENİR (yalnız GENİŞLETİR — ham eşleşme aynen korunur).
            var plateTerm = new string(t.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());
            rows = rows.Where(r =>
                r.Rez.ReservationNo.Contains(t, StringComparison.OrdinalIgnoreCase)
                || (!anonymousNames.Contains(r.Rez.MusteriId) && r.MusteriAd.Contains(t, StringComparison.OrdinalIgnoreCase))
                || r.Plaka.Contains(t, StringComparison.OrdinalIgnoreCase)
                || (plateTerm.Length > 0 && r.Plaka.Contains(plateTerm, StringComparison.OrdinalIgnoreCase)));
        }
        return rows.ToList();
    }

    public async Task<Reservation?> FindReservationAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        return await db.Reservations.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, ct);
    }

    public async Task CreateReservationAsync(Reservation reservation, CancellationToken ct = default)
    {
        await PgRetry.RunAsync(async () => // P0-5: deadlock/serialization çakışmasında baştan dene
        {
            await using var db = await _factory.CreateDbContextAsync(ct);
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            reservation.ReservationNo = await DocumentNoGenerator.GenerateAsync(db, db.TenantId, DocumentNoType.Rezervasyon, ct);
            db.Reservations.Add(reservation);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }, ct);
    }

    /// <summary>F5.1 adversarial L6 — sürümsüz yol da satır kilidi (<c>FOR UPDATE</c>) ALTINDA oku-uygula-yaz:
    /// onayla/iptal/güncelle'nin <paramref name="apply"/> içindeki durum denetimi eşzamanlı kiraya-çevirme ile yarışamaz
    /// (kiraya çevrilmiş rezervasyon "İptal"/"Onaylı"ya ezilmez).</summary>
    public Task<bool> UpdateReservationAsync(Guid id, Action<Reservation> apply, CancellationToken ct = default)
        => RowVersionSql.UpdateAsync(_factory, RowVersionSql.Reservations, id, expectedVersion: null,
            (db, k, c) => db.Reservations.FirstOrDefaultAsync(x => x.Id == k, c), apply, ct);

    public Task<bool> UpdateReservationAsync(Guid id, string? expectedVersion, Action<Reservation> apply, CancellationToken ct = default)
        => RowVersionSql.UpdateAsync(_factory, RowVersionSql.Reservations, id, expectedVersion,
            (db, k, c) => db.Reservations.FirstOrDefaultAsync(x => x.Id == k, c), apply, ct);

    public async Task<string?> ReservationVersionAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        return await RowVersionSql.ReadAsync(db, RowVersionSql.Reservations, id, ct);
    }

    // ---- Kira ----

    public async Task<IReadOnlyList<RentalContract>> ListRentalsAsync(RentACar.Application.Authorization.BranchScope.BranchFilter scope = default, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var q = db.Rentals.AsNoTracking();
        // C4 ŞABLON (InScope ile birebir): türetilmiş-FK-eşit VEYA ofis-metni-eşit (Ordinal).
        if (!scope.Unrestricted)
        {
            var kid = scope.SubeId; var kad = scope.SubeAd;
            q = q.Where(r => (kid != null && r.CikisSubeId == kid)
                          || ((kid == null || r.CikisSubeId == null) && kad != null && r.CikisOfisi != null && r.CikisOfisi.Trim() == kad)); // C5
        }
        return await q.OrderByDescending(r => r.CreatedAtUtc).ToListAsync(ct);
    }

    public async Task<RentalContract?> FindRentalAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        return await db.Rentals.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, ct);
    }

    public async Task<IReadOnlyList<RentalRow>> SearchRentalRowsAsync(RentalFilter filter, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);

        var q = db.Rentals.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(filter.Sube)) q = q.Where(r => r.CikisOfisi == filter.Sube);
        // C4 ŞABLON (InScope ile birebir): türetilmiş-FK-eşit VEYA ofis-metni-eşit (Ordinal).
        if (!filter.Kapsam.Unrestricted)
        {
            var kkid = filter.Kapsam.SubeId; var kkad = filter.Kapsam.SubeAd;
            q = q.Where(r => (kkid != null && r.CikisSubeId == kkid)
                          || ((kkid == null || r.CikisSubeId == null) && kkad != null && r.CikisOfisi != null && r.CikisOfisi.Trim() == kkad)); // C5
        }
        if (filter.Durum is { } d) q = q.Where(r => r.Durum == d);

        // FAZ-46 — tarih aralığı HANGİ alana uygulanacak (canlı "Tarih Listesi" seçicisi).
        // null → Baslangic: bu fazdan önceki davranış birebir korunur.
        var min = filter.BaslangicMin; var max = filter.BaslangicMax;
        if (min is not null || max is not null)
        {
            switch (filter.TarihTuru ?? DateListType.Baslangic)
            {
                case DateListType.Bitis:
                    if (min is { } bmin) q = q.Where(r => r.BitTar >= bmin);
                    if (max is { } bmax) q = q.Where(r => r.BitTar <= bmax);
                    break;
                case DateListType.Islem:
                    if (min is { } imin) q = q.Where(r => r.CreatedAtUtc >= imin);
                    if (max is { } imax) q = q.Where(r => r.CreatedAtUtc <= imax);
                    break;
                case DateListType.Vade:
                    // Vadesi GİRİLMEMİŞ sözleşme vade aralığına DÜŞMEZ (null sessizce eşleşmez).
                    if (min is { } vmin) q = q.Where(r => r.VadeTar != null && r.VadeTar >= vmin);
                    if (max is { } vmax) q = q.Where(r => r.VadeTar != null && r.VadeTar <= vmax);
                    break;
                default:
                    if (min is { } smin) q = q.Where(r => r.BasTar >= smin);
                    if (max is { } smax) q = q.Where(r => r.BasTar <= smax);
                    break;
            }
        }

        // FAZ-46 — ofis filtresi çıkış/dönüş ayrımıyla. Seçim yoksa eski davranış (herhangi biri).
        if (!string.IsNullOrWhiteSpace(filter.Ofis))
        {
            var office = filter.Ofis;
            q = filter.OfisDurum switch
            {
                OfficeStatus.Cikis => q.Where(r => r.CikisOfisi == office),
                OfficeStatus.Donus => q.Where(r => r.DonusOfisi == office),
                _ => q.Where(r => r.CikisOfisi == office || r.DonusOfisi == office)
            };
        }

        // FAZ-46 — sözleşmenin KENDİ Kaynak alanı. Karşılaştırma bellek-içi yapılamaz (sayfa
        // tümünü çekmesin diye) ama kültür tuzağına düşmemek için SQL'e lower() itilmez:
        // eşitlik Ordinal'e denk gelen doğrudan karşılaştırmadır (Trim uygulaması yazma yolunda).
        if (!string.IsNullOrWhiteSpace(filter.RezKaynak))
        {
            var source = filter.RezKaynak.Trim();
            q = q.Where(r => r.Kaynak == source);
        }
        if (filter.PersonelId is { } pid) q = q.Where(r => r.TeslimAlanPersonelId == pid);

        // FAZ-46 — araç boyutundan süzme (sahip / grup). Araç kümesi ÖNCE çözülür: aksi hâlde
        // her satır için araç sorgusu gerekirdi. Eşleşen araç yoksa sonuç boştur (erken çıkış).
        if (!string.IsNullOrWhiteSpace(filter.SahipGrup) || !string.IsNullOrWhiteSpace(filter.AracGrubu))
        {
            var vq = db.Vehicles.AsNoTracking().Select(v => new { v.Id, v.Grup, v.AracSahibi });
            if (!string.IsNullOrWhiteSpace(filter.SahipGrup))
            {
                var owner = filter.SahipGrup.Trim();
                vq = vq.Where(v => v.AracSahibi == owner);
            }
            if (!string.IsNullOrWhiteSpace(filter.AracGrubu))
            {
                var group = filter.AracGrubu.Trim();
                vq = vq.Where(v => v.Grup == group);
            }
            var matching = await vq.Select(v => v.Id).ToListAsync(ct);
            if (matching.Count == 0) return [];
            q = q.Where(r => matching.Contains(r.VehicleId));
        }

        var rentals = await q.OrderByDescending(r => r.CreatedAtUtc).ToListAsync(ct);

        var custIds = rentals.Select(r => r.MusteriId).Distinct().ToList();
        var vehIds = rentals.Select(r => r.VehicleId).Distinct().ToList();
        var rentalIds = rentals.Select(r => r.Id).ToList();

        var custRows = await db.Customers.AsNoTracking().Where(c => custIds.Contains(c.Id)).ToListAsync(ct);
        var custNames = custRows.ToDictionary(c => c.Id, c => c.DisplayName);
        // KVKK (rezervasyon aramasıyla aynı desen): adı anonimleştirilmiş carinin GERÇEK adı arama terimiyle
        // eşleşmez; satır bayrağı taşır, /api/ui yüzeyleri MusteriGorunumu.ListeAdi ile maskeler.
        var anonymousNames = custRows.Where(c => c.AnonimAd).Select(c => c.Id).ToHashSet();
        var plates = (await db.Vehicles.AsNoTracking().Where(v => vehIds.Contains(v.Id))
            .Select(v => new { v.Id, v.Plaka }).ToListAsync(ct))
            .ToDictionary(v => v.Id, v => v.Plaka);
        var invoicedSet = (await db.Invoices.AsNoTracking()
            .Where(i => i.RentalId != null && rentalIds.Contains(i.RentalId!.Value))
            .Select(i => i.RentalId!.Value).ToListAsync(ct)).ToHashSet();

        var rows = rentals.Select(r => new RentalRow
        {
            Id = r.Id,
            SozlesmeNo = r.SozlesmeNo,
            MusteriId = r.MusteriId,
            Doviz = r.Doviz,
            MusteriAd = custNames.GetValueOrDefault(r.MusteriId, "—"),
            MusteriAnonimAd = anonymousNames.Contains(r.MusteriId),
            Plaka = plates.GetValueOrDefault(r.VehicleId, "—"),
            BasTar = r.BasTar,
            BitTar = r.BitTar,
            Gun = r.Gun,
            Tutar = r.Tutar,
            GenelToplam = r.GenelToplam,
            Bakiye = r.Bakiye,
            Durum = r.Durum,
            Faturali = invoicedSet.Contains(r.Id),
            // FAZ-46 — entity'de zaten var olan kolonlar projeksiyona taşındı (hesap YOK).
            Kaynak = r.Kaynak,
            Provizyon = r.Provizyon,
            Depozito = r.Depozito,
            KomisyonOran = r.KomisyonOran,
            KomisyonTutar = r.KomisyonTutar,
            VadeTar = r.VadeTar,
            OnayKodu = r.OnayKodu,
            ProjeAdi = r.ProjeAdi,
            AssistFirma = r.AssistFirma,
            OzelSoforBilgisi = r.OzelSoforBilgisi,
            HediyeGun = r.HediyeGun,
            FaturalananGun = r.FaturalananGun,
            CikisOfisi = r.CikisOfisi,
            DonusOfisi = r.DonusOfisi
        }).AsEnumerable();

        if (filter.Faturali is { } fat) rows = rows.Where(r => r.Faturali == fat);
        if (!string.IsNullOrWhiteSpace(filter.Query))
        {
            var t = filter.Query.Trim();
            rows = rows.Where(r =>
                r.SozlesmeNo.Contains(t, StringComparison.OrdinalIgnoreCase)
                || (!r.MusteriAnonimAd && r.MusteriAd.Contains(t, StringComparison.OrdinalIgnoreCase))
                || r.Plaka.Contains(t, StringComparison.OrdinalIgnoreCase));
        }
        return rows.ToList();
    }

    public async Task CreateRentalAsync(
        RentalContract contract, Func<RentalContract, ContractFeeData, NewRentalLines> buildLines, CancellationToken ct = default)
    {
        await PgRetry.RunAsync(async () => // P0-5: deadlock/serialization çakışmasında baştan dene
        {
            await using var db = await _factory.CreateDbContextAsync(ct);
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            contract.SozlesmeNo = await DocumentNoGenerator.GenerateAsync(db, db.TenantId, DocumentNoType.KiraSozlesmesi, ct);
            try
            {
                await AddRentalWithLinesAsync(db, contract, buildLines, ct);
                await tx.CommitAsync(ct);
            }
            catch (DbUpdateException ex) when (IsExclusionViolation(ex))
            {
                await tx.RollbackAsync(ct);
                throw new AvailabilityConflictException();
            }
        }, ct);
    }

    public Task<bool> UpdateRentalAsync(Guid id, Action<RentalContract> apply, CancellationToken ct = default)
        => UpdateRentalAsync(id, null, apply, ct);

    public async Task<bool> UpdateRentalAsync(Guid id, string? expectedVersion, Action<RentalContract> apply, CancellationToken ct = default)
    {
        return await PgRetry.RunAsync(async () => // P0-5: deadlock/serialization çakışmasında baştan dene
        {
            await using var db = await _factory.CreateDbContextAsync(ct);
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            // F4.1 adversarial M2: satır OKUNMADAN önce kilitlenir — eşzamanlı dönüş/ek hizmet/uzatma
            // serileşir, apply kilit altındaki GÜNCEL durumu görür (Tamamlandı kira uzatılamaz, += kaybolmaz).
            await RentalLocks.RowAsync(db, id, ct);
            // F4.3 adversarial F2: iyimser eşzamanlılık — sürüm kilit ALTINDA okunur (kontrol ile yazma arasında
            // başka yazım giremez). Bayat istemci (başka oturum drop ücretini değiştirdi) hiçbir şey yazamaz.
            if (expectedVersion is not null && await RentalLocks.VersionAsync(db, id, ct) is { } current
                && !string.Equals(current, expectedVersion.Trim(), StringComparison.Ordinal))
                throw new ConcurrentModificationException(ConcurrentModificationException.RentalMessage);
            var r = await db.Rentals.FirstOrDefaultAsync(x => x.Id == id, ct);
            if (r is null) return false;
            apply(r);
            try
            {
                await db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
            }
            catch (DbUpdateException ex) when (IsExclusionViolation(ex))
            {
                // Kira uzatma (ExtendAsync) tarih aralığını değiştirdiğinde GiST exclusion'a takılabilir →
                // CreateRentalAsync ile aynı zarif hata (adversarial I1 MEDIUM-1).
                await tx.RollbackAsync(ct);
                throw new AvailabilityConflictException();
            }
            return true;
        }, ct);
    }

    public async Task<string?> RentalVersionAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        return await RentalLocks.VersionAsync(db, id, ct);
    }

    public Task<bool> UpdateRentalWithVehicleAsync(
        Guid id, Action<RentalContract> applyRental, Action<Vehicle> applyVehicle,
        Func<RentalContract, VehicleKmLog>? kmLog = null, RentACar.Application.Kabis.KabisOutbox? kabis = null,
        CancellationToken ct = default)
        => UpdateRentalVehicleAsync(id, (r, _) => applyRental(r), applyVehicle, kmLog, kabis, contextual: false, ct);

    public Task<bool> UpdateRentalWithVehicleAsync(
        Guid id, Action<RentalContract, KiraKilitBaglami> applyRental, Action<Vehicle> applyVehicle,
        Func<RentalContract, VehicleKmLog>? kmLog = null, RentACar.Application.Kabis.KabisOutbox? kabis = null,
        CancellationToken ct = default)
        => UpdateRentalVehicleAsync(id, applyRental, applyVehicle, kmLog, kabis, contextual: true, ct);

    private async Task<bool> UpdateRentalVehicleAsync(
        Guid id, Action<RentalContract, KiraKilitBaglami> applyRental, Action<Vehicle> applyVehicle,
        Func<RentalContract, VehicleKmLog>? kmLog, RentACar.Application.Kabis.KabisOutbox? kabis, bool contextual,
        CancellationToken ct)
    {
        return await PgRetry.RunAsync(async () => // deadlock/serialization çakışmasında baştan dene
        {
            // ServiceRecordRepository.TransitionAsync deseni: tek context + TX + iki entity + tek SaveChanges.
            // Araç TX İÇİNDE okunur — PgRetry tekrarında bayat vehicle okunmaz (adversarial inceleme 3a).
            await using var db = await _factory.CreateDbContextAsync(ct);
            await using var tx = await db.Database.BeginTransactionAsync(ct);

            // F4.1 adversarial M2/M3: bağlamlı yolda ÖNCE kira-fatura advisory kilidi (fatura kesimiyle
            // serileşir), SONRA satır kilidi (KiraKilitleri sıra kuralı). Satır OKUNMADAN önce kilitlenir.
            if (contextual) await RentalLocks.InvoiceAsync(db, id, ct);
            await RentalLocks.RowAsync(db, id, ct);

            var r = await db.Rentals.FirstOrDefaultAsync(x => x.Id == id, ct);
            if (r is null) return false;

            // Ek hizmet toplamı ve açık fatura KİLİT ALTINDA: ek hizmet ekle/sil de aynı satır kilidini
            // alıp SUM'u yazıyor → burada okunan toplam commit edilmiş son hâldir.
            var context = contextual
                ? new KiraKilitBaglami(
                    await db.RentalAddOns.Where(a => a.RentalId == id).SumAsync(a => a.Toplam, ct),
                    await RentalLocks.HasOpenInvoiceAsync(db, id, ct),
                    // #391 M3: yansıtılmış HGS geçişi — iptal ve geçişten önceki dönüş bunu görür (satır kilidi altında).
                    await db.HgsGecisleri.AsNoTracking()
                        .Where(c => c.RentalId == id && c.Durum == HgsCrossingStatus.Yansitildi)
                        .MaxAsync(c => (DateTimeOffset?)c.GecisZamani, ct))
                : new KiraKilitBaglami(0m, false);
            applyRental(r, context);

            var vehicle = await db.Vehicles.FirstOrDefaultAsync(v => v.Id == r.VehicleId, ct);
            if (vehicle is not null)
            {
                applyVehicle(vehicle);
                vehicle.UpdatedAtUtc = DateTimeOffset.UtcNow;
            }

            // FAZ 2.5: km zaman-serisi — kira güncellemesiyle AYNI transaction (yarım seri kalmaz).
            if (kmLog is not null) db.KmLoglari.Add(kmLog(r));

            // KABİS outbox: teslim/dönüş commit olduysa kuyruk kaydı da vardır (arada çökme yarım bırakamaz).
            if (kabis is not null) await KabisQueries.AddOutboxAsync(db, r.Id, kabis, ct);

            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return true;
        }, ct);
    }

    public async Task<bool> HasOverlappingActiveRentalAsync(
        Guid vehicleId, DateTimeOffset startDate, DateTimeOffset bitTar,
        Guid? excludeRentalId = null, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        return await db.Rentals.AsNoTracking()
            .Where(r => r.VehicleId == vehicleId
                && r.Durum == RentalStatus.Kirada
                && (excludeRentalId == null || r.Id != excludeRentalId)
                && r.BasTar < bitTar && startDate < r.BitTar) // [bas,bit) ∩ [r.Bas,r.Bit)
            .AnyAsync(ct);
    }

    public async Task<Guid> ConvertToRentalAsync(
        Guid reservationId, Func<Reservation, RentalContract> buildRental,
        Func<RentalContract, ContractFeeData, NewRentalLines> buildLines, CancellationToken ct = default)
    {
        return await PgRetry.RunAsync(async () => // P0-5: deadlock/serialization çakışmasında baştan dene
        {
            await using var db = await _factory.CreateDbContextAsync(ct);
            await using var tx = await db.Database.BeginTransactionAsync(ct);

            // F5.1 adversarial L6: satır OKUMADAN ÖNCE kilitlenir, durum kilit ALTINDA yeniden denetlenir — servisin kilit
            // dışı kontrolü ile eşzamanlı iptal/ikinci çevirme arasındaki pencere kapanır.
            await RowVersionSql.LockAsync(db, RowVersionSql.Reservations, reservationId, ct);
            var reservation = await db.Reservations.FirstOrDefaultAsync(r => r.Id == reservationId, ct)
                ?? throw new ValidationException("Rezervasyon bulunamadı.");
            if (reservation.RentalContractId is not null
                || reservation.Durum is not (ReservationStatus.Rezerv or ReservationStatus.Onayli))
                throw new ConcurrentModificationException(
                    $"Rezervasyon bu sırada başka bir oturumda '{reservation.Durum}' durumuna geçti; kiraya çevrilmedi.");

            var rental = buildRental(reservation);
            rental.SozlesmeNo = await DocumentNoGenerator.GenerateAsync(db, db.TenantId, DocumentNoType.KiraSozlesmesi, ct);

            reservation.Durum = ReservationStatus.KirayaCevrildi;
            reservation.RentalContractId = rental.Id;
            reservation.UpdatedAtUtc = DateTimeOffset.UtcNow;

            try
            {
                // rental insert + ücret satırları + dönem planı + reservation update + audit, atomik
                await AddRentalWithLinesAsync(db, rental, buildLines, ct);
                await tx.CommitAsync(ct);
            }
            catch (DbUpdateException ex) when (IsExclusionViolation(ex))
            {
                await tx.RollbackAsync(ct);
                throw new AvailabilityConflictException();
            }

            return rental.Id;
        }, ct);
    }

    /// <summary>
    /// Kira + alt satırları (DEVIR §6) çağıranın transaction'ında TEK SaveChanges ile yazar: toplamlar kalemlerle
    /// birlikte (RentalTotals — ek hizmet deposuyla aynı formül); kalemler kira grafına (EkHizmetler) bağlanır, EF
    /// kirayı FK sırasıyla önce ekler. PgRetry yeniden denemesi AYNI nesnelerle gelir (doğrudan kira): navigasyon her
    /// denemede baştan atanır, böylece önceki denemenin EF fixup'ı (kalemleri EkHizmetler'e eklemesi) ikinci bir
    /// INSERT üretemez (#416 M1: 40P01 sonrası 23505 PK_RentalAddOns → 500). Dönem satırlarının navigasyonu yok;
    /// her denemede taze context'e Added olarak girerler. Satırlar her denemede, o denemenin transaction'ında okunan ücret
    /// ana verisinden yeniden kurulur (#416 L2).
    /// </summary>
    private static async Task AddRentalWithLinesAsync(
        AppDbContext db, RentalContract rental, Func<RentalContract, ContractFeeData, NewRentalLines> buildLines, CancellationToken ct)
    {
        await VehicleCommitmentQueries.LockUnsoldAsync(db, rental.VehicleId, ct);
        var lines = buildLines(rental, await ReadFeeDataAsync(db, rental, ct));
        if (lines.AddOns.Any(a => a.RentalId != rental.Id) || lines.Periods.Any(p => p.RentalId != rental.Id))
            throw new InvalidOperationException("Alt satır başka bir kiraya ait.");
        RentalTotals.Recompute(rental, lines.AddOns.Sum(a => a.Toplam));
        rental.EkHizmetler = [.. lines.AddOns];
        db.Rentals.Add(rental);
        db.FaturaDonemleri.AddRange(lines.Periods);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// #416 L2: sistem ücretinin ana verisi, çağıranın transaction'ında ve KENDİ bağlantısından (ek bağlantı yok — L1)
    /// okunur; çevirmede rezervasyon kilidi ALINDIKTAN sonra, doğrudan kirada sözleşme no tahsisinden sonra. Sıralar
    /// depo listeleriyle aynı (VehicleGroupRepository/DropDefinitionRepository/AddOnDefinitionRepository.ListAsync) →
    /// önizleme ile aynı eşleşme.
    /// </summary>
    private static async Task<ContractFeeData> ReadFeeDataAsync(AppDbContext db, RentalContract rental, CancellationToken ct) => new(
        await db.Vehicles.AsNoTracking().Where(v => v.Id == rental.VehicleId).Select(v => v.Grup).FirstOrDefaultAsync(ct),
        await db.VehicleGroups.AsNoTracking().OrderBy(g => g.Kod).ToListAsync(ct),
        await db.Customers.AsNoTracking().Where(c => c.Id == rental.MusteriId).Select(c => c.DogumTarihi).FirstOrDefaultAsync(ct),
        await db.DropTanimlari.AsNoTracking().OrderBy(t => t.Lokasyon).ThenBy(t => t.Sube).ToListAsync(ct),
        await db.EkHizmetTanimlari.AsNoTracking().OrderBy(t => t.Kod).ToListAsync(ct));

    private static bool IsExclusionViolation(DbUpdateException ex)
        => ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.ExclusionViolation };
}
