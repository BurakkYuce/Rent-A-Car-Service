using RentACar.Application.Common;
using RentACar.Application.Finance;
using RentACar.Domain.Common;
using RentACar.Domain.Entities;
using RentACar.Domain.Enums;

namespace RentACar.Application.Bookings;

/// <summary>
/// Customer risk limit: when a limit is set (&gt;0) and the debt exceeds it, a rental opens only with manager/admin approval.
/// EVERY path that opens a rental goes through here (direct rental, conversion from a reservation). The role is checked
/// here; hiding the approval box in the UI is not enough. The result (was an approval really needed and given) is what the
/// contract stores, not the flag that was sent.
/// </summary>
internal static class RiskLimitRule
{
    public static async Task<bool> EnsureAsync(
        Customer? customer, ICashRepository cash, ICurrentUser user, bool approved, CancellationToken ct)
    {
        if (customer is not { RiskLimiti: > 0m }) return false;
        var balance = await cash.GetAccountBalanceAsync(customer.Id, ct);
        if (balance <= customer.RiskLimiti) return false;
        if (!approved)
            throw new ValidationException(
                $"Risk limiti aşıldı (bakiye {balance:N2} > limit {customer.RiskLimiti:N2}) — Yönetici onayı gerekir.", "riskOnay");
        if (user.Role is not (UserRole.Admin or UserRole.Yonetici))
            throw new ValidationException("Risk onayı yalnız Yönetici/Admin tarafından verilebilir.", "riskOnay");
        return true;
    }
}
