using RentACar.Api.Common;
using RentACar.Api.Dtos;
using RentACar.Application.Authorization;
using RentACar.Application.Bookings;

namespace RentACar.Api.Endpoints;

/// <summary>Rezervasyon JSON API + durum geçişleri (onayla/iptal/kiraya çevir). Geçersiz geçiş →
/// 400 (hata zarfı); çakışma → 409. Okuma ve yazma OperationsWrite (web ile aynı), iptal OperationsDelete; tenant izolasyonu JWT→RLS.</summary>
public static class ReservationsApi
{
    public static IEndpointRouteBuilder MapReservationsApi(this IEndpointRouteBuilder app)
    {
        var grp = app.MapGroup("/api/v1/reservations").WithTags("Reservations").RequireAuthorization();

        grp.MapGet("/", async (ReservationService svc, CancellationToken ct) =>
            Results.Ok((await svc.ListAsync(ct)).Select(ReservationResponse.From)))
            .RequirePermission(Permission.OperationsWrite);

        grp.MapGet("/{id:guid}", async (Guid id, ReservationService svc, CancellationToken ct) =>
            await svc.GetAsync(id, ct) is { } r
                ? Results.Ok(ReservationResponse.From(r))
                : NotFound())
            .RequirePermission(Permission.OperationsWrite);

        grp.MapPost("/", async (BookingRequest req, ReservationService svc, CancellationToken ct) =>
        {
            // Müşteri/araç varlık kontrolü ReservationService.CreateAsync girişinde (BookingPartyCheck; tek kural).
            var id = await svc.CreateAsync(req.ToInput(), ct);
            return Results.Created($"/api/v1/reservations/{id}", ReservationResponse.From((await svc.GetAsync(id, ct))!));
        }).RequirePermission(Permission.OperationsWrite);

        grp.MapPost("/{id:guid}/confirm", async (Guid id, ReservationService svc, CancellationToken ct) =>
            await svc.ConfirmAsync(id, ct) ? Results.Ok(ReservationResponse.From((await svc.GetAsync(id, ct))!)) : NotFound())
            .RequirePermission(Permission.OperationsWrite);

        grp.MapPost("/{id:guid}/cancel", async (Guid id, ReservationService svc, CancellationToken ct) =>
            await svc.CancelAsync(id, ct) ? Results.Ok(ReservationResponse.From((await svc.GetAsync(id, ct))!)) : NotFound())
            .RequirePermission(Permission.OperationsDelete);

        grp.MapPost("/{id:guid}/convert", async (Guid id, ConvertReservationRequest? req, ReservationService svc, CancellationToken ct) =>
        {
            var rentalId = await svc.ConvertToRentalAsync(id, req?.RiskOnay ?? false, ct);
            return Results.Created($"/api/v1/rentals/{rentalId}", new { rentalId });
        }).RequirePermission(Permission.OperationsWrite);

        return app;
    }

    /// <summary>Optional body: manager/admin approval when the customer is over the risk limit.</summary>
    public sealed record ConvertReservationRequest(bool RiskOnay = false);

    private static IResult NotFound()
        => Results.Json(new ApiError("not_found", "Rezervasyon bulunamadı."), statusCode: StatusCodes.Status404NotFound);
}
