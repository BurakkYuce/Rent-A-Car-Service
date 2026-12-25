using System.Threading.RateLimiting;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using RentACar.Application;
using RentACar.Domain.Common;
using RentACar.Infrastructure;
using RentACar.Infrastructure.Integrations;
using RentACar.PublicSite;
using RentACar.PublicSite.Components;

var builder = WebApplication.CreateBuilder(args);

// ---- Bağlantı: yalnız Default (racar_app, RLS uygulanan runtime) — bu proje migration ÇALIŞTIRMAZ. ----
var appConn = builder.Configuration.GetConnectionString("Default")
    ?? throw new InvalidOperationException("ConnectionStrings:Default eksik.");

// ---- Blazor: static SSR (interaktif circuit YOK — halka açık siteye ziyaretçi başına
// SignalR circuit/bellek maliyeti bindirmemek bilinçli bir tercih; formlar minimal-API'ye POST eder). ----
builder.Services.AddRazorComponents();

// ---- İstek-scoped tenant bağlamı (host-çözümleme middleware'i doldurur). ----
builder.Services.AddScoped<PublicTenantContext>();
builder.Services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<PublicTenantContext>());
builder.Services.AddScoped<ICurrentUser>(sp => sp.GetRequiredService<PublicTenantContext>());

// ---- Site teması (Components/Themes): istek başına bir kez çözülür (?tema= önizleme → firmanın ayarı → pazar). ----
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<RentACar.PublicSite.Components.Themes.ThemeAccessor>();
builder.Services.AddScoped<BookingRequestDrafts>();

// ---- PR-2/PR-3.5: host→tenant çözümleme (Found değilse 404 — asla varsayılan tenant'a düşmez).
// Singleton ŞART: CachedPublicTenantResolver kendi MemoryCache'ini istekler arası TAŞIMALI — Scoped
// olsaydı her istekte sıfırdan cache kurulur, cache hiç işe yaramazdı. PublicTenantResolver da
// stateless (DI-dışı ham context kurar) — Singleton'a aday, scoped'a gerek yok. AddMemoryCache()
// GEREKMEZ — CachedPublicTenantResolver kendi dedike MemoryCache'ini kendi içinde `new`'ler
// (paylaşımlı IMemoryCache'e SizeLimit koymanın diğer tüketicileri etkileme riski var — bkz. sınıfın kendi yorumu). ----
builder.Services.AddSingleton<PublicTenantResolver>();
builder.Services.AddSingleton<IPublicTenantResolver>(sp =>
    new CachedPublicTenantResolver(sp.GetRequiredService<PublicTenantResolver>()));
builder.Services.AddScoped<TenantHostResolutionMiddleware>();

// ---- PR-5: Caddy on_demand_tls ask-endpoint cache'i — CachedPublicTenantResolver'ın AYNI Singleton +
// dedike-MemoryCache deseni (bkz. DomainAskCache.cs). ----
builder.Services.AddSingleton<DomainAskCache>();
// Küçültülmüş firma logosu önbelleği (bkz. BrandEndpoints.cs) — aynı dedike-MemoryCache deseni.
builder.Services.AddSingleton<WebLogoCache>();

// PII blind-index anahtarı — bu proje v1'de PII şifreli alan okumaz/yazmaz, ama Infrastructure paylaşımlı
// katman olduğu için Web/Api ile AYNI üretim guard'ı (dev dışı ortamda zorunlu) tutarlılık için uygulanır.
var piiKey = builder.Configuration["Pii:HmacKey"];
if (!builder.Environment.IsDevelopment() && string.IsNullOrWhiteSpace(piiKey))
    throw new InvalidOperationException("Pii:HmacKey bu ortamda zorunludur (PII blind-index anahtarı).");

// DataProtection key-ring — Web/Api ile AYNI guard. Bu proje bugün *Enc PII yazmıyor ama key-ring'i
// ANTIFORGERY token'ları için KULLANIYOR: dizin publish çıktısının içine düşerse her redeploy'da halka
// açık formlar (talep/arama) açık sekmelerde 400 verir. Ayrıca guard'ın burada OLMAMASI asimetrikti —
// Web env yokken açılmayı reddederken PublicSite sessizce KENDİ key-ring'ini yaratıyordu; ileride bu
// projeye PII'ye dokunan bir yol eklendiği anda sessiz ve geri dönülemez cipher kaybı olurdu.
if (!builder.Environment.IsDevelopment()
    && string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(RentACar.Infrastructure.Security.KeyRingPath.EnvVar)))
    throw new InvalidOperationException("RACAR_DP_KEYS bu ortamda zorunludur (DataProtection key-ring kalıcı dizini; Web/Api ile AYNI dizin verilmelidir).");

