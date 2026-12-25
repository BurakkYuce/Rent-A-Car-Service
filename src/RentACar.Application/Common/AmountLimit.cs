namespace RentACar.Application.Common;

/// <summary>
/// Upper bound of a price typed in by a user, shared by the web API and the external API. Not a business rule but an overflow
/// fence: worst product 1e8 × 1,827 days (5 years) × 1.2 VAT ≈ 2.2e11, far below <c>numeric(19,4)</c>'s 1e15.
/// </summary>
public static class AmountLimit
{
    public const decimal Max = 100_000_000m;

    public static void Check(decimal? value, string field, string label)
    {
        if (value is > Max or < -Max)
            throw new ValidationException($"{label} en fazla {Max:N0} olabilir.", field);
    }
}
