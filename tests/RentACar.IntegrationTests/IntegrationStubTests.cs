using Microsoft.Extensions.DependencyInjection;
using RentACar.Application.Integrations;
using RentACar.Infrastructure.Integrations;

namespace RentACar.IntegrationTests;

/// <summary>
/// v1 entegrasyon stub'ları kayıtlı + çağrılabilir (DB gerektirmez).
///
/// <para><b>DÜRÜST STUB KURALI (kalıcı kilit):</b> yapılandırma yokken hiçbir stub "başarılı"
/// dönmez. Sahte başarı, çağıranın kalıcı kayda yanlış yazmasına yol açar — e-Fatura'da sahte
/// ETTN (M2), POS'ta var olmayan işlem referansı, KABİS'te yapılmamış yasal bildirim, SMS'te
/// gitmemiş müşteri mesajı. Bu testler o kuralı her port için ayrı ayrı sabitler; bir stub
/// yeniden "true" dönmeye başlarsa suite kırmızıya döner.</para>
/// </summary>
public sealed class IntegrationStubTests
{
    private static ServiceProvider Build()
        => new ServiceCollection().AddIntegrationStubs().BuildServiceProvider();

    [Fact]
    public void All_ports_resolve()
    {
        using var sp = Build();
        Assert.NotNull(sp.GetService<ISmsService>());
        Assert.NotNull(sp.GetService<IEmailSender>());
        Assert.NotNull(sp.GetService<IWhatsAppService>());
        Assert.NotNull(sp.GetService<IGoogleCalendarService>());
        Assert.NotNull(sp.GetService<IEInvoiceService>());
        Assert.NotNull(sp.GetService<IPosService>());
        Assert.NotNull(sp.GetService<IKabisService>());
        Assert.NotNull(sp.GetService<IHgsService>());
    }

    [Fact]
    public async Task Einvoice_stub_gondermez_ettn_yok()
    {
        // Adversarial M2: stub GERÇEKTEN göndermez → Success=false, ETTN yok (fatura sahte "gönderildi"
        // işaretlenmesin). Gerçek adapter takılınca Success=true döner.
        using var sp = Build();
        var result = await sp.GetRequiredService<IEInvoiceService>()
            .SendAsync(new EInvoiceRequest("1234567890", "ACME", 100m, 20m, "TRY"));
        Assert.False(result.Success);
        Assert.Null(result.Ettn);
    }

    [Fact]
    public async Task Pos_stub_sahte_islem_referansi_uretmez()
    {
        // Yapılandırma yokken hiçbir kart bloke EDİLMEZ ve hiçbir ödeme sayfası açılmaz. Eskiden
        // "STUBTX-…" referansıyla true dönüyordu; o referans provizyon kaydına yazılsaydı sistemde
        // geçerli bir işlem varmış gibi görünürdü.
        using var sp = Build();
        var pos = sp.GetRequiredService<IPosService>();

        var start = await pos.StartAsync(new PosOdemeIstegi(
            500m, "TRY", "RZ-1", "https://ornek/donus",
            new PosAlici("M1", "Ahmet", "Yılmaz", "a@b.c", "+905000000000", "11111111110",
                "Adres", "İstanbul", "Turkey", "1.2.3.4"),
            "Depozito", Provizyon: true));
        Assert.False(start.Ok);
        Assert.Null(start.Token);
        Assert.Null(start.OdemeSayfasiUrl);
        Assert.False(string.IsNullOrWhiteSpace(start.Hata));

        var status = await pos.ResultAsync("herhangi-token");
        Assert.False(status.Ok);
        Assert.Null(status.OdemeId);

        foreach (var result in new[]
        {
            await pos.CloseAsync("1", 10m, "1.2.3.4"),
            await pos.CancelAsync("1", "1.2.3.4"),
            await pos.RefundAsync("1", 10m, "1.2.3.4"),
        })
        {
            Assert.False(result.Success);
            Assert.Null(result.TxRef);
        }
    }

    [Fact]
    public async Task Sms_stub_gondermez()
    {
        // Gitmeyen müşteri mesajı "gitti" sayılmamalı — çağıran bunu bildirim kaydına yazacak.
        using var sp = Build();
        Assert.False(await sp.GetRequiredService<ISmsService>().SendAsync("+905321112233", "deneme"));
    }

