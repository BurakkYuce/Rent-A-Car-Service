using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using RentACar.Application.Customers;
using RentACar.Domain.Entities;
using RentACar.Domain.Enums;
using RentACar.IntegrationTests.Infrastructure;

namespace RentACar.IntegrationTests;

/// <summary>
/// KVKK — the external API's customer endpoints follow the web API's rule: no response carries the national id (only
/// <c>tcKimlikVar</c>), anonymous customers are masked, and a PUT that sends back the read body wipes no hidden field.
/// </summary>
[Collection("postgres")]
public sealed class ApiCustomerPrivacyTests(PostgresFixture fx)
{
    private const string Customers = "/api/v1/customers";
    private const string NationalId = "10000000146"; // valid checksum

    private sealed record Session(Guid Tenant, HttpClient C);

    private async Task<Session> LoginAsync(ApiFactory api, UserRole role = UserRole.Admin)
    {
        var (code, password) = ($"privacy{Guid.NewGuid():N}", Guid.NewGuid().ToString("N"));
        var tenant = await ApiSeed.TenantUserAsync(fx.OwnerConnectionString, code, "umit", password, role);
        return new Session(tenant, await api.LoginClientAsync(code, "umit", password));
    }

    private async Task<Guid> SeedAsync(Guid tenant, CustomerInput input)
    {
        using var host = new TestHost(fx.AppConnectionString);
        using var scope = host.ScopeFor(tenant);
        return await scope.ServiceProvider.GetRequiredService<CustomerService>().CreateAsync(input);
    }

    private async Task<Customer> StoredAsync(Guid tenant, Guid id)
    {
        using var host = new TestHost(fx.AppConnectionString);
        using var scope = host.ScopeFor(tenant);
        return (await scope.ServiceProvider.GetRequiredService<CustomerService>().GetAsync(id))!;
    }

