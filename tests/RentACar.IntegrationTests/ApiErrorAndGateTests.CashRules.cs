using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using RentACar.Domain.Enums;
using RentACar.IntegrationTests.Infrastructure;

namespace RentACar.IntegrationTests;

/// <summary>External cash endpoints follow the web's rules: branch scope, customer = rental's customer, amount and text limits.</summary>
public sealed partial class ApiErrorAndGateTests
{
    private const string Cash = "/api/v1/finance/cash";
    private const decimal ColumnLimit = 1_000_000_000_000_000m; // numeric(19,4): 15 integer digits

    private sealed record Rental(Guid Id, Guid CustomerId);

    private static async Task<Rental> RentalAsync(HttpClient c, string? office = null)
    {
        var customer = await CreateAsync(c, "/api/v1/customers", new { tip = "Bireysel", ad = "Renter" });
        var vehicle = await CreateAsync(c, "/api/v1/vehicles", Vehicle());
        var start = TestZaman.DaysLater(10);
        return new Rental(await CreateAsync(c, "/api/v1/rentals", new
        { musteriId = customer, vehicleId = vehicle, basTar = start, bitTar = start.AddDays(3), gunlukUcret = 100m, cikisOfisi = office }), customer);
    }

    private static async Task<decimal> BalanceAsync(HttpClient c, Guid customerId)
        => (await c.GetFromJsonAsync<JsonElement>($"/api/v1/finance/customers/{customerId}/balance")).GetProperty("bakiye").GetDecimal();

    private static object Entry(Rental r, decimal amount = 100m, Guid? customerId = null)
        => new { cariId = customerId ?? r.CustomerId, rentalId = r.Id, tutar = amount, hesap = "Kasa" };

    private static async Task<Guid> PostedAsync(HttpClient c, string operation, object body)
        => (await JsonAsync(await c.PostMoneyAsync($"{Cash}/{operation}", body), HttpStatusCode.Created)).GetProperty("id").GetGuid();

    private Task<HttpClient> BranchCashierAsync(ApiFactory api, Tenant t)
        => UserAsync(api, t, UserRole.Operator, ["FinanceWrite", "FinanceReverse"], branch: "Merkez");

    [Fact]
    public async Task Branch_user_cannot_post_or_invoice_on_another_branchs_rental()
    {
        using var api = new ApiFactory(fx.AppConnectionString);
        var t = await TenantAsync();
        var admin = await api.LoginClientAsync(t.Code, "umit", t.Password);
        var (own, other) = (await RentalAsync(admin, "Merkez"), await RentalAsync(admin, "Ankara"));
        var c = await BranchCashierAsync(api, t);

        foreach (var operation in new[] { "collect", "pay" })
        {
            var err = await JsonAsync(await c.PostMoneyAsync($"{Cash}/{operation}", Entry(other)), HttpStatusCode.Forbidden);
            Assert.Equal("forbidden", err.GetProperty("error").GetString());
        }
        await JsonAsync(await c.PostAsync($"/api/v1/finance/invoices/from-rental/{other.Id}", null), HttpStatusCode.Forbidden);
        Assert.Equal(0m, await BalanceAsync(admin, other.CustomerId));

        await PostedAsync(c, "collect", Entry(own));
        Assert.Equal(-100m, await BalanceAsync(admin, own.CustomerId));
        await JsonAsync(await c.PostAsync($"/api/v1/finance/invoices/from-rental/{own.Id}", null), HttpStatusCode.Created);
    }

    [Fact]
    public async Task Branch_user_can_reverse_only_cash_of_own_branchs_rental()
    {
        using var api = new ApiFactory(fx.AppConnectionString);
        var t = await TenantAsync();
        var admin = await api.LoginClientAsync(t.Code, "umit", t.Password);
        var (own, other) = (await RentalAsync(admin, "Merkez"), await RentalAsync(admin, "Ankara"));
        var ownCash = await PostedAsync(admin, "collect", Entry(own));
        var otherCash = await PostedAsync(admin, "collect", Entry(other));
        var firmCash = await PostedAsync(admin, "collect", new { cariId = other.CustomerId, tutar = 40m, hesap = "Kasa" }); // no rental → firm-wide
        var c = await BranchCashierAsync(api, t);

        foreach (var id in new[] { otherCash, firmCash })
            await JsonAsync(await c.PostAsync($"{Cash}/{id}/reverse", null), HttpStatusCode.Forbidden);
        Assert.Equal(-140m, await BalanceAsync(admin, other.CustomerId));

        await JsonAsync(await c.PostAsync($"{Cash}/{ownCash}/reverse", null), HttpStatusCode.Created);
        Assert.Equal(0m, await BalanceAsync(admin, own.CustomerId));
    }

