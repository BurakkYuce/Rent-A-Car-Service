using System.Globalization;
using RentACar.Application.Common;
using RentACar.Application.Fleet;

namespace RentACar.PublicSite.Components.Themes.Kadran;

/// <summary>Geometry of the dials. The big dial shows the angles from -<see cref="End"/> to +<see cref="End"/> degrees (0 =
/// top); the small gauges sweep 270 degrees, from a share between 0 and 1.</summary>
public static class KadranScale
{
    /// <summary>First and last number of the big dial. Its small ticks stand 1.4 degrees apart and the longer ones 7, so 2, 3, 4,
    /// 5 or 7 evenly spread numbers always meet a longer tick.</summary>
    public const double End = 42;

    /// <summary>Most numbers on the big dial.</summary>
    public const int MaxStops = 5;

    /// <summary>Most numbers on a phone, where five-digit prices would touch otherwise.</summary>
    public const int PhoneStops = 4;

    public static string Css(double value) => value.ToString("0.####", CultureInfo.InvariantCulture);

    public static double Angle(int index, int count) => count < 2 ? -End : -End + 2 * End * index / (count - 1);

    /// <summary>Position on the rim for css: <c>--x</c> and <c>--y</c>, sine and cosine of the angle; <c>--px</c> and
    /// <c>--py</c> the same for phones, where the angle may differ.</summary>
    public static string Place(double degrees, double? phone = null)
        => $"--x:{Sin(degrees)};--y:{Cos(degrees)};--px:{Sin(phone ?? degrees)};--py:{Cos(phone ?? degrees)}";

    private static string Sin(double degrees) => Css(Math.Sin(degrees * Math.PI / 180));
    private static string Cos(double degrees) => Css(Math.Cos(degrees * Math.PI / 180));

    /// <summary>Where a value stands between two ends, 0 to 1.</summary>
    public static double Share(decimal value, decimal low, decimal high)
        => high <= low ? 0 : (double)Math.Clamp((value - low) / (high - low), 0m, 1m);

    /// <summary>"Fiat Egea" from "Fiat Egea Manuel Dizel": the lamps already say gearbox and fuel.</summary>
    public static string NameOf(string title, IReadOnlyList<FeatureItem> features) => ListingTitle.Split(title, features).Name;
}

/// <summary>Row: line of the price list, with the booking button. Tile: small, the whole tile is the link. Alone: the only car of
/// the fleet, large.</summary>
public enum KadranCarLayout { Row, Tile, Alone }

/// <summary>One number of the big dial and where it leads.</summary>
public sealed record KadranStop(string Price, string Label, string Href, string Spoken, bool ByClass)
{
    /// <summary>Classes with their lowest daily price; without classes, cars spread over the price range. Cheapest first.</summary>
    public static IReadOnlyList<KadranStop> Build(IReadOnlyList<ListingCard> cards)
    {
        var gears = KadranGear.Build(cards);
        if (gears.Count > 1 && gears[0].Key == "sinif")
            return [.. Spread([.. gears.Where(g => g.Value is not null)]).Select(g =>
                new KadranStop(PriceText.Tl(g.From), g.Name, g.Href, $"{g.Name}, günlük en düşük {PriceText.Tl(g.From)}", true))];
        return [.. Spread([.. cards.OrderBy(c => c.GunlukFiyat).DistinctBy(c => c.GunlukFiyat)]).Select(c =>
            new KadranStop(PriceText.Tl(c.GunlukFiyat), KadranScale.NameOf(c.Baslik, c.AllFeatures), c.DetailUrl,
                $"{c.Baslik}, günlük {PriceText.Tl(c.GunlukFiyat)}", false))];
    }

    /// <summary>At most <see cref="KadranScale.MaxStops"/> items, evenly picked, always with the first and the last.</summary>
    private static IEnumerable<T> Spread<T>(IReadOnlyList<T> all)
        => all.Count <= KadranScale.MaxStops ? all
            : Enumerable.Range(0, KadranScale.MaxStops).Select(i => all[(int)Math.Round(i * (all.Count - 1) / (KadranScale.MaxStops - 1.0))]);
}

