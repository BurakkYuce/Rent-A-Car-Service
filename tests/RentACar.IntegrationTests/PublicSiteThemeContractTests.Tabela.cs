using RentACar.IntegrationTests.Infrastructure;

namespace RentACar.IntegrationTests;

public sealed partial class PublicSiteThemeContractTests
{
    /// <summary>Theme "tabela" gives a company's own main colour to its buttons and arrow boards. Its css finds that company by a
    /// mark in the header, which must be on every page, and absent while the palette's own colours are in use.</summary>
    [Fact]
    public async Task Tabela_marks_the_header_only_for_a_company_with_its_own_colour()
    {
        Assert.Contains(".page:has(.tb-own-color)", ReadCss("tema-tabela.css"));
        var tenant = await SeedTenantAsync("tabela", "havalimani", "#c0392b");
        using (var factory = new PublicSiteFactory(fx, tenant))
            foreach (var path in new[] { "/", "/musaitlik", "/yok/boyle/bir/adres" })
                Assert.Contains("tb-own-color", await (await factory.Client().GetAsync(path)).Content.ReadAsStringAsync());

        var plain = await SeedTenantAsync("tabela");
        using (var factory = new PublicSiteFactory(fx, plain))
            Assert.DoesNotContain("tb-own-color", await factory.Client().GetStringAsync("/"));
    }
}
