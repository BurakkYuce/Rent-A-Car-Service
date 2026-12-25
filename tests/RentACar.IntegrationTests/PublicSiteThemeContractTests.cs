using System.Text.RegularExpressions;
using RentACar.Application.Fleet;
using RentACar.Application.TenantSettings;
using RentACar.IntegrationTests.Infrastructure;
using RentACar.PublicSite;
using RentACar.PublicSite.Components.Themes;
using RentACar.PublicSite.Components.Themes.Kadran;
using RentACar.PublicSite.Components.Themes.Tabela;

namespace RentACar.IntegrationTests;

/// <summary>
/// Site tema sözleşmesi — YAPISAL testler (css dosyaları kaynaktan okunur; Components/Themes/README.md).
/// Kontrast beklentisi WCAG 2.x formülünün testteki BAĞIMSIZ uygulamasıyla ölçülür (üretim kodu çağrılmaz;
/// yalnız palet değerlerinin kendisi SitePaletteCss'ten gelir, AA'ları ayrıca bağımsız hesapla doğrulanır —
/// palet üreticisinin kendi değişmezleri SitePaletteCssTests'te).
/// </summary>
[Collection("postgres")]
public sealed partial class PublicSiteThemeContractTests(PostgresFixture fx)
{
    public static readonly string[] SemanticTokens =
    [
        "--bg", "--bg-alt", "--surface", "--surface-raised", "--ink", "--ink-muted", "--line", "--brand",
        "--brand-ink", "--brand-text", "--accent", "--accent-ink", "--focus", "--danger", "--ok",
        "--font-display", "--font-body", "--step--1", "--step-0", "--step-1", "--step-2", "--step-3",
        "--step-4", "--step-5", "--space-1", "--space-2", "--space-3", "--space-4", "--space-5", "--space-6",
        "--space-7", "--space-8", "--radius-s", "--radius-m", "--radius-l", "--shadow-1", "--shadow-2", "--measure",
        // base.css'in ayrıca kullandıkları (README "base.css ayrıca şunları kullanır")
        "--ink-subtle", "--line-strong", "--on-brand", "--brand-soft",
        // Palet bloğunun şemadan bağımsız sabitleri — tema css'i yedeklerini tanımlar.
        "--day-bg", "--day-ink", "--night-bg", "--night-ink",
    ];

    /// <summary>
    /// Primitive'e (<c>var(--p-…)</c>) bağlanabilen token'lar: palet bloğunun bastığı token'ların YEDEKLERİ (blok
    /// basılamazsa site aynı görünsün) + gerekçeli muafiyetler. Geri kalan her token ve her slot kuralı semantik
    /// token'a bağlanır — palet her şeyi değiştirsin.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> PrimitiveExemptions = new Dictionary<string, string>
    {
        ["--danger"] = "durum rengi (hata) palete bağlı değil; her setin zemininde AA ayrıca ölçülür",
        ["--ok"] = "durum rengi (başarı) palete bağlı değil; her setin zemininde AA ayrıca ölçülür",
        ["--shadow-1"] = "koyu modda gölge saf siyah (palete bağlı değil); açık modda mürekkep tonu",
        ["--shadow-2"] = "koyu modda gölge saf siyah (palete bağlı değil); açık modda mürekkep tonu",
        ["--wa-bg"] = "WhatsApp düğmesi markanın sabit koyu yeşili (palete bağlı değil); beyaz yazıyla AA ayrıca ölçülür",
        ["--wa-ink"] = "WhatsApp düğmesinin yazısı sabit beyaz; --wa-bg üstünde AA ayrıca ölçülür",
    };

    /// <summary>Colour pairs that do not come from the palette: text on ground keeps 4.5:1 in both schemes. White on
    /// WhatsApp's own #25d366 is only 1.98:1, so that green is never used. A theme that adds a pair adds its row here.</summary>
    [Theory]
    [InlineData("ufuk", "--wa-ink", "--wa-bg")]
    [InlineData("tabela", "--wa-ink", "--wa-bg")]
    [InlineData("kadran", "--wa-ink", "--wa-bg")]
    [InlineData("otopark", "--wa-ink", "--wa-bg")]
    public void Fixed_colour_pairs_keep_AA(string key, string ink, string ground)
    {
        var css = ReadCss(ThemeFile(SiteThemes.Resolve(key)));
        foreach (var dark in new[] { false, true })
        {
            var map = Tokens(css, dark);
            var c = Contrast(ResolveHex(map, ink), ResolveHex(map, ground));
            Assert.True(c >= 4.5, $"{key} {(dark ? "koyu" : "açık")}: {ink}/{ground} = {c:0.00}");
        }
        Assert.NotEqual("#25d366", ResolveHex(Tokens(css, false), ground));
    }