    [Theory]
    [InlineData("collect")]
    [InlineData("pay")]
    public async Task Rental_cash_must_belong_to_the_rentals_customer(string operation)
    {
        using var api = new ApiFactory(fx.AppConnectionString);
        var t = await TenantAsync();
        var c = await api.LoginClientAsync(t.Code, "umit", t.Password);
        var rental = await RentalAsync(c);
        var stranger = await CreateAsync(c, "/api/v1/customers", new { tip = "Bireysel", ad = "Stranger" });

        var err = await JsonAsync(await c.PostMoneyAsync($"{Cash}/{operation}", Entry(rental, customerId: stranger)), HttpStatusCode.BadRequest);

        Assert.Equal("cariId", err.GetProperty("field").GetString());
        Assert.Equal(0m, await BalanceAsync(c, stranger));
        Assert.Equal(0m, (await c.GetFromJsonAsync<JsonElement>($"/api/v1/rentals/{rental.Id}")).GetProperty("tahsilat").GetDecimal());
    }

    [Fact]
    public async Task Cancelled_rental_takes_no_collection_but_can_be_refunded()
    {
        using var api = new ApiFactory(fx.AppConnectionString);
        var t = await TenantAsync();
        var c = await api.LoginClientAsync(t.Code, "umit", t.Password);
        var rental = await RentalAsync(c);
        await JsonAsync(await c.PostAsync($"/api/v1/rentals/{rental.Id}/cancel", null), HttpStatusCode.OK);

        var err = await JsonAsync(await c.PostMoneyAsync($"{Cash}/collect", Entry(rental)), HttpStatusCode.BadRequest);
        Assert.Equal("rentalId", err.GetProperty("field").GetString());
        Assert.Equal(0m, await BalanceAsync(c, rental.CustomerId));

        await PostedAsync(c, "pay", Entry(rental, 30m));
        Assert.Equal(30m, await BalanceAsync(c, rental.CustomerId));
    }

    [Theory]
    [InlineData("collect")]
    [InlineData("pay")]
    [InlineData("transfer")]
    public async Task Cash_amounts_and_texts_outside_the_columns_get_400_with_field(string operation)
    {
        using var api = new ApiFactory(fx.AppConnectionString);
        var t = await TenantAsync();
        var c = await api.LoginClientAsync(t.Code, "umit", t.Password);
        var customer = await CreateAsync(c, "/api/v1/customers", new { tip = "Bireysel", ad = "Limits" });

        object Body(decimal amount, string currency = "TRY", decimal? rate = null, string? note = null) => new
        { cariId = customer, hesap = "Kasa", kaynak = "Kasa", hedef = "Banka", tutar = amount, doviz = currency, kur = rate, aciklama = note };

        foreach (var (body, field) in new[]
                 {
                     (Body(ColumnLimit), "tutar"),
                     (Body(decimal.MaxValue), "tutar"),
                     (Body(0.00001m), "tutar"),                      // would round to a zero-amount entry
                     (Body(1m, "USD", 10_000_000_000_000m), "kur"),  // numeric(19,6): 13 integer digits
                     (Body(1_000_000_000m, "USD", 1_000_000m), "tutar"), // base = 10^15
                     (Body(1m, note: new string('x', 513)), "aciklama"),
                 })
        {
            var err = await JsonAsync(await c.PostMoneyAsync($"{Cash}/{operation}", body), HttpStatusCode.BadRequest);
            Assert.Equal(("validation", field), (err.GetProperty("error").GetString(), err.GetProperty("field").GetString()));
        }
        Assert.Empty((await c.GetFromJsonAsync<List<JsonElement>>("/api/v1/reports/account-ledger?type=Kasa"))!);
    }
}
