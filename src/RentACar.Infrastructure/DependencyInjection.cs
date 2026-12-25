using System.IO;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RentACar.Application.Auditing;
using RentACar.Application.Availability;
using RentACar.Application.Bookings;
using RentACar.Application.Branches;
using RentACar.Application.CancelReasons;
using RentACar.Application.Brands;
using RentACar.Application.Currencies;
using RentACar.Application.Customers;
using RentACar.Application.DamageFiles;
using RentACar.Application.Details;
using RentACar.Application.AddOnDefinitions;
using RentACar.Application.Expenses;
using RentACar.Application.KdvRates;
using RentACar.Application.Finance;
using RentACar.Application.Fleet;
using RentACar.Application.Locations;
using RentACar.Application.Penalties;
using RentACar.Application.PenaltyTypes;
using RentACar.Application.Pricing;
using RentACar.Application.Regulation;
using RentACar.Application.Reporting;
using RentACar.Application.ReservationSources;
using RentACar.Application.CoverageProducts;
using RentACar.Application.RateMatrices;
using RentACar.Application.RentalRules;
using RentACar.Application.ServiceRecords;
using RentACar.Application.Users;
using RentACar.Application.VehicleGroups;
using RentACar.Application.VehicleSales;
using RentACar.Application.Vehicles;
using RentACar.Domain.Entities;
using RentACar.Infrastructure.Identity;
using RentACar.Infrastructure.Integrations;
using RentACar.Infrastructure.Persistence;
using RentACar.Infrastructure.Persistence.Interceptors;
using RentACar.Infrastructure.Persistence.Repositories;

