using Microsoft.Extensions.DependencyInjection;
using RentACar.Application.Integrations;

namespace RentACar.Infrastructure.Integrations;

// v1 STUB adapter'lar: gerçek entegrasyon (e-Fatura/POS/KABIS/HGS/SMS/WhatsApp/Calendar)
// bu port'ların arkasına kademeli olarak gelir.
//
// KURAL (dürüst stub): yapılandırma YOKKEN bir stub ASLA "başarılı" dönmez. Sahte başarı, çağıranın
// "gitti" sanıp kalıcı kayda (fatura ETTN'i, bildirim izi, provizyon kaydı) yanlış yazmasına yol
// açar — e-Fatura stub'ında bu bilinçli olarak zaten böyleydi (M2), aynı kural SMS/POS/KABİS'e de
// uygulandı. Boş liste dönenler (HGS, e-Fatura gelen kutusu) zaten dürüsttür: "veri yok" ≠ "başarı".
public sealed class StubSmsService : ISmsService
{
    // Sahte başarı YOK: SMS sağlayıcısı yapılandırılmadıysa mesaj GİTMEZ, çağıran bunu görmelidir.
    public Task<bool> SendAsync(string phone, string message, string? sender = null, CancellationToken ct = default)
        => Task.FromResult(false);
}

/// <summary>SMTP yapılandırılmadığında devreye giren gönderici — sessizce başarı dönmez.</summary>
public sealed class NoopEmailSender : IEmailSender
{
    public Task<EpostaSonuc> SendAsync(SmtpAyar setting, EpostaMesaj message, CancellationToken ct = default)
        => Task.FromResult(new EpostaSonuc(false, "E-posta göndericisi yapılandırılmadı."));
}

public sealed class StubWhatsAppService : IWhatsAppService
{
    // Never report fake success: with true, the daily summary was recorded as sent without being sent.
    public Task<bool> SendTemplateAsync(
        string phone, string templateName, IReadOnlyDictionary<string, string> parameters, CancellationToken ct = default)
        => Task.FromResult(false);
}

public sealed class StubGoogleCalendarService : IGoogleCalendarService
{
    public Task<string?> CreateEventAsync(CalendarEvent ev, CancellationToken ct = default)
        => Task.FromResult<string?>(null);
}

public sealed class StubEInvoiceService : IEInvoiceService
{
    // Stub GERÇEKTEN GÖNDERMEZ → Success=false (adversarial M2): aksi halde InvoiceService faturayı sahte ETTN ile
    // "e-Fatura gönderildi" (EFaturaGonderildi=true) işaretliyordu — immutable kayıtta yasal/denetim açısından
    // yanıltıcı. Gerçek adapter takılınca Success=true döner → o zaman işaretlenir. Fatura yine kesilir/postlanır.
    public Task<EInvoiceResult> SendAsync(EInvoiceRequest request, CancellationToken ct = default)
        => Task.FromResult(new EInvoiceResult(false, Ettn: null, Error: "e-Fatura entegrasyonu yapılandırılmadı (stub)"));

    // Stub gelen kutusu BOŞ döner (GİB kimliği yapılandırılmadı). Gerçek adapter takılınca gerçek liste gelir;
    // GelenEFaturaService bunları ETTN'e göre upsert eder → kimlik-flip yeterli, çağrı yolu hazır.
    public Task<IReadOnlyList<EInvoiceInboxItem>> FetchInboxAsync(
        DateTimeOffset from, DateTimeOffset to, CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<EInvoiceInboxItem>>([]);
}

public sealed class StubPosService : IPosService
{
    // Sahte işlem referansı ÜRETMEZ: o referans provizyon/tahsilat kaydına yazılsa, hiçbir kart
    // bloke edilmemişken sistemde geçerli bir işlem varmış gibi görünürdü. Para yolunda sahte
    // başarı, e-Fatura'daki sahte ETTN ile aynı sınıf hatadır.
    private const string NotConfigured = "Ödeme sağlayıcısı yapılandırılmadı (stub).";

