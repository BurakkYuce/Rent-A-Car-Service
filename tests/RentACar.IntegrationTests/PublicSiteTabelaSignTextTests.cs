using RentACar.Application.Fleet;
using RentACar.PublicSite.Components.Themes;
using RentACar.PublicSite.Components.Themes.Tabela;

namespace RentACar.IntegrationTests;

/// <summary>Theme "tabela": what stands on the price sign of the gantry. Expected values are written by hand.</summary>
public sealed class PublicSiteTabelaSignTextTests
{
    private static ListingCard Car(string slug, string title, decimal price, string? vehicleClass = null)
    {
        List<FeatureItem> features = [new("Vites", "Manuel"), new("Yakıt", "Dizel")];
        if (vehicleClass is not null) features.Add(new("Sınıf", vehicleClass));
        return new(slug, title, null, null, price, true, [], 1, null, null, "/") { AllFeatures = features };
    }

    [Fact]
    public void Lists_the_cheapest_price_of_every_class_and_links_to_the_filtered_list()
    {
        var rows = TabelaSignText.Prices(
            [Car("a", "Dacia Duster", 2250, "SUV"), Car("b", "Fiat Egea", 1650, "Ekonomik"), Car("c", "Kia Sorento", 1900, "SUV")], 6);

        Assert.Equal([new("Ekonomik", 1650, "/musaitlik?sinif=Ekonomik"), new PriceRow("SUV", 1900, "/musaitlik?sinif=SUV")], rows);
    }

    [Fact]
    public void Falls_back_to_models_when_the_company_enters_no_class()
    {
        var rows = TabelaSignText.Prices(
            [Car("clio-1", "Renault Clio Manuel Dizel", 2750), Car("egea", "Fiat Egea Manuel Dizel", 1800), Car("clio-2", "Renault Clio", 1750)], 6);

        Assert.Equal([new("Renault Clio", 1750, "/araclar/clio-2"), new PriceRow("Fiat Egea", 1800, "/araclar/egea")], rows);
        Assert.Single(TabelaSignText.Prices([Car("a", "A", 1), Car("b", "B", 2)], 1));
    }

    [Theory]
    [InlineData("Fiat Egea Manuel Dizel", "Fiat Egea", "Manuel Dizel")]
    [InlineData("Dizel", "Dizel", null)]
    [InlineData("Fiat Egea 1.4", "Fiat Egea 1.4", null)]
    public void Splits_the_title_into_model_and_trim(string title, string model, string? trim)
        => Assert.Equal((model, trim), TabelaSignText.SplitTitle(title, Car("a", title, 1).AllFeatures));
}