    private static async Task<string> BodyAsync(HttpResponseMessage resp, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var raw = await resp.Content.ReadAsStringAsync();
        Assert.True(resp.StatusCode == expected, $"expected {(int)expected}, got {(int)resp.StatusCode}: {raw}");
        return raw;
    }

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage resp, HttpStatusCode expected = HttpStatusCode.OK)
        => JsonDocument.Parse(await BodyAsync(resp, expected)).RootElement.Clone();

    /// <summary>What an external client does: read the card, change one field, send the body back as is.</summary>
    private static async Task<HttpResponseMessage> RoundTripAsync(HttpClient c, Guid id, Action<JsonObject>? change = null)
    {
        var body = JsonNode.Parse(await BodyAsync(await c.GetAsync($"{Customers}/{id}")))!.AsObject();
        change?.Invoke(body);
        return await c.PutAsJsonAsync($"{Customers}/{id}", body);
    }

    [Fact]
    public async Task National_id_is_never_returned_only_the_exists_flag()
    {
        using var api = new ApiFactory(fx.AppConnectionString);
        var (_, c) = await LoginAsync(api);

        var created = await BodyAsync(await c.PostAsJsonAsync(Customers,
            new { tip = "Bireysel", ad = "Ece", soyad = "Ak", tcKimlik = NationalId }), HttpStatusCode.Created);
        var id = JsonDocument.Parse(created).RootElement.GetProperty("id").GetGuid();
        var card = await BodyAsync(await c.GetAsync($"{Customers}/{id}"));
        var list = await BodyAsync(await c.GetAsync(Customers));
        var updated = await BodyAsync(await RoundTripAsync(c, id));

        foreach (var raw in new[] { created, card, list, updated }) Assert.DoesNotContain(NationalId, raw);
        Assert.True(JsonDocument.Parse(card).RootElement.GetProperty("tcKimlikVar").GetBoolean());

        var without = await JsonAsync(await c.PostAsJsonAsync(Customers, new { tip = "Bireysel", ad = "No id" }), HttpStatusCode.Created);
        Assert.False(without.GetProperty("tcKimlikVar").GetBoolean());
    }

    [Fact]
    public async Task Tax_number_is_hidden_for_individuals_and_returned_for_companies()
    {
        using var api = new ApiFactory(fx.AppConnectionString);
        var (_, c) = await LoginAsync(api);

        // An individual's tax number may be the national id → same as the web card: not returned.
        var person = await JsonAsync(await c.PostAsJsonAsync(Customers, new { tip = "Bireysel", ad = "Individual", vergiNo = "1234567890" }), HttpStatusCode.Created);
        Assert.Equal(JsonValueKind.Null, person.GetProperty("vergiNo").ValueKind);
        Assert.True(person.GetProperty("vergiNoVar").GetBoolean());

        var company = await JsonAsync(await c.PostAsJsonAsync(Customers, new { tip = "Kurumsal", unvan = "ACME", vergiNo = "9876543210" }), HttpStatusCode.Created);
        Assert.Equal("9876543210", company.GetProperty("vergiNo").GetString());
    }

    [Fact]
    public async Task PUT_sending_back_the_read_body_keeps_hidden_fields()
    {
        using var api = new ApiFactory(fx.AppConnectionString);
        var (tenant, c) = await LoginAsync(api);
        var consent = new DateTimeOffset(2026, 3, 5, 0, 0, 0, TimeSpan.Zero);
        var id = await SeedAsync(tenant, new CustomerInput
        {
            Tip = CustomerType.Bireysel, Ad = "Ece", Soyad = "Ak", TcKimlik = NationalId, VergiNo = "1234567890",
            EhliyetNo = "EHL-778899", PasaportNo = "U12345678", CepTel = "05321112233",
            // Fields absent from the external contract: PUT says nothing about them.
            KvkkOnay = true, KvkkOnayTarih = consent, BankaIban = "TR330006100519786457841326", AracVerilmez = true,
            Kisiler = [new CustomerContactInput { AdSoyad = "Contact Person", Telefon = "05550001122" }],
        });

        await JsonAsync(await RoundTripAsync(c, id, b => b["cepTel"] = "05329998877"));

        var s = await StoredAsync(tenant, id);
        Assert.Equal("05329998877", s.CepTel);
        Assert.Equal(NationalId, s.TcKimlik);
        Assert.Equal("1234567890", s.VergiNo);
        Assert.Equal("EHL-778899", s.EhliyetNo);
        Assert.Equal("U12345678", s.PasaportNo);
        Assert.True(s.KvkkOnay);
        Assert.Equal(consent, s.KvkkOnayTarih);
        Assert.Equal("TR330006100519786457841326", s.BankaIban);
        Assert.True(s.AracVerilmez);
        var contact = Assert.Single(s.Kisiler);
        Assert.Equal(("Contact Person", "05550001122"), (contact.AdSoyad, contact.Telefon));

        // A visible field is fully replaced (null = clear); a hidden number is cleared only with "".
        await JsonAsync(await RoundTripAsync(c, id, b => { b["cepTel"] = null; b["tcKimlik"] = ""; }));
        s = await StoredAsync(tenant, id);
        Assert.Null(s.CepTel);
        Assert.Null(s.TcKimlik);
        Assert.Equal("EHL-778899", s.EhliyetNo);
    }

    /// <summary>Guard: a new field on <see cref="CustomerInput"/> must not be silently wiped by the external PUT.</summary>
    [Fact]
    public void PUT_input_carries_every_field_of_the_stored_record()
    {
        var notCopied = typeof(CustomerInput).GetProperties()
            .Where(p => typeof(Customer).GetProperty(p.Name)?.PropertyType != p.PropertyType)
            .Select(p => p.Name).Order();
        // Kisiler has another type and is mapped by hand; an empty Sifre means "unchanged" in the service.
        Assert.Equal(["Kisiler", "Sifre"], notCopied);
    }

    [Theory]
    [InlineData(UserRole.Admin)]
    [InlineData(UserRole.Operator)]
    public async Task Anonymous_customer_is_masked_and_PUT_keeps_anonymity_and_hidden_values(UserRole role)
    {
        using var api = new ApiFactory(fx.AppConnectionString);
        var (tenant, c) = await LoginAsync(api, role);
        var id = await SeedAsync(tenant, new CustomerInput
        {
            Tip = CustomerType.Bireysel, Ad = "Hidden", Soyad = "Person", TcKimlik = NationalId, CepTel = "05321112233",
            Email = "hidden@example.test", Il = "Ankara", Ilce = "Çankaya", Adres = "Atatürk Caddesi 1",
            AnonimAd = true, AnonimTc = true, AnonimTelefon = true, AnonimMail = true, AnonimAdres = true, AnonimBelge = true,
        });

        var card = await BodyAsync(await c.GetAsync($"{Customers}/{id}"));
        var list = await BodyAsync(await c.GetAsync(Customers));
        var updated = await BodyAsync(await RoundTripAsync(c, id, b => b["vadeGun"] = 15));

        Assert.Equal("Anonim müşteri", JsonDocument.Parse(card).RootElement.GetProperty("displayName").GetString());
        foreach (var hidden in new[] { "Hidden", "Person", NationalId, "05321112233", "hidden@example.test", "Ankara", "Çankaya", "Atatürk Caddesi" })
            foreach (var raw in new[] { card, list, updated })
            {
                // Turkish characters may be escaped in the response → search the unescaped text.
                Assert.DoesNotContain(hidden, System.Text.RegularExpressions.Regex.Unescape(raw));
            }

        var s = await StoredAsync(tenant, id);
        Assert.Equal(15, s.VadeGun);
        Assert.Equal(("Hidden", "Person", "05321112233", "hidden@example.test"), (s.Ad, s.Soyad, s.CepTel, s.Email));
        Assert.Equal(("Ankara", "Çankaya", "Atatürk Caddesi 1"), (s.Il, s.Ilce, s.Adres));
        Assert.True(s.AnonimAd && s.AnonimTc && s.AnonimTelefon && s.AnonimMail && s.AnonimAdres && s.AnonimBelge);
    }

    /// <summary>With a mismatched key ring the stored number cannot be decrypted; PUT must not treat it as empty and wipe the cipher.</summary>
    [Fact]
    public async Task PUT_with_an_undecryptable_number_gets_400_and_keeps_the_cipher()
    {
        using var api = new ApiFactory(fx.AppConnectionString);
        var (tenant, c) = await LoginAsync(api);
        var id = await SeedAsync(tenant, new CustomerInput { Tip = CustomerType.Bireysel, Ad = "Cipher", EhliyetNo = "EHL-778899" });
        await using (var broken = await RowLock.BeginAsync(fx.AppConnectionString, tenant,
            """UPDATE "Customers" SET "EhliyetNoEnc" = 'unreadable' WHERE "Id" = @id""", id))
            await broken.CommitAsync();

        await JsonAsync(await RoundTripAsync(c, id), HttpStatusCode.BadRequest);
        Assert.Equal("unreadable", (await StoredAsync(tenant, id)).EhliyetNoEnc);
    }

    [Fact]
    public async Task Changing_customer_type_requires_the_hidden_tax_number_again()
    {
        using var api = new ApiFactory(fx.AppConnectionString);
        var (tenant, c) = await LoginAsync(api);
        var id = await SeedAsync(tenant, new CustomerInput { Tip = CustomerType.Bireysel, Ad = "Individual", VergiNo = "1234567890" });

        var err = await JsonAsync(await RoundTripAsync(c, id, b => { b["tip"] = "Kurumsal"; b["unvan"] = "New Corp"; }), HttpStatusCode.BadRequest);

        Assert.Equal("vergiNo", err.GetProperty("field").GetString());
        Assert.Equal(CustomerType.Bireysel, (await StoredAsync(tenant, id)).Tip);
    }

    /// <summary>PUT merges with the stored record; if someone changes it between read and write (e.g. anonymises it)
    /// the old values are not written back → 409.</summary>
    [Fact]
    public async Task PUT_gets_409_when_the_record_changes_meanwhile_and_the_other_write_stays()
    {
        using var api = new ApiFactory(fx.AppConnectionString);
        var (tenant, c) = await LoginAsync(api);
        var id = await SeedAsync(tenant, new CustomerInput { Tip = CustomerType.Bireysel, Ad = "Race", CepTel = "05321112233" });

        await using var other = await RowLock.BeginAsync(fx.AppConnectionString, tenant,
            """UPDATE "Customers" SET "AnonimAd" = true WHERE "Id" = @id""", id);
        var put = RoundTripAsync(c, id, b => b["cepTel"] = "05329998877");
        await other.WaitForBlockedAsync(put);
        await other.CommitAsync();

        var err = await JsonAsync(await put, HttpStatusCode.Conflict);
        Assert.Equal("conflict", err.GetProperty("error").GetString());
        var s = await StoredAsync(tenant, id);
        Assert.True(s.AnonimAd);
        Assert.Equal("05321112233", s.CepTel);
    }

    [Fact]
    public async Task Reports_do_not_return_name_or_contact_of_an_anonymous_customer()
    {
        using var api = new ApiFactory(fx.AppConnectionString);
        var (tenant, c) = await LoginAsync(api);
        var hidden = await SeedAsync(tenant, new CustomerInput
        {
            Tip = CustomerType.Bireysel, Ad = "Concealed", Soyad = "Debtor", CepTel = "05321112233", Email = "concealed@example.test",
            AnonimAd = true, AnonimTelefon = true, AnonimMail = true,
        });
        var open = await SeedAsync(tenant, new CustomerInput { Tip = CustomerType.Bireysel, Ad = "Visible", Soyad = "Debtor", CepTel = "05324445566" });
        foreach (var customer in new[] { hidden, open })
            await BodyAsync(await c.PostMoneyAsync("/api/v1/finance/cash/pay", new { cariId = customer, tutar = 100m, hesap = "Kasa" }), HttpStatusCode.Created);

        // A profitability row exists only for a vehicle with ledger entries and carries its last rental's customer name.
        var start = TestZaman.Now().AddDays(-1);
        foreach (var customer in new[] { hidden, open })
        {
            var plate = "34" + Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
            var vehicle = await JsonAsync(await c.PostAsJsonAsync("/api/v1/vehicles",
                new { plaka = plate, grup = "B", durum = "Musait", km = 0, yakit = "Benzin" }), HttpStatusCode.Created);
            var rental = await JsonAsync(await c.PostAsJsonAsync("/api/v1/rentals", new
            { musteriId = customer, vehicleId = vehicle.GetProperty("id").GetGuid(), basTar = start, bitTar = start.AddDays(3), gunlukUcret = 100m }),
                HttpStatusCode.Created);
            var invoice = await c.PostAsync($"/api/v1/finance/invoices/from-rental/{rental.GetProperty("id").GetGuid()}", null);
            Assert.True(invoice.IsSuccessStatusCode, await invoice.Content.ReadAsStringAsync());
        }

        foreach (var report in new[] { "cari-bakiye", "aging", "account-ledger?type=Kasa", "karlilik" })
        {
            var raw = System.Text.RegularExpressions.Regex.Unescape(await BodyAsync(await c.GetAsync($"/api/v1/reports/{report}")));
            Assert.Contains("Anonim müşteri", raw);
            Assert.Contains("Visible Debtor", raw);
            foreach (var value in new[] { "Concealed", "05321112233", "concealed@example.test" }) Assert.DoesNotContain(value, raw);
        }
    }
}
