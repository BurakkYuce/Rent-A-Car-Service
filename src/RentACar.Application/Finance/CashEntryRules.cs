using RentACar.Application.Authorization;
using RentACar.Application.Bookings;
using RentACar.Application.Common;
using RentACar.Domain.Common;
using RentACar.Domain.Entities;
using RentACar.Domain.Enums;

namespace RentACar.Application.Finance;

/// <summary>
/// Rules of a cash entry typed in by a user, shared by the web API and the external API. <see cref="CashService"/> does not
/// check the branch scope (jobs and period collections use it too), so every endpoint must call these first.
/// </summary>
public static class CashEntryRules
{
    /// <summary>
    /// Validates and normalises a collection/payment (currency code, UTC date). A rental-bound entry needs the rental in the
    /// caller's branch scope and must be posted to the rental's own customer: the invoice debits that customer, so an entry on
    /// another one would lower the rental's balance without closing the debt. A cancelled rental takes no collection but can
    /// be refunded. Returns the rental, if any.
    /// </summary>
    /// <param name="rentalField">Name of the rental field in the caller's contract, used in errors.</param>
    public static async Task<RentalContract?> PrepareAsync(
        CashInput input, bool collection, RentalService rentals, CancellationToken ct, string rentalField = "kiraId")
    {
        if (input.CariId == Guid.Empty) throw new ValidationException("Cari seçilmelidir.", "cariId");
        MoneyInputRules.Amount(input.Tutar);
        input.Doviz = MoneyInputRules.Currency(input.Doviz);
        MoneyInputRules.Rate(input.Kur);
        MoneyInputRules.BaseLimit(input.Tutar, input.Kur);
        MoneyInputRules.Text(input.Aciklama, 512, "aciklama");
        if (CashKanal.TryNormalize(input.Kanal) is null)
            throw new ValidationException($"Geçersiz kanal: '{input.Kanal}'. İzin verilenler: {string.Join(", ", CashKanal.Hepsi)}.", "kanal");
        MoneyInputRules.WithField("tarih", () => DatePolicy.MoneyDate(input.Tarih, "İşlem"));
        input.Tarih = input.Tarih?.ToUniversalTime(); // Npgsql rejects a non-zero offset on timestamptz

        if (input.RentalId is not { } rentalId) return null;
        var rental = await RentalInScopeAsync(rentals, rentalId, ct, rentalField);
        if (rental.MusteriId != input.CariId)
            throw new ValidationException("Kira işlemi yalnız kiranın müşterisi (cari) adına yapılabilir.", "cariId");
        if (collection && rental.Durum == RentalStatus.Iptal)
            throw new ValidationException("İptal edilmiş kirada tahsilat yapılmaz.", rentalField);
        return rental;
    }

    /// <summary>The rental exists and is in the caller's branch scope (<see cref="RentalService.GetAsync"/> → 403).</summary>
    public static async Task<RentalContract> RentalInScopeAsync(
        RentalService rentals, Guid rentalId, CancellationToken ct, string field = "kiraId")
    {
        if (rentalId == Guid.Empty) throw new ValidationException("Kira seçilmelidir.", field);
        return await rentals.GetAsync(rentalId, ct)
               ?? throw new ValidationException("Kira sözleşmesi bulunamadı.", field);
    }

    /// <summary>
    /// Branch scope of a reversal; call it BEFORE any state check. Cash without a rental belongs to no branch (cash and bank
    /// accounts are firm-wide), so only a user without a branch restriction may reverse it.
    /// </summary>
    public static async Task RequireReversalInScopeAsync(
        CashTransaction transaction, RentalService rentals, ICurrentUser user, CancellationToken ct)
    {
        if (transaction.RentalId is { } rentalId) await RentalInScopeAsync(rentals, rentalId, ct);
        else if (!BranchScope.EffectiveFilter(user).Unrestricted)
            throw new NoPermissionException("Kiraya bağlı olmayan kasa işlemini yalnız şube kısıtı olmayan kullanıcı ters alabilir.");
    }
}
