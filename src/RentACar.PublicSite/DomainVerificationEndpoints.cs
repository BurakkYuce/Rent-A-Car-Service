namespace RentACar.PublicSite;

/// <summary>
/// Caddy `on_demand_tls` ask endpoint: before issuing or renewing a certificate Caddy asks whether the host is VERIFIED
/// (`Active`) in `TenantDomains`. Pending or expired records get 404: ownership is proven by DNS TXT, not by the
/// certificate (see DomainAskCache). Anonymous, no guard: Caddy calls it locally (127.0.0.1).
/// </summary>
public static class DomainVerificationEndpoints
{
    public static IEndpointRouteBuilder MapDomainVerificationEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/dogrulama/ask", async (string? domain, DomainAskCache cache, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(domain)) return Results.NotFound();
            return await cache.ExistsAsync(domain, ct) ? Results.Ok() : Results.NotFound();
        });
        return app;
    }
}
