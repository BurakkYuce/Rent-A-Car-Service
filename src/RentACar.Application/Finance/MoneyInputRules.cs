using RentACar.Application.Common;
using RentACar.Application.ExchangeRates;

namespace RentACar.Application.Finance;

/// <summary>
/// Field-level limits of money input, shared by the web API and the external API. They run before the service so that
/// a value the columns cannot hold gives 400 with its field instead of a database overflow.
/// </summary>
public static class MoneyInputRules
{
    /// <summary><c>numeric(19,4)</c>: 15 integer digits — both the amount and the base (amount × rate) stay below it.</summary>
    public const decimal AmountUpperLimit = 1_000_000_000_000_000m;
    /// <summary><c>numeric(19,6)</c>: 13 integer digits — rate columns.</summary>
    public const decimal RateUpperLimit = 10_000_000_000_000m;

    /// <summary>Positive, fits the column and does not round to zero at 4 decimals (a zero-amount entry would still take a number).</summary>
    public static void Amount(decimal amount, string field = "tutar")
    {
        if (amount <= 0m) throw new ValidationException("Tutar pozitif olmalıdır.", field);
        if (amount >= AmountUpperLimit) throw new ValidationException("Tutar çok büyük.", field);
        if (Math.Round(amount, 4, MidpointRounding.AwayFromZero) == 0m)
            throw new ValidationException("Tutar en az 0,0001 olmalıdır.", field);
    }

    /// <summary>An explicit rate is positive and fits the column; "TRY means 1" and the manual-rate lock live in <see cref="ExchangeRateResolver"/>.</summary>
    public static void Rate(decimal? rate)
    {
        if (rate is <= 0m) throw new ValidationException("Kur pozitif olmalıdır (boş = otomatik).", "kur");
        if (rate >= RateUpperLimit) throw new ValidationException("Kur çok büyük.", "kur");
    }

    /// <summary>Base amount with an explicit rate. Amount and rate are already bounded, so the product cannot overflow decimal.</summary>
    public static void BaseLimit(decimal amount, decimal? rate, string field = "tutar")
    {
        if (rate is { } r && amount * r >= AmountUpperLimit) throw new ValidationException("Tutar × kur çok büyük.", field);
    }

    /// <summary>
    /// Base limit for an empty rate: resolves the rate the service WILL use (TRY=1; tenant's fixed rate → TCMB) and applies
    /// the limit to it. A huge fixed rate would otherwise write a row that overflows every later sum.
    /// </summary>
    public static async Task ResolvedBaseAsync(
        ExchangeRateResolver rates, decimal amount, string currency, decimal? rate, DateTimeOffset? date,
        CancellationToken ct, string field = "tutar")
    {
        if (rate is not null) return;
        decimal resolved = 0m;
        try { resolved = await rates.ResolveAsync(currency, null, date, ct); }
        catch (ValidationException ex) when (ex.GetType() == typeof(ValidationException) && ex.Alan is null)
        { throw new ValidationException(ex.Message, "kur"); }
        if (!IsWithinBaseLimit(amount, resolved)) throw new ValidationException("Tutar × kur çok büyük.", field);
    }

    /// <summary>Safe comparison even when the product would overflow decimal (≈7.9·10^28).</summary>
    public static bool IsWithinBaseLimit(decimal amount, decimal rate)
    {
        var a = Math.Abs(amount);
        var r = Math.Abs(rate);
        if (a == 0m || r == 0m) return true;
        // r < 1: a × r ≤ a cannot overflow, while limit / r would for a tiny r (< 1e-13). r ≥ 1: the division is safe.
        try { return r < 1m ? a * r < AmountUpperLimit : a < AmountUpperLimit / r && a * r < AmountUpperLimit; }
        catch (OverflowException) { return false; }
    }

    /// <summary>Text fits its column (<c>HasMaxLength</c> in the EF configuration).</summary>
    public static void Text(string? value, int max, string field)
    {
        if (value is { Length: var n } && n > max)
            throw new ValidationException($"En çok {max} karakter olabilir.", field);
    }

    /// <summary>Empty → TRY; otherwise reduced to an ISO code, malformed → field error.</summary>
    public static string Currency(string? currency)
    {
        if (string.IsNullOrWhiteSpace(currency)) return "TRY";
        var code = "";
        WithField("doviz", () => code = ExchangeRateService.NormalizeCodeStrict(currency));
        return code;
    }

    /// <summary>At most 4 decimals (<c>numeric(19,4)</c>): more is rejected, not silently rounded.</summary>
    public static void AmountScale(decimal value, string field, int maxDecimals = 4)
    {
        if (decimal.Round(value, maxDecimals) != value)
            throw new ValidationException($"En çok {maxDecimals} ondalık basamak girilebilir.", field);
    }

    /// <summary>At most 6 decimals (<c>numeric(19,6)</c>).</summary>
    public static void RateScale(decimal? rate, string field = "kur")
    {
        if (rate is { } r && decimal.Round(r, 6) != r)
            throw new ValidationException("Kur en çok 6 ondalık basamak olabilir.", field);
    }

    /// <summary>All limits of an amount + currency + rate triple; returns the normalised currency code.</summary>
    public static string Money(decimal amount, string? currency, decimal? rate, string amountField = "tutar")
    {
        Amount(amount, amountField);
        AmountScale(amount, amountField);
        var code = Currency(currency);
        Rate(rate);
        RateScale(rate);
        BaseLimit(amount, rate, amountField);
        return code;
    }

    /// <summary>Rethrows a field-less validation error with its field; subtypes (permission, duplicate) pass through.</summary>
    public static void WithField(string field, Action validate)
    {
        try { validate(); }
        catch (ValidationException ex) when (ex.GetType() == typeof(ValidationException) && ex.Alan is null)
        { throw new ValidationException(ex.Message, field); }
    }
}
