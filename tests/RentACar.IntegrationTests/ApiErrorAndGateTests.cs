using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using RentACar.Application.Users;
using RentACar.Domain.Enums;
using RentACar.IntegrationTests.Infrastructure;

namespace RentACar.IntegrationTests;

/// <summary>Dış API: çakışma/mükerrer/eşzamanlı değişiklik → 409, uç kapısı = servis izni, OpenAPI yalnız geliştirmede.</summary>
[Collection("postgres")]
public sealed class ApiErrorAndGateTests(PostgresFixture fx)
{
    private const string OpenApi = "/openapi/v1.json";

    private sealed record Tenant(Guid Id, string Code, string Password);

    private async Task<Tenant> TenantAsync()
    {
        var (code, password) = ($"kapi{Guid.NewGuid():N}", Guid.NewGuid().ToString("N"));
        return new Tenant(await ApiSeed.TenantUserAsync(fx.OwnerConnectionString, code, "umit", password), code, password);
    }

    /// <summary>İstisnalı kullanıcı: rol + tek ek/yasak izin.</summary>
    private async Task<HttpClient> UserAsync(ApiFactory api, Tenant t, UserRole role, string? permission = null, bool give = true)
    {
        var name = $"u{Guid.NewGuid():N}"[..12];
        using (var host = new TestHost(fx.AppConnectionString))
        using (var scope = host.ScopeFor(t.Id))
        {
            var id = await scope.ServiceProvider.GetRequiredService<UserService>().CreateAsync(new UserInput
            { UserName = name, DisplayName = name, Rol = role, Password = t.Password });
            if (permission is not null)
                await scope.ServiceProvider.GetRequiredService<UserPermissionService>().SetAsync(id, permission, give);
        }
        return await api.LoginClientAsync(t.Code, name, t.Password);
    }

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage resp, HttpStatusCode expected)
    {
        var raw = await resp.Content.ReadAsStringAsync();
        Assert.True(resp.StatusCode == expected, $"beklenen {(int)expected}, gelen {(int)resp.StatusCode}: {raw}");
        return JsonDocument.Parse(raw).RootElement.Clone();
    }

    private static async Task<Guid> CreateAsync(HttpClient c, string url, object body)
        => (await JsonAsync(await c.PostAsJsonAsync(url, body), HttpStatusCode.Created)).GetProperty("id").GetGuid();

    private static object Vehicle(string? plate = null) => new
    { plaka = plate ?? "34" + Guid.NewGuid().ToString("N")[..6].ToUpperInvariant(), grup = "B", durum = "Musait", km = 0, yakit = "Benzin" };

    private static async Task<object> BookingAsync(HttpClient c, Guid? vehicleId = null)
    {
        var start = TestZaman.DaysLater(10);
        return new
        {
            musteriId = await CreateAsync(c, "/api/v1/customers", new { tip = "Bireysel", ad = "Kapı" }),
            vehicleId = vehicleId ?? await CreateAsync(c, "/api/v1/vehicles", Vehicle()),
            basTar = start, bitTar = start.AddDays(3), gunlukUcret = 100m,
        };
    }

    // ------------------------------------------------------------------ 409

    [Fact]
    public async Task Ayni_plaka_409_duplicate()
    {
        using var api = new ApiFactory(fx.AppConnectionString);
        var t = await TenantAsync();
        var c = await api.LoginClientAsync(t.Code, "umit", t.Password);
        await CreateAsync(c, "/api/v1/vehicles", Vehicle("34CAK409"));

        var err = await JsonAsync(await c.PostAsJsonAsync("/api/v1/vehicles", Vehicle("34CAK409")), HttpStatusCode.Conflict);
        Assert.Equal("duplicate", err.GetProperty("error").GetString());
    }

    [Fact]
    public async Task Ayni_araca_cakisan_kira_409_conflict()
    {
        using var api = new ApiFactory(fx.AppConnectionString);
        var t = await TenantAsync();
        var c = await api.LoginClientAsync(t.Code, "umit", t.Password);
        var vehicle = await CreateAsync(c, "/api/v1/vehicles", Vehicle());
        await CreateAsync(c, "/api/v1/rentals", await BookingAsync(c, vehicle));

        var err = await JsonAsync(await c.PostAsJsonAsync("/api/v1/rentals", await BookingAsync(c, vehicle)), HttpStatusCode.Conflict);
        Assert.Equal("conflict", err.GetProperty("error").GetString());
    }

    [Fact]
    public async Task Eszamanli_iptal_edilen_rezervasyonu_kiraya_cevirme_409_conflict()
    {
        using var api = new ApiFactory(fx.AppConnectionString);
        var t = await TenantAsync();
        var c = await api.LoginClientAsync(t.Code, "umit", t.Password);
        var reservation = await CreateAsync(c, "/api/v1/reservations", await BookingAsync(c));

        await using var other = await RowLock.BeginAsync(fx.AppConnectionString, t.Id,
            $"""UPDATE "Reservations" SET "Durum" = {(int)ReservationStatus.Iptal} WHERE "Id" = @id""", reservation);
        var convert = c.PostAsync($"/api/v1/reservations/{reservation}/convert", null);
        await other.WaitForBlockedAsync(convert);
        await other.CommitAsync();

        var err = await JsonAsync(await convert, HttpStatusCode.Conflict);
        Assert.Equal("conflict", err.GetProperty("error").GetString());
        Assert.Empty((await c.GetFromJsonAsync<List<JsonElement>>("/api/v1/rentals"))!);
    }

    // ------------------------------------------------------------------ izin kapıları

    /// <summary>Servis bu uçlarda yalnız OperationsDelete ister; eski OperationsWrite kapısı izni taşıyan kullanıcıyı da reddediyordu.</summary>
    [Fact]
    public async Task Silme_ve_iptal_uclari_OperationsDelete_ile_acilir()
    {
        using var api = new ApiFactory(fx.AppConnectionString);
        var t = await TenantAsync();
        var admin = await api.LoginClientAsync(t.Code, "umit", t.Password);
        var c = await UserAsync(api, t, UserRole.Muhasebe, "OperationsDelete"); // OperationsWrite YOK

        var customer = await CreateAsync(admin, "/api/v1/customers", new { tip = "Bireysel", ad = "Silinecek" });
        var vehicle = await CreateAsync(admin, "/api/v1/vehicles", Vehicle());
        var addOn = await CreateAsync(admin, "/api/v1/ek-hizmetler", new { kod = "SIL", ad = "Silinecek", birimUcret = 10m });
        var reservation = await CreateAsync(admin, "/api/v1/reservations", await BookingAsync(admin));
        var rental = await CreateAsync(admin, "/api/v1/rentals", await BookingAsync(admin));

        foreach (var url in new[] { $"/api/v1/customers/{customer}", $"/api/v1/vehicles/{vehicle}", $"/api/v1/ek-hizmetler/{addOn}" })
        {
            var resp = await c.DeleteAsync(url);
            Assert.True(resp.StatusCode == HttpStatusCode.NoContent, $"DELETE {url} → {(int)resp.StatusCode}");
        }
        foreach (var url in new[] { $"/api/v1/reservations/{reservation}/cancel", $"/api/v1/rentals/{rental}/cancel" })
            Assert.Equal("Iptal", (await JsonAsync(await c.PostAsync(url, null), HttpStatusCode.OK)).GetProperty("durum").GetString());
    }

    [Fact]
    public async Task Operator_silme_ve_iptal_uclarinda_403_kayit_yerinde()
    {
        using var api = new ApiFactory(fx.AppConnectionString);
        var t = await TenantAsync();
        var admin = await api.LoginClientAsync(t.Code, "umit", t.Password);
        var c = await UserAsync(api, t, UserRole.Operator);

        var customer = await CreateAsync(admin, "/api/v1/customers", new { tip = "Bireysel", ad = "Kalan" });
        var rental = await CreateAsync(admin, "/api/v1/rentals", await BookingAsync(admin));

        Assert.Equal(HttpStatusCode.Forbidden, (await c.DeleteAsync($"/api/v1/customers/{customer}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.PostAsync($"/api/v1/rentals/{rental}/cancel", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync($"/api/v1/customers/{customer}")).StatusCode);
        Assert.Equal("Kirada", (await admin.GetFromJsonAsync<JsonElement>($"/api/v1/rentals/{rental}")).GetProperty("durum").GetString());
    }

    [Fact]
    public async Task FinanceReverse_yasakli_kullanici_ters_kayit_alamaz_403()
    {
        using var api = new ApiFactory(fx.AppConnectionString);
        var t = await TenantAsync();
        var admin = await api.LoginClientAsync(t.Code, "umit", t.Password);
        var c = await UserAsync(api, t, UserRole.Muhasebe, "FinanceReverse", give: false);
        var customer = await CreateAsync(admin, "/api/v1/customers", new { tip = "Bireysel", ad = "Ters" });
        var cash = (await JsonAsync(await c.PostMoneyAsync("/api/v1/finance/cash/collect",
            new { cariId = customer, tutar = 100m, hesap = "Kasa" }), HttpStatusCode.Created)).GetProperty("id").GetGuid();

        Assert.Equal(HttpStatusCode.Forbidden, (await c.PostAsync($"/api/v1/finance/cash/{cash}/reverse", null)).StatusCode);
        Assert.Equal(-100m, (await c.GetFromJsonAsync<JsonElement>($"/api/v1/finance/customers/{customer}/balance"))
            .GetProperty("bakiye").GetDecimal());
    }

    // ------------------------------------------------------------------ OpenAPI

    [Fact]
    public async Task OpenApi_belgesi_gelistirmede_acik_uretimde_404()
    {
        using (var development = new ApiFactory(fx.AppConnectionString))
            Assert.Equal(HttpStatusCode.OK, (await development.CreateClient().GetAsync(OpenApi)).StatusCode);

        // Geliştirme dışı açılış zorunlulukları (Pii/Jwt/DP anahtarları) çalışma anında üretilir.
        var oldKeys = Environment.GetEnvironmentVariable("RACAR_DP_KEYS");
        try
        {
            Environment.SetEnvironmentVariable("RACAR_DP_KEYS", Directory.CreateTempSubdirectory("racar-dp-openapi").FullName);
            using var production = new ApiFactory(fx.AppConnectionString, new Dictionary<string, string?>
            {
                ["environment"] = "Production",
                ["Pii:HmacKey"] = $"{Guid.NewGuid():N}{Guid.NewGuid():N}",
                ["Jwt:Key"] = $"{Guid.NewGuid():N}{Guid.NewGuid():N}",
            });
            var c = production.CreateClient();
            Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/health/live")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync(OpenApi)).StatusCode);
        }
        finally { Environment.SetEnvironmentVariable("RACAR_DP_KEYS", oldKeys); }
    }
}