/// <summary>One position of the gear lever on the home page: a class of cars, cheapest first.</summary>
/// <param name="Key">Filter dimension ("sinif"; without classes "vites", "yakit" or "koltuk").</param>
/// <param name="Value">Value of that dimension; null for the cars that do not state it and for the groups without an own position.</param>
public sealed record KadranGear(string Key, string? Value, IReadOnlyList<ListingCard> Cards)
{
    /// <summary>The gate has room for three columns of two.</summary>
    public const int Max = 6;

    public string Name => Value ?? "Diğer";
    public decimal From => Cards[0].GunlukFiyat;
    public string Href => Value is null ? "/musaitlik" : $"/musaitlik?{Key}={Uri.EscapeDataString(Value)}";

    /// <summary>Groups by the first filter dimension that tells cars apart and that at least half of them state, cheapest group
    /// first; no such dimension: empty.</summary>
    public static IReadOnlyList<KadranGear> Build(IReadOnlyList<ListingCard> cards)
    {
        var same = StringComparer.Create(CultureInfo.GetCultureInfo("tr-TR"), ignoreCase: true);
        foreach (var (key, _, _) in FleetFilter.Dimensions)
        {
            var groups = cards.GroupBy(c => FleetFilter.ValueOf(c.AllFeatures, key) ?? "", same).ToList();
            var stated = groups.Where(g => g.Key.Length > 0).ToList();
            if (stated.Count < 2 || stated.Sum(g => g.Count()) * 2 < cards.Count) continue;
            return [.. groups.Select(g => new KadranGear(key, g.Key.Length == 0 ? null : g.Key, [.. g.OrderBy(c => c.GunlukFiyat)]))
                .OrderBy(g => g.Value is null).ThenBy(g => g.From)];
        }
        return [];
    }

    /// <summary>The gears of the lever: when there are more groups than positions, the last position holds all the others.</summary>
    public static IReadOnlyList<KadranGear> Lever(IReadOnlyList<ListingCard> cards)
    {
        var all = Build(cards);
        return all.Count <= Max ? all
            : [.. all.Take(Max - 1), new KadranGear(all[0].Key, null, [.. all.Skip(Max - 1).SelectMany(g => g.Cards).OrderBy(c => c.GunlukFiyat)])];
    }
}

/// <summary>A condition of the company as a gauge: the value, the ends of its scale and where the needle stands.</summary>
public sealed record KadranFact(string Label, string Value, string? Note, string Low, string High, double Share)
{
    /// <summary>Only stated values (T2). Insurance, cancellation and a deposit without an amount have no scale: <see cref="Texts"/>.</summary>
    public static IReadOnlyList<KadranFact> Gauges(SiteFacts? f)
    {
        if (f is null) return [];
        var list = new List<KadranFact>(4);
        if (f.DepozitoTutari is { } deposit)
        {
            var top = new[] { 5_000m, 10_000m, 20_000m, 50_000m, 100_000m }.FirstOrDefault(t => t > deposit, deposit * 2);
            list.Add(new("Depozito", deposit == 0 ? "Alınmıyor" : PriceText.Tl(deposit), Clean(f.DepozitoAciklama),
                "0", $"{PriceText.Count((int)(top / 1000))} bin", KadranScale.Share(deposit, 0, top)));
        }
        if (f.KmSinirsiz) list.Add(new("Kilometre", "Sınırsız", null, "0", "", 1));
        else if (f.GunlukKmSiniri is { } km)
        {
            var top = km < 500 ? 500 : km * 2;
            list.Add(new("Kilometre", $"{PriceText.Count(km)} km", "Günlük", "0", PriceText.Count(top), KadranScale.Share(km, 0, top)));
        }
        if (f.MinYas is { } age) list.Add(new("Sürücü yaşı", $"{age}", "En az", "18", "30", KadranScale.Share(age, 18, 30)));
        if (f.MinEhliyetYili is { } years and > 0) list.Add(new("Ehliyet", $"{years} yıl", "En az", "0", "10", KadranScale.Share(years, 0, 10)));
        return list;
    }

    public static IReadOnlyList<FactLine> Texts(SiteFacts? f)
        => [.. SiteFactsText.Lines(f).Where(l => l.Label is "Sigorta" or "İptal" || (l.Label == "Depozito" && f!.DepozitoTutari is null))];

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