builder.Services.AddApplication();
builder.Services.AddInfrastructure(appConn, piiKey);
// Ödeme: halka açık sitede online rezervasyon ödemesi de aynı adaptörü kullanır.
builder.Services.AddIyzico(builder.Configuration, builder.Environment.IsDevelopment());

// ---- PR-8: rate-limit (IP başına sabit pencere). PR-4.5'in UseForwardedHeaders'ına BAĞIMLI —
// o olmadan Caddy arkasında RemoteIpAddress hep 127.0.0.1 olur, limit tek partition'a düşerdi.
// İKİ policy: sıkı "booking-request" (talep POST'u — spam/lead-flood) + gevşek "public-search"
// (/musaitlik: her istek availability sorgusu + grup başına quote motoru → en pahalı anonim uç). ----
var talepPermit = builder.Configuration.GetValue("RateLimit:BookingRequestPermit", 5);
var talepWindowSec = builder.Configuration.GetValue("RateLimit:BookingRequestWindowSeconds", 60);
var aramaPermit = builder.Configuration.GetValue("RateLimit:PublicSearchPermit", 30);
var aramaWindowSec = builder.Configuration.GetValue("RateLimit:PublicSearchWindowSeconds", 60);
builder.Services.AddRateLimiter(o =>
{
    o.AddPolicy("booking-request", http => RateLimitPartition.GetFixedWindowLimiter(
        http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions
        { PermitLimit = talepPermit, Window = TimeSpan.FromSeconds(talepWindowSec), QueueLimit = 0 }));

    o.AddPolicy("public-search", http => RateLimitPartition.GetFixedWindowLimiter(
        http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions
        { PermitLimit = aramaPermit, Window = TimeSpan.FromSeconds(aramaWindowSec), QueueLimit = 0 }));

    // M-4: 302 → /cok-istek (200) YERİNE 429 + Retry-After. Yönlendirme tarayıcı botlara "kalıcı
    // içerik" gibi görünüyordu ve "yavaşla" sinyali kayboluyordu. Ziyaretçi yine boş sayfa görmez:
    // /cok-istek sayfası 429 durum koduyla gövde olarak render edilir (StatusPageReExecuteMiddleware).
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.OnRejected = (ctx, _) =>
    {
        RentACar.Application.Observability.RacarMetrics.RateLimitRejected("public-site");
        var retryAfter = ctx.Lease.TryGetMetadata(MetadataName.RetryAfter, out var ra)
            ? (int)Math.Ceiling(ra.TotalSeconds)
            : Math.Max(talepWindowSec, aramaWindowSec);
        var res = ctx.HttpContext.Response;
        res.StatusCode = StatusCodes.Status429TooManyRequests;
        res.Headers.RetryAfter = Math.Max(1, retryAfter).ToString(System.Globalization.CultureInfo.InvariantCulture);
        StatusPageReExecuteMiddleware.Request(ctx.HttpContext, "/cok-istek");
        return ValueTask.CompletedTask;
    };
});

builder.Services.AddHealthChecks();

var app = builder.Build();

// Reverse-proxy (Caddy, aynı makinede) arkasında gerçek istemci IP'si — roadmap PR-8'in rate-limit'i
// doğru IP'yi görsün diye ŞİMDİDEN kurulur (PR-4.5). Varsayılan KnownProxies=loopback: uzak istemciden
// gelen sahte X-Forwarded-For'a güvenilmez — Web/Api ile AYNI desen (Program.cs'lerinde doğrulandı).
app.UseForwardedHeaders(new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto,
});

