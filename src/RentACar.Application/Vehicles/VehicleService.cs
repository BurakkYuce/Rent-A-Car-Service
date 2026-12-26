using RentACar.Application.Authorization;
using RentACar.Application.Branches;
using RentACar.Application.Common;
using RentACar.Domain.Common;
using RentACar.Domain.Entities;

namespace RentACar.Application.Vehicles;

/// <summary>
/// Araç iş mantığı: doğrulama (plaka zorunlu + tenant içinde benzersiz) + CRUD.
/// Tenant izolasyonu ve audit alt katmanda (DbContext filter + RLS + interceptor) otomatik.
/// Liste, rol bazlı ŞUBE kapsamıyla filtrelenir (operatör yalnız kendi şubesi).
/// </summary>
public sealed class VehicleService(
    IVehicleRepository repository, ICurrentUser currentUser, IBranchRepository branches, ITenantCache cache,
    VehicleGroups.DefaultGroupResolver defaultGroup)
{
    private readonly IVehicleRepository _repository = repository;
    private readonly ICurrentUser _currentUser = currentUser;
    private readonly IBranchRepository _branches = branches;
    private readonly ITenantCache _cache = cache;
    public const string CacheKey = "vehicles"; // dropdown kaynağı (tam tenant listesi); RentalService de invalidate eder (araç Durum değişince)

    /// <summary>PR-10: bu liste halka açık siteden de (AYRI PROCESS) okunuyor — oradaki cache'i bu
    /// process'in Invalidate'i temizleyemez, tazelik yalnız TTL'den gelir. 10 dk'lık genel varsayılan
    /// "grup atadım, vitrinde neden yok" sorusunu üretiyordu → bu anahtar 60 sn'ye opt-in eder.
    /// (Grup/foto/tarife okumaları cache'siz olduğu için ONLAR zaten anında yansır.)</summary>
    private static readonly TimeSpan CacheTtl = TimeSpan.FromSeconds(60);

    /// <summary>Serbest-metin şubeyi tenant içi Branch FK'sine çözer (roadmap F1); eşleşmezse null (metin korunur).</summary>
    private async Task<Guid?> ResolveBranchAsync(string? branch, CancellationToken ct)
        => string.IsNullOrWhiteSpace(branch) ? null : (await _branches.FindByNameAsync(branch.Trim(), ct))?.Id;

    /// <summary>Dropdown kaynağı: TAM tenant listesi cache'lenir, şube kapsamı bellek-içi filtrelenir
    /// (operatör kendi şubesini görür). Yazımda invalidate. Durum diğer yollarca değişirse TTL (10dk) tazeler.</summary>
    public async Task<IReadOnlyList<Vehicle>> ListAsync(CancellationToken ct = default)
    {
        var all = await _cache.GetOrCreateAsync(CacheKey, () => _repository.ListAsync(null, ct), ct, CacheTtl);
        var scope = BranchScope.EffectiveFilter(_currentUser); // C3: FK-farkındalı (rename kurtarması)
        return scope.Unrestricted ? all
            : all.Where(v => BranchScope.InScope(scope, v.SubeId, v.Sube)).ToList();
    }

    /// <summary>Liste ekranı: arama/filtre + sayfalama. Rol bazlı şube kapsamı zorlanır.</summary>
    public Task<Common.PagedResult<Vehicle>> SearchAsync(VehicleFilter filter, CancellationToken ct = default)
    {
        filter.Kapsam = BranchScope.EffectiveFilter(_currentUser); // C3: UI Sube filtresinden BAĞIMSIZ kapsam
        filter.Page = Math.Clamp(filter.Page, 1, 1_000_000); // page × size stays within int
        if (filter.PageSize is < 1 or > 200) filter.PageSize = 20;
        return _repository.SearchAsync(filter, ct);
    }


    /// <summary>
    /// FAZ-28 — detaylı araç listesi. Aracın kendi alanlarına ek olarak kredi bankası, muayene,
    /// kasko/trafik bitişi, satış-ihale bilgisi ve AKTİF kira (canlı çözülür) döner.
    /// Şube kapsamı burada UYGULANMAZ: liste zaten `ListAsync` gibi tüm filoyu gösteren bir
    /// yönetim görünümü ve sayfa Admin/Yönetici kapılı.
    /// </summary>
    public Task<IReadOnlyList<VehicleDetailRow>> ListDetailAsync(
        VehicleDetailFilter? filter = null, CancellationToken ct = default)
        => _repository.ListDetailAsync(filter, ct);

    /// <summary>
    /// FAZ-11 — araç listesinde gösterilen sayfanın ek bilgisi (aktif kira sözleşme no, açık
    /// servis/BAF/satış bayrakları, kasko, kredi). Ayrı çağrıdır çünkü <see cref="SearchAsync"/>
    /// 20'yi aşkın yerden çağrılıyor ve dönüş tipini değiştirmek gereksiz bir kırılma olurdu.
    ///
    /// <para>Şube kapsamı burada ayrıca zorlanmaz: çağıran zaten kapsamlı bir listeden gelen
    /// araç kimliklerini verir; RLS + tenant filtresi çapraz-tenant sızıntıyı kapatır.</para>
    /// </summary>
    public Task<IReadOnlyDictionary<Guid, VehicleListExtra>> ListExtrasAsync(
        IReadOnlyCollection<Guid> vehicleIds, CancellationToken ct = default)
        => _repository.ListExtrasAsync(vehicleIds, ct);

    public async Task<Vehicle?> GetAsync(Guid id, CancellationToken ct = default)
    {
        var v = await _repository.FindAsync(id, ct);
        if (v is not null) BranchScope.RequireInScope(_currentUser, v.SubeId, v.Sube); // adversarial M3 + C3 FK
        return v;
    }

    public async Task<Guid> CreateAsync(VehicleInput input, CancellationToken ct = default)
    {
        PermissionGuard.Require(_currentUser, Permission.OperationsWrite); // adversarial M4
        var plate = Normalize(input.Plaka);
        Validate(plate, input);

        if (await _repository.PlateExistsAsync(plate, excludeId: null, ct))
            throw new DuplicatePlateException(plate);

        var branchId = await ResolveBranchAsync(input.Sube, ct);
        // PR-10: grup BELİRTİLMEMİŞSE varsayılana düşer. Web formu grubu <select> ile önseçili
        // getirdiği için bu dal fiilen yalnız REST API + Excel import yollarında çalışır.
        // "(Grupsuz)" boş DEĞİLDİR (GrupBilincliBos) — bilinçli seçimi varsayılana snap'lemek
        // kullanıcının kararını sessizce geri alırdı.
        var group = Trim(input.Grup);
        if (group is null && !input.GrupBilincliBos) group = await defaultGroup.NameAsync(ct);
        var vehicle = new Vehicle
        {
            Plaka = plate,
            Marka = Trim(input.Marka),
            Tip = Trim(input.Tip),
            Grup = group,
            Segment = Trim(input.Segment),
            Sipp = NormalizeSipp(input.Sipp),
            Renk = Trim(input.Renk),
            ModelYili = input.ModelYili,
            Vites = input.Vites,
            SasiNo = Trim(input.SasiNo),
            MotorNo = Trim(input.MotorNo),
            Sube = Trim(input.Sube),
            SubeId = branchId,
            Durum = input.Durum,
            FiloDurum = input.FiloDurum,
            Km = input.Km,
            Yakit = input.Yakit
        };
        ApplyExtended(vehicle, input);

        // Yarış koşulunda DB benzersiz index son güvencedir → repo 23505'i çevirir.
        await _repository.CreateAsync(vehicle, ct);
        _cache.Invalidate(CacheKey);
        return vehicle.Id;
    }

    public Task<bool> UpdateAsync(Guid id, VehicleInput input, CancellationToken ct = default)
        => UpdateAsync(id, input, expectedVersion: null, ct);

    /// <summary>F6.1a — satır sürümü (Postgres <c>xmin</c>, opak); yoksa <c>null</c>. Kapsam kontrolü ÇAĞIRANDA
    /// (<see cref="GetAsync"/>) — sürüm tek başına veri sızdırmaz.</summary>
    public Task<string?> VersionAsync(Guid id, CancellationToken ct = default) => _repository.VersionAsync(id, ct);

    /// <summary>
    /// F6.1a — <paramref name="expectedVersion"/> doluysa satır kilidi altında sürüm karşılaştırmalı tam değiştirme
    /// (uyuşmazlık → <see cref="ConcurrentModificationException"/>, hiçbir şey yazılmaz). Null → eski davranış (Blazor).
    /// </summary>
    public async Task<bool> UpdateAsync(Guid id, VehicleInput input, string? expectedVersion, CancellationToken ct = default)
    {
        PermissionGuard.Require(_currentUser, Permission.OperationsWrite); // adversarial M4
        var plate = Normalize(input.Plaka);
        // #285: yeni tarih/tutar kuralları YALNIZ değişen alana uygulanır — aralık dışı ESKİ verisi olan araç,
        // başka bir alanı düzenlenirken kilitlenmez (FiloKiralamaService.UpdateMetaAsync #271 Low-1 dersi).
        var existing = await _repository.FindAsync(id, ct);
        Validate(plate, input, existing);

        if (await _repository.PlateExistsAsync(plate, excludeId: id, ct))
            throw new DuplicatePlateException(plate);

        var branchId = await ResolveBranchAsync(input.Sube, ct);
        // Kabul bulgusu: durum elle açık kira/servis/tahsisle çelişen değere çekilemez. Açık kayıtlar her güncellemede
        // okunur (durum aynı görünse de kilitli satırın durumu arada değişmiş olabilir — karar kilit altındaki değerle).
        var commitments = existing is null ? VehicleCommitments.None : await _repository.CommitmentsAsync(id, ct);
        void Apply(Vehicle v)
        {
            BranchScope.RequireInScope(_currentUser, v.SubeId, v.Sube); // adversarial M3 + C3 FK (reassign ÖNCESİ)
            // Kural kontrolleri kilitli satırın GÜNCEL değeriyle (eşzamanlı manuel km / kira teslimi sonrası).
            if (input.Km != v.Km) Odometer.EnsureNotBackwards(v.Km, input.Km);
            VehicleStatusRule.EnsureManualChange(v.Durum, input.Durum, commitments);
            v.Plaka = plate;
            v.Marka = Trim(input.Marka);
            v.Tip = Trim(input.Tip);
            v.Grup = Trim(input.Grup);
            v.Segment = Trim(input.Segment);
            v.Sipp = NormalizeSipp(input.Sipp);
            v.Renk = Trim(input.Renk);
            v.ModelYili = input.ModelYili;
            v.Vites = input.Vites;
            v.SasiNo = Trim(input.SasiNo);
            v.MotorNo = Trim(input.MotorNo);
            v.Sube = Trim(input.Sube);
            v.SubeId = branchId;
            v.Durum = input.Durum;
            v.FiloDurum = input.FiloDurum;
            v.Km = input.Km;
            v.Yakit = input.Yakit;
            ApplyExtended(v, input);
            v.UpdatedAtUtc = DateTimeOffset.UtcNow;
        }
        var ok = expectedVersion is null
            ? await _repository.UpdateAsync(id, Apply, ct)
            : await _repository.UpdateAsync(id, expectedVersion, Apply, ct);
        _cache.Invalidate(CacheKey);
        return ok;
    }

    public async Task<bool> DeleteAsync(Guid id, CancellationToken ct = default)
    {
        PermissionGuard.Require(_currentUser, Permission.OperationsDelete); // inceltme: yazan herkes SİLEMEZ
        var vDel = await _repository.FindAsync(id, ct);
        BranchScope.RequireInScope(_currentUser, vDel?.SubeId, vDel?.Sube); // adversarial M3 + C3 FK
        var ok = await _repository.DeleteAsync(id, ct);
        _cache.Invalidate(CacheKey);
        return ok;
    }

    /// <summary>FAZ 2.5 — araç kartından manuel odometre girişi: km log + Vehicle.Km AYNI transaction'da.
    /// Geriye-gitme reddi repo TX'inde (odometre monoton); tarih geleceğe kapalı.</summary>
    public async Task EnterManualKmAsync(Guid id, int km, DateTimeOffset? date = null, CancellationToken ct = default)
    {
        PermissionGuard.Require(_currentUser, Permission.OperationsWrite);
        var vTek = await _repository.FindAsync(id, ct);
        BranchScope.RequireInScope(_currentUser, vTek?.SubeId, vTek?.Sube); // C3 FK
        if (km < 0) throw new ValidationException("KM negatif olamaz.");
        var t = date ?? DateTimeOffset.UtcNow;
        if (t > DateTimeOffset.UtcNow.AddMinutes(5))
            throw new ValidationException("KM tarihi gelecekte olamaz.");
        if (t < MinReasonableDate)
            throw new ValidationException("KM tarihi 01.01.1950'den önce olamaz.");
        if (!await _repository.AddManualKmAsync(id, km, t, ct))
            throw new ValidationException("Araç bulunamadı.");
        _cache.Invalidate(CacheKey); // Km listede görünür — bayat kalmasın
    }

    /// <summary>FAZ 2.5 — km zaman serisi (araç kartı; en yeni önce).</summary>
    public Task<IReadOnlyList<VehicleKmLog>> KmLogsAsync(Guid vehicleId, int limit = 10, CancellationToken ct = default)
        => _repository.KmLogsAsync(vehicleId, limit, ct);

    /// <param name="existing">Güncellemede mevcut kayıt: #278 tarih aralığı ve negatif tutar kuralları yalnız DEĞİŞEN
    /// alana uygulanır (aynı an ya da aynı takvim günü = değişmedi). Oluşturmada <c>null</c> → her alan denetlenir.</param>
    private static void Validate(string plate, VehicleInput input, Vehicle? existing = null)
    {
        if (string.IsNullOrWhiteSpace(plate))
            throw new ValidationException("Plaka zorunludur.");
        if (input.Km < 0)
            throw new ValidationException("KM negatif olamaz.");
        var maxModelYear = DateTimeOffset.UtcNow.Year + 1; // yeni model araç en fazla gelecek yıl olabilir
        if (input.ModelYili is < 1950 || input.ModelYili > maxModelYear)
            throw new ValidationException($"Model yılı 1950 ile {maxModelYear} arasında olmalıdır.");
        var sipp = input.Sipp?.Trim();
        if (!string.IsNullOrEmpty(sipp) && sipp.Length != 4)
            throw new ValidationException("SIPP kodu 4 harf olmalıdır (ör. CDMD).");
        // Karne/KPI para alanları — negatif bedel anlamsız ve aşağı akışta (amortisman/ROI) bozucu.
        if (input.AlimBedeli is < 0m)
            throw new ValidationException("Alım bedeli negatif olamaz.");
        if (input.IkinciElDeger is < 0m)
            throw new ValidationException("İkinci el değeri negatif olamaz.");
        // #278 L4 — vergi/maliyet/kur alanlarında negatif değer anlamsız (karne/maliyet hesaplarını bozar).
        foreach (var (get, getExisting, label) in NonNegativeAmounts)
            if (get(input) is < 0m && (existing is null || get(input) != getExisting(existing)))
                throw new ValidationException($"{label} negatif olamaz.");
        // #278 L4 — tarihler makul aralıkta: 1950-01-01 … bugün + 30 yıl (typo'lu yıl 0026/20266 kayda girmesin).
        foreach (var (get, getExisting, label) in DateFields)
            if (existing is null || FleetRentals.FleetRentalService.IsDateChanged(getExisting(existing), get(input)))
                EnsureReasonableDate(get(input), label);
        // PR-11: üst sınır, "12" yerine "1200" yazan bir typo'nun vitrinde "1200 araç" basmasını önler.
        if (input.VitrinAdet is < 1 or > 999)
            throw new ValidationException("Vitrin adedi 1 ile 999 arasında olmalıdır (boş = 1).");
    }

    private static readonly (Func<VehicleInput, decimal?> Get, Func<Vehicle, decimal?> Existing, string Label)[] NonNegativeAmounts =
    [
        (i => i.AlisVergisiz, v => v.AlisVergisiz, "Alış vergisiz tutarı"), (i => i.AlisOtv, v => v.AlisOtv, "Alış ÖTV"),
        (i => i.AlisKdv, v => v.AlisKdv, "Alış KDV"), (i => i.AylikMaliyet, v => v.AylikMaliyet, "Aylık maliyet"),
        (i => i.FiloYonetimMaliyeti, v => v.FiloYonetimMaliyeti, "Filo yönetim maliyeti"),
        (i => i.KiraFiyat, v => v.KiraFiyat, "Kira fiyatı"), (i => i.TsbKaskoDegeri, v => v.TsbKaskoDegeri, "TSB kasko değeri"),
        (i => i.AlisEuroFiyat, v => v.AlisEuroFiyat, "Alış EUR fiyatı"), (i => i.SatisEuroFiyat, v => v.SatisEuroFiyat, "Satış EUR fiyatı"),
        (i => i.AlimBedeliKur, v => v.AlimBedeliKur, "Alım bedeli kuru"), (i => i.Arac2FiyatKur, v => v.Arac2FiyatKur, "Araç 2. fiyat kuru"),
        (i => i.SimdiKur, v => v.SimdiKur, "Şimdiki kur"), (i => i.AylikMaliyetDoviz, v => v.AylikMaliyetDoviz, "Döviz aylık maliyet"),
    ];

    private static readonly (Func<VehicleInput, DateTimeOffset?> Get, Func<Vehicle, DateTimeOffset?> Existing, string Label)[] DateFields =
    [
        (i => i.TescilTarihi, v => v.TescilTarihi, "Tescil tarihi"), (i => i.AlimTarihi, v => v.AlimTarihi, "Alım tarihi"),
        (i => i.FiloGirisTarih, v => v.FiloGirisTarih, "Filo giriş tarihi"), (i => i.FiloCikisTarih, v => v.FiloCikisTarih, "Filo çıkış tarihi"),
        (i => i.SonTeslimTarihi, v => v.SonTeslimTarihi, "Son teslim tarihi"), (i => i.KiraBitTar, v => v.KiraBitTar, "Kira bitiş tarihi"),
        (i => i.KiraBekTar, v => v.KiraBekTar, "Kira beklenen tarihi"), (i => i.SonBakimTarih, v => v.SonBakimTarih, "Son bakım tarihi"),
        (i => i.KapatmaTarih, v => v.KapatmaTarih, "Kapatma tarihi"),
        (i => i.CikmasiPlananTarih, v => v.CikmasiPlananTarih, "Çıkması planlanan tarih"),
    ];

    /// <summary>Araç tarihlerinin makul alt sınırı (model yılı alt sınırıyla aynı).</summary>
    public static readonly DateTimeOffset MinReasonableDate = new(1950, 1, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>Makul üst sınır: bugünden 30 yıl sonrası.</summary>
    public const int MaxYearsAhead = 30;

    private static void EnsureReasonableDate(DateTimeOffset? value, string label)
    {
        if (value is not { } d) return;
        var max = DateTimeOffset.UtcNow.AddYears(MaxYearsAhead);
        if (d < MinReasonableDate || d > max)
            throw new ValidationException($"{label} 01.01.1950 ile {max.ToString("dd.MM.yyyy", System.Globalization.CultureInfo.InvariantCulture)} arasında olmalıdır.");
    }

    private static string Normalize(string? plate) => PlateKey(plate);

    /// <summary>
    /// Plaka eşleştirme/benzersizlik anahtarı: trim + büyük harf + boşluksuz.
    ///
    /// <para><b>PUBLIC ve TEK KURAL (FAZ-29 adversarial M4):</b> toplu gider ekranı plakayı araca
    /// çözerken bu metodu kullanır. Web tarafında ayrı bir kopya vardı; kopya olduğu sürece iki
    /// kural zamanla ayrışır ve kullanıcı listede gördüğü plakayı yazdığında "araç bulunamadı"
    /// alırdı.</para>
    /// </summary>
    public static string PlateKey(string? plate)
        => (plate ?? string.Empty).Trim().ToUpperInvariant().Replace(" ", string.Empty);

    /// <summary>Parite zenginleştirme alanlarını uygular (Create + Update ortak). Hepsi opsiyonel.</summary>
    private static void ApplyExtended(Vehicle v, VehicleInput input)
    {
        v.MotorGucu = input.MotorGucu;
        v.SilindirHacmi = input.SilindirHacmi;
        v.RuhsatNo = Trim(input.RuhsatNo);
        v.TescilTarihi = input.TescilTarihi;
        v.AracSahibi = Trim(input.AracSahibi);
        v.AlimBedeli = input.AlimBedeli;
        v.AlimTarihi = input.AlimTarihi;
        v.AlisVergisiz = input.AlisVergisiz;
        v.AlisOtv = input.AlisOtv;
        v.AlisKdv = input.AlisKdv;
        v.AylikMaliyet = input.AylikMaliyet;
        v.FiloYonetimMaliyeti = input.FiloYonetimMaliyeti;
        v.IkinciElDeger = input.IkinciElDeger;
        v.FiloGirisTarih = input.FiloGirisTarih;
        v.FiloCikisTarih = input.FiloCikisTarih;
        v.OzelKod1 = Trim(input.OzelKod1);
        v.OzelKod2 = Trim(input.OzelKod2);
        v.OzelKod3 = Trim(input.OzelKod3);
        v.OzelKod4 = Trim(input.OzelKod4);
        v.OzelKod5 = Trim(input.OzelKod5);
        // FAZ-28 detay alanları
        v.BelgeNo = Trim(input.BelgeNo);
        v.RuhsatSahibi = Trim(input.RuhsatSahibi);
        v.SozNo = Trim(input.SozNo);
        v.AraciAlan = Trim(input.AraciAlan);
        v.Kiralayan = Trim(input.Kiralayan);
        v.AssistanFirma = Trim(input.AssistanFirma);
        v.TsbKodu = Trim(input.TsbKodu);
        v.OdemeSekli = Trim(input.OdemeSekli);
        v.PasifSebep = Trim(input.PasifSebep);
        v.SonDurum = Trim(input.SonDurum);
        v.HgsFirma = Trim(input.HgsFirma);
        v.SonTeslimKm = input.SonTeslimKm;
        v.KiraGun = input.KiraGun;
        v.DisKmLimit = input.DisKmLimit;
        v.KiraFiyat = input.KiraFiyat;
        v.TsbKaskoDegeri = input.TsbKaskoDegeri;
        v.AlisEuroFiyat = input.AlisEuroFiyat;
        v.SatisEuroFiyat = input.SatisEuroFiyat;
        v.SonTeslimTarihi = input.SonTeslimTarihi;
        v.KiraBitTar = input.KiraBitTar;
        v.KiraBekTar = input.KiraBekTar;
        v.KiraMusteriId = input.KiraMusteriId;
        v.AlisEuro = input.AlisEuro;
        // roadmap G1
        v.HgsNo = Trim(input.HgsNo);
        v.OgsNo = Trim(input.OgsNo);
        v.KasaTipi = Trim(input.KasaTipi);
        v.DetayTipi = Trim(input.DetayTipi);
        v.AlimFaturaNo = Trim(input.AlimFaturaNo);
        v.AlimYapilanFirma = Trim(input.AlimYapilanFirma);
        v.KiraKmLimiti = input.KiraKmLimiti;
        v.VitrinAdet = input.VitrinAdet; // PR-11 (yalnız vitrin gösterimi)
        // roadmap K2 — operasyon bayrakları + bakım/lastik
        v.WebRezKapat = input.WebRezKapat;
        v.OfisRezKapat = input.OfisRezKapat;
        v.ZIzni = input.ZIzni;
        v.Utts = input.Utts;
        v.KarLastigi = input.KarLastigi;
        v.YedekAnahtar = input.YedekAnahtar;
        v.Temizlik = input.Temizlik;
        v.Rehin = input.Rehin;
        v.SonBakimTarih = input.SonBakimTarih;
        v.SonBakimKm = input.SonBakimKm;
        v.LastikDurumu = Trim(input.LastikDurumu);
        // FAZ-10 araç kartı derinliği — tek map (create ve update aynı ApplyExtended'i çağırır).
        v.TsrbMarkaKodu = Trim(input.TsrbMarkaKodu);
        v.TsrbTipKodu = Trim(input.TsrbTipKodu);
        v.AltGrupAdi = Trim(input.AltGrupAdi);
        v.EntegrasyonKodu = Trim(input.EntegrasyonKodu);
        v.TeypKodu = Trim(input.TeypKodu);
        v.TakipMarka = Trim(input.TakipMarka);
        v.TakipNo = Trim(input.TakipNo);
        v.SahipGrup = Trim(input.SahipGrup);
        v.AracSahibiNo = Trim(input.AracSahibiNo);
        v.AracSahibi2 = Trim(input.AracSahibi2);
        v.KrediFirma = Trim(input.KrediFirma);
        v.KapatmaTarih = input.KapatmaTarih;
        v.CikmasiPlananTarih = input.CikmasiPlananTarih;
        v.AracSatisKm = input.AracSatisKm;
        v.Aciklama = Trim(input.Aciklama);
        v.Konum = Trim(input.Konum);
        v.AlimBedeliKur = input.AlimBedeliKur;
        v.Arac2FiyatKur = input.Arac2FiyatKur;
        v.SimdiKur = input.SimdiKur;
        v.AylikMaliyetDoviz = input.AylikMaliyetDoviz;
    }

    private static string? Trim(string? s)
        => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    /// <summary>SIPP/ACRISS kodu: trim + büyük harf (boş → null).</summary>
    private static string? NormalizeSipp(string? s)
        => string.IsNullOrWhiteSpace(s) ? null : s.Trim().ToUpperInvariant();
}
