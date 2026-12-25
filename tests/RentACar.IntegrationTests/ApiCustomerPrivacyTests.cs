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
/// KVKK — dış API cari uçları web API'siyle aynı kurala uyar: TC numarası hiçbir yanıtta yok (yalnız
/// <c>tcKimlikVar</c>), anonim cari maskeli, okunan gövdeyi geri gönderen PUT gösterilmeyen hiçbir alanı silmez.
/// </summary>
[Collection("postgres")]
public sealed class ApiCustomerPrivacyTests(PostgresFixture fx)
{
    private const string Customers = "/api/v1/customers";
    private const string NationalId = "10000000146"; // geçerli sağlamalı

    private sealed record Session(Guid Tenant, HttpClient C);

    private async Task<Session> LoginAsync(ApiFactory api, UserRole role = UserRole.Admin)
    {
        var (code, password) = ($"kvkk{Guid.NewGuid():N}", Guid.NewGuid().ToString("N"));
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
        Assert.True(resp.StatusCode == expected, $"beklenen {(int)expected}, gelen {(int)resp.StatusCode}: {raw}");
        return raw;
    }

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage resp, HttpStatusCode expected = HttpStatusCode.OK)
        => JsonDocument.Parse(await BodyAsync(resp, expected)).RootElement.Clone();

    /// <summary>Dış istemcinin yaptığı: kartı oku, bir alanı değiştir, gövdeyi olduğu gibi geri gönder.</summary>
    private static async Task<HttpResponseMessage> RoundTripAsync(HttpClient c, Guid id, Action<JsonObject>? change = null)
    {
        var body = JsonNode.Parse(await BodyAsync(await c.GetAsync($"{Customers}/{id}")))!.AsObject();
        change?.Invoke(body);
        return await c.PutAsJsonAsync($"{Customers}/{id}", body);
    }

    [Fact]
    public async Task Tc_numarasi_hicbir_yanitta_donmez_yalniz_var_bayragi()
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

        var without = await JsonAsync(await c.PostAsJsonAsync(Customers, new { tip = "Bireysel", ad = "Tc'siz" }), HttpStatusCode.Created);
        Assert.False(without.GetProperty("tcKimlikVar").GetBoolean());
    }

    [Fact]
    public async Task Bireysel_vergi_no_ve_tc_bicimli_deger_donmez_kurumsal_vergi_no_doner()
    {
        using var api = new ApiFactory(fx.AppConnectionString);
        var (_, c) = await LoginAsync(api);

        // Şahıs vergi numarası TC olabilir → web kartındaki kural: bireyselde numara dönmez.
        var person = await JsonAsync(await c.PostAsJsonAsync(Customers, new { tip = "Bireysel", ad = "Şahıs", vergiNo = "1234567890" }), HttpStatusCode.Created);
        Assert.Equal(JsonValueKind.Null, person.GetProperty("vergiNo").ValueKind);
        Assert.True(person.GetProperty("vergiNoVar").GetBoolean());

        var company = await JsonAsync(await c.PostAsJsonAsync(Customers, new { tip = "Kurumsal", unvan = "ACME", vergiNo = "9876543210" }), HttpStatusCode.Created);
        Assert.Equal("9876543210", company.GetProperty("vergiNo").GetString());
    }

    [Fact]
    public async Task Okunan_govdeyi_geri_gonderen_PUT_gosterilmeyen_alanlari_silmez()
    {
        using var api = new ApiFactory(fx.AppConnectionString);
        var (tenant, c) = await LoginAsync(api);
        var consent = new DateTimeOffset(2026, 3, 5, 0, 0, 0, TimeSpan.Zero);
        var id = await SeedAsync(tenant, new CustomerInput
        {
            Tip = CustomerType.Bireysel, Ad = "Ece", Soyad = "Ak", TcKimlik = NationalId, VergiNo = "1234567890",
            EhliyetNo = "EHL-778899", PasaportNo = "U12345678", CepTel = "05321112233",
            // Dış sözleşmede hiç yer almayan alanlar: PUT bunlar hakkında bir şey söylemez.
            KvkkOnay = true, KvkkOnayTarih = consent, BankaIban = "TR330006100519786457841326", AracVerilmez = true,
            Kisiler = [new CustomerContactInput { AdSoyad = "Vekil Kişi", Telefon = "05550001122" }],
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
        Assert.Equal(("Vekil Kişi", "05550001122"), (contact.AdSoyad, contact.Telefon));

        // Görünen alan tam değiştirilir (null = boşalt); gizli numara ancak "" ile temizlenir.
        await JsonAsync(await RoundTripAsync(c, id, b => { b["cepTel"] = null; b["tcKimlik"] = ""; }));
        s = await StoredAsync(tenant, id);
        Assert.Null(s.CepTel);
        Assert.Null(s.TcKimlik);
        Assert.Equal("EHL-778899", s.EhliyetNo);
    }

    /// <summary>Çıt: <see cref="CustomerInput"/>'a eklenen yeni alan dış PUT'ta sessizce silinmesin.</summary>
    [Fact]
    public void PUT_girdisi_saklanan_kaydin_tum_alanlarini_tasir()
    {
        var notCopied = typeof(CustomerInput).GetProperties()
            .Where(p => typeof(Customer).GetProperty(p.Name)?.PropertyType != p.PropertyType)
            .Select(p => p.Name).Order();
        // Kisiler ayrı türden elle taşınır; Sifre'nin boşu serviste "değiştirme" demektir.
        Assert.Equal(["Kisiler", "Sifre"], notCopied);
    }

    [Theory]
    [InlineData(UserRole.Admin)]
    [InlineData(UserRole.Operator)]
    public async Task Anonim_cari_maskeli_doner_ve_PUT_anonimligi_ve_gizli_degerleri_korur(UserRole role)
    {
        using var api = new ApiFactory(fx.AppConnectionString);
        var (tenant, c) = await LoginAsync(api, role);
        var id = await SeedAsync(tenant, new CustomerInput
        {
            Tip = CustomerType.Bireysel, Ad = "Gizlenen", Soyad = "Kişi", TcKimlik = NationalId, CepTel = "05321112233",
            Email = "gizli@ornek.test", Il = "Ankara", Ilce = "Çankaya", Adres = "Gizli Sokak 1",
            AnonimAd = true, AnonimTc = true, AnonimTelefon = true, AnonimMail = true, AnonimAdres = true, AnonimBelge = true,
        });

        var card = await BodyAsync(await c.GetAsync($"{Customers}/{id}"));
        var list = await BodyAsync(await c.GetAsync(Customers));
        var updated = await BodyAsync(await RoundTripAsync(c, id, b => b["vadeGun"] = 15));

        Assert.Equal("Anonim müşteri", JsonDocument.Parse(card).RootElement.GetProperty("displayName").GetString());
        foreach (var hidden in new[] { "Gizlenen", "Kişi", NationalId, "05321112233", "gizli@ornek.test", "Ankara", "Çankaya", "Gizli Sokak" })
            foreach (var raw in new[] { card, list, updated })
            {
                // Türkçe karakter yanıtta kaçışlı yazılabilir → çözülmüş metinde aranır.
                Assert.DoesNotContain(hidden, System.Text.RegularExpressions.Regex.Unescape(raw));
            }

        var s = await StoredAsync(tenant, id);
        Assert.Equal(15, s.VadeGun);
        Assert.Equal(("Gizlenen", "Kişi", "05321112233", "gizli@ornek.test"), (s.Ad, s.Soyad, s.CepTel, s.Email));
        Assert.Equal(("Ankara", "Çankaya", "Gizli Sokak 1"), (s.Il, s.Ilce, s.Adres));
        Assert.True(s.AnonimAd && s.AnonimTc && s.AnonimTelefon && s.AnonimMail && s.AnonimAdres && s.AnonimBelge);
    }

    /// <summary>Anahtar halkası uyumsuzsa saklı numara çözülemez; PUT onu "boş" sanıp şifreli değeri silmemeli.</summary>
    [Fact]
    public async Task Cozulemeyen_numara_varken_PUT_400_ve_sifreli_deger_yerinde()
    {
        using var api = new ApiFactory(fx.AppConnectionString);
        var (tenant, c) = await LoginAsync(api);
        var id = await SeedAsync(tenant, new CustomerInput { Tip = CustomerType.Bireysel, Ad = "Cipher", EhliyetNo = "EHL-778899" });
        await using (var broken = await RowLock.BeginAsync(fx.AppConnectionString, tenant,
            """UPDATE "Customers" SET "EhliyetNoEnc" = 'cozulemez' WHERE "Id" = @id""", id))
            await broken.CommitAsync();

        await JsonAsync(await RoundTripAsync(c, id), HttpStatusCode.BadRequest);
        Assert.Equal("cozulemez", (await StoredAsync(tenant, id)).EhliyetNoEnc);
    }

    [Fact]
    public async Task Tur_degisikliginde_gizli_vergi_no_acilmaz_yeniden_istenir()
    {
        using var api = new ApiFactory(fx.AppConnectionString);
        var (tenant, c) = await LoginAsync(api);
        var id = await SeedAsync(tenant, new CustomerInput { Tip = CustomerType.Bireysel, Ad = "Şahıs", VergiNo = "1234567890" });

        var err = await JsonAsync(await RoundTripAsync(c, id, b => { b["tip"] = "Kurumsal"; b["unvan"] = "Yeni A.Ş."; }), HttpStatusCode.BadRequest);

        Assert.Equal("vergiNo", err.GetProperty("field").GetString());
        Assert.Equal(CustomerType.Bireysel, (await StoredAsync(tenant, id)).Tip);
    }

    /// <summary>PUT saklanan kaydı okuyup birleştirir; okuma ile yazma arasında başkası kaydı değiştirirse (ör. anonimleştirme)
    /// eski değerler geri yazılmaz → 409.</summary>
    [Fact]
    public async Task PUT_sirasinda_kayit_degisirse_409_ve_diger_yazim_korunur()
    {
        using var api = new ApiFactory(fx.AppConnectionString);
        var (tenant, c) = await LoginAsync(api);
        var id = await SeedAsync(tenant, new CustomerInput { Tip = CustomerType.Bireysel, Ad = "Yarış", CepTel = "05321112233" });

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
    public async Task Raporlarda_anonim_carinin_adi_ve_iletisimi_donmez()
    {
        using var api = new ApiFactory(fx.AppConnectionString);
        var (tenant, c) = await LoginAsync(api);
        var hidden = await SeedAsync(tenant, new CustomerInput
        {
            Tip = CustomerType.Bireysel, Ad = "Saklanan", Soyad = "Borclu", CepTel = "05321112233", Email = "saklanan@ornek.test",
            AnonimAd = true, AnonimTelefon = true, AnonimMail = true,
        });
        var open = await SeedAsync(tenant, new CustomerInput { Tip = CustomerType.Bireysel, Ad = "Gorunen", Soyad = "Borclu", CepTel = "05324445566" });
        foreach (var customer in new[] { hidden, open })
            await BodyAsync(await c.PostMoneyAsync("/api/v1/finance/cash/pay", new { cariId = customer, tutar = 100m, hesap = "Kasa" }), HttpStatusCode.Created);

        // Kârlılık satırı yalnız defter hareketi olan araç için çıkar ve son kiranın müşteri adını taşır.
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
            Assert.Contains("Gorunen Borclu", raw);
            foreach (var value in new[] { "Saklanan", "05321112233", "saklanan@ornek.test" }) Assert.DoesNotContain(value, raw);
        }
    }
}
