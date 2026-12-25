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
/// Rate matrix resolution (price lookup): pure and deterministic. Used by the rate screen's price query panel; the
/// price written to a rental comes from <c>RentalQuoteEngine</c>. The order of the rows (<see cref="ByPreference"/>), the
/// day tier (<see cref="TierRate"/>) and the maximum-duration check are shared by both, so the query never shows a daily
/// rate the engine would not apply.
///
/// Candidates are approved, active rows that match scope and date, cover the duration and have a price. A null scope field
/// on the row matches any query; a filled one must equal the query value (case-insensitive). Never touches the ledger.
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

    /// <summary>Scope, date and approval filter plus the deterministic pick; ignores day tiers.</summary>
    internal static RateMatrix? Select(IEnumerable<RateMatrix> rows, RateMatrisSorgu q)
        => rows
            .Where(r => r.Aktif && r.OnayDurumu == TariffApprovalStatus.Onayli)
            .Where(r => Scope(r.Kanal, q.Kanal) && Scope(r.Sube, q.Sube) && Scope(r.AracGrupKod, q.AracGrupKod))
            .Where(r => Scope(r.ParaBirimi, q.ParaBirimi)) // para birimi de joker/scope semantiği (adversarial Medium):
                                                            // satır-döviz doluysa sorgu eşleşmeli; sorgu para vermezse
                                                            // YALNIZ varsayılan (null-döviz) satır → yabancı-döviz sızmaz
            .Where(r => IsDateEligible(r, q.Tarih))
            .ByPreference(q.AracGrupKod, q.Kanal, q.Sube)
            .OrderByDescending(r => r.ParaBirimi is not null) // the asked currency before the default one (stable sort)
            .FirstOrDefault();

    /// <summary>The one order between matching rows: own group, exact channel, base row (no channel), exact branch, all
    /// branches, then Kod. The validity window does NOT count: of two rows for the same scope the lower Kod wins.</summary>
    internal static IOrderedEnumerable<RateMatrix> ByPreference(
        this IEnumerable<RateMatrix> rows, string? group, string? channel, string? branch)
        => rows
            .OrderByDescending(m => group is not null && string.Equals(m.AracGrupKod, group, StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(m => channel is not null && string.Equals(m.Kanal, channel, StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(m => m.Kanal is null)
            .ThenByDescending(m => branch is not null && string.Equals(m.Sube, branch, StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(m => m.Sube is null)
            .ThenBy(m => m.Kod, StringComparer.Ordinal);

    /// <summary>
    /// Daily rate for a rental duration; the single rule for both the price query and the quote engine. 30+ days →
    /// monthly (weekly if missing), 8-29 days → weekly; otherwise day N (capped at 7), and if that tier is empty the
    /// NEAREST filled one (down first, then up). Null when the row has no price at all.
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
}
