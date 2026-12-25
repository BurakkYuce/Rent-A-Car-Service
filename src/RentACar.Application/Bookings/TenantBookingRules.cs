using RentACar.Application.Common;
using RentACar.Application.TenantSettings;
using RentACar.Domain.Enums;

namespace RentACar.Application.Bookings;

/// <summary>
/// Booking rules from the tenant settings screen: minimum/maximum rental days and "reservation approval required".
/// Empty or 0 means no rule. Read from the repository (like <c>VatDefault</c>) because operators may not open the settings.
/// </summary>
public sealed class TenantBookingRules(ITenantSettingsRepository settings)
{
    /// <param name="extending">The minimum is skipped: an old short rental must stay extendable.</param>
    public async Task EnsureDaysAsync(DateTimeOffset start, DateTimeOffset end, bool extending = false, CancellationToken ct = default)
    {
        var s = await settings.GetAsync(ct);
        var days = BookingMath.ComputeDays(start, end);
        if (!extending && s?.MinKiraGun is > 0 and var min && days < min)
            throw new ValidationException($"Firma kuralı: en az {min} gün kiralanabilir (istenen: {days} gün).", "bitTar");
        if (s?.MaxKiraGun is > 0 and var max && days > max)
            throw new ValidationException($"Firma kuralı: en çok {max} gün kiralanabilir (istenen: {days} gün).", "bitTar");
    }

    public async Task EnsureConvertibleAsync(ReservationStatus status, CancellationToken ct = default)
    {
        if (status != ReservationStatus.Onayli && (await settings.GetAsync(ct))?.RezOnayZorunlu == true)
            throw new ValidationException("Firma kuralı: rezervasyon onaylanmadan kiraya çevrilemez. Önce rezervasyonu onaylayın.");
    }
}
