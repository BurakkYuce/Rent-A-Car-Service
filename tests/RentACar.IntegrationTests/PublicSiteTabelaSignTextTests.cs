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

    /// <summary>Two classed cars among five: "SUV" and "Orta" alone would hide the cheapest prices of the company.</summary>
    [Fact]
    public void A_few_classed_cars_do_not_hide_the_others()
        => Assert.Equal(["Fiat Egea", "Kia Rio", "Fiat Fiorino", "Kia Cerato", "Dacia Duster"], TabelaSignText.Prices(
            [Car("a", "Fiat Egea", 900), Car("b", "Kia Rio", 950), Car("c", "Fiat Fiorino", 1000), Car("d", "Dacia Duster", 2250, "SUV"), Car("e", "Kia Cerato", 2000, "Orta")], 6)
            .Select(r => r.Name));

    private static string Lanes(params ListingCard[] cards)
        => string.Join(" | ", TabelaSignText.Lanes(cards).Select(l => $"{l.Name}: {string.Join(' ', l.Cards.Select(c => c.Slug))}"));

    [Fact]
    public void Lanes_are_classes_cheapest_first_and_cars_without_a_class_come_last()
        => Assert.Equal("Ekonomik: b e | SUV: a c | Diğer: d", Lanes(Car("a", "A", 2250, "SUV"), Car("b", "B", 1650, "Ekonomik"),
            Car("c", "C", 1900, "SUV"), Car("d", "D", 900), Car("e", "E", 1700, "ekonomik")));

    /// <summary>1.100 to 4.900: steps of 250 and 500 would need more than four lanes, 1.000 gives 1–2, 2–3 and 4–5 thousand.</summary>
    [Fact]
    public void Without_classes_the_lanes_are_price_steps()
        => Assert.Equal("₺1.000 – ₺2.000: a b | ₺2.000 – ₺3.000: c d | ₺4.000 – ₺5.000: e",
            Lanes(Car("a", "A", 1100), Car("b", "B", 1999), Car("c", "C", 2000), Car("d", "D", 2500), Car("e", "E", 4900)));

    [Fact]
    public void Small_fleet_has_no_signs()
        => Assert.Equal(": a b", Lanes(Car("a", "A", 1, "SUV"), Car("b", "B", 2, "Orta")));

    /// <summary>A long headline gets more lines, so its letters stay readable; no line is wider than the text.</summary>
    [Fact]
    public void Heading_fits_its_sign()
    {
        Assert.Contains("--phone-lines:1", TabelaSignText.Fit("Egea"));
        Assert.DoesNotContain("--phone-lines:1", TabelaSignText.Fit("İzmir’de aracınız hazır"));
        Assert.StartsWith("--wide:1;--wide-lines:1;", TabelaSignText.Fit("")); // no text: no division by zero
    }

    [Theory]
    [InlineData("Fiat Egea Manuel Dizel", "Fiat Egea", "Manuel Dizel")]
    [InlineData("Dizel", "Dizel", null)]
    [InlineData("Fiat Egea 1.4", "Fiat Egea 1.4", null)]
    public void Splits_the_title_into_model_and_trim(string title, string model, string? trim)
        => Assert.Equal((model, trim), ListingTitle.Split(title, Car("a", title, 1).AllFeatures));
}
