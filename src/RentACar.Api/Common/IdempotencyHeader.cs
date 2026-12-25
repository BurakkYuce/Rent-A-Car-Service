using RentACar.Api.Identity;
using RentACar.Application.Common;

namespace RentACar.Api.Common;

/// <summary>
/// Mandatory <c>Idempotency-Key</c> header of the money-writing endpoints. Name, format (16–128 visible ASCII) and derivation
/// match the web's <c>IdempotencyHeader.RequiredKey</c> (<see cref="OperationKeyDeriver"/>: tenant + user + header).
/// The service treats every call without a key as a NEW operation, so a request without the header gets 400.
/// </summary>
public static class IdempotencyHeader
{
    public const string Name = "Idempotency-Key";

    public static Guid RequiredKey(HttpContext ctx)
    {
        var values = ctx.Request.Headers[Name];
        if (values.Count == 0)
            throw new ValidationException("Idempotency-Key başlığı zorunlu (para işlemi çift gönderim koruması).", Name);
        if (values.Count > 1)
            throw new ValidationException("Idempotency-Key başlığı tek değer olmalı.", Name);
        var identity = ctx.RequestServices.GetRequiredService<ApiIdentity>();
        return OperationKeyDeriver.Derive(identity.TenantId!.Value, identity.UserId!.Value, values[0]!); // malformed → 400
    }
}
