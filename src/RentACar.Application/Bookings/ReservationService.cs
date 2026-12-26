using RentACar.Application.Authorization;
using RentACar.Application.Common;
using RentACar.Application.Customers;
using RentACar.Application.Pricing;
using RentACar.Application.Vehicles;
using RentACar.Application.ReservationSources;
using RentACar.Domain.Common;
using RentACar.Domain.Entities;
using RentACar.Domain.Enums;

namespace RentACar.Application.Bookings;

/// <summary>
/// Rezervasyon iş mantığı + durum makinesi (Rezerv→Onaylı→KirayaCevrildi/İptal).
/// Tenant izolasyonu/audit alt katmanda otomatik. Liste rol bazlı şube kapsamıyla (çıkış ofisi).
/// </summary>
public sealed class ReservationService(
    IBookingRepository repository, ICurrentUser currentUser, PricingService pricing, FeeLineService feeLines,
    ReservationSourceRuleService sourceRule, ICustomerRepository customers, IVehicleRepository vehicles,
    Finance.ICashRepository cash, TenantBookingRules tenantRules)
{
    private readonly IBookingRepository _repository = repository;
    private readonly ICurrentUser _currentUser = currentUser;
    private readonly PricingService _pricing = pricing;
    private readonly FeeLineService _feeLines = feeLines;
    private readonly ReservationSourceRuleService _sourceRule = sourceRule; // FAZ-49

    public Task<IReadOnlyList<Reservation>> ListAsync(CancellationToken ct = default)
        => _repository.ListReservationsAsync(BranchScope.EffectiveFilter(_currentUser), ct); // C4

    /// <summary>FAZ-48 — rezervasyon listesi: filtre + müşteri/araç adları. Rol bazlı şube kapsamı
    /// BURADA zorlanır (çağıranın filtredeki Kapsam'ı yok sayılır — genişletme yolu yok).</summary>
    public Task<IReadOnlyList<ReservationRow>> SearchAsync(ReservationFilter filter, CancellationToken ct = default)
    {
        filter.Kapsam = BranchScope.EffectiveFilter(_currentUser); // C4: FK-farkındalı
        return _repository.SearchReservationsAsync(filter, ct);
    }

    public async Task<Reservation?> GetAsync(Guid id, CancellationToken ct = default)
    {
        var r = await _repository.FindReservationAsync(id, ct);
        if (r is not null) BranchScope.RequireInScope(_currentUser, r.CikisSubeId, r.CikisOfisi); // adversarial M3
        return r;
    }

    public async Task<Guid> CreateAsync(BookingInput input, CancellationToken ct = default)
    {
        PermissionGuard.Require(_currentUser, Permission.OperationsWrite); // adversarial M4
        BookingMath.Validate(input);
        DatePolicy.ReservationStart(input.BasTar); // geçmişe kapalı; gelecek ≤ +1yıl
        // FAZ-49 KURAL MATRİSİ — GİRİŞ NOKTASINDA (fiyatlamadan/kabulden ÖNCE): kaynağın gün sınırı
        // ve drop yasağı burada reddedilir, km sınırsızlığı burada sabitlenir.
        var source = await _sourceRule.ResolveAsync(input.Kaynak, ct);
        ReservationSourceRule.MaxDaysGuard(source, BookingMath.ComputeDays(input.BasTar, input.BitTar));
        ReservationSourceRule.DropGuard(source, input.CikisOfisi, input.DonusOfisi);
        await tenantRules.EnsureDaysAsync(input.BasTar, input.BitTar, ct: ct);
        // #366 M2: sınırsızlık AÇIK bayrak (form ya da KmSinirsiz kaynak); limit 0 = BOŞ → dönüşümde tarife/grup.
        var kmUnlimited = (input.KmSinirsiz ?? false) || source is { KmSinirsiz: true };
        var kmLimit = kmUnlimited ? 0 : input.KmLimit;
        // Varlık kontrolü (DEVIR §6 Low): müşteri/araç bu kiracıda var olmalı — kiraya çevrilince aynı kimlikler
        // kiraya taşınır. Harici API, /api/ui ve Blazor aynı kuraldan geçer (uç kopyaları kaldırıldı).
        await BookingPartyCheck.RequireAsync(customers, vehicles, input.MusteriId, input.VehicleId, ct);
        var pr = await _pricing.PriceAsync(input, ct: ct); // fiyat motoru: manuel >0 kazanır, yoksa tarife

        // Aktif kira çakışması varsa rezervasyon alınamaz (yumuşak ön-kontrol).
        if (await _repository.HasOverlappingActiveRentalAsync(input.VehicleId, input.BasTar, input.BitTar, null, ct))
            throw new AvailabilityConflictException();

        var reservation = new Reservation
        {
            Durum = ReservationStatus.Rezerv,
            MusteriId = input.MusteriId,
            VehicleId = input.VehicleId,
            BasTar = input.BasTar,
            BitTar = input.BitTar,
            CikisOfisi = input.CikisOfisi,
            DonusOfisi = input.DonusOfisi,
            Gun = pr.Gun,
            GunlukUcret = input.GunlukUcret,
            Tutar = pr.Tutar,
            HediyeGun = pr.HediyeGun, FaturalananGun = pr.FaturalananGun, IskontoTutar = pr.IskontoTutar, HaftaSonuFark = pr.HaftaSonuFark,
            KmLimit = kmLimit,                 // FAZ-49: KmSinirsiz kaynakta 0'a sabitlenir
            KmSinirsiz = kmUnlimited,
            FazlaKmUcret = input.FazlaKmUcret,
            YakitBirimUcret = input.YakitBirimUcret,
            Provizyon = input.Provizyon,
            Depozito = input.Depozito,
            KomisyonOran = input.KomisyonOran,
            KomisyonTutar = input.KomisyonTutar,
            DropUcreti = input.DropUcreti,
            SonraOdeOran = input.SonraOdeOran,
            Aciklama = input.Aciklama,
            Kaynak = string.IsNullOrWhiteSpace(input.Kaynak) ? null : input.Kaynak.Trim(),
            KampanyaKodu = string.IsNullOrWhiteSpace(input.KampanyaKodu) ? null : input.KampanyaKodu.Trim(),
            FiyatTuru = string.IsNullOrWhiteSpace(input.FiyatTuru) ? null : input.FiyatTuru.Trim(), // A6-B2
            KdvOranSnapshot = pr.KdvOranSnapshot,
            // FAZ 4.5 — OTA bileşen fiyatları (bilgi; REST/kanal doldurur)
            OtaKiraBedeli = input.OtaKiraBedeli, OtaDropBedeli = input.OtaDropBedeli,
            OtaBebekKoltugu = input.OtaBebekKoltugu, OtaNavigasyon = input.OtaNavigasyon,
            OtaLcf = input.OtaLcf, OtaCdw = input.OtaCdw, OtaScdw = input.OtaScdw,
            OtaEkSurucu = input.OtaEkSurucu,
            // FAZ-48 — talep/organizasyon bilgisi (deftere/fiyata GİRMEZ; dönüşümde kiraya taşınır).
            TalepTuru = BookingMath.Clamp(input.TalepTuru, 64, "Talep türü"),
            GeldigiBirim = BookingMath.Clamp(input.GeldigiBirim, 64, "Geldiği birim"),
            OnayKodu = BookingMath.Clamp(input.OnayKodu, 64, "Onay kodu"),
            ProjeAdi = BookingMath.Clamp(input.ProjeAdi, 128, "Proje adı")
        };
        await _repository.CreateReservationAsync(reservation, ct);
        return reservation.Id;
    }

    /// <summary>
    /// Rezervasyon düzenleme (roadmap I2): yalnız Rezerv/Onaylı durumda — tarih/araç/fiyat/ek alanlar/kaynak
    /// güncellenir, fiyat yeniden hesaplanır, aktif kira çakışması yeniden kontrol edilir. Defter etkilemez.
    /// </summary>
    public Task<bool> UpdateAsync(Guid id, BookingInput input, CancellationToken ct = default)
        => UpdateAsync(id, input, expectedVersion: null, ct);

    /// <summary>
    /// F5.1 — yukarıdakiyle aynı iş kuralları; <paramref name="expectedVersion"/> doluysa (yeni arayüzün tam
    /// değiştirme PUT'u) yazma satır kilidi ALTINDA sürüm karşılaştırmasıyla yapılır — bayat form başka oturumun
    /// değişikliğini (fiyat, tarih) sessizce ezemez (<see cref="ConcurrentModificationException"/>). null → Blazor yolu
    /// (davranış DEĞİŞMEDİ).
    /// </summary>
    public async Task<bool> UpdateAsync(Guid id, BookingInput input, string? expectedVersion, CancellationToken ct = default)
    {
        PermissionGuard.Require(_currentUser, Permission.OperationsWrite); // adversarial M4
        BookingMath.Validate(input);
        var existing = await _repository.FindReservationAsync(id, ct);
        if (existing is null) return false;
        if (existing.Durum is not (ReservationStatus.Rezerv or ReservationStatus.Onayli))
            throw new ValidationException("Yalnız Rezerv/Onaylı rezervasyon düzenlenebilir.");
        // Tarih politikası YALNIZ başlangıç GERÇEKTEN değişiyorsa (typo koruması) — yaşlanmış rezervasyonun
        // (başlangıcı doğal olarak geçmişte kalmış, hâlâ Rezerv/Onaylı) not/araç/fiyat düzenlemesini KİLİTLEME
        // (adversarial H5). Yeni bir geçmiş/aşırı-ileri tarihe taşıma hâlâ reddedilir.
        if (input.BasTar != existing.BasTar)
            DatePolicy.ReservationStart(input.BasTar);

        // FAZ-49 KURAL MATRİSİ — GİRİŞ NOKTASINDA. Kaynak bu istekte DEĞİŞEBİLDİĞİ için İKİ kaynak
        // da çözülür: yasak kural (tarih kilidi/uzatma yasağı) hangisinden gelirse gelsin geçerlidir
        // — aksi halde "kaynağı serbest olana çevir + tarihi değiştir" tek istekte kuralı delerdi.
        // Sınır/biçim kuralları (MaxGun/drop/km) SONUÇ durumu tanımladığından YENİ kaynağa bakar.
        //
        // <b>YALNIZ GERÇEKTEN DEĞİŞEN alan denetlenir</b> (tarih politikasıyla AYNI ders): kural
        // kaynağa SONRADAN konabilir. Kural konmadan önce açılmış bir rezervasyonun (ör. 10 günlük
        // ya da drop'lu) not/araç düzenlemesini de reddetseydik, kayıt hiç düzenlenemez hale gelir
        // ve tüm yaşlanmış-kayıt akışı kilitlenirdi. Yeni bir ihlal YARATMAK hâlâ reddedilir.
        var existingSource = await _sourceRule.ResolveAsync(existing.Kaynak, ct);
        var newSource = await _sourceRule.ResolveAsync(input.Kaynak, ct);
        var dateChanged = input.BasTar != existing.BasTar || input.BitTar != existing.BitTar;
        var sourceChanged = !string.Equals(input.Kaynak?.Trim() ?? "", existing.Kaynak ?? "",
            StringComparison.OrdinalIgnoreCase);
        var officeChanged =
            !string.Equals(input.CikisOfisi ?? "", existing.CikisOfisi ?? "", StringComparison.Ordinal)
            || !string.Equals(input.DonusOfisi ?? "", existing.DonusOfisi ?? "", StringComparison.Ordinal);

        if (dateChanged)
        {
            ReservationSourceRule.DateChangeGuard(existingSource, newSource);
            // Same length: a booking older than the rule can still be moved to other days.
            if (BookingMath.ComputeDays(input.BasTar, input.BitTar) != BookingMath.ComputeDays(existing.BasTar, existing.BitTar))
                await tenantRules.EnsureDaysAsync(input.BasTar, input.BitTar, ct: ct);
        }
        if (input.BitTar > existing.BitTar) // bitişi ileri almak = uzatma
        {
            ReservationSourceRule.ExtensionGuard(existingSource);
            ReservationSourceRule.ExtensionGuard(newSource);
        }
        if (dateChanged || sourceChanged)
            ReservationSourceRule.MaxDaysGuard(newSource, BookingMath.ComputeDays(input.BasTar, input.BitTar));
        if (officeChanged || sourceChanged)
            ReservationSourceRule.DropGuard(newSource, input.CikisOfisi, input.DonusOfisi);
        // Km sabitlemesi bir RED değil, sonucu yazma biçimidir → koşulsuz (kilitleme riski yok).
        // #366 M2: bayrak belirtilmediyse (null) mevcut değer korunur — eski istemci tam-durum PUT'unda
        // sınırsız kaydı sessizce "boş (grup limiti)"ne çevirmesin.
        var requestedUnlimited = input.KmSinirsiz ?? existing.KmSinirsiz;
        // Kaynak kuralından MİRAS bayrak yapışkan değildir: eski kaynak sınırsızdı, kullanıcı bayrağa dokunmadıysa düşer.
        if (requestedUnlimited && requestedUnlimited == existing.KmSinirsiz && existingSource is { KmSinirsiz: true })
            requestedUnlimited = false;
        var kmUnlimited = requestedUnlimited || newSource is { KmSinirsiz: true };
        var kmLimit = kmUnlimited ? 0 : input.KmLimit;
        // Varlık kontrolü KOŞULSUZ (yalnız değişende değil): tam değiştirme yazımı kimlikleri yeniden yazar ve
        // kiraya çevrilince taşınır — önceden (kontrol yokken) yazılmış yabancı kimlik düzenlemeyle "aklanmasın".
        // Maliyet iki birincil anahtar okuması. Önceki /api/ui davranışıyla aynı (orada da her PUT'ta denetleniyordu).
        await BookingPartyCheck.RequireAsync(customers, vehicles, input.MusteriId, input.VehicleId, ct, existing.VehicleId);
        NormalizeEditedFee(existing, input);

        // FAZ 3.A7 adversarial B4: FİYAT-ETKİLEYEN girdiler değişmedikçe REPRICE ATLANIR — no-op/not
        // düzenlemesi kabul edilmiş fiyatı (create'te kilitlenen surge dahil) SESSİZCE düşüremez/yükseltemez.
        // Girdiler değiştiyse (tarih/araç/müşteri/ücret/mod/kod/kaynak/ofis) yeni koşullarla reprice —
        // ama DOLULUK ÇARPANI (surge) UYGULANMAZ (kullanıcı kararı 2026-09-25, DEVIR Karar (4)):
        // rezervasyon müşteriye verilmiş bir taahhüttür; düzenleme anındaki doluluk ona zam bindiremez.
        // Surge yalnız YENİ rezervasyon/kira/teklif fiyatlamasında (CreateAsync) uygulanır.
        var priceChanged =
            existing.BasTar != input.BasTar || existing.BitTar != input.BitTar
            || existing.VehicleId != input.VehicleId || existing.MusteriId != input.MusteriId
            || existing.GunlukUcret != input.GunlukUcret
            || !string.Equals(existing.FiyatTuru ?? "", input.FiyatTuru?.Trim() ?? "", StringComparison.OrdinalIgnoreCase)
            || !string.Equals(existing.KampanyaKodu ?? "", input.KampanyaKodu?.Trim() ?? "", StringComparison.OrdinalIgnoreCase)
            || !string.Equals(existing.Kaynak ?? "", input.Kaynak?.Trim() ?? "", StringComparison.OrdinalIgnoreCase)
            || !string.Equals(existing.CikisOfisi ?? "", input.CikisOfisi ?? "", StringComparison.Ordinal);
        // KDV MODU YALNIZ ÜCRET VEYA MOD DEĞİŞTİYSE UYGULANIR. Düzenleme formu ücreti KAYITLI (brüte
        // normalize edilmiş) değerle doldurup fiyat türünü aynen geri gönderiyor; net modda ("Günlük"/
        // "Toplam") dönüşümü tekrar uygulamak her kayıtta sessiz %20 zam üretiyordu (1.000 → 1.200 →
        // 1.440 …). Kullanıcı ücrete de moda da dokunmadıysa saklanan değer zaten brüttür.
        var feeOrModeChanged =
            existing.GunlukUcret != input.GunlukUcret
            || !string.Equals(existing.FiyatTuru ?? "", input.FiyatTuru?.Trim() ?? "", StringComparison.OrdinalIgnoreCase);
        var pr = priceChanged
            ? await _pricing.PriceAsync(input, applyOccupancy: false, applyVatMode: feeOrModeChanged, ct: ct)
            : null;

        if (await _repository.HasOverlappingActiveRentalAsync(input.VehicleId, input.BasTar, input.BitTar, null, ct))
            throw new AvailabilityConflictException();

        // FAZ-48 — uzunluk çitleri YAZMADAN ÖNCE (delege içinde patlamak yarım iş bırakma riski taşır).
        var requestType = BookingMath.Clamp(input.TalepTuru, 64, "Talep türü");
        var sourceUnit = BookingMath.Clamp(input.GeldigiBirim, 64, "Geldiği birim");
        var confirmationCode = BookingMath.Clamp(input.OnayKodu, 64, "Onay kodu");
        var projectName = BookingMath.Clamp(input.ProjeAdi, 128, "Proje adı");

        void Apply(Reservation r)
        {
            BranchScope.RequireInScope(_currentUser, r.CikisSubeId, r.CikisOfisi); // adversarial M3
            if (r.Durum is not (ReservationStatus.Rezerv or ReservationStatus.Onayli))
                throw new ValidationException("Yalnız Rezerv/Onaylı rezervasyon düzenlenebilir.");
            r.MusteriId = input.MusteriId;
            r.VehicleId = input.VehicleId;
            r.BasTar = input.BasTar;
            r.BitTar = input.BitTar;
            r.CikisOfisi = input.CikisOfisi;
            r.DonusOfisi = input.DonusOfisi;
            if (pr is not null) // fiyat-etkileyen girdi değişti → yeni fiyat; aksi halde mevcut korunur
            {
                r.Gun = pr.Gun;
                r.GunlukUcret = input.GunlukUcret;
                r.Tutar = pr.Tutar;
                r.HediyeGun = pr.HediyeGun; r.FaturalananGun = pr.FaturalananGun; r.IskontoTutar = pr.IskontoTutar; r.HaftaSonuFark = pr.HaftaSonuFark;
                // KDV modu atlandıysa yeni fiyatlama snapshot ÜRETMEZ; mevcut snapshot korunur —
                // aksi halde tarih düzenlemesi faturanın ayrıştırma oranını sessizce sıfırlardı.
                r.KdvOranSnapshot = feeOrModeChanged ? pr.KdvOranSnapshot : r.KdvOranSnapshot;
            }
            r.KmLimit = kmLimit;               // FAZ-49: KmSinirsiz kaynakta 0'a sabitlenir
            r.KmSinirsiz = kmUnlimited;
            r.FazlaKmUcret = input.FazlaKmUcret;
            r.YakitBirimUcret = input.YakitBirimUcret;
            r.Provizyon = input.Provizyon;
            r.Depozito = input.Depozito;
            r.KomisyonOran = input.KomisyonOran;
            r.KomisyonTutar = input.KomisyonTutar;
            r.DropUcreti = input.DropUcreti;
            r.SonraOdeOran = input.SonraOdeOran;
            r.Aciklama = input.Aciklama;
            r.Kaynak = string.IsNullOrWhiteSpace(input.Kaynak) ? null : input.Kaynak.Trim();
            // FAZ 4.5 — OTA alanları (bilgi; reprice'tan bağımsız güncellenir)
            r.OtaKiraBedeli = input.OtaKiraBedeli; r.OtaDropBedeli = input.OtaDropBedeli;
            r.OtaBebekKoltugu = input.OtaBebekKoltugu; r.OtaNavigasyon = input.OtaNavigasyon;
            r.OtaLcf = input.OtaLcf; r.OtaCdw = input.OtaCdw; r.OtaScdw = input.OtaScdw;
            r.OtaEkSurucu = input.OtaEkSurucu;
            r.KampanyaKodu = string.IsNullOrWhiteSpace(input.KampanyaKodu) ? null : input.KampanyaKodu.Trim();
            r.FiyatTuru = string.IsNullOrWhiteSpace(input.FiyatTuru) ? null : input.FiyatTuru.Trim(); // A6-B2
            // FAZ-48 — talep/organizasyon bilgisi (fiyat-etkisiz; reprice'tan bağımsız güncellenir).
            r.TalepTuru = requestType;
            r.GeldigiBirim = sourceUnit;
            r.OnayKodu = confirmationCode;
            r.ProjeAdi = projectName;
            r.UpdatedAtUtc = DateTimeOffset.UtcNow;
        }

        return expectedVersion is null
            ? await _repository.UpdateReservationAsync(id, Apply, ct)
            : await _repository.UpdateReservationAsync(id, expectedVersion, Apply, ct);
    }

    /// <summary>Kayıtta GÜNLÜK BRÜT saklanan (PricingService.ApplyVatMode normalize eder) fiyat türleri — girilen
    /// değeri net ya da toplam olarak yorumlayan modlar.</summary>
    private static readonly string[] NonDailyGrossModes = ["Günlük", "Toplam", "KDV Dahil Toplam"];

    /// <summary>
    /// #361 adversarial M1: net/toplam modlu rezervasyonda (site talebi "Toplam" ile gelir; elle de seçilebilir)
    /// kayıtlı <c>GunlukUcret</c> GÜNLÜK BRÜT'tür ve düzenleme formunun "Günlük ücret" alanı bu değeri gösterir.
    /// Kullanıcı modu değiştirmeden ücreti düzenlerse yazdığı değer de günlük brüttür — eskiden servis onu modun
    /// anlamıyla (net toplam / net günlük) yeniden yorumluyordu: Toplam modda 1.700 → tutar 2.040 (beklenen
    /// 3 × 1.700 = 5.100). Bu durumda fiyat türü "KDV Dahil Günlük"e normalize edilir: tutar = gün × girilen ücret,
    /// net-mod snapshot'ı düşer (yeni fiyat brüt girildi; fatura tenant oranından ayrıştırır).
    /// <para>"Günlük" (net günlük) mod da aynı sınıftadır — alanda brüt 1.200 görünürken 1.100 yazmak net 1.100
    /// sayılıp 1.320 olurdu; kural üç modu birlikte kapsar. Ücrete dokunulmadıysa ya da mod da değiştirildiyse
    /// (kullanıcı modun anlamını bilerek seçti) davranış değişmez.</para>
    /// </summary>
    private static void NormalizeEditedFee(Reservation existing, BookingInput input)
    {
        var sameMode = string.Equals(existing.FiyatTuru ?? "", input.FiyatTuru?.Trim() ?? "", StringComparison.OrdinalIgnoreCase);
        var nonDailyGross = NonDailyGrossModes.Any(m => string.Equals(m, existing.FiyatTuru?.Trim(), StringComparison.OrdinalIgnoreCase));
        if (sameMode && nonDailyGross && existing.GunlukUcret != input.GunlukUcret && input.GunlukUcret > 0m)
            input.FiyatTuru = "KDV Dahil Günlük";
    }

    public Task<bool> ConfirmAsync(Guid id, CancellationToken ct = default)
    {
        PermissionGuard.Require(_currentUser, Permission.OperationsWrite); // adversarial M4
        return Transition(id, ReservationStatus.Onayli, [ReservationStatus.Rezerv], ct);
    }

    public Task<bool> CancelAsync(Guid id, CancellationToken ct = default)
    {
        PermissionGuard.Require(_currentUser, Permission.OperationsDelete); // inceltme: belge iptali ayrı izin
        return Transition(id, ReservationStatus.Iptal, [ReservationStatus.Rezerv, ReservationStatus.Onayli], ct);
    }

    /// <summary>Tasfiye: rezervasyonu kira sözleşmesine çevirir. Yeni kira Id döner.
    /// FAZ 3.A3a: sistem ücret satırları dönüşümle AYNI transaction'da yazılır; rezervasyon kilit altında tek kez
    /// çevrilebildiği için "rez→kira çift ücret" imkânsız (ikinci çevirme kilitte reddedilir, hiçbir şey yazmaz).
    /// <paramref name="riskApproved"/>: manager/admin approval when the customer is over the limit (<see cref="RiskLimitRule"/>).</summary>
    public async Task<Guid> ConvertToRentalAsync(Guid id, bool riskApproved = false, CancellationToken ct = default)
    {
        PermissionGuard.Require(_currentUser, Permission.OperationsWrite); // adversarial M4
        var reservation = await _repository.FindReservationAsync(id, ct)
            ?? throw new ValidationException("Rezervasyon bulunamadı.");
        BranchScope.RequireInScope(_currentUser, reservation.CikisSubeId, reservation.CikisOfisi); // adversarial M3
        if (reservation.Durum is not (ReservationStatus.Rezerv or ReservationStatus.Onayli))
            throw new ValidationException("Yalnız Rezerv/Onaylı rezervasyon kiraya çevrilebilir.");
        await tenantRules.EnsureConvertibleAsync(reservation.Durum, ct);
        riskApproved = await RiskLimitRule.EnsureAsync(await customers.FindAsync(reservation.MusteriId, ct), cash, _currentUser, riskApproved, ct);

        // Kabul bulgusu d-rapor-km-detay-03: doğrudan kirayla AYNI kural (GroupKmPolicy) — rezervasyonda km
        // limiti boşsa grubun limiti × gün ve aşım ücreti kiraya snapshot'lanır; KmSinirsiz kaynak 0'da tutar.
        var km = GroupKmPolicy.Resolve(
            reservation.KmSinirsiz || reservation.KmLimit > 0
                ? (null, null)
                : await _pricing.ResolveKmRuleAsync(reservation.VehicleId, reservation.Kaynak, reservation.CikisOfisi,
                    reservation.BasTar, reservation.BitTar, ct),
            reservation.Gun, reservation.KmLimit, reservation.FazlaKmUcret,
            currency: null, // rezervasyon dövizsizdir (TL); dönüşen kira da varsayılan dövizde açılır
            source: await _sourceRule.ResolveAsync(reservation.Kaynak, ct),
            kmUnlimited: reservation.KmSinirsiz);

        RentalContract Build(Reservation res) => new()
        {
            Durum = RentalStatus.Kirada,
            ReservationId = res.Id,
            MusteriId = res.MusteriId,
            VehicleId = res.VehicleId,
            BasTar = res.BasTar,
            BitTar = res.BitTar,
            CikisOfisi = res.CikisOfisi,
            DonusOfisi = res.DonusOfisi,
            Gun = res.Gun,
            GunlukUcret = res.GunlukUcret,
            KmLimit = km.KmLimit,
            FazlaKmUcret = km.FazlaKmUcret,
            KmLimitGunluk = km.KmLimitGunluk,
            KmSinirsiz = km.KmSinirsiz,
            YakitBirimUcret = res.YakitBirimUcret,
            Tutar = res.Tutar,
            HediyeGun = res.HediyeGun, FaturalananGun = res.FaturalananGun, IskontoTutar = res.IskontoTutar, HaftaSonuFark = res.HaftaSonuFark,
            GenelToplam = res.Tutar,
            Tahsilat = 0m,
            Bakiye = res.Tutar,
            Provizyon = res.Provizyon,
            Depozito = res.Depozito,
            KomisyonOran = res.KomisyonOran,
            KomisyonTutar = res.KomisyonTutar,
            DropUcreti = res.DropUcreti,
            SonraOdeOran = res.SonraOdeOran,
            Aciklama = res.Aciklama,
            // Dönüşüm REZERVASYON FİYAT TAAHHÜDÜNÜ taşır — yeniden fiyatlama/kod doğrulaması YAPILMAZ
            // (müşteriye verilen fiyat dönüşümde değişmez). Kod + kaynak İZ olarak kopyalanır
            // (adversarial A5-B3: iz kopyalanmayınca indirimli tutarın gerekçesi denetimde kayboluyordu).
            Kaynak = res.Kaynak,
            KampanyaKodu = res.KampanyaKodu,
            // A6-B2: net-mod niyeti + gross-up oranı kiraya taşınır — fatura SNAPSHOT'tan ayrışır,
            // tenant oranı rez-create ile fatura arasında değişse bile matrah niyetten sapmaz.
            FiyatTuru = res.FiyatTuru,
            KdvOranSnapshot = res.KdvOranSnapshot,
            // FAZ-48 — talep/organizasyon bilgisi rezervasyondan sözleşmeye AYNEN taşınır (aynı adlı
            // alanlar RentalContract'ta zaten vardı); operatör kira mega-formunda tekrar girmez.
            TalepTuru = res.TalepTuru,
            GeldigiBirim = res.GeldigiBirim,
            OnayKodu = res.OnayKodu,
            ProjeAdi = res.ProjeAdi,
            RiskOnay = riskApproved
        };

        // DEVIR §6: ücret satırları + dönem planı dönüşümle AYNI transaction'da (doğrudan kirayla aynı yol). Önceden
        // ücret ayrı adımdı (patlarsa rezervasyon çevrilmiş, kira ücretsiz kalıyordu) ve dönüşen kiraya plan HİÇ
        // kurulmuyordu (uzatmaya kadar dönem paneli boş). Kilitten önce yalnız eksik SYS-* tanımları yaratılır; ücret
        // girdileri (kilit altında okunan rezervasyon + ana veri) kilit ALTINDA, transaction'ın kendi bağlantısından
        // okunur (#416 L1: ek bağlantı yok; L2: arada değişen müşteri/grup/drop/KDV bayat yazılmaz).
        await _feeLines.EnsureSystemDefinitionsAsync(Build(reservation), ct);
        return await _repository.ConvertToRentalAsync(id, Build,
            (rental, fees) => new NewRentalLines(FeeLineService.LinesFor(rental, fees),
                InvoicePeriods.InvoicePeriodPlanService.BuildPlan(rental)),
            ct);
    }

    private async Task<bool> Transition(
        Guid id, ReservationStatus to, ReservationStatus[] allowedFrom, CancellationToken ct)
    {
        return await _repository.UpdateReservationAsync(id, r =>
        {
            BranchScope.RequireInScope(_currentUser, r.CikisSubeId, r.CikisOfisi); // adversarial M3 (Confirm/Cancel)
            if (Array.IndexOf(allowedFrom, r.Durum) < 0)
                throw new ValidationException($"Rezervasyon '{r.Durum}' durumundan '{to}' durumuna geçemez.");
            r.Durum = to;
            r.UpdatedAtUtc = DateTimeOffset.UtcNow;
        }, ct);
    }
}
