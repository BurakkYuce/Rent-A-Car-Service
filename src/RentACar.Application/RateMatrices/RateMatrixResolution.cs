using RentACar.Domain.Entities;
using RentACar.Domain.Enums;

namespace RentACar.Application.RateMatrices;

/// <summary>Tarife matrisi çözümleme sorgusu: hangi kanal/şube/grup/tarih/kaç-gün için fiyat.</summary>
public sealed record RateMatrisSorgu(
    string? Kanal, string? Sube, string? AracGrupKod, DateTimeOffset Tarih, int GunSayisi, string? ParaBirimi = null);

/// <summary>Çözümleme sonucu: eşleşen matris satırı + kademe günlük fiyatı + toplam.</summary>
public sealed record RateMatrisSonuc(
    Guid Id, string Kod, string Ad, decimal GunlukFiyat, string? ParaBirimi, decimal ToplamFiyat);

/// <summary>
/// Tarife matrisi ÇÖZÜMLEME (fiyat bulma) — SAF + deterministik. Tarife ekranının fiyat-sorgu paneli kullanır;
/// kiraya yazılan fiyatı <c>RentalQuoteEngine</c> hesaplar. Gün kademesi (<see cref="TierRate"/>) ve azami süre
/// elemesi ikisinde ORTAKTIR, sorgu motorun uygulamayacağı bir günlük fiyat göstermez.
///
/// Verilen kanal×şube×araç-grup×tarih×gün-sayısı için Onaylı+Aktif+kapsam-uyumlu+tarih-geçerli, süreyi kapsayan ve
/// fiyatı olan satırlar arasından deterministik seçer: (1) en spesifik (en az joker/null-kapsam), (2) en dar
/// geçerlilik penceresi, (3) en yeni, (4) Kod. Joker: satırın kapsam alanı null ise her sorguya uyar; doluysa sorgu
/// değeriyle (case-insensitive) eşleşmeli. Deftere DOKUNMAZ (saf fiyat okuma).
/// </summary>
public static class RateMatrixResolution
{
    public static RateMatrisSonuc? Resolve(IEnumerable<RateMatrix> rows, RateMatrisSorgu q)
    {
        if (q.GunSayisi < 1) return null;
        var winner = Select(rows.Where(r => !(r.KiraSuresi is { } max && q.GunSayisi > max)
            && TierRate(r, q.GunSayisi) is not null), q);
        if (winner is null) return null;

        var daily = TierRate(winner, q.GunSayisi)!.Value;
        return new RateMatrisSonuc(winner.Id, winner.Kod, winner.Ad, daily, winner.ParaBirimi, daily * q.GunSayisi);
    }

    /// <summary>Kapsam + tarih + onay süzgeci ve deterministik seçim; gün kademesine bakmaz.</summary>
    internal static RateMatrix? Select(IEnumerable<RateMatrix> rows, RateMatrisSorgu q)
        => rows
            .Where(r => r.Aktif && r.OnayDurumu == TariffApprovalStatus.Onayli)
            .Where(r => Scope(r.Kanal, q.Kanal) && Scope(r.Sube, q.Sube) && Scope(r.AracGrupKod, q.AracGrupKod))
            .Where(r => Scope(r.ParaBirimi, q.ParaBirimi)) // para birimi de joker/scope semantiği (adversarial Medium):
                                                            // satır-döviz doluysa sorgu eşleşmeli; sorgu para vermezse
                                                            // YALNIZ varsayılan (null-döviz) satır → yabancı-döviz sızmaz
            .Where(r => IsDateEligible(r, q.Tarih))
            .OrderByDescending(Specificity)                 // en spesifik (en az joker) önce
            .ThenBy(WindowWidth)                     // en dar geçerlilik penceresi
            .ThenByDescending(r => r.CreatedAtUtc)        // en yeni
            .ThenBy(r => r.Kod, StringComparer.Ordinal)  // son deterministik kırıcı
            .FirstOrDefault();

    /// <summary>
    /// Kira süresinin günlük fiyatı — TEK kural (sorgu + teklif motoru). 30+ gün → aylık (tanımsızsa haftalık),
    /// 8-29 gün → haftalık; uzun-dönem kademesi yoksa ve 1-7 günde Gün N (7'ye kırpılır), o kademe boşsa EN YAKIN dolu
    /// kademe (önce aşağı, sonra yukarı). Hiç fiyat yoksa null.
    /// </summary>
    public static decimal? TierRate(RateMatrix r, int day)
    {
        if (day >= 30 && (r.GunAylik ?? r.GunHaftalik) is { } monthly) return monthly;
        if (day is >= 8 and < 30 && r.GunHaftalik is { } weekly) return weekly;

        var tiers = new[] { r.Gun1, r.Gun2, r.Gun3, r.Gun4, r.Gun5, r.Gun6, r.Gun7 };
        var tier = Math.Clamp(day, 1, 7);
        for (var t = tier; t >= 1; t--) if (tiers[t - 1] is { } below) return below;
        for (var t = tier + 1; t <= 7; t++) if (tiers[t - 1] is { } above) return above;
        return null;
    }

    // Kapsam (joker) eşleşmesi: satır null → her sorguya uyar; doluysa sorgu değeriyle case-insensitive eşleşir.
    private static bool Scope(string? rowVal, string? qVal)
        => rowVal is null || (qVal is not null && string.Equals(rowVal.Trim(), qVal.Trim(), StringComparison.OrdinalIgnoreCase));

    // Geçerlilik: BasTar dahil, BitTar dahil; null → açık uç.
    private static bool IsDateEligible(RateMatrix r, DateTimeOffset t)
        => (r.BasTar is null || t >= r.BasTar) && (r.BitTar is null || t <= r.BitTar);

    private static int Specificity(RateMatrix r)
        => (r.Kanal is not null ? 1 : 0) + (r.Sube is not null ? 1 : 0)
         + (r.AracGrupKod is not null ? 1 : 0) + (r.ParaBirimi is not null ? 1 : 0);

    private static double WindowWidth(RateMatrix r)
        => r is { BasTar: { } b, BitTar: { } t } ? (t - b).TotalDays : double.PositiveInfinity;
}
