using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using RentACar.Domain.Common;
using RentACar.Domain.Entities;

namespace RentACar.Infrastructure.Persistence;

/// <summary>
/// Uygulama DbContext'i. Kısa-ömürlü kullanılır (Blazor circuit'i boyunca scoped DEĞİL;
/// <see cref="Microsoft.EntityFrameworkCore.IDbContextFactory{TContext}"/> ile her işlemde
/// yeni context). Constructor, tenant'ı bir kez yakalar (context ömrü kısa olduğundan
/// tenant sabittir) → global query filter bu sabit değere göre çalışır.
/// </summary>
/// <remarks>
/// YENİ TABLO eklerken: config'i BU DOSYAYA DEĞİL, Configurations/ altına
/// IEntityTypeConfiguration sınıfı olarak ekle; HasQueryFilter YAZMA —
/// OnModelCreating'deki merkezi döngü tüm ITenantOwned entity'lere tenant
/// filtresini otomatik uygular (tek tek unutulamaz).
/// </remarks>
public sealed class AppDbContext : DbContext
{
    private readonly ICurrentUser _currentUser;

    public AppDbContext(
        DbContextOptions<AppDbContext> options,
        ITenantContext tenantContext,
        ICurrentUser currentUser)
        : base(options)
    {
        _currentUser = currentUser;
        // Kısa-ömürlü context: tenant'ı oluştururken yakala (query filter + RLS bunu kullanır).
        TenantId = tenantContext.TenantId ?? Guid.Empty;
    }

    /// <summary>Bu context örneğinin tenant'ı. Query filter ve RLS GUC'u buna dayanır.</summary>
    public Guid TenantId { get; }

    public Guid? CurrentUserId => _currentUser.UserId;
    public string? CurrentUserName => _currentUser.UserName;

    // Platform tabloları (RLS yok)
    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<User> Users => Set<User>();
    public DbSet<KullaniciIzinIstisna> KullaniciIzinIstisnalari => Set<KullaniciIzinIstisna>(); // kullanıcı-bazlı izin istisnası (platform deseni, Users gibi)
    public DbSet<TenantDomain> TenantDomains => Set<TenantDomain>(); // PR-0: public site host→tenant (platform, RLS yok)
    // PR-B: platformdan tenant'lara dağıtılan hazır PDF'ler. RLS YOK → izolasyon uygulama
    // katmanında (PlatformBelgeRepository.Gorunur); ModelGuardTests platform listesini pinliyor.
    public DbSet<PlatformBelge> PlatformBelgeler => Set<PlatformBelge>();
    public DbSet<PlatformBelgeHedef> PlatformBelgeHedefler => Set<PlatformBelgeHedef>();
    // PR-C: paylaşım linki PLATFORM tablosu (anonim token çözümü RLS'siz olmak ZORUNDA).
    public DbSet<PaylasimLink> PaylasimLinkler => Set<PaylasimLink>();

