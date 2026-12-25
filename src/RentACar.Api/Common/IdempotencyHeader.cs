using RentACar.Api.Identity;
using RentACar.Application.Common;

namespace RentACar.Api.Common;

/// <summary>Mandatory <c>Idempotency-Key</c> header of the money-writing endpoints; the rules are <see cref="OperationKeyDeriver"/>'s, shared with the web.</summary>
public static class IdempotencyHeader
{
    public static Guid RequiredKey(HttpContext ctx)
    {
        var identity = ctx.RequestServices.GetRequiredService<ApiIdentity>();
        return OperationKeyDeriver.Require(OperationKeyDeriver.DeriveFromHeader(
            ctx.Request.Headers[OperationKeyDeriver.HeaderName], identity.TenantId, identity.UserId));
    }
}
