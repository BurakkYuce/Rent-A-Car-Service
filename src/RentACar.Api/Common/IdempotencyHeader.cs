using RentACar.Api.Identity;
using RentACar.Application.Common;

namespace RentACar.Api.Common;

/// <summary>
/// Para yazan uçların zorunlu <c>Idempotency-Key</c> başlığı. Ad, biçim (16–128 görünür ASCII) ve türetme web'in
/// <c>IdempotencyHeader.RequiredKey</c>'iyle aynıdır (<see cref="OperationKeyDeriver"/>: kiracı + kullanıcı + başlık).
/// Anahtarsız çağrı serviste her seferinde YENİ işlem sayıldığı için başlıksız istek 400 alır.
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
        return OperationKeyDeriver.Derive(identity.TenantId!.Value, identity.UserId!.Value, values[0]!); // biçimsiz → 400
    }
}
