using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RentACar.Application.Finance;
using RentACar.Application.Penalties;
using RentACar.Application.Reporting;
using RentACar.Application.VehicleOrders;
using RentACar.Domain.Entities;
using RentACar.Domain.Enums;
using RentACar.Infrastructure.Persistence;
using RentACar.IntegrationTests.Infrastructure;

namespace RentACar.IntegrationTests;

/// <summary>
/// KVKK — adı anonimleştirilmiş carinin GERÇEK adı listelerin serbest metin aramasında eşleşmez (aksi hâlde ekranda
/// "Anonim müşteri" yazan satır, adı bilen birine kimliğini doğrular); cari listesi ve genel arama gibi yalnız
/// görünen etiketle bulunur. Sahne elle kurulur: aynı soyadı taşıyan bir açık, bir anonim cari; her listede birer kayıt.
/// </summary>
[Collection("postgres")]
public sealed class AnonimAdAramaTests(PostgresFixture fx)
{
    private const string Surname = "Karahisarlı";
    private static readonly DateTimeOffset Start = new(2026, 5, 4, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Anonim_carinin_gercek_adi_hicbir_liste_aramasinda_eslesmez()
    {
        using var host = new TestHost(fx.AppConnectionString);
        using var scope = host.ScopeFor(Guid.NewGuid());
        var sp = scope.ServiceProvider;
        await using (var db = await sp.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync())
        {
            foreach (var (code, anonymous) in new[] { ("ACIK", false), ("GIZLI", true) })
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
                    new RentalAddOn { RentalId = rental.Id, EkHizmetTanimId = addOnType.Id, Ad = "Koltuk" });
            }
            await db.SaveChangesAsync();
        }

        var reports = sp.GetRequiredService<IReportRepository>();
        var searches = new Dictionary<string, Func<string, Task<IEnumerable<string>>>>
        {
            ["fatura"] = async q => (await sp.GetRequiredService<IInvoiceRepository>().SearchAsync(new InvoiceFilter { Ara = q })).Select(x => x.Fatura.No),
            ["ceza"] = async q => (await sp.GetRequiredService<IPenaltyRepository>().ListRowsAsync(new PenaltyFilter { Musteri = q })).Select(x => x.Ceza.No),
            ["araç siparişi"] = async q => (await sp.GetRequiredService<IVehicleOrderRepository>().SearchAsync(new VehicleOrderFilter { Ara = q })).Select(x => x.No),
            ["tahsilat mutabakatı"] = async q => (await reports.GetCollectionReconciliationRowsAsync(new TahsilatMutabakatFilter { Ara = q })).Select(x => x.SozlesmeNo),
            ["ek hizmet detayı"] = async q => (await reports.GetAddOnDetailRowsAsync(new EkHizmetDetayFilter { Ara = q })).Select(x => x.SozlesmeNo),
            ["kira fatura durumu"] = async q => (await reports.GetRentalInvoiceStatusRowsAsync(null, null, new KiraFaturaDurumFilter { Q = q })).Select(x => x.SozlesmeNo),
        };
        foreach (var (list, search) in searches)
        {
            var byRealName = await search(Surname);
            Assert.True(byRealName.SequenceEqual(["ACIK"]), $"{list}: '{Surname}' → [{string.Join(", ", byRealName)}]");
            var byLabel = await search("anonim müş");
            Assert.True(byLabel.SequenceEqual(["GIZLI"]), $"{list}: etiket → [{string.Join(", ", byLabel)}]");
        }
    }
}
