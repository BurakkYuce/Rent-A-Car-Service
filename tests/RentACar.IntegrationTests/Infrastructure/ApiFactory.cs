using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using RentACar.Domain.Entities;
using RentACar.Domain.Enums;
using RentACar.Infrastructure.Persistence;

namespace RentACar.IntegrationTests.Infrastructure;

/// <summary>
/// RentACar.Api'yi bellek-içi host eder (gerçek HTTP pipeline). Default bağlantı + JWT
/// ayarları test DB'sine yönlendirilir. API JWT'den tenant context çözer → RLS test DB'de
/// gerçekten uygulanır (izolasyon ispatlanabilir).
/// </summary>
public sealed class ApiFactory(string appConnectionString, IDictionary<string, string?>? extraSettings = null)
    : WebApplicationFactory<RentACar.Api.ApiAssemblyMarker>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:Default", appConnectionString);
        builder.UseSetting("Jwt:Key", "test-only-symmetric-key-at-least-32-bytes-long!!");
        builder.UseSetting("Jwt:Issuer", "RentACarApi");
        builder.UseSetting("Jwt:Audience", "RentACarClients");
        builder.UseSetting("Jwt:ExpiresMinutes", "60");
        if (extraSettings is not null)
            foreach (var (key, value) in extraSettings)
                builder.UseSetting(key, value);

        // Api'nin AddSerilog'u statik Log.Logger'ı devralır ve host kapanırken onu KAPATIR (CloseAndFlush). Aynı süreçte
        // koşan Web test host'unun logları da statik logger'dan geçtiği için bir Api testi bittikten sonra Web log
        // dosyası susuyordu (UiIstemciHataTests "Log olayı bulunamadı"). Test host'unda Serilog fabrikası yerine
        // standart LoggerFactory: Serilog logger'ı hiç kurulmaz, statik logger'a dokunulmaz.
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<ILoggerFactory>();
            services.AddSingleton<ILoggerFactory, LoggerFactory>();
        });
    }
}

/// <summary>API testleri için tenant + kullanıcı tohumlama (owner bağlantısı; platform tabloları).</summary>
public static class ApiSeed
{
    public static async Task<Guid> TenantUserAsync(
        string ownerConn, string code, string userName, string password,
        UserRole role = UserRole.Admin, string? branch = null)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(ownerConn).Options;
        await using var db = new AppDbContext(options, NullTenantContext.Instance, NullCurrentUser.Instance);

        var tenant = new Tenant { Code = code, Name = code, IsActive = true };
        db.Tenants.Add(tenant);

        var user = new User
        {
            TenantId = tenant.Id, UserName = userName, DisplayName = userName,
            Rol = role, AtanmisSube = branch, IsActive = true
        };
        user.PasswordHash = new PasswordHasher<User>().HashPassword(user, password);
        db.Users.Add(user);

        await db.SaveChangesAsync();
        return tenant.Id;
    }
}

/// <summary>API testleri için login → Bearer header'lı HttpClient.</summary>
public static class ApiClientExtensions
{
    public static async Task<HttpClient> LoginClientAsync(this ApiFactory api, string company, string user, string password)
    {
        var c = api.CreateClient();
        var resp = await c.PostAsJsonAsync("/api/v1/auth/login", new { firma = company, kullanici = user, sifre = password });
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        var token = doc.RootElement.GetProperty("token").GetString();
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return c;
    }

    /// <summary>POST to a money-writing endpoint: <c>Idempotency-Key</c> is mandatory; without an explicit key every call is a NEW operation.</summary>
    public static Task<HttpResponseMessage> PostMoneyAsync(this HttpClient c, string url, object body, string? key = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", key ?? Guid.NewGuid().ToString());
        return c.SendAsync(request);
    }
}
