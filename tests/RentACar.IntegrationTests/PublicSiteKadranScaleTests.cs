using RentACar.Application.Fleet;
using RentACar.Application.SiteContent;
using RentACar.PublicSite.Components.Themes;
using RentACar.PublicSite.Components.Themes.Kadran;

namespace RentACar.IntegrationTests;

/// <summary>Theme "kadran": which prices stand on the big dial and where the needles point. Expected values are written by hand.</summary>
public sealed class PublicSiteKadranScaleTests
{
    private static ListingCard Car(string slug, string title, decimal price, string? vehicleClass = null)
        => new(slug, title, null, null, price, true, [], 1, null, null, "/")
        {
            AllFeatures = vehicleClass is null ? [new("Vites", "Manuel")] : [new("Vites", "Manuel"), new("Sınıf", vehicleClass)],
        };

    [Fact]
    public void Dial_shows_the_lowest_price_of_every_class_cheapest_first()
    {
        var stops = KadranStop.Build([Car("a", "Dacia Duster", 2250, "SUV"), Car("b", "Fiat Egea", 1650, "Ekonomik"), Car("c", "Kia Sorento", 1900, "SUV")]);
        Assert.Equal(["₺1.650 Ekonomik /musaitlik?sinif=Ekonomik", "₺1.900 SUV /musaitlik?sinif=SUV"], stops.Select(s => $"{s.Price} {s.Label} {s.Href}"));
    }

    /// <summary>Nine different prices, five places: first, last and three evenly between them.</summary>
    [Fact]
    public void Without_classes_the_dial_spreads_cars_from_the_cheapest_to_the_dearest()
    {
        var stops = KadranStop.Build([.. Enumerable.Range(1, 9).Reverse().Select(i => Car($"c{i}", $"Car {i}", i * 1000))]);
        Assert.Equal(["₺1.000", "₺3.000", "₺5.000", "₺7.000", "₺9.000"], stops.Select(s => s.Price));
        Assert.Equal("/araclar/c1", stops[0].Href);
        Assert.Empty(KadranStop.Build([]));
    }

    [Theory]
    [InlineData(0, 5, -42)]
    [InlineData(2, 5, 0)]
    [InlineData(4, 5, 42)]
    [InlineData(0, 1, -42)]
    public void Numbers_are_spread_evenly_over_the_dial(int index, int count, double degrees)
        => Assert.Equal(degrees, KadranScale.Angle(index, count), 6);

    /// <summary>Deposit 3.000 on a scale to 5.000 = 0,6; 300 km on 500 = 0,6; age 21 between 18 and 30 = 0,25. Above the scale
    /// it grows, unlimited is a full gauge.</summary>
    [Fact]
    public void Gauges_point_to_the_stated_conditions()
    {
        var gauges = KadranFact.Gauges(new SiteFacts { DepozitoTutari = 3000m, GunlukKmSiniri = 300, MinYas = 21 });
        Assert.Equal([("₺3.000", 0.6), ("300 km", 0.6), ("21", 0.25)], gauges.Select(g => (g.Value, g.Share)));
        Assert.Equal(1, Assert.Single(KadranFact.Gauges(new SiteFacts { KmSinirsiz = true })).Share);
        Assert.Equal(0.5, Assert.Single(KadranFact.Gauges(new SiteFacts { DepozitoTutari = 250_000m })).Share);
        Assert.Empty(KadranFact.Gauges(null));
    }
}
