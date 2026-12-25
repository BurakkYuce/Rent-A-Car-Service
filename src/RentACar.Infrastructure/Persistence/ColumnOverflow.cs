using Npgsql;

namespace RentACar.Infrastructure.Persistence;

/// <summary>
/// Client data that does not fit its column (PostgreSQL 22001 string_data_right_truncation, 22003
/// numeric_value_out_of_range) is a 400, not a 500, in both APIs. Endpoints check their limits first; this net catches the
/// missed and the derived ones (e.g. rental Tahsilat + delta). Only these two SQLSTATEs: other database errors stay 500.
/// </summary>
public static class ColumnOverflow
{
    /// <summary>Generic message: the PostgreSQL detail (column/table name) is not leaked.</summary>
    public const string Message = "Girilen değerlerden biri izin verilen büyüklüğü ya da uzunluğu aşıyor.";

    public static bool Is(Exception ex)
    {
        for (var e = ex; e is not null; e = e.InnerException)
            if (e is PostgresException { SqlState: PostgresErrorCodes.StringDataRightTruncation or PostgresErrorCodes.NumericValueOutOfRange }) return true;
        return false;
    }
}
