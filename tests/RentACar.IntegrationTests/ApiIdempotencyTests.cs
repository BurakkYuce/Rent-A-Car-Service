using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using RentACar.IntegrationTests.Infrastructure;

namespace RentACar.IntegrationTests;

/// <summary>
/// Dış API'nin (<c>/api/v1/finance</c>) para yazan uçlarında çift gönderim koruması: <c>Idempotency-Key</c> zorunlu,
/// tekrar gönderim ikinci kez YAZMAZ. Beklenen bakiyeler elle: tahsilat 100 → −100, ödeme 100 → +100, virman 50 → Banka 50.
/// </summary>
[Collection("postgres")]
public sealed class ApiIdempotencyTests(PostgresFixture fx)
{
    private const string Finance = "/api/v1/finance";

    private async Task<HttpClient> LoginAsync(ApiFactory api)
    {
        var (code, password) = ($"idem{Guid.NewGuid():N}", Guid.NewGuid().ToString("N"));
        await ApiSeed.TenantUserAsync(fx.OwnerConnectionString, code, "umit", password);
        return await api.LoginClientAsync(code, "umit", password);
    }

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage resp, HttpStatusCode expected)
    {
        var raw = await resp.Content.ReadAsStringAsync();
        Assert.True(resp.StatusCode == expected, $"beklenen {(int)expected}, gelen {(int)resp.StatusCode}: {raw}");
        return JsonDocument.Parse(raw).RootElement.Clone();
    }

    private static async Task<Guid> CustomerAsync(HttpClient c)
        => (await JsonAsync(await c.PostAsJsonAsync("/api/v1/customers", new { tip = "Bireysel", ad = "Tekrar" }), HttpStatusCode.Created))
            .GetProperty("id").GetGuid();

    private static async Task<decimal> BalanceAsync(HttpClient c, Guid customerId)
        => (await c.GetFromJsonAsync<JsonElement>($"{Finance}/customers/{customerId}/balance")).GetProperty("bakiye").GetDecimal();

    private static async Task<decimal> BankAsync(HttpClient c)
        => (await c.GetFromJsonAsync<JsonElement>("/api/v1/reports/kasa-banka")).GetProperty("bankaBakiye").GetDecimal();

    private static object Cash(Guid customerId, decimal amount) => new { cariId = customerId, tutar = amount, hesap = "Kasa" };

    private static object Transfer(decimal amount) => new { kaynak = "Kasa", hedef = "Banka", tutar = amount };

    [Theory]
    [InlineData("collect")]
    [InlineData("pay")]
    public async Task Basliksiz_tahsilat_ve_odeme_400_alir_ve_yazmaz(string operation)
    {
        using var api = new ApiFactory(fx.AppConnectionString);
        var c = await LoginAsync(api);
        var customer = await CustomerAsync(c);

        var err = await JsonAsync(await c.PostAsJsonAsync($"{Finance}/cash/{operation}", Cash(customer, 100m)), HttpStatusCode.BadRequest);

        Assert.Equal("validation", err.GetProperty("error").GetString());
        Assert.Equal("Idempotency-Key", err.GetProperty("field").GetString());
        Assert.Equal(0m, await BalanceAsync(c, customer));
    }

    [Fact]
    public async Task Basliksiz_virman_400_alir_ve_yazmaz()
    {
        using var api = new ApiFactory(fx.AppConnectionString);
        var c = await LoginAsync(api);

        var err = await JsonAsync(await c.PostAsJsonAsync($"{Finance}/cash/transfer", Transfer(50m)), HttpStatusCode.BadRequest);

        Assert.Equal("Idempotency-Key", err.GetProperty("field").GetString());
        Assert.Equal(0m, await BankAsync(c));
    }

    [Fact]
    public async Task Bicimsiz_anahtar_400_alir()
    {
        using var api = new ApiFactory(fx.AppConnectionString);
        var c = await LoginAsync(api);
        var customer = await CustomerAsync(c);

        // Kural web ile aynı: 16–128 karakter, görünür ASCII.
        var err = await JsonAsync(await c.PostMoneyAsync($"{Finance}/cash/collect", Cash(customer, 100m), key: "kisa"), HttpStatusCode.BadRequest);

        Assert.Equal("Idempotency-Key", err.GetProperty("field").GetString());
        Assert.Equal(0m, await BalanceAsync(c, customer));
    }

    [Theory]
    [InlineData("collect", -100)]
    [InlineData("pay", 100)]
    public async Task Ayni_anahtarla_tekrar_ikinci_kez_yazmaz_yeni_anahtar_yazar(string operation, decimal once)
    {
        using var api = new ApiFactory(fx.AppConnectionString);
        var c = await LoginAsync(api);
        var customer = await CustomerAsync(c);
        var (url, key) = ($"{Finance}/cash/{operation}", Guid.NewGuid().ToString());

        await JsonAsync(await c.PostMoneyAsync(url, Cash(customer, 100m), key), HttpStatusCode.Created);
        var err = await JsonAsync(await c.PostMoneyAsync(url, Cash(customer, 100m), key), HttpStatusCode.Conflict);

        Assert.Equal("duplicate_submission", err.GetProperty("error").GetString());
        Assert.Equal(once, await BalanceAsync(c, customer));

        // Aynı anahtar başka tutarla da yazmaz; yeni anahtar bilinçli ikinci işlemdir.
        await JsonAsync(await c.PostMoneyAsync(url, Cash(customer, 30m), key), HttpStatusCode.Conflict);
        Assert.Equal(once, await BalanceAsync(c, customer));
        await JsonAsync(await c.PostMoneyAsync(url, Cash(customer, 100m)), HttpStatusCode.Created);
        Assert.Equal(2 * once, await BalanceAsync(c, customer));
    }

    [Fact]
    public async Task Virman_tekrari_ayni_icerikte_sessiz_farkli_icerikte_409()
    {
        using var api = new ApiFactory(fx.AppConnectionString);
        var c = await LoginAsync(api);
        var (url, key) = ($"{Finance}/cash/transfer", Guid.NewGuid().ToString());

        await JsonAsync(await c.PostMoneyAsync(url, Transfer(50m), key), HttpStatusCode.OK);
        await JsonAsync(await c.PostMoneyAsync(url, Transfer(50m), key), HttpStatusCode.OK);
        Assert.Equal(50m, await BankAsync(c));

        var err = await JsonAsync(await c.PostMoneyAsync(url, Transfer(70m), key), HttpStatusCode.Conflict);
        Assert.Equal("duplicate_submission", err.GetProperty("error").GetString());
        Assert.Equal(50m, await BankAsync(c));
    }
}