namespace RentACar.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Infrastructure servislerini kaydeder. ITenantContext ve ICurrentUser impl'leri
    /// ÇAĞIRAN (Web/Tests) tarafından scoped kaydedilmelidir.
    /// </summary>
    /// <param name="appConnectionString">Runtime (racar_app — kısıtlı, RLS uygulanan) bağlantısı.</param>
    /// <param name="piiHmacKey">PII blind-index HMAC anahtarı (Pii:HmacKey). null → dev anahtarı
    /// (üretim guard'ı Web/Api Program.cs'te).</param>
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services, string appConnectionString, string? piiHmacKey = null)
    {
        // Interceptor'lar: bağlantı-tenant (scoped, ITenantContext okur) + şube-FK çözücü + audit (singleton).
        services.AddScoped<TenantConnectionInterceptor>();
        services.AddSingleton<BranchFkInterceptor>();
        services.AddSingleton<OfficeBranchInterceptor>(); // FAZ 5-C4
        services.AddSingleton<AuditSaveChangesInterceptor>();
        services.AddSingleton<LedgerAmountGuardInterceptor>(); // F8.1a M1: defter baz tutarı son savunma

        // Şifreleme (roadmap D1): hassas tenant kimliklerini at-rest şifrele. Key-ring KALICI
        // (PersistKeysToFileSystem + SetApplicationName) → restart/redeploy sonrası aynı anahtarla çözülür.
        // Yol çözümü KeyRingPath'te (test edilebilir): fallback ARTIK bin/ altında DEĞİL — build çıktısına
        // yazmak `dotnet clean`/redeploy'da key-ring'i siliyor ve *Enc PII kalıcı çözülemez hale geliyordu.
        var keysDir = RentACar.Infrastructure.Security.KeyRingPath.Resolve();
        Directory.CreateDirectory(keysDir);
        services.AddDataProtection()
            .PersistKeysToFileSystem(new DirectoryInfo(keysDir))
            .SetApplicationName("RentACar");
        services.AddSingleton<RentACar.Application.Common.ISecretProtector,
            RentACar.Infrastructure.Security.DataProtectionSecretProtector>();

        // PII blind-index (KVKK/F2): şifreli PII üzerinde benzersizlik/tam-eşleşme araması için
        // deterministik HMAC anahtarı.
        services.AddSingleton<RentACar.Application.Common.IPiiHasher>(
            new RentACar.Infrastructure.Security.HmacPiiHasher(piiHmacKey));

        // DbContextOptions scope başına kurulur; interceptor'lar oradan eklenir.
        services.AddScoped(sp =>
        {
            var builder = new DbContextOptionsBuilder<AppDbContext>();
            builder.UseNpgsql(appConnectionString);
            builder.AddInterceptors(
                sp.GetRequiredService<TenantConnectionInterceptor>(),
                sp.GetRequiredService<BranchFkInterceptor>(), // audit'ten ÖNCE: çözülen SubeFk denetime yansısın
                sp.GetRequiredService<OfficeBranchInterceptor>(), // FAZ 5-C4: ofis→şube FK
                sp.GetRequiredService<LedgerAmountGuardInterceptor>(), // F8.1a M1: |tutar × kur| < 10^15
                sp.GetRequiredService<AuditSaveChangesInterceptor>());
            return builder.Options;
        });

        // Açık scoped factory (tenant/user'ı oluşturulan context'e taşır).
        services.AddScoped<IDbContextFactory<AppDbContext>, ScopedAppDbContextFactory>();

        services.AddScoped<IVehicleRepository, VehicleRepository>();
        services.AddScoped<RentACar.Application.Vehicles.IVehiclePhotoRepository,
            Persistence.Repositories.VehiclePhotoRepository>(); // PR-3
        services.AddScoped<RentACar.Application.Fleet.IPublicBrandingRepository,
            Persistence.Repositories.PublicBrandingRepository>(); // PR-4
        services.AddScoped<RentACar.Application.Blog.IBlogRepository,
            Persistence.Repositories.BlogRepository>(); // PR-6
        services.AddScoped<RentACar.Application.PublicSite.IPublicBookingRequestRepository,
            Persistence.Repositories.PublicBookingRequestRepository>(); // PR-8
        services.AddScoped<ICustomerRepository, CustomerRepository>();
        services.AddScoped<IBranchRepository, BranchRepository>();
        services.AddScoped<RentACar.Application.Notifications.INotificationRepository, NotificationRepository>();
        services.AddMemoryCache(); // master/referans cache (Web zaten çağırıyor; idempotent)
        services.AddScoped<RentACar.Application.Common.ITenantCache, RentACar.Infrastructure.Caching.TenantCache>();
        services.AddScoped<ICurrencyRepository, CurrencyRepository>();
        services.AddScoped<RentACar.Application.ExchangeRates.IExchangeRateRepository, ExchangeRateRepository>();
        services.AddScoped<RentACar.Application.ExchangeRates.IPinnedRateRepository, FixedExchangeRateRepository>();
        services.AddScoped<IRateCardRepository, RateCardRepository>();
        services.AddScoped<ILocationRepository, LocationRepository>();
        services.AddScoped<IAddOnDefinitionRepository, AddOnDefinitionRepository>();
        services.AddScoped<RentACar.Application.FuelKinds.IFuelKindRepository, FuelKindRepository>();
        services.AddScoped<RentACar.Application.TransmissionTypes.ITransmissionTypeRepository, TransmissionTypeRepository>();
        services.AddScoped<RentACar.Application.VehicleColors.IVehicleColorRepository, VehicleColorRepository>();
        services.AddScoped<RentACar.Application.CustomerGroups.ICustomerGroupRepository, CustomerGroupRepository>();
        services.AddScoped<RentACar.Application.InsuranceCompanies.IInsuranceCompanyRepository, InsuranceCompanyRepository>();
        services.AddScoped<RentACar.Application.Banks.IBankRepository, BankRepository>();
        services.AddScoped<RentACar.Application.Departments.IDepartmentRepository, DepartmentRepository>();
        services.AddScoped<RentACar.Application.PaymentTypes.IPaymentTypeRepository, PaymentTypeRepository>();
        services.AddScoped<RentACar.Application.Countries.ICountryRepository, CountryRepository>();
        services.AddScoped<RentACar.Application.Accessories.IAccessoryRepository, AccessoryRepository>();
        services.AddScoped<ICancelReasonRepository, CancelReasonRepository>();
        services.AddScoped<IReservationSourceRepository, ReservationSourceRepository>();
        services.AddScoped<RentACar.Application.VehicleSegments.IVehicleSegmentRepository, VehicleSegmentRepository>();
        services.AddScoped<RentACar.Application.VehicleTypes.IVehicleTypeRepository, VehicleTypeRepository>();
        services.AddScoped<RentACar.Application.VehicleOwners.IVehicleOwnerRepository, VehicleOwnerRepository>();
        services.AddScoped<RentACar.Application.ExpenseCategories.IExpenseCategoryRepository, ExpenseCategoryRepository>();
        services.AddScoped<RentACar.Application.FinancialAccounts.IFinancialAccountRepository, FinancialAccountRepository>();
        services.AddScoped<RentACar.Application.CustomCodes.ICustomCodeRepository, CustomCodeRepository>();
        services.AddScoped<IBrandRepository, BrandRepository>();
        services.AddScoped<IVatRateRepository, VatRateRepository>();
        services.AddScoped<IVehicleGroupRepository, VehicleGroupRepository>();
        services.AddScoped<RentACar.Application.WebSite.IWebListingRepository,
            Persistence.Repositories.WebListingRepository>(); // PR-13
        services.AddScoped<RentACar.Application.PlatformDocuments.IPlatformDocumentRepository,
            Persistence.Repositories.PlatformDocumentRepository>(); // PR-B
        services.AddScoped<RentACar.Application.CompanyFiles.ICompanyFileRepository,
            Persistence.Repositories.CompanyFileRepository>(); // firma dokümanları (tenant-owned)
        services.AddScoped<RentACar.Application.Bookings.IContractShareRepository,
            Persistence.Repositories.ContractShareRepository>(); // PR-C
        services.AddScoped<RentACar.Application.SiteDesign.ISiteDesignRepository, Persistence.Repositories.SiteDesignRepository>();
        services.AddScoped<RentACar.Application.SiteContent.ISiteContentRepository,
            Persistence.Repositories.SiteContentRepository>(); // PR-16
        services.AddScoped<IRateMatrixRepository, RateMatrixRepository>();
        services.AddScoped<ICoverageProductRepository, CoverageProductRepository>();
        services.AddScoped<IRentalRuleRepository, RentalRuleRepository>();
        services.AddScoped<RentACar.Application.BrokerBans.IBrokerBanRepository, BrokerBanRepository>();
        services.AddScoped<RentACar.Application.ReservationTerms.IReservationTermRepository, ReservationTermRepository>();
        services.AddScoped<RentACar.Application.Jobs.IJobRunLogRepository, JobRunLogRepository>();
        services.AddScoped<RentACar.Application.TariffGroups.ITariffGroupRepository, TariffGroupRepository>();
        services.AddScoped<RentACar.Application.TenantSettings.ITenantSettingsRepository,
            Persistence.Repositories.TenantSettingsRepository>();
        services.AddScoped<RentACar.Application.Notifications.IMessageRepository,
            Persistence.Repositories.MessageRepository>();
        services.AddScoped<RentACar.Application.Kabis.IKabisRepository, Persistence.Repositories.KabisRepository>();
        // F11.1b — tam değiştirme PUT'larının sürüm deposu (iş/job yolu uygulamaları sürüm bilmez; ayrı sözleşme)
        services.AddScoped<RentACar.Application.TenantSettings.ITenantSettingsVersionStore,
            Persistence.Repositories.TenantSettingsRepository>();
        services.AddScoped<RentACar.Application.Notifications.IMessageTemplateVersionStore,
            Persistence.Repositories.MessageRepository>();
        // F11.1b güvenlik M6 — özel alan adı DNS TXT sahiplik doğrulaması
        services.AddSingleton<RentACar.Application.TenantSettings.IDnsTxtResolver, Integrations.UdpDnsTxtResolver>();
        services.AddScoped<RentACar.Application.TenantSettings.ITenantDomainRepository,
            Persistence.Repositories.TenantDomainRepository>(); // PR-2: public-site host self-servis
        services.AddScoped<RentACar.Application.Personnel.IPersonnelRepository,
            Persistence.Repositories.PersonnelRepository>();
        services.AddScoped<RentACar.Application.Personnel.IPersonnelShiftRepository,
            Persistence.Repositories.StaffShiftRepository>();   // FAZ-45
        services.AddScoped<RentACar.Application.Legal.ILegalCaseRepository,
            Persistence.Repositories.LegalCaseRepository>();
        services.AddScoped<RentACar.Application.Crm.ISurveyRepository,
            Persistence.Repositories.SurveyRepository>();
        services.AddScoped<RentACar.Application.Crm.IComplaintRepository,
            Persistence.Repositories.ComplaintRepository>();
        services.AddScoped<RentACar.Application.Crm.IAssistanceRequestRepository,
            Persistence.Repositories.AssistanceRequestRepository>();   // FAZ-44
        services.AddScoped<RentACar.Application.FleetPlans.IFleetPlanRepository,
            Persistence.Repositories.FleetPlanRepository>();   // FAZ-19
        services.AddScoped<RentACar.Application.CustomerInstallments.ICustomerInstallmentRepository,
            Persistence.Repositories.CustomerInstallmentRepository>();   // FAZ-66
        services.AddScoped<RentACar.Application.Pricing.ICostQuotationRepository,
            Persistence.Repositories.CostQuotationRepository>();   // FAZ-74
        services.AddScoped<RentACar.Application.Search.ISearchRepository,
            Persistence.Repositories.SearchRepository>();
        services.AddScoped<RentACar.Application.Periods.IPeriodLockRepository,
            Persistence.Repositories.PeriodLockRepository>();
        services.AddScoped<RentACar.Application.Periods.IPeriodClosingRepository,
            Persistence.Repositories.PeriodClosingRepository>(); // PR-A atomik/serileştirilmiş kapanış fişi
        services.AddScoped<RentACar.Application.Authorization.IScreenPermissionRepository,
            Persistence.Repositories.ScreenPermissionRepository>();
        services.AddScoped<RentACar.Application.Authorization.IPermissionGroupRepository,
            Persistence.Repositories.PermissionGroupRepository>(); // PR-D — ekran-izni şablonu
        services.AddScoped<IFleetStatusRepository, FleetStatusRepository>();
        services.AddScoped<IBookingRepository, BookingRepository>();
        services.AddScoped<RentACar.Application.RentalAddOns.IRentalAddOnRepository, RentalAddOnRepository>();
        services.AddScoped<IQuotationRepository, QuotationRepository>();
        services.AddScoped<ICalendarRepository, CalendarRepository>();
        services.AddScoped<ICashRepository, CashRepository>();
        services.AddScoped<IInvoiceRepository, InvoiceRepository>();
        services.AddScoped<RentACar.Application.EInvoicing.IEDocumentRepository, EDocumentRepository>(); // e-belge gönderim kaydı
        services.AddScoped<RentACar.Application.IncomingEInvoices.IIncomingEInvoiceRepository, IncomingEInvoiceRepository>();
        services.AddScoped<IExpenseRepository, ExpenseRepository>();
        services.AddScoped<IRegulationRepository, RegulationRepository>();
        // F9.1: generic row-version store for /api/ui full-replacement PUTs (servis/sigorta/fiyat tanımları).
        services.AddScoped<RentACar.Application.Common.IRowVersionStore, RowVersionStore>();
        services.AddScoped<IPenaltyRepository, PenaltyRepository>();
        services.AddScoped<RentACar.Application.Hgs.IHgsCrossingRepository, HgsCrossingRepository>();
        services.AddScoped<IPenaltyTypeRepository, PenaltyTypeRepository>();
        services.AddScoped<ILedgerPoster, LedgerPoster>();
        services.AddScoped<IVehicleSaleRepository, VehicleSaleRepository>();
        services.AddScoped<RentACar.Application.FleetRentals.IFleetRentalRepository, Persistence.Repositories.FleetRentalRepository>(); // roadmap L1
        services.AddScoped<RentACar.Application.VehicleOrders.IVehicleOrderRepository, Persistence.Repositories.VehicleOrderRepository>(); // roadmap L3
        services.AddScoped<RentACar.Application.VehicleLoans.IVehicleLoanRepository, Persistence.Repositories.VehicleLoanRepository>(); // roadmap L4
        services.AddScoped<RentACar.Application.Bafs.IBafRepository, Persistence.Repositories.BafRepository>(); // roadmap L5
        services.AddScoped<RentACar.Application.AccountCodes.IAccountCodeRepository, Persistence.Repositories.AccountCodeRepository>(); // roadmap N1
        services.AddScoped<RentACar.Application.ServiceDefinitions.IServiceDefinitionRepository, Persistence.Repositories.ServiceDefinitionRepository>(); // roadmap N1
        services.AddScoped<RentACar.Application.DropDefinitions.IDropDefinitionRepository, Persistence.Repositories.DropDefinitionRepository>(); // roadmap N2
        services.AddScoped<RentACar.Application.OccupancyPricing.IOccupancyPriceRuleRepository, Persistence.Repositories.OccupancyPriceRuleRepository>(); // FAZ 3.A7
        services.AddScoped<RentACar.Application.OccupancyPricing.IOccupancyProvider, Persistence.Repositories.OccupancyProvider>();
        services.AddScoped<RentACar.Application.DocumentTemplates.IDocumentTemplateRepository, Persistence.Repositories.DocumentTemplateRepository>(); // marka-özel PDF metin şablonu
        services.AddScoped<RentACar.Application.InvoicePeriods.IInvoicePeriodRepository, Persistence.Repositories.InvoicePeriodRepository>(); // FAZ 4.2-B1
        services.AddScoped<RentACar.Application.OutsourcedServices.IOutsourcedServiceRepository, Persistence.Repositories.OutsourcedServiceRepository>(); // FAZ 4.3
        services.AddScoped<IDamageFileRepository, DamageFileRepository>();
        services.AddScoped<IServiceRecordRepository, ServiceRecordRepository>();
        services.AddScoped<IReportRepository, ReportRepository>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IUserPermissionRepository, UserPermissionRepository>(); // izin istisnaları
        services.AddScoped<RentACar.Application.TableLayouts.ITableLayoutRepository, Persistence.Repositories.TableLayoutRepository>(); // F3.5 kişisel tablo düzeni
        services.AddScoped<IAvailabilityRepository, AvailabilityRepository>();
        services.AddScoped<IDetailRepository, DetailRepository>();
        services.AddScoped<IAuditRepository, AuditRepository>();

        // Kimlik/şifre: paylaşılan login doğrulaması (Web cookie + API JWT ortak kullanır).
        services.AddSingleton<IPasswordHasher<User>, PasswordHasher<User>>();
        services.AddSingleton<RentACar.Application.Common.IPasswordHasher, AspNetPasswordHasher>();
        services.AddScoped<LoginService>();
        // Güvenlik F1 — oturum damgası önbelleği (çerez doğrulaması okur, UserRepository yazımda geçersiz kılar).
        services.AddSingleton<UserSessionStateCache>();

        // Entegrasyon adapter'ları (v1 stub; gerçek impl Faz 2/3'te).
        services.AddIntegrationStubs();
        // E-posta: gerçek SMTP göndericisi stub'ı KOŞULSUZ override eder (son kayıt kazanır).
        // Yapılandırma global config'te değil TENANT satırındadır (TenantSettings.Smtp*), bu yüzden
        // "kurulu mu" kararı DI'da değil gönderim anında verilir — BildirimKanaliService ayar yoksa
        // açık hata döndürür, sessiz başarı üretmez.
        services.AddSingleton<RentACar.Application.Integrations.IEmailSender,
            Integrations.MailKitEmailSender>();

        return services;
    }
}
