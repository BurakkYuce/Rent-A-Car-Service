using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using RentACar.IntegrationTests.Infrastructure;

namespace RentACar.IntegrationTests;

/// <summary>
/// Duplicate-submission protection of the external API's money-writing endpoints (<c>/api/v1/finance</c>):
/// <c>Idempotency-Key</c> is mandatory and a resend does NOT write twice. Expected balances are set by hand:
/// collect 100 → −100, pay 100 → +100, transfer 50 → bank 50.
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
        Assert.True(resp.StatusCode == expected, $"expected {(int)expected}, got {(int)resp.StatusCode}: {raw}");
        return JsonDocument.Parse(raw).RootElement.Clone();
    }

    private static async Task<Guid> CustomerAsync(HttpClient c)
        => (await JsonAsync(await c.PostAsJsonAsync("/api/v1/customers", new { tip = "Bireysel", ad = "Repeat" }), HttpStatusCode.Created))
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
    public async Task Collect_and_pay_without_header_get_400_and_write_nothing(string operation)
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
    public async Task Transfer_without_header_gets_400_and_writes_nothing()
    {
        using var api = new ApiFactory(fx.AppConnectionString);
        var c = await LoginAsync(api);

        var err = await JsonAsync(await c.PostAsJsonAsync($"{Finance}/cash/transfer", Transfer(50m)), HttpStatusCode.BadRequest);

        Assert.Equal("Idempotency-Key", err.GetProperty("field").GetString());
        Assert.Equal(0m, await BankAsync(c));
    }

    [Fact]
    public async Task Malformed_key_gets_400()
    {
        using var api = new ApiFactory(fx.AppConnectionString);
        var c = await LoginAsync(api);
        var customer = await CustomerAsync(c);

        // Same rule as the web: 16–128 characters, visible ASCII.
        var err = await JsonAsync(await c.PostMoneyAsync($"{Finance}/cash/collect", Cash(customer, 100m), key: "short"), HttpStatusCode.BadRequest);

        Assert.Equal("Idempotency-Key", err.GetProperty("field").GetString());
        Assert.Equal(0m, await BalanceAsync(c, customer));
    }

    [Theory]
    [InlineData("collect", -100)]
    [InlineData("pay", 100)]
    public async Task Repeating_a_key_does_not_write_twice_but_a_new_key_writes(string operation, decimal once)
    {
        using var api = new ApiFactory(fx.AppConnectionString);
        var c = await LoginAsync(api);
        var customer = await CustomerAsync(c);
        var (url, key) = ($"{Finance}/cash/{operation}", Guid.NewGuid().ToString());

        await JsonAsync(await c.PostMoneyAsync(url, Cash(customer, 100m), key), HttpStatusCode.Created);
        var err = await JsonAsync(await c.PostMoneyAsync(url, Cash(customer, 100m), key), HttpStatusCode.Conflict);

        Assert.Equal("duplicate_submission", err.GetProperty("error").GetString());
        Assert.Equal(once, await BalanceAsync(c, customer));

        // The same key does not write another amount either; a new key is a deliberate second operation.
        await JsonAsync(await c.PostMoneyAsync(url, Cash(customer, 30m), key), HttpStatusCode.Conflict);
        Assert.Equal(once, await BalanceAsync(c, customer));
        await JsonAsync(await c.PostMoneyAsync(url, Cash(customer, 100m)), HttpStatusCode.Created);
        Assert.Equal(2 * once, await BalanceAsync(c, customer));
    }

    [Fact]
    public async Task Repeated_transfer_is_silent_for_same_content_and_409_for_different()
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
