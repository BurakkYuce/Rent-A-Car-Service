using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RentACar.Application.Finance;
using RentACar.Application.Penalties;
using RentACar.Application.Reporting;
using RentACar.Application.VehicleOrders;
using RentACar.Domain.Common;
using RentACar.Domain.Entities;
using RentACar.Domain.Enums;
using RentACar.Infrastructure.Persistence;
using RentACar.IntegrationTests.Infrastructure;

namespace RentACar.IntegrationTests;

/// <summary>
/// KVKK: the REAL name of an anonymized customer must not match free-text search in any list, otherwise a row shown as
/// "Anonim müşteri" confirms the identity to anyone who knows the name. Like the customer list and global search, it is
/// found only by the visible label. Hand-built scene: one open and one anonymized customer with the same surname.
/// </summary>
[Collection("postgres")]
public sealed class AnonymousNameSearchTests(PostgresFixture fx)
{
    private const string Surname = "Karahisarlı";
    private static readonly DateTimeOffset Start = new(2026, 5, 4, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Real_name_of_anonymized_customer_matches_in_no_list_search()
    {
        using var host = new TestHost(fx.AppConnectionString);
        using var scope = host.ScopeFor(Guid.NewGuid());
        var sp = scope.ServiceProvider;
        await using (var db = await sp.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync())
        {
            foreach (var (code, anonymous) in new[] { ("OPEN", false), ("MASKED", true) })
            {
                var customer = new Customer
                {
                    Tip = CustomerType.Bireysel, Ad = "Selin", Soyad = Surname, AnonimAd = anonymous,
                    Email = Surname + "@ornek.com", AnonimMail = anonymous
                };
                var vehicle = new Vehicle { Plaka = "34" + code };
                var rental = new RentalContract
                {
                    SozlesmeNo = code, Durum = RentalStatus.Kirada, MusteriId = customer.Id, VehicleId = vehicle.Id,
                    BasTar = Start, BitTar = Start.AddDays(3)
                };
                var addOnType = new EkHizmetTanim { Kod = code, Ad = "Koltuk " + code };
                db.AddRange(customer, vehicle, rental, addOnType,
                    new Invoice { No = code, CariId = customer.Id, RentalId = rental.Id, Tarih = Start, NetTutar = 100m, GenelToplam = 100m },
                    new Penalty { No = code, CariId = customer.Id, CezaTuru = "Hız", TebligTarihi = Start, VadeTarihi = Start, Tutar = 1m, Kalan = 1m },
                    new AracSiparis { No = code, Tedarikci = "Bayi", TedarikciCariId = customer.Id },
                    new RentalAddOn { RentalId = rental.Id, EkHizmetTanimId = addOnType.Id, Ad = "Koltuk" },
                    new CashTransaction { No = code, CariId = customer.Id, Tarih = Start, Amount = new Money(1m, "TRY", 1m) },
                    new AccountLedgerEntry
                    {
                        AccountType = LedgerAccountType.Cari, AccountRef = customer.Id, Direction = LedgerDirection.Debit,
                        Amount = new Money(anonymous ? 2m : 1m, "TRY", 1m), EntryDateUtc = Start, SourceType = "Fatura", SourceId = Guid.NewGuid()
                    });
            }
            await db.SaveChangesAsync();
        }

        var reports = sp.GetRequiredService<IReportRepository>();
        var searches = new Dictionary<string, Func<string, Task<IEnumerable<string>>>>
        {
            ["invoice"] = async q => (await sp.GetRequiredService<IInvoiceRepository>().SearchAsync(new InvoiceFilter { Ara = q })).Select(x => x.Fatura.No),
            ["cash"] = async q => (await sp.GetRequiredService<ICashRepository>().SearchTransactionsAsync(new CashFilter { Ara = q })).Select(x => x.Islem.No),
            ["customer balance"] = async q => (await sp.GetRequiredService<ReportService>().GetAccountBalancesAsync(new CariBakiyeFilter { Ara = q }))
                .Select(x => x.Bakiye == 2m ? "MASKED" : "OPEN"),
            ["penalty"] = async q => (await sp.GetRequiredService<IPenaltyRepository>().ListRowsAsync(new PenaltyFilter { Musteri = q })).Select(x => x.Ceza.No),
            ["vehicle order"] = async q => (await sp.GetRequiredService<IVehicleOrderRepository>().SearchAsync(new VehicleOrderFilter { Ara = q })).Select(x => x.No),
            ["collection reconciliation"] = async q => (await reports.GetCollectionReconciliationRowsAsync(new TahsilatMutabakatFilter { Ara = q })).Select(x => x.SozlesmeNo),
            ["add-on detail"] = async q => (await reports.GetAddOnDetailRowsAsync(new EkHizmetDetayFilter { Ara = q })).Select(x => x.SozlesmeNo),
            ["rental invoice status"] = async q => (await reports.GetRentalInvoiceStatusRowsAsync(null, null, new KiraFaturaDurumFilter { Q = q })).Select(x => x.SozlesmeNo),
        };
        foreach (var (list, search) in searches)
        {
            var byRealName = await search(Surname);
            Assert.True(byRealName.SequenceEqual(["OPEN"]), $"{list}: '{Surname}' → [{string.Join(", ", byRealName)}]");
            var byLabel = await search("anonim müş");
            Assert.True(byLabel.SequenceEqual(["MASKED"]), $"{list}: label → [{string.Join(", ", byLabel)}]");
        }
    }
}