    // Tenant-owned tablolar (EF filter + Postgres RLS)
    public DbSet<Branch> Branches => Set<Branch>();
    public DbSet<Bildirim> Bildirimler => Set<Bildirim>();
    public DbSet<RateCard> RateCards => Set<RateCard>();
    public DbSet<Location> Locations => Set<Location>();
    public DbSet<EkHizmetTanim> EkHizmetTanimlari => Set<EkHizmetTanim>();
    public DbSet<FuelKind> FuelKinds => Set<FuelKind>();
    public DbSet<TransmissionType> TransmissionTypes => Set<TransmissionType>();
    public DbSet<VehicleColor> VehicleColors => Set<VehicleColor>();
    public DbSet<CustomerGroup> CustomerGroups => Set<CustomerGroup>();
    public DbSet<InsuranceCompany> InsuranceCompanies => Set<InsuranceCompany>();
    public DbSet<Bank> Banks => Set<Bank>();
    public DbSet<Department> Departments => Set<Department>();
    public DbSet<PaymentType> PaymentTypes => Set<PaymentType>();
    public DbSet<Country> Countries => Set<Country>();
    public DbSet<Accessory> Accessories => Set<Accessory>();
    public DbSet<CancelReason> CancelReasons => Set<CancelReason>();
    public DbSet<ReservationSource> ReservationSources => Set<ReservationSource>();
    public DbSet<VehicleSegment> VehicleSegments => Set<VehicleSegment>();
    public DbSet<VehicleType> VehicleTypes => Set<VehicleType>();
    public DbSet<VehicleOwner> VehicleOwners => Set<VehicleOwner>();
    public DbSet<ExpenseCategory> ExpenseCategories => Set<ExpenseCategory>();
    public DbSet<FinancialAccount> FinancialAccounts => Set<FinancialAccount>();
    public DbSet<CustomCode> CustomCodes => Set<CustomCode>();
    public DbSet<Brand> Brands => Set<Brand>();
    public DbSet<Currency> Currencies => Set<Currency>();
    public DbSet<KurKaydi> KurKayitlari => Set<KurKaydi>();   // TCMB günlük kur (paylaşımlı/platform)
    public DbSet<SabitKur> SabitKurlar => Set<SabitKur>();    // tenant kur sabitleme (tenant-owned/RLS)
    public DbSet<PenaltyType> CezaTurleri => Set<PenaltyType>();
    public DbSet<KdvRate> KdvOranlari => Set<KdvRate>();
    public DbSet<VehicleGroup> VehicleGroups => Set<VehicleGroup>();
    public DbSet<RateMatrix> RateMatrices => Set<RateMatrix>();
    public DbSet<CoverageProduct> CoverageProducts => Set<CoverageProduct>();
    public DbSet<RentalRule> RentalRules => Set<RentalRule>();
    public DbSet<BrokerYasak> BrokerYasaklar => Set<BrokerYasak>();
    public DbSet<Vehicle> Vehicles => Set<Vehicle>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<CustomerContact> CariYetkiliKisiler => Set<CustomerContact>(); // PR-E — kurumsal yetkili kişiler
    public DbSet<Reservation> Reservations => Set<Reservation>();
    public DbSet<Quotation> Quotations => Set<Quotation>();
    public DbSet<RentalContract> Rentals => Set<RentalContract>();
    public DbSet<SozlesmePdf> SozlesmePdfler => Set<SozlesmePdf>();   // PR-C anlık görüntü (tenant-owned + RLS)
    public DbSet<SayfaIcerik> SayfaIcerikler => Set<SayfaIcerik>();   // PR-16 halka açık içerik sayfası
    public DbSet<SssKaydi> SssKayitlari => Set<SssKaydi>();           // PR-16 sık sorulan sorular
    /// <summary>Home page sections of the company's website (one row per tenant and kind).</summary>
    public DbSet<SiteSection> SiteSections => Set<SiteSection>();
    public DbSet<SiteDesignDraft> SiteDesignDrafts => Set<SiteDesignDraft>();
    public DbSet<TalepNotu> TalepNotlari => Set<TalepNotu>();         // PR-17 talep takip geçmişi
    public DbSet<RentalAddOn> RentalAddOns => Set<RentalAddOn>();
    public DbSet<TenantSequence> TenantSequences => Set<TenantSequence>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<AccountLedgerEntry> AccountLedgerEntries => Set<AccountLedgerEntry>();
    public DbSet<CashTransaction> CashTransactions => Set<CashTransaction>();
    public DbSet<DepozitoIrat> DepozitoIratlar => Set<DepozitoIrat>(); // FAZ 1.2
    public DbSet<Invoice> Invoices => Set<Invoice>();
    /// <summary>Faturaların e-belge (e-Fatura/e-Arşiv) gönderim kaydı — fatura başına tek satır.</summary>
    public DbSet<EDocument> EDocuments => Set<EDocument>();
    public DbSet<GelenEFatura> GelenEFaturalar => Set<GelenEFatura>();
    public DbSet<InvoiceLine> InvoiceLines => Set<InvoiceLine>();
    public DbSet<Expense> Expenses => Set<Expense>();
    /// <summary>FAZ-64 — gider kısmi ödeme takibi (append-only; DEFTERE YAZMAZ).</summary>
    public DbSet<GiderOdeme> GiderOdemeleri => Set<GiderOdeme>();