    [Fact]
    public async Task WhatsApp_stub_does_not_report_success()
    {
        // With true, the daily summary would be recorded as sent without being sent and never retried that day.
        using var sp = Build();
        Assert.False(await sp.GetRequiredService<IWhatsAppService>()
            .SendTemplateAsync("+905321112233", "gunluk_ozet", new Dictionary<string, string>()));
    }

    [Fact]
    public async Task Calendar_stub_returns_no_fake_event_id()
    {
        using var sp = Build();
        Assert.Null(await sp.GetRequiredService<IGoogleCalendarService>()
            .CreateEventAsync(new CalendarEvent("deneme", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddHours(1), null)));
    }

    [Fact]
    public async Task Kabis_stub_bildirim_yapmaz()
    {
        // KABİS yasal yükümlülük: bildirilmemiş kiralamayı "bildirildi" göstermek cezayı gizler.
        using var sp = Build();
        var ok = await sp.GetRequiredService<IKabisService>().NotifyAsync(
            new KabisBildirim("RZ-000001", "34ABC123", "11111111110",
                DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(3)));
        Assert.False(ok);
    }

    [Fact]
    public async Task Kabis_stub_yeni_yontemlerde_bagli_degil_doner_dis_referans_uretmez()
    {
        // Yeni port (kiralama/iade/iptal/sorgu): hiçbiri başarı ya da sahte dış referans döndürmez. "Bağlı değil"
        // sınıfı kuyruğa deneme hakkı yakmadan Bekliyor kalmasını söyler.
        using var sp = Build();
        var kabis = sp.GetRequiredService<IKabisService>();
        var credentials = new KabisKimlik(RentACar.Domain.Enums.KabisAuthority.Emniyet, "firma", Guid.NewGuid().ToString("N"));
        var person = new KabisKisi("Ali", "Kaya", "11111111110", null, null, null, null, null, null, null, null);
        foreach (var r in new[]
        {
            await kabis.NotifyRentalAsync(credentials, new KabisKiralamaBildirimi("RZ-1", "34ABC123", null, person, null,
                false, null, null, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(1), null, null)),
            await kabis.NotifyReturnAsync(credentials, new KabisIadeBildirimi("RZ-1", null, "34ABC123", DateTimeOffset.UtcNow, null, 100)),
            await kabis.CancelAsync(credentials, "RZ-1", null, "iptal"),
        })
        {
            Assert.False(r.Basarili);
            Assert.Equal(KabisSonucTuru.BagliDegil, r.Tur);
            Assert.Null(r.DisReferans);
            Assert.False(string.IsNullOrWhiteSpace(r.Hata));
        }
        var q = await kabis.QueryAsync(credentials, "RZ-1");
        Assert.Equal(KabisSonucTuru.BagliDegil, q.Tur);
        Assert.False(q.KayitVar);
        // Kimlik/şifre kayıt yazdırımında görünmez.
        Assert.DoesNotContain(credentials.Sifre, credentials.ToString());
        Assert.DoesNotContain("11111111110", person.ToString());
    }

    [Fact]
    public async Task Eposta_noop_gonderici_hata_dondurur()
    {
        using var sp = Build();
        var result = await sp.GetRequiredService<IEmailSender>().SendAsync(
            new SmtpAyar("mail.ornek.com", 587, true, null, null, "a@ornek.com", null),
            new EpostaMesaj("b@ornek.com", "konu", "<p>gövde</p>"));
        Assert.False(result.Ok);
        Assert.False(string.IsNullOrWhiteSpace(result.Hata));
    }

    [Fact]
    public async Task Hgs_stub_bos_liste_dondurur()
    {
        // Boş liste DÜRÜSTTÜR: "veri yok" ≠ "başarı". Yansıtma mantığı no-op çalışır, yanlış kayıt yazmaz.
        using var sp = Build();
        var passages = await sp.GetRequiredService<IHgsService>().GetCrossingsAsync(
            "34ABC123", DateTimeOffset.UtcNow.AddDays(-7), DateTimeOffset.UtcNow);
        Assert.Empty(passages);
    }
}
