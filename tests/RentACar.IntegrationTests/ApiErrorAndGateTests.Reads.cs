using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RentACar.Domain.Entities;
using RentACar.Domain.Enums;
using RentACar.Infrastructure.Persistence;
using RentACar.IntegrationTests.Infrastructure;

namespace RentACar.IntegrationTests;

/// <summary>External read endpoints: same branch scope and same permissions as their web counterparts.</summary>
public sealed partial class ApiErrorAndGateTests
{
    private const string Invoices = "/api/v1/finance/invoices";

    /// <summary>An invoice belongs to the branch of its rental: directly, through the source rental of a difference invoice,
    /// or through the source invoice of a refund. A manual invoice is firm-wide.</summary>
    [Fact]
    public async Task Branch_user_reads_only_invoices_of_own_branchs_rentals()
    {
        using var api = new ApiFactory(fx.AppConnectionString);
        var t = await TenantAsync();
        var admin = await api.LoginClientAsync(t.Code, "umit", t.Password);
        var (own, other) = (await RentalAsync(admin, "Merkez"), await RentalAsync(admin, "Ankara"));

        Invoice New(Guid customer) => new() { TenantId = t.Id, No = Guid.NewGuid().ToString("N"), CariId = customer, NetTutar = 100m, KdvTutar = 20m, GenelToplam = 120m };
        List<Invoice> Set(Rental r)
        {
            var (rental, difference, rentalRefund, differenceRefund) = (New(r.CustomerId), New(r.CustomerId), New(r.CustomerId), New(r.CustomerId));
            rental.RentalId = r.Id;
            (difference.KaynakKiraId, difference.KaynakKiraFarkSira) = (r.Id, 1);
            (rentalRefund.IadeMi, rentalRefund.KaynakFaturaId) = (true, rental.Id);
            (differenceRefund.IadeMi, differenceRefund.KaynakFaturaId) = (true, difference.Id);
            return [rental, difference, rentalRefund, differenceRefund];
        }
        var (ownSet, otherSet, manual) = (Set(own), Set(other), New(own.CustomerId));
        manual.ManuelMi = true;
        using (var host = new TestHost(fx.AppConnectionString))
        using (var scope = host.ScopeFor(t.Id))
        {
            await using var db = await scope.ServiceProvider.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();
            db.Invoices.AddRange([.. ownSet, .. otherSet, manual]);
            await db.SaveChangesAsync();
        }

        static async Task<List<Guid>> IdsAsync(HttpClient c)
            => [.. (await JsonAsync(await c.GetAsync(Invoices), HttpStatusCode.OK)).EnumerateArray().Select(i => i.GetProperty("id").GetGuid()).Order()];

        var c = await BranchCashierAsync(api, t);
        Assert.Equal(ownSet.Select(i => i.Id).Order(), await IdsAsync(c));
        Assert.Equal(9, (await IdsAsync(admin)).Count);
        Assert.Equal(9, (await IdsAsync(await UserAsync(api, t, UserRole.Muhasebe))).Count);

        foreach (var invoice in ownSet)
            await JsonAsync(await c.GetAsync($"{Invoices}/{invoice.Id}"), HttpStatusCode.OK);
        foreach (var invoice in otherSet.Append(manual))
        {
            var err = await JsonAsync(await c.GetAsync($"{Invoices}/{invoice.Id}"), HttpStatusCode.Forbidden);
            Assert.Equal("forbidden", err.GetProperty("error").GetString());
            await JsonAsync(await admin.GetAsync($"{Invoices}/{invoice.Id}"), HttpStatusCode.OK);
        }
        await JsonAsync(await c.GetAsync($"{Invoices}/{Guid.NewGuid()}"), HttpStatusCode.NotFound);
    }

    /// <summary>Expected permissions are the web's, typed in by hand from its endpoint gates; each user holds exactly one of them.</summary>
    [Fact]
    public async Task Reads_need_the_same_permission_as_the_web()
    {
        using var api = new ApiFactory(fx.AppConnectionString);
        var t = await TenantAsync();
        var users = new Dictionary<string, HttpClient>
        {
            ["none"] = await UserAsync(api, t, UserRole.Operator, ["OperationsWrite"], give: false),
            ["operations"] = await UserAsync(api, t, UserRole.Operator),
            ["finance"] = await UserAsync(api, t, UserRole.Muhasebe, ["ViewReports", "FinanceReverse"], give: false),
            ["reports"] = await UserAsync(api, t, UserRole.Muhasebe, ["FinanceWrite", "FinanceReverse"], give: false),
        };

        var failures = new List<string>();
        foreach (var (path, hasDetail, allowed) in new (string, bool, string[])[]
                 {
                     ("vehicles", true, ["operations", "reports"]),
                     ("rentals", true, ["operations", "finance"]),
                     ("reservations", true, ["operations"]),
                     ("ek-hizmetler", true, ["operations"]),
                     ("legal", false, ["operations"]),
                     ("crm/anketler", false, ["operations"]),
                     ("crm/sikayetler", false, ["operations"]),
                     ("donem-kapanis", false, ["finance"]),
                     ("personel", false, []),
                 })
            foreach (var (user, client) in users)
            {
                async Task ExpectAsync(string url, HttpStatusCode whenAllowed)
                {
                    var expected = allowed.Contains(user) ? whenAllowed : HttpStatusCode.Forbidden;
                    var actual = (await client.GetAsync(url)).StatusCode;
                    if (actual != expected) failures.Add($"{user} {url}: expected {(int)expected}, got {(int)actual}");
                }
                await ExpectAsync($"/api/v1/{path}", HttpStatusCode.OK);
                if (hasDetail) await ExpectAsync($"/api/v1/{path}/{Guid.Empty}", HttpStatusCode.NotFound); // past the gate
            }
        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }
}