    public static readonly string[] ComponentTokens =
    [
        "--btn-bg", "--btn-ink", "--btn-radius", "--card-bg", "--card-radius", "--card-border",
        "--field-bg", "--field-border", "--price-ink", "--price-mark",
    ];

    [GeneratedRegex(@"#[0-9a-fA-F]{3,8}\b|\brgba?\(|\bhsla?\(")]
    private static partial Regex ColorLiteral();

    [GeneratedRegex(@"/\*.*?\*/", RegexOptions.Singleline)]
    private static partial Regex Comment();

    [GeneratedRegex(@"@import\s+url\(""([^""]+)""\)\s*;")]
    private static partial Regex Import();

    private static string CssDir()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "RentACar.slnx"))) d = d.Parent;
        Assert.NotNull(d);
        return Path.Combine(d!.FullName, "src", "RentACar.PublicSite", "wwwroot", "css");
    }

    /// <summary>Yorumsuz css; <c>@import url("x.css")</c> satırları aynı klasörden içeriğe açılır.</summary>
    private static string ReadCss(string file)
    {
        var text = Comment().Replace(File.ReadAllText(Path.Combine(CssDir(), file)), "");
        return Import().Replace(text, m => ReadCss(m.Groups[1].Value));
    }

    private static string ThemeFile(SiteTheme t) => Path.GetFileName(t.CssPath);

    public static TheoryData<string> Themes() => [.. SiteThemes.All.Select(t => t.Key)];

    [Fact]
    public void Kayit_ve_ayar_anahtarlari_ayni()
    {
        // Beklenen anahtarlar elle (oracle): kayıt ve ayar listesi ikisi de buna eşit, aynı sırada.
        Assert.Equal(["ufuk", "tabela", "kadran", "otopark"], SiteThemeKeys.All);
        Assert.Equal(SiteThemeKeys.All, SiteThemes.All.Select(t => t.Key));
        Assert.Equal("ufuk", SiteThemeKeys.Default);
        Assert.Equal("ufuk", SiteThemes.Resolve(null).Key);
        Assert.Equal("ufuk", SiteThemes.Resolve("olmayan").Key);
        Assert.Same(TabelaTheme.Theme, SiteThemes.Resolve(" TABELA "));
        Assert.Same(KadranTheme.Theme, SiteThemes.Resolve("vitrin")); // sökülen tema karşılığına (varsayılana değil)
        foreach (var t in SiteThemes.All)
        {
            Assert.True(File.Exists(Path.Combine(CssDir(), ThemeFile(t))), t.CssPath);
            Assert.All(t.FontPreloads, f => Assert.Contains(t.Fonts, x => x.File == f));
        }
    }

    [GeneratedRegex("^[a-z0-9-]{1,30}$")]
    private static partial Regex PaletteKeyFormat();

    /// <summary>PublicSite palet setleri ↔ Application <see cref="SitePaletteKeys"/> (API aitlik doğrulaması + ERP
    /// kartları) BİREBİR: aynı anahtarlar aynı sırada (ilk = varsayılan), aynı ad, kart çipleri setin renkleri.</summary>
    [Fact]
    public void Palet_setleri_ve_ayar_anahtarlari_ayni()
    {
        Assert.Equal(SiteThemeKeys.All.Order(StringComparer.Ordinal), SitePaletteKeys.ByTheme.Keys.Order(StringComparer.Ordinal));
        foreach (var theme in SiteThemes.All)
        {
            Assert.NotEmpty(theme.Palettes);
            Assert.Same(theme.Palettes[0], theme.DefaultPalette);
            Assert.Equal(theme.Palettes.Count, theme.Palettes.Select(p => p.Key).Distinct().Count());
            var options = SitePaletteKeys.For(theme.Key);
            Assert.Equal(theme.Palettes.Select(p => p.Key), options.Select(o => o.Key));
            foreach (var (p, o) in theme.Palettes.Zip(options))
            {
                Assert.Matches(PaletteKeyFormat(), p.Key);
                Assert.Equal(p.Key, SitePaletteKeys.Normalize(p.Key));
                var expected = new SitePaletteOption(p.Key, p.Name,p.Light.Bg, p.Light.Ink, p.Light.Primary, p.Light.Accent,
                    p.Dark.Bg);
                Assert.True(expected == o, $"{theme.Key}/{p.Key}: SitePaletteKeys satırı {expected} olmalı, {o} yazılı");
                foreach (var hex in new[] { p.Light.Bg, p.Light.Surface, p.Light.Ink, p.Light.Primary, p.Dark.Bg,
                             p.Dark.Surface, p.Dark.Ink, p.Dark.Primary })
                    Assert.Matches("^#[0-9a-f]{6}$", hex);
            }
        }
    }

    [GeneratedRegex(@"var\(--p-[\w-]+\)")]
    private static partial Regex PrimitiveRef();

    /// <summary>
    /// Primitive bloğundan SONRA <c>var(--p-…)</c> yalnız <c>:root</c>'taki palet token yedeklerinde
    /// (<see cref="SitePaletteCss.SchemeTokenNames"/> + <see cref="SitePaletteCss.FixedTokenNames"/>) ya da gerekçeli
    /// muafiyetlerde (<see cref="PrimitiveExemptions"/>) geçebilir. Slot kuralları (<c>.marka img</c> …) ve bileşen
    /// token'ları (<c>--board-*</c>, <c>--stage-*</c>, <c>--logo-plate</c>, <c>--field-bg</c>, <c>--line-soft</c> …)
    /// primitive'e doğrudan bağlanırsa palet onları değiştiremezdi.
    /// </summary>
    [Theory]
    [MemberData(nameof(Themes))]
    public void Primitive_yalniz_palet_yedeklerinde_ve_gerekceli_muafiyetlerde(string key)
    {
        var allowed = SitePaletteCss.SchemeTokenNames.Concat(SitePaletteCss.FixedTokenNames)
            .Concat(PrimitiveExemptions.Keys).ToHashSet(StringComparer.Ordinal);
        var violations = PrimitiveUses(ReadCss(ThemeFile(SiteThemes.Resolve(key))))
            .Where(u => u.Selector != ":root"
                        || !(allowed.Contains(u.Property) || u.Property.StartsWith("--scene-", StringComparison.Ordinal)))
            .Select(u => $"{u.Selector} {{ {u.Property}: …{u.Reference} }}")
            .ToList();
        Assert.True(violations.Count == 0, $"{key}: primitive'e doğrudan bağlı: " + string.Join(" | ", violations));
    }

    /// <summary>İlk (primitive) <c>:root</c> bloğundan sonraki her <c>var(--p-…)</c>: hangi seçicide, hangi özellikte.</summary>
    private static List<(string Selector, string Property, string Reference)> PrimitiveUses(string css)
    {
        var start = css.IndexOf(":root", StringComparison.Ordinal);
        var rest = css[(css.IndexOf('}', start) + 1)..];
        var uses = new List<(string, string, string)>();
        foreach (Match m in PrimitiveRef().Matches(rest))
        {
            var declStart = Math.Max(rest.LastIndexOf('{', m.Index), rest.LastIndexOf(';', m.Index)) + 1;
            var property = rest[declStart..m.Index].Split(':')[0].Trim();
            var open = rest.LastIndexOf('{', m.Index);
            var selStart = Math.Max(rest.LastIndexOf('}', open), rest.LastIndexOf('{', open - 1)) + 1;
            uses.Add((rest[selStart..open].Trim(), property, m.Value));
        }
        return uses;
    }

    /// <summary>Kendi kendini denetler: tarayıcı gerçekten seçiciyi ve özelliği buluyor mu (slot kuralı, bileşen
    /// token'ı, koyu bloktaki semantik token).</summary>
    [Fact]
    public void Primitive_tarayicisi_secici_ve_ozelligi_bulur()
    {
        const string css = ":root{--p-a:#fff}:root{--bg:var(--p-a);--board-bg:var(--p-a)}.x{background:var(--p-a)}"
                           + "@media (prefers-color-scheme: dark){:root{--focus:var(--p-a);--danger:var(--p-a)}}";
        Assert.Equal(
            [(":root", "--bg"), (":root", "--board-bg"), (".x", "background"), (":root", "--focus"), (":root", "--danger")],
            PrimitiveUses(css).Select(u => (u.Selector, u.Property)));
    }

    // Keys of removed themes are PERMANENT aliases (shared ?tema= links, a PUT of an old client) and lead straight to a
    // theme of today. They are not valid values: they cannot be stored again and do not show up in the ERP.
    [Theory]
    [InlineData("anahtar", "ufuk")]
    [InlineData("tarife", "ufuk")]
    [InlineData(" Pazar ", "ufuk")]
    [InlineData("kiyas", "tabela")]
    [InlineData("KONTUAR", "tabela")]
    [InlineData(" Rota", "tabela")]
    [InlineData("paket", "kadran")]
    [InlineData(" VITRIN ", "kadran")]
    [InlineData("ufuk", "ufuk")]
    [InlineData("tabela", "tabela")]
    [InlineData("kadran", "kadran")]
    [InlineData("otopark", "otopark")]
    public void Old_key_is_normalized_to_todays_key(string input, string expected)
    {
        Assert.Equal(expected, SiteThemeKeys.Normalize(input));
        Assert.True(SiteThemes.IsKnown(input));
        Assert.Equal(expected, SiteThemes.Resolve(input).Key);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("tarife2")]
    [InlineData("kontuar;}")]
    [InlineData("mavi")]
    public void Bilinmeyen_anahtar_normalize_edilmez(string? input)
    {
        Assert.Null(SiteThemeKeys.Normalize(input));
        Assert.False(SiteThemes.IsKnown(input));
        Assert.Equal("ufuk", SiteThemes.Resolve(input).Key);
    }

    [Fact]
    public void Eski_anahtarlar_gecerli_listede_yok_ve_esleme_yalniz_gecerli_anahtara_gider()
    {
        Assert.Equal(new Dictionary<string, string>
            {
                ["anahtar"] = "ufuk", ["pazar"] = "ufuk", ["tarife"] = "ufuk",
                ["kiyas"] = "tabela", ["rota"] = "tabela", ["kontuar"] = "tabela",
                ["paket"] = "kadran", ["vitrin"] = "kadran",
            },
            SiteThemeKeys.LegacyAliases.ToDictionary(x => x.Key, x => x.Value));
        Assert.All(SiteThemeKeys.LegacyAliases.Keys, k => Assert.DoesNotContain(k, SiteThemeKeys.All));
        Assert.All(SiteThemeKeys.LegacyAliases.Values, v => Assert.Contains(v, SiteThemeKeys.All));
    }

    // Slot imzaları SÖZLEŞMEDİR (README): DynamicComponent eksik/yanlış adlı parametreyi ÇALIŞMA ANINDA reddeder.
    // The six slot components of every theme carry exactly this [Parameter] set; a new theme that differs fails here.
    private static readonly Dictionary<string, (string Name, Type Type)[]> SlotParameters = new()
    {
        ["Card"] = [("Card", typeof(ListingCard)), ("Dates", typeof(StayDates))],
        ["Header"] = [("Branding", typeof(FleetBranding)), ("Nav", typeof(IReadOnlyList<SiteLink>))],
        ["Footer"] =
        [
            ("Branding", typeof(FleetBranding)), ("Pages", typeof(IReadOnlyList<SiteLink>)),
            ("LegalPages", typeof(IReadOnlyList<SiteLink>)),
        ],
        ["Home"] = [("Model", typeof(HomeModel))],
        ["Fleet"] = [("Model", typeof(FleetModel))],
        ["DetailHero"] = [("Model", typeof(DetailHeroModel))],
    };

    [Theory]
    [MemberData(nameof(Themes))]
    public void Theme_carries_the_six_slots_with_contract_signatures(string key)
    {
        var theme = SiteThemes.Resolve(key);
        var slots = new Dictionary<string, Type>
        {
            ["Card"] = theme.Card, ["Header"] = theme.Header, ["Footer"] = theme.Footer,
            ["Home"] = theme.Home, ["Fleet"] = theme.Fleet, ["DetailHero"] = theme.DetailHero,
        };
        Assert.Equal(SlotParameters.Keys.Order(), slots.Keys.Order());
        foreach (var (slot, type) in slots)
        {
            Assert.True(typeof(Microsoft.AspNetCore.Components.IComponent).IsAssignableFrom(type), $"{key} {slot}: bileşen değil");
            var declared = type.GetProperties()
                .Where(p => p.IsDefined(typeof(Microsoft.AspNetCore.Components.ParameterAttribute), inherit: true))
                .Select(p => (p.Name, p.PropertyType))
                .OrderBy(p => p.Name, StringComparer.Ordinal)
                .ToList();
            var expected = SlotParameters[slot].OrderBy(p => p.Name, StringComparer.Ordinal).ToList();
            Assert.True(expected.SequenceEqual(declared),
                $"{key} {slot} ({type.Name}) parametreleri: " + string.Join(", ", declared.Select(d => $"{d.Name}:{d.PropertyType.Name}")));
        }

        // Her tema KENDİ bileşenlerini taşır (başka temanın bileşenine düşmek dağıtımı test etmez).
        Assert.Equal(6, slots.Values.Distinct().Count());
        Assert.All(SiteThemes.All.Where(t => t != theme), other =>
            Assert.Empty(slots.Values.Intersect([other.Card, other.Header, other.Footer, other.Home, other.Fleet, other.DetailHero])));
    }

    [GeneratedRegex("^[a-z][a-z0-9-]*$")]
    private static partial Regex ExtraNameFormat();

    /// <summary>
    /// Scene colours (<see cref="SchemeColors.Extras"/>, <c>--scene-*</c>): every palette of a theme declares the SAME names
    /// in both schemes (a missing one would keep the colour of another palette or of the daylight) with an exact hex
    /// value; the css fallbacks equal the default palette. The palette block gives no contrast guarantee here, so every
    /// "x-ink" is measured on "x". Contrast by the test's own WCAG formula.
    /// </summary>
    [Theory]
    [MemberData(nameof(Themes))]
    public void Scene_colours_are_complete_and_text_on_them_keeps_AA(string key)
    {
        var theme = SiteThemes.Resolve(key);
        var names = theme.DefaultPalette.Light.Extras.Keys.Order(StringComparer.Ordinal).ToList();
        Assert.All(names, n => Assert.Matches(ExtraNameFormat(), n));
        foreach (var palette in theme.Palettes)
        foreach (var (scheme, mode) in new[] { (palette.Light, "light"), (palette.Dark, "dark") })
        {
            Assert.Equal(names, scheme.Extras.Keys.Order(StringComparer.Ordinal));
            Assert.All(scheme.Extras.Values, v => Assert.Matches("^#[0-9a-f]{6}$", v));
            foreach (var ink in names.Where(n => n.EndsWith("-ink", StringComparison.Ordinal)))
            {
                var c = Contrast(scheme.Extras[ink], scheme.Extras[ink[..^"-ink".Length]]);
                Assert.True(c >= 4.5, $"{key}/{palette.Key} {mode}: {ink} = {c:0.00}");
            }
        }

        var css = ReadCss(ThemeFile(theme));
        foreach (var (dark, scheme) in new[] { (false, theme.DefaultPalette.Light), (true, theme.DefaultPalette.Dark) })
        foreach (var (name, value) in scheme.Extras)
            Assert.Equal(value, ResolveHex(Tokens(css, dark), "--scene-" + name));
        // A scene token that no palette declares would leave the property without a value.
        Assert.All(SceneToken().Matches(css).Select(m => m.Groups[1].Value).Distinct(), n => Assert.Contains(n, names));
    }

    [GeneratedRegex(@"--scene-([a-z0-9-]+)")]
    private static partial Regex SceneToken();

    /// <summary>Font files on disk are the ones the themes register: a font that no theme uses any more is deleted.</summary>
    [Fact]
    public void Every_font_file_belongs_to_a_theme()
    {
        var onDisk = Directory.GetFiles(Path.Combine(CssDir(), "..", "fonts"), "*.woff2").Select(f => "fonts/" + Path.GetFileName(f));
        Assert.Equal(SiteThemes.All.SelectMany(t => t.Fonts).Select(f => f.File).Distinct().Order(StringComparer.Ordinal),
            onDisk.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Base_css_renk_literali_icermez()
    {
        var hits = ColorLiteral().Matches(ReadCss("base.css")).Select(m => m.Value).ToList();
        Assert.True(hits.Count == 0, "base.css renk literali: " + string.Join(", ", hits));
    }

    [Theory]
    [MemberData(nameof(Themes))]
    public void Tema_tum_tokenlari_tanimlar_ve_literaller_yalniz_primitive_blokta(string key)
    {
        var css = ReadCss(ThemeFile(SiteThemes.Resolve(key)));
        foreach (var token in SemanticTokens.Concat(ComponentTokens))
            Assert.True(Regex.IsMatch(css, Regex.Escape(token) + @"\s*:"), $"{key}: {token} tanımlı değil");

        // İlk :root bloğu primitive; ondan SONRA renk literali yok.
        var start = css.IndexOf(":root", StringComparison.Ordinal);
        Assert.True(start >= 0, $"{key}: :root yok");
        var end = css.IndexOf('}', start);
        var rest = css[(end + 1)..];
        var hits = ColorLiteral().Matches(rest).Select(m => m.Value).ToList();
        Assert.True(hits.Count == 0, $"{key}: primitive bloğu dışında renk literali: " + string.Join(", ", hits));
    }
}
