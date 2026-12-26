using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using RentACar.Application.Users;
using RentACar.Domain.Enums;
using RentACar.IntegrationTests.Infrastructure;

namespace RentACar.IntegrationTests;

/// <summary>External API: conflict/duplicate/concurrent change → 409, endpoint gate = service permission, OpenAPI only in Development.</summary>
[Collection("postgres")]
public sealed partial class ApiErrorAndGateTests(PostgresFixture fx)
{
    private const string OpenApi = "/openapi/v1.json";

    private sealed record Tenant(Guid Id, string Code, string Password);

    private async Task<Tenant> TenantAsync()
    {
        var (code, password) = ($"gate{Guid.NewGuid():N}", Guid.NewGuid().ToString("N"));
        return new Tenant(await ApiSeed.TenantUserAsync(fx.OwnerConnectionString, code, "umit", password), code, password);
    }

    /// <summary>User with exceptions: role + granted or denied permissions, optionally tied to a branch.</summary>
    private async Task<HttpClient> UserAsync(ApiFactory api, Tenant t, UserRole role,
        string[]? permissions = null, bool give = true, string? branch = null)
    {
        var name = $"u{Guid.NewGuid():N}"[..12];
        using (var host = new TestHost(fx.AppConnectionString))
        using (var scope = host.ScopeFor(t.Id))
        {
            var id = await scope.ServiceProvider.GetRequiredService<UserService>().CreateAsync(new UserInput
            { UserName = name, DisplayName = name, Rol = role, Password = t.Password, AtanmisSube = branch });
            foreach (var permission in permissions ?? [])
                await scope.ServiceProvider.GetRequiredService<UserPermissionService>().SetAsync(id, permission, give);
        }
        return await api.LoginClientAsync(t.Code, name, t.Password);
    }

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage resp, HttpStatusCode expected)
    {
        var raw = await resp.Content.ReadAsStringAsync();
        Assert.True(resp.StatusCode == expected, $"expected {(int)expected}, got {(int)resp.StatusCode}: {raw}");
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
            musteriId = await CreateAsync(c, "/api/v1/customers", new { tip = "Bireysel", ad = "Gate" }),
            vehicleId = vehicleId ?? await CreateAsync(c, "/api/v1/vehicles", Vehicle()),
            basTar = start, bitTar = start.AddDays(3), gunlukUcret = 100m,
        };
    }

    // ------------------------------------------------------------------ 409

    [Fact]
    public async Task Duplicate_plate_gets_409_duplicate()
    {
        using var api = new ApiFactory(fx.AppConnectionString);
        var t = await TenantAsync();
        var c = await api.LoginClientAsync(t.Code, "umit", t.Password);
        await CreateAsync(c, "/api/v1/vehicles", Vehicle("34DUP409"));

        var err = await JsonAsync(await c.PostAsJsonAsync("/api/v1/vehicles", Vehicle("34DUP409")), HttpStatusCode.Conflict);
        Assert.Equal("duplicate", err.GetProperty("error").GetString());
    }

    [Fact]
    public async Task Overlapping_rental_of_same_vehicle_gets_409_conflict()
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
    public async Task Converting_a_concurrently_cancelled_reservation_gets_409_conflict()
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

    // ------------------------------------------------------------------ permission gates

    /// <summary>The service requires only OperationsDelete here; the old OperationsWrite gate also rejected users who hold it.</summary>
    [Fact]
    public async Task Delete_and_cancel_endpoints_open_with_OperationsDelete()
    {
        using var api = new ApiFactory(fx.AppConnectionString);
        var t = await TenantAsync();
        var admin = await api.LoginClientAsync(t.Code, "umit", t.Password);
        var c = await UserAsync(api, t, UserRole.Muhasebe, ["OperationsDelete"]); // has no OperationsWrite

        var customer = await CreateAsync(admin, "/api/v1/customers", new { tip = "Bireysel", ad = "To delete" });
        var vehicle = await CreateAsync(admin, "/api/v1/vehicles", Vehicle());
        var addOn = await CreateAsync(admin, "/api/v1/ek-hizmetler", new { kod = "DEL", ad = "To delete", birimUcret = 10m });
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
    public async Task Operator_gets_403_on_delete_and_cancel_and_record_stays()
    {
        using var api = new ApiFactory(fx.AppConnectionString);
        var t = await TenantAsync();
        var admin = await api.LoginClientAsync(t.Code, "umit", t.Password);
        var c = await UserAsync(api, t, UserRole.Operator);

        var customer = await CreateAsync(admin, "/api/v1/customers", new { tip = "Bireysel", ad = "Stays" });
        var rental = await CreateAsync(admin, "/api/v1/rentals", await BookingAsync(admin));

        Assert.Equal(HttpStatusCode.Forbidden, (await c.DeleteAsync($"/api/v1/customers/{customer}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.PostAsync($"/api/v1/rentals/{rental}/cancel", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync($"/api/v1/customers/{customer}")).StatusCode);
        Assert.Equal("Kirada", (await admin.GetFromJsonAsync<JsonElement>($"/api/v1/rentals/{rental}")).GetProperty("durum").GetString());
    }

    [Fact]
    public async Task User_denied_FinanceReverse_gets_403_on_reversal()
    {
        using var api = new ApiFactory(fx.AppConnectionString);
        var t = await TenantAsync();
        var admin = await api.LoginClientAsync(t.Code, "umit", t.Password);
        var c = await UserAsync(api, t, UserRole.Muhasebe, ["FinanceReverse"], give: false);
        var customer = await CreateAsync(admin, "/api/v1/customers", new { tip = "Bireysel", ad = "Reversal" });
        var cash = (await JsonAsync(await c.PostMoneyAsync("/api/v1/finance/cash/collect",
            new { cariId = customer, tutar = 100m, hesap = "Kasa" }), HttpStatusCode.Created)).GetProperty("id").GetGuid();

        Assert.Equal(HttpStatusCode.Forbidden, (await c.PostAsync($"/api/v1/finance/cash/{cash}/reverse", null)).StatusCode);
        Assert.Equal(-100m, (await c.GetFromJsonAsync<JsonElement>($"/api/v1/finance/customers/{customer}/balance"))
            .GetProperty("bakiye").GetDecimal());
    }

    /// <summary>Same as the web: reading customers takes one of the operations, finance or report permissions.</summary>
    [Fact]
    public async Task Customer_reads_need_operations_finance_or_report_permission()
    {
        using var api = new ApiFactory(fx.AppConnectionString);
        var t = await TenantAsync();
        var admin = await api.LoginClientAsync(t.Code, "umit", t.Password);
        var customer = await CreateAsync(admin, "/api/v1/customers", new { tip = "Bireysel", ad = "Read" });

        var none = await UserAsync(api, t, UserRole.Operator, ["OperationsWrite"], give: false);
        var accountant = await UserAsync(api, t, UserRole.Muhasebe);
        foreach (var url in new[] { "/api/v1/customers", $"/api/v1/customers/{customer}" })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await none.GetAsync(url)).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await accountant.GetAsync(url)).StatusCode);
        }
    }

    /// <summary>Every report of the external API is firm-wide on the web too: closed to a user tied to a branch.</summary>
    [Fact]
    public async Task Firm_wide_reports_are_closed_to_a_branch_user()
    {
        using var api = new ApiFactory(fx.AppConnectionString);
        var t = await TenantAsync();
        var scoped = await UserAsync(api, t, UserRole.Operator, ["ViewReports"], branch: "Merkez");
        var unscoped = await UserAsync(api, t, UserRole.Operator, ["ViewReports"]);

        foreach (var report in new[]
                 { "kasa-banka", "account-ledger", "kasa-banka/hesaplar", "gelir-gider", "cari-bakiye", "aging", "filo", "servis-maliyet", "karlilik" })
        {
            var err = await JsonAsync(await scoped.GetAsync($"/api/v1/reports/{report}"), HttpStatusCode.Forbidden);
            Assert.Equal("forbidden", err.GetProperty("error").GetString());
            Assert.Equal(HttpStatusCode.OK, (await unscoped.GetAsync($"/api/v1/reports/{report}")).StatusCode);
        }
    }

    // ------------------------------------------------------------------ OpenAPI

    [Fact]
    public async Task OpenApi_document_is_served_in_development_and_404_in_production()
    {
        using (var development = new ApiFactory(fx.AppConnectionString))
            Assert.Equal(HttpStatusCode.OK, (await development.CreateClient().GetAsync(OpenApi)).StatusCode);

        // Keys required to boot outside Development (Pii/Jwt/DP) are generated at runtime.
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
