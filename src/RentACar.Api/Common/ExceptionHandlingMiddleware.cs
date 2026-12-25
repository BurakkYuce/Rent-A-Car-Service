using System.Text.Json.Serialization;
using RentACar.Application.Bookings;
using RentACar.Application.Common;
using RentACar.Application.Customers;
using RentACar.Application.Vehicles;
using RentACar.Infrastructure.Persistence;

namespace RentACar.Api.Common;

/// <summary>Tutarlı JSON hata zarfı (error code + message). <c>field</c> is written only when the error belongs to a single field or header.</summary>
public sealed record ApiError(string Error, string Message,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Field = null);

/// <summary>
/// Domain/uygulama istisnalarını tutarlı HTTP durum + JSON zarfına çevirir:
///   ValidationException and data that does not fit its column → 400, availability conflict/concurrent change → 409 (conflict), duplicate national id/tax no/plate
///   → 409 (duplicate), repeated operation → 409 (duplicate_submission), permission denied → 403, anything else → 500.
/// İş kuralı hataları log'a WARNING, beklenmeyenler ERROR olarak yazılır.
/// </summary>
public sealed class ExceptionHandlingMiddleware(RequestDelegate next, ILogger<ExceptionHandlingMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext ctx)
    {
        try
        {
            await next(ctx);
        }
        // NOT: çakışma istisnaları ValidationException'dan TÜRER → önce onları yakala (sıra önemli).
        catch (ValidationException ex) when (ex is AvailabilityConflictException or ConcurrentModificationException)
        {
            await WriteAsync(ctx, StatusCodes.Status409Conflict, "conflict", ex.Message);
        }
        catch (ValidationException ex) when (ex is DuplicateCustomerException or DuplicatePlateException)
        {
            await WriteAsync(ctx, StatusCodes.Status409Conflict, "duplicate", ex.Message);
        }
        // F1.1: yetki reddi (PermissionGuard/BranchScope/ekran yetkisi) artık 400 değil 403; idempotency
        // kısıtı ihlali (aynı işlemin ikinci gönderimi) 409. İkisi de ValidationException alt tipi → önce.
        catch (NoPermissionException ex)
        {
            await WriteAsync(ctx, StatusCodes.Status403Forbidden, "forbidden", ex.Message);
        }
        catch (DuplicateOperationException ex)
        {
            await WriteAsync(ctx, StatusCodes.Status409Conflict, "duplicate_submission", ex.Message);
        }
        catch (ValidationException ex)
        {
            await WriteAsync(ctx, StatusCodes.Status400BadRequest, "validation", ex.Message, ex.Alan);
        }
        // Bağlama hatası (bozuk tarih/JSON): Development'ta ThrowOnBadRequest istisna atar → 500 değil 400.
        catch (BadHttpRequestException ex)
        {
            await WriteAsync(ctx, ex.StatusCode, "bad_request", "İstek biçimi geçersiz (parametre ya da gövde okunamadı).");
        }
        // Client data that does not fit its column; still logged, because a limit is missing at the endpoint.
        catch (Exception ex) when (ColumnOverflow.Is(ex))
        {
            logger.LogWarning(ex, "Kolona sığmayan veri: {Path}", ctx.Request.Path);
            await WriteAsync(ctx, StatusCodes.Status400BadRequest, "validation", ColumnOverflow.Message);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Beklenmeyen hata: {Path}", ctx.Request.Path);
            await WriteAsync(ctx, StatusCodes.Status500InternalServerError, "server_error", "Beklenmeyen bir hata oluştu.");
        }
    }

    private static async Task WriteAsync(HttpContext ctx, int status, string error, string message, string? field = null)
    {
        if (ctx.Response.HasStarted) return;
        ctx.Response.Clear();
        ctx.Response.StatusCode = status;
        // WriteAsJsonAsync → uygulamanın yapılandırılmış JSON seçenekleri (camelCase) ile tutarlı zarf.
        await ctx.Response.WriteAsJsonAsync(new ApiError(error, message, field));
    }
}