    /// <summary>FAZ-29 — kapatma tahsisleri (hangi tahsilat hangi borç kalemini kapattı).</summary>
    public DbSet<KapatmaTahsis> KapatmaTahsisleri => Set<KapatmaTahsis>();
    public DbSet<InsurancePolicy> InsurancePolicies => Set<InsurancePolicy>();
    /// <summary>FAZ-15 — poliçe zeyilleri (BİLGİ/GEÇMİŞ; deftere yazmaz).</summary>
    public DbSet<InsurancePolicyZeyil> InsurancePolicyZeyilleri => Set<InsurancePolicyZeyil>();
    public DbSet<MtvRecord> MtvRecords => Set<MtvRecord>();
    public DbSet<InspectionRecord> InspectionRecords => Set<InspectionRecord>();
    public DbSet<MtvOdeme> MtvOdemeleri => Set<MtvOdeme>();                 // FAZ-14 kısmi ödeme
    public DbSet<MuayeneOdeme> MuayeneOdemeleri => Set<MuayeneOdeme>();     // FAZ-14 kısmi ödeme
    public DbSet<Penalty> Penalties => Set<Penalty>();
    public DbSet<PenaltySatir> PenaltySatirlari => Set<PenaltySatir>();     // FAZ-60 ceza kalemi
    public DbSet<PenaltyOdeme> PenaltyOdemeleri => Set<PenaltyOdeme>();     // FAZ-60 kalem ödemesi
    public DbSet<VehicleSale> VehicleSales => Set<VehicleSale>();
    public DbSet<FiloKiralama> FiloKiralamalar => Set<FiloKiralama>(); // roadmap L1
    public DbSet<AracSiparis> AracSiparisleri => Set<AracSiparis>(); // roadmap L3
    public DbSet<AracKredi> AracKredileri => Set<AracKredi>(); // roadmap L4
    public DbSet<Baf> Baflar => Set<Baf>(); // roadmap L5
    public DbSet<HesapKodu> HesapKodlari => Set<HesapKodu>(); // roadmap N1
    public DbSet<ServisTanim> ServisTanimlari => Set<ServisTanim>(); // roadmap N1
    public DbSet<DropTanim> DropTanimlari => Set<DropTanim>(); // roadmap N2
    public DbSet<DamageFile> DamageFiles => Set<DamageFile>();
    public DbSet<ServiceRecord> ServiceRecords => Set<ServiceRecord>();
    public DbSet<ServiceLine> ServiceLines => Set<ServiceLine>();
    public DbSet<TenantSettings> TenantSettings => Set<TenantSettings>();
    public DbSet<WhatsAppGonderim> WhatsAppGonderimler => Set<WhatsAppGonderim>();
    /// <summary>Müşteriye giden mesaj şablonları (tür + kanal başına tek).</summary>
    public DbSet<MesajSablon> MesajSablonlari => Set<MesajSablon>();
    /// <summary>Müşteriye giden mesajların kalıcı gönderim kaydı (idempotency + "gitti mi").</summary>
    public DbSet<GidenMesaj> GidenMesajlar => Set<GidenMesaj>();
    /// <summary>KABİS bildirim kuyruğu — kira × tür başına tek satır (PII taşımaz).</summary>
    public DbSet<KabisNotification> KabisBildirimleri => Set<KabisNotification>();
    public DbSet<Personel> Personeller => Set<Personel>();
    public DbSet<PersonelVardiya> PersonelVardiyalari => Set<PersonelVardiya>();   // FAZ-45 — vardiya/çalışma grafiği
    public DbSet<HukukDosya> HukukDosyalari => Set<HukukDosya>();
    public DbSet<Anket> Anketler => Set<Anket>();
    public DbSet<AnketCevap> AnketCevaplari => Set<AnketCevap>();   // FAZ-42
    public DbSet<Sikayet> Sikayetler => Set<Sikayet>();
    public DbSet<AssistansTalep> AssistansTalepleri => Set<AssistansTalep>();   // FAZ-44 — yol yardım
    public DbSet<FiloPlanHedefi> FiloPlanHedefleri => Set<FiloPlanHedefi>();   // FAZ-19 — kapasite planı
    public DbSet<MusteriTaksit> MusteriTaksitleri => Set<MusteriTaksit>();     // FAZ-66 — müşteri taksit takibi
    public DbSet<RezSart> RezSartlar => Set<RezSart>();   // FAZ-25 — müşteri özel talebi (operasyonel not)
    public DbSet<JobCalismaLog> JobCalismaLoglari => Set<JobCalismaLog>();   // FAZ-26 — otomatik servis koşu günlüğü
    public DbSet<CariVirmanBilgi> CariVirmanBilgileri => Set<CariVirmanBilgi>();   // FAZ-59 — virman künyesi (para taşımaz)
    public DbSet<KasaVirmanBilgi> KasaVirmanBilgileri => Set<KasaVirmanBilgi>();   // FAZ-50 — kasa/banka virman künyesi (para taşımaz)
    public DbSet<TarifeGrubu> TarifeGruplari => Set<TarifeGrubu>();   // FAZ-72 — tarife/fiyat grubu master
    public DbSet<MaliyetTeklifi> MaliyetTeklifleri => Set<MaliyetTeklifi>();   // FAZ-74 — kayıtlı maliyet teklifi (deftere yazmaz)
    public DbSet<SubeUcretsizHizmet> SubeUcretsizHizmetler => Set<SubeUcretsizHizmet>();   // FAZ-23
    public DbSet<DonemKilidi> DonemKilitleri => Set<DonemKilidi>();
    public DbSet<ScreenPermission> EkranYetkileri => Set<ScreenPermission>();
    public DbSet<YetkiGrup> YetkiGruplari => Set<YetkiGrup>(); // PR-D — ekran-izni şablonu
    public DbSet<VehicleKmLog> KmLoglari => Set<VehicleKmLog>(); // FAZ 2.5 — km zaman serisi
    public DbSet<VehiclePhoto> VehiclePhotos => Set<VehiclePhoto>(); // PR-3 — halka açık site araç galerisi
    public DbSet<WebIlan> WebIlanlar => Set<WebIlan>();              // PR-13 — halka açık site ilanları
    public DbSet<WebIlanOzellik> WebIlanOzellikler => Set<WebIlanOzellik>();
    public DbSet<BlogPost> BlogYazilari => Set<BlogPost>(); // PR-6 — halka açık site blog
    public DbSet<PublicBookingRequest> SiteTalepleri => Set<PublicBookingRequest>(); // PR-8 — site rezervasyon talebi
    public DbSet<DolulukFiyatKural> DolulukFiyatKurallari => Set<DolulukFiyatKural>(); // FAZ 3.A7
    public DbSet<FaturaDonemi> FaturaDonemleri => Set<FaturaDonemi>(); // FAZ 4.2-B1
    public DbSet<DisHizmetAlimi> DisHizmetAlimlari => Set<DisHizmetAlimi>(); // FAZ 4.3
    public DbSet<HgsCrossing> HgsGecisleri => Set<HgsCrossing>(); // HGS dosyadan içe aktarım (yansıtılınca değişmez)
    public DbSet<BelgeSablon> BelgeSablonlari => Set<BelgeSablon>(); // marka-özel PDF metin şablonları
    // Firmanın KENDİ yüklediği PDF'ler. PlatformBelgeler ile karıştırma: o platform→tenant dağıtımı
    // (RLS yok), bu tenant'ın kendi dosyası (ITenantOwned + RLS).
    public DbSet<FirmaDokuman> FirmaDokumanlari => Set<FirmaDokuman>();
    /// <summary>Yeni arayüzün kişisel tablo düzenleri (kullanıcı × tablo, F3.5).</summary>
    public DbSet<TabloDuzeni> TabloDuzenleri => Set<TabloDuzeni>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);

        // Tüm entity config'leri Configurations/ altındaki IEntityTypeConfiguration
        // sınıflarından uygulanır (alan-gruplu dosyalar; bu dosyada inline config YOK).
        b.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);

        // Tüm ITenantOwned entity'lere tenant filtresi MERKEZİ uygulanır (tek tek unutulamaz).
        // Expression.Constant(this) → EF context-instance'ı tanır ve sorgu başına geçerli tenant'ı parametreler
        // (inline x => x.TenantId == TenantId ile birebir aynı mekanizma).
        // NOT: Bu döngü ApplyConfigurationsFromAssembly'den SONRA çalışmalı (entity type'lar kayıtlı olmalı).
        foreach (var et in b.Model.GetEntityTypes())
        {
            if (!typeof(ITenantOwned).IsAssignableFrom(et.ClrType) || et.BaseType is not null) continue;
            var p = Expression.Parameter(et.ClrType, "x");
            var body = Expression.Equal(
                Expression.Property(p, nameof(ITenantOwned.TenantId)),
                Expression.Property(Expression.Constant(this), nameof(TenantId)));
            b.Entity(et.ClrType).HasQueryFilter(Expression.Lambda(body, p));
        }
    }
}
