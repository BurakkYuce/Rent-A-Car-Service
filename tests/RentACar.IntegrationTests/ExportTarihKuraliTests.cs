using RentACar.Domain.Entities;
using RentACar.Domain.Enums;
using RentACar.Web.Reports;

namespace RentACar.IntegrationTests;

/// <summary>
/// Export and PDF date rule: <b>Istanbul calendar day</b> (<see cref="ExportDate"/>). Needs no DB.
///
/// <para><b>Neden bu test var:</b> tarih alanları forma yerel gün olarak girilir ve
/// <c>FormParse.Date</c> UTC'ye çevirir (01.03 00:00 +03 → 28.02 21:00 UTC). Export'lar bir dönem
/// ham UTC yazıyordu → indirilen dosyada <b>bir gün geri</b> görünüyordu. Hata canlı duman
/// testinde bulunmuştu; kuralı tutan bir test YOKTU, yani sessizce geri dönebilirdi.</para>
///
/// <para><b>Saat diliminden bağımsızlık:</b> CI UTC'de koşar; orada yerel gün = UTC gün olduğu için
/// <c>.LocalDateTime</c>'a doğrudan bakan bir iddia kendiliğinden geçer ve hiçbir şey kanıtlamaz.
/// Bu yüzden <see cref="ExportDate.Day"/> saat dilimini parametre olarak alır ve testler
/// İstanbul (+03) diliminde SABİT beklentilerle koşar — makineden bağımsız gerçek kilit.</para>
/// </summary>
public sealed class ExportTarihKuraliTests
{
    /// <summary>İstanbul; CI/konteyner tzdata'sında IANA adı, Windows'ta ayrı ad → ikisi de denenir.</summary>
    private static readonly TimeZoneInfo Istanbul = Find("Europe/Istanbul", "Turkey Standard Time");

    private static TimeZoneInfo Find(params string[] names)
    {
        foreach (var a in names)
            if (TimeZoneInfo.TryFindSystemTimeZoneById(a, out var tz)) return tz;
        // Son çare: sabit +03 (İstanbul 2016'dan beri yaz saati uygulamıyor — gün sınırı aynı).
        return TimeZoneInfo.CreateCustomTimeZone("test-+03", TimeSpan.FromHours(3), "+03", "+03");
    }

    [Fact]
    public void Gece_yarisina_yakin_UTC_damgasi_YEREL_gune_dusme()
    {
        // Kullanıcı 1 Mart girdi → FormParse.Date 28 Şubat 21:00 UTC sakladı.
        var stored = new DateTimeOffset(2026, 2, 28, 21, 0, 0, TimeSpan.Zero);

        // Beklenen ELLE: +03'te 1 Mart 00:00 → "2026-03-01". (Eski hatalı davranış: "2026-02-28".)
        Assert.Equal("2026-03-01", ExportDate.Day(stored, Istanbul));
        Assert.Equal("2026-03-01", ExportDate.Cell(stored, Istanbul).ToString("yyyy-MM-dd"));
    }

    [Fact]
    public void Gun_ortasi_damga_kaymaz()
    {
        var noon = new DateTimeOffset(2026, 6, 15, 12, 0, 0, TimeSpan.Zero);
        Assert.Equal("2026-06-15", ExportDate.Day(noon, Istanbul));
    }

    [Fact]
    public void Null_tarih_null_doner()
    {
        Assert.Null(ExportDate.Day(null, Istanbul));
    }

    [Fact]
    public void Text_converts_day_and_time_to_the_zone()
    {
        var stamp = new DateTimeOffset(2026, 2, 28, 21, 30, 0, TimeSpan.Zero);
        Assert.Equal("01.03.2026 00:30", ExportDate.Text(stamp, "dd.MM.yyyy HH:mm", Istanbul));
        // Istanbul is also the default: production runs in UTC and the server zone must not be used.
        Assert.Equal("01.03.2026 00:30", ExportDate.Text(stamp, "dd.MM.yyyy HH:mm"));
        Assert.Equal("2026-03-01", ExportDate.Day(stamp));
        Assert.Equal(new DateTime(2026, 3, 1, 0, 30, 0), ExportDate.Cell(stamp));
    }

    /// <summary>
    /// PDF text cannot be read back in a test, so the rule is locked in the source: no line may use the server's time zone
    /// (<c>LocalDateTime</c>, <c>TimeZoneInfo.Local</c>, <c>DateTime.Now/Today</c>). Production runs in UTC, where
    /// those print the Istanbul day one day early.
    /// </summary>
    [Fact]
    public void Server_code_never_uses_the_machine_time_zone()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(root!.FullName, "RentACar.slnx"))) root = root.Parent;

        var findings = new[] { "RentACar.Domain", "RentACar.Application", "RentACar.Infrastructure", "RentACar.Web" }
            .SelectMany(p => Directory.EnumerateFiles(Path.Combine(root.FullName, "src", p), "*.cs", SearchOption.AllDirectories))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
            .SelectMany(f => File.ReadLines(f).Select((line, i) => (f, i, line)))
            .Where(x => !x.line.TrimStart().StartsWith("//", StringComparison.Ordinal)
                && System.Text.RegularExpressions.Regex.IsMatch(x.line, @"\.LocalDateTime\b|\.ToLocalTime\(|TimeZoneInfo\.Local\b|\bDateTime(Offset)?\.(Now|Today)\b"))
            .Select(x => $"{Path.GetRelativePath(root.FullName, x.f)}:{x.i + 1}  {x.line.Trim()}")
            .ToList();

        Assert.True(findings.Count == 0, "Dates that depend on the server time zone:\n  " + string.Join("\n  ", findings));
    }

    /// <summary>Catalogs really use the rule; the expected day is written by hand.</summary>
    [Fact]
    public void Catalog_output_shows_the_Istanbul_day()
    {
        var stamp = new DateTimeOffset(2026, 2, 28, 21, 0, 0, TimeSpan.Zero);
        var vehicle = new Vehicle
        {
            Plaka = "34 TZ 01", Durum = VehicleStatus.Musait,
            TescilTarihi = stamp, AlimTarihi = stamp
        };

        var t = ListExportCatalog.Vehicles([vehicle]);
        var registrationIdx = t.Headers.ToList().IndexOf("Tescil Tarihi");
        var purchaseIdx = t.Headers.ToList().IndexOf("Alım Tarihi");
        Assert.True(registrationIdx >= 0 && purchaseIdx >= 0);

        Assert.Equal("2026-03-01", t.Rows[0][registrationIdx]);
        Assert.Equal("2026-03-01", t.Rows[0][purchaseIdx]);
    }
}
