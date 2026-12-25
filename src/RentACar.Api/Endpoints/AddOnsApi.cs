using RentACar.Api.Common;
using RentACar.Api.Dtos;
using RentACar.Application.Authorization;
using RentACar.Application.AddOnDefinitions;

namespace RentACar.Api.Endpoints;

/// <summary>Ek hizmet tanımı master JSON CRUD. Okuma ve yazma: OperationsWrite (web ile aynı); silme: OperationsDelete.
/// Tenant izolasyonu JWT→ApiIdentity→RLS. Master sözlük (sayfalamasız liste).</summary>
public static class AddOnsApi
{
    public static IEndpointRouteBuilder MapAddOnsApi(this IEndpointRouteBuilder app)
    {
        var grp = app.MapGroup("/api/v1/ek-hizmetler").WithTags("EkHizmetler").RequireAuthorization();

        grp.MapGet("/", async (AddOnDefinitionService svc, CancellationToken ct, bool aktif = false) =>
            Results.Ok((aktif ? await svc.ListActiveAsync(ct) : await svc.ListAsync(ct)).Select(EkHizmetTanimResponse.From)))
            .RequirePermission(Permission.OperationsWrite);

        grp.MapGet("/{id:guid}", async (Guid id, AddOnDefinitionService svc, CancellationToken ct) =>
            await svc.GetAsync(id, ct) is { } t ? Results.Ok(EkHizmetTanimResponse.From(t)) : NotFound())
            .RequirePermission(Permission.OperationsWrite);

        grp.MapPost("/", async (AddOnDefinitionRequest req, AddOnDefinitionService svc, CancellationToken ct) =>
        {
            var id = await svc.CreateAsync(req.ToInput(), ct);
            return Results.Created($"/api/v1/ek-hizmetler/{id}", EkHizmetTanimResponse.From((await svc.GetAsync(id, ct))!));
        }).RequirePermission(Permission.OperationsWrite);

        grp.MapPut("/{id:guid}", async (Guid id, AddOnDefinitionRequest req, AddOnDefinitionService svc, CancellationToken ct) =>
            await svc.UpdateAsync(id, req.ToInput(), ct)
                ? Results.Ok(EkHizmetTanimResponse.From((await svc.GetAsync(id, ct))!)) : NotFound())
            .RequirePermission(Permission.OperationsWrite);

        grp.MapDelete("/{id:guid}", async (Guid id, AddOnDefinitionService svc, CancellationToken ct) =>
            await svc.DeleteAsync(id, ct) ? Results.NoContent() : NotFound())
            .RequirePermission(Permission.OperationsDelete);

        return app;
    }

    private static IResult NotFound()
        => Results.Json(new ApiError("not_found", "Ek hizmet bulunamadı."), statusCode: StatusCodes.Status404NotFound);
}
