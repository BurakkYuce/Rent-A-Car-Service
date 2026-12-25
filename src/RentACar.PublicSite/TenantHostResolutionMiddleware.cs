using Microsoft.AspNetCore.StaticAssets;

namespace RentACar.PublicSite;

/// <summary>
/// PR-2: ince sarmalayıcı — <see cref="IPublicTenantResolver"/> (PR-3.5'ten beri `CachedPublicTenantResolver`)
/// ile Host header'ını tenant'a çözer, `Found` DEĞİLSE 404 (asla varsayılan/başka bir tenant'a düşmez —
/// hem bilinmeyen host hem kapalı tenant hem kapalı site aynı sonucu verir, hangisi olduğu dışarıya
/// sızdırılmaz). `Found` ise istek scope'undaki <see cref="PublicTenantContext"/> doldurulur; geri kalan
/// DI akışı (IDbContextFactory üzerinden) TenantConnectionInterceptor ile normal şekilde RLS GUC'unu ayarlar.
/// </summary>
public sealed class TenantHostResolutionMiddleware(IPublicTenantResolver resolver) : IMiddleware
{
    public async Task InvokeAsync(HttpContext ctx, RequestDelegate next)
    {
        if (ShouldSkip(ctx))
        {
            await next(ctx);
            return;
        }

        var result = await resolver.ResolveAsync(ctx.Request.Host.Host, ctx.RequestAborted);
        if (result.Kind != PublicTenantResolution.Found)
        {
            ctx.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        ctx.RequestServices.GetRequiredService<PublicTenantContext>().TenantId = result.TenantId;
        await next(ctx);
    }

    private static bool ShouldSkip(HttpContext ctx)
    {
        var p = ctx.Request.Path.Value ?? "";
        // Sağlık ucu TAM eşleşmeyle atlanır, ÖNEK ile değil. Önek atlaması `/health` gibi
        // MAPLENMEMİŞ bir yolu da tenant çözümlemesinden muaf tutuyordu; istek Razor'a düşüyor,
        // sayfa tenant-kapsamlı DB'ye gidiyor ve "Tenant bağlamı boş" ile 500 patlıyordu
        // (temiz 404 yerine). Yeni bir sağlık yolu eklenirse buraya da eklenmeli — sessizce
        // muaf kalan bir yol bırakmaktansa açıkça listelemek doğrusu.
        return p.Equals("/health/live", StringComparison.OrdinalIgnoreCase)
            || p.StartsWith("/_framework", StringComparison.OrdinalIgnoreCase)
            // PR-5: Caddy on_demand_tls ask-endpoint'i — İSTEĞİN KENDİ Host header'ı (Caddy'nin ask isteği,
            // sorulan domain DEĞİL, query string'de) tenant çözümlemesine hiç GİRMEMELİ, platform-seviyesi bir uç.
            || p.StartsWith("/dogrulama", StringComparison.OrdinalIgnoreCase)
            // A real static file (MapStaticAssets endpoint). The extension is NOT a signal: /robots.txt and /sitemap.xml
            // depend on the tenant and /araclar/x.php falls through to Razor, which fails with 500 without a tenant.
            || ctx.GetEndpoint()?.Metadata.GetMetadata<StaticAssetDescriptor>() is not null;
    }
}
