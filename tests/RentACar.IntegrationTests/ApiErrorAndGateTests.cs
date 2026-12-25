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
}