    public Task<PosBaslatSonuc> StartAsync(PosOdemeIstegi request, CancellationToken ct = default)
        => Task.FromResult(new PosBaslatSonuc(false, null, null, NotConfigured));

    public Task<PosDurumSonuc> ResultAsync(string token, CancellationToken ct = default)
        => Task.FromResult(new PosDurumSonuc(false, null, null, null, null, null, null, NotConfigured));

    public Task<PosResult> CloseAsync(string paymentId, decimal amount, string ip, CancellationToken ct = default) => None();
    public Task<PosResult> CancelAsync(string paymentId, string ip, CancellationToken ct = default) => None();
    public Task<PosResult> RefundAsync(string transactionId, decimal amount, string ip, CancellationToken ct = default) => None();

    private static Task<PosResult> None()
        => Task.FromResult(new PosResult(false, TxRef: null, Error: NotConfigured));
}

public sealed class StubKabisService : IKabisService
{
    // KABİS bildirimi YASAL yükümlülük (1774 sayılı Kanun ek md. 3). Yapılandırma yokken "bildirildi" demek,
    // bildirilmemiş kiralamayı bildirilmiş göstermek olur — teslimden önce bildirmemenin idari para cezası
    // (ek md. 3/4) gizlenir. Ayrıntı: docs/entegrasyon/kabis.md.
    public Task<bool> NotifyAsync(KabisBildirim notification, CancellationToken ct = default) => Task.FromResult(false);

    // Yeni akış: sahte dış referans ÜRETİLMEZ; "bağlı değil" döner → kuyruk kaydı Bekliyor kalır, deneme hakkı yanmaz.
    public const string NotConfigured = "KABİS bağlantısı yapılandırılmadı (bağlı değil).";

    private static readonly KabisSonuc None = new(KabisSonucTuru.BagliDegil, DisReferans: null, Hata: NotConfigured);

    public Task<KabisSonuc> NotifyRentalAsync(KabisKimlik credentials, KabisKiralamaBildirimi notice, CancellationToken ct = default)
        => Task.FromResult(None);

    public Task<KabisSonuc> NotifyReturnAsync(KabisKimlik credentials, KabisIadeBildirimi notice, CancellationToken ct = default)
        => Task.FromResult(None);

    public Task<KabisSonuc> CancelAsync(KabisKimlik credentials, string reference, string? externalReference, string reason,
        CancellationToken ct = default)
        => Task.FromResult(None);

    public Task<KabisSorguSonucu> QueryAsync(KabisKimlik credentials, string reference, CancellationToken ct = default)
        => Task.FromResult(new KabisSorguSonucu(KabisSonucTuru.BagliDegil, KayitVar: false, Durum: null, Hata: NotConfigured));
}

public sealed class StubHgsService : IHgsService
{
    public Task<IReadOnlyList<TollCrossing>> GetCrossingsAsync(
        string plate, DateTimeOffset from, DateTimeOffset to, CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<TollCrossing>>([]);
}

public static class IntegrationStubs
{
    /// <summary>v1 stub adapter'larını kaydeder. Gerçek impl'ler kademeli olarak değiştirilir.</summary>
    public static IServiceCollection AddIntegrationStubs(this IServiceCollection services)
    {
        services.AddSingleton<ISmsService, StubSmsService>();
        services.AddSingleton<IEmailSender, NoopEmailSender>();
        services.AddSingleton<IWhatsAppService, StubWhatsAppService>();
        services.AddSingleton<IGoogleCalendarService, StubGoogleCalendarService>();
        services.AddSingleton<IEInvoiceService, StubEInvoiceService>();
        services.AddSingleton<IPosService, StubPosService>();
        services.AddSingleton<IKabisService, StubKabisService>();
        services.AddSingleton<IHgsService, StubHgsService>();
        return services;
    }
}
