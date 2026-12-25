using RentACar.Domain.Entities;

namespace RentACar.Application.Finance;

/// <summary>
/// What is still held of a customer's deposit in one foreign currency, rebuilt from the deposit ledger rows.
/// An outflow leaves its own currency first, at the average taking rate. The rest of its value (a TRY or third-currency
/// refund of an FX deposit, or an old row booked at another rate) leaves the TRY part, then the FX parts in proportion.
/// A TRY refund of exactly one currency's value closes that currency only.
/// So the rate is always an average of taking rates: it cannot become zero or negative.
/// </summary>
public static class DepositHoldings
{
    private const decimal Cent = 0.01m;

    /// <returns>Amount held (4 decimals) and its rate (6 decimals), both rounded down so that a full refund never exceeds what
    /// is held; (0, 0) when nothing is held.</returns>
    public static (decimal Amount, decimal Rate) Held(IEnumerable<AccountLedgerEntry> rows, string currency)
    {
        var fx = new Dictionary<string, (decimal Amount, decimal Value)>();
        var local = 0m; // below zero: value that left before the deposit covering it (backdated rows)
        // shortcut: the ledger keeps no insertion order, so rows follow their entry date (same instant: deposits first).
        // A backdated outflow can therefore leave another part of the deposit than the user meant (the total stays right).
        // No screen sends a date for deposits; add an insertion number before one does.
        foreach (var e in rows.OrderBy(e => e.EntryDateUtc).ThenByDescending(e => e.Direction))
        {
            var (amount, code) = (e.Amount.Amount, e.Amount.Currency);
            var value = e.Amount.AmountInBase;
            var (held, heldValue) = fx.GetValueOrDefault(code);
            if (code == "TRY" && e.Direction == LedgerDirection.Credit)
                local += value;
            else if (code == "TRY")
            {
                var closed = local < value ? fx.FirstOrDefault(p => Math.Abs(p.Value.Value - value) < Cent).Key : null;
                if (closed is null) local -= value;
                else fx.Remove(closed);
            }
            else if (e.Direction == LedgerDirection.Credit)
                fx[code] = (held + amount, heldValue + value);
            else
            {
                var taken = Math.Min(amount, held);
                var takenValue = held == 0m ? 0m : heldValue * taken / held;
                fx[code] = (held - taken, heldValue - takenValue);
                local -= value - takenValue;
            }

            var fxValue = fx.Values.Sum(p => p.Value);
            if (Math.Abs(fxValue + local) < Cent) // closed: a rounding remainder must not touch the next deposit
            {
                fx.Clear();
                local = 0m;
                continue;
            }
            if (local >= 0m || fxValue <= 0m) continue;
            var covered = Math.Min(-local, fxValue);
            var left = 1m - covered / fxValue;
            foreach (var c in fx.Keys.ToList()) fx[c] = (fx[c].Amount * left, fx[c].Value * left);
            local += covered;
        }

        var (total, totalValue) = fx.GetValueOrDefault(currency);
        // The first rounding removes the noise of the divisions above (99.99999999… is 100).
        var rounded = decimal.Round(decimal.Round(total, 10), 4, MidpointRounding.ToZero);
        return rounded > 0m
            ? (rounded, decimal.Round(decimal.Round(totalValue / total, 12), 6, MidpointRounding.ToZero))
            : (0m, 0m);
    }
}