// ---- PR-9: güvenlik yanıt başlıkları. RentACar.Web/Program.cs'teki AYNI set — paylaşılan bir
// kütüphaneye ÇIKARILMADI (PR-4'ün VehiclePhotoEndpoints kararıyla tutarlı: iki Web-SDK projesinde
// ~15 satırlık tekrar, yanlış katmana abstraction sokmaktan iyi). PublicSite'ta interaktif circuit YOK,
// bu yüzden connect-src'a ws gerekmiyor; frame-ancestors 'none' (halka açık site iframe'lenmemeli —
// clickjacking yüzeyini kapatır; Web'de 'self' çünkü orada PDF-yazdır iframe'i var). ----
app.Use(async (ctx, next) =>
{
    var h = ctx.Response.Headers;
    h["X-Content-Type-Options"] = "nosniff";
    h["X-Frame-Options"] = "DENY";
    h["Referrer-Policy"] = "strict-origin-when-cross-origin";
    h["Permissions-Policy"] = "geolocation=(), camera=(), microphone=(), payment=()";
    h["Content-Security-Policy"] =
        "default-src 'self'; " +
        "script-src 'self'; " +      // inline script YOK (static SSR; Blazor'ın kendi js'i harici dosya)
        "style-src 'self' 'unsafe-inline'; " + // inline style attr'ları (Web ile aynı bilinçli taviz)
        "img-src 'self' data:; " +
        "font-src 'self'; " +
        "connect-src 'self'; " +
        "form-action 'self'; " +
        "frame-ancestors 'none'; " +
        "base-uri 'self'; " +
        "object-src 'none'";
    await next();
});

// ---- SEO teknik katmanı (sıra ÖNEMLİ; hepsi UseRouting'den ÖNCE) ----
// 1) HEAD → GET yönlendirmesi, gövde atılır (M-5: `curl -I /` 404 dönüyordu).
// 2) X-Robots-Tag (M-3): kararı ÖZGÜN istek yolundan verir → yeniden çalıştırmanın DIŞINDA durur.
// 3) 404 gövdesi (H-2): gövdesiz 404 yanıtı kabuklu /not-found sayfasıyla doldurulur, durum 404 kalır
//    (ayrıntı ve neden hazır UseStatusCodePagesWithReExecute değil: NotFoundPageMiddleware.cs).
// 4) Durum kodunu koruyan yeniden çalıştırma (M-4 429, L-5 410): yeni yol için uç YENİDEN seçilsin
//    diye yönlendirme bundan sonra ve AÇIKÇA çağrılır (örtük UseRouting boru hattının başına eklenirdi).
app.UseMiddleware<HeadRequestMiddleware>();
app.UseMiddleware<NoIndexHeaderMiddleware>();
app.UseMiddleware<NotFoundPageMiddleware>();
app.UseMiddleware<StatusPageReExecuteMiddleware>();
app.UseRouting();

app.UseRateLimiter(); // PR-8 — ForwardedHeaders'tan SONRA (gerçek IP partition'ı)

// PR-19: `UseStaticFiles()` DEĞİL `MapStaticAssets()` — ERP (RentACar.Web) zaten bunu kullanıyor.
// Neden: statik varlıklar .NET 10'da manifest üzerinden (parmak izi + önceden sıkıştırılmış .gz
// varyantları) servis ediliyor. Eski API sıkıştırılmış varyantı çözemiyor ve istek statik dosya
// olmaktan çıkıp Blazor yönlendirmesine düşüyordu → kök-slug catch-all'ı yakalayıp 500 veriyordu.
// CANLIDA GÖRÜLDÜ: site.css 6,9 KB'dan 16 KB'a çıkınca .gz varyantı üretildi ve SİTE CSS'SİZ KALDI.
app.MapStaticAssets();
app.UseAntiforgery();
app.UseMiddleware<TenantHostResolutionMiddleware>();

app.MapHealthChecks("/health/live");

app.MapVehiclePhotoEndpoints(); // PR-4
app.MapBrandEndpoints(); // firma logosu (/marka/logo)
app.MapDomainVerificationEndpoints(); // PR-5: Caddy on_demand_tls ask
app.MapBlogEndpoints(); // PR-6: blog kapak serve
app.MapPublicBookingRequestEndpoints(); // PR-8: talep formu POST
app.MapSeoEndpoints(); // PR-9: robots.txt + sitemap.xml (kanonik host'tan)

app.MapRazorComponents<App>();

app.Run();
