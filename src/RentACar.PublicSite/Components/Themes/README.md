# Site temaları — sözleşme

Halka açık firma sitesi dört temadan birini kullanır: `ufuk` (varsayılan), `tabela`, `kadran`, `otopark`. Sayfalar
veriyi toplar, **tema yalnız çizer**; hangi bölümün basılacağına, sırasına ve yazılarına **firma** karar verir
(ERP: `/app/site-design`). Bu belge bir temayı yazmak için gereken her şeyi içerir.

Kod İngilizce yazılır (sınıf, özellik, css sınıfı, yorum, test adı). Türkçe kalan: ekranda görünen metinler ve zaten var
olan alan adları (`Baslik`, `GunlukFiyat`, `SiteFacts` alanları, `bas`/`bit`/`sube` gibi form alanları).

| Anahtar | Dünya | Kime |
|---|---|---|
| `ufuk` | Tek bir yolculuk: gün doğumundan geceye uzanan kesintisiz yol | Sahil/tatil bölgesi |
| `tabela` | Dev otoyol levhaları: her sınıfın kendi şeridi ve levhası | Havalimanı, şehirler arası |
| `kadran` | Gösterge paneli: fiyatlar kadranda, araçlar vites kolunda | Hız ve netlik isteyen, üst segment |
| `otopark` | Sitenin tamamı kuşbakışı otopark: fiyatlar yere boyalı | Şehir içi, karışık filo |

## Bir temanın dosyaları (yalnız bunlara dokunulur)

| Dosya | İçerik |
|---|---|
| `Components/Themes/<Ad>/<Ad>{Header,Footer,Home,Fleet,Card,DetailHero}.razor` | Altı kayıtlı slot |
| `Components/Themes/<Ad>/<Ad>Hero.razor` | Karşılama alanı; slot değil, `<Ad>Home`'un iç bileşeni (imzası temaya ait) |
| `Components/Themes/<Ad>/<Ad>Theme.cs` | Kayıt: bileşenler, css yolu, yazı tipleri, önyükleme |
| `Components/Themes/<Ad>/<Ad>Palettes.cs` | Dört renk seti |
| `wwwroot/css/tema-<ad>.css` | Temanın bütün stili |
| `wwwroot/fonts/…` | Temanın kendi yazı tipleri + lisans dosyası |
| `Application/TenantSettings/SitePaletteKeys.<Ad>.cs` | Aynı setlerin ERP kartı için özeti |

Temaya özgü yeni alt bileşen aynı klasöre konur. css sınıfı öneki: `uf-`, `tb-`, `kd-`, `op-`. Ortak dosyalar (`base.css`,
`Components/Shared`, `SlotModels.cs`, `HomeContent.cs`, sayfalar, testler) dört temanın ortağıdır; birini değiştirmek
gerekiyorsa bu ayrı bir iştir. Aynı temanın iki dosyası (set ve `SitePaletteKeys.<Ad>.cs`) birlikte değişir.

## Slotlar

Parametre adları ve tipleri **sabittir** (yapısal test).

| Slot | Parametre | Nerede basılır |
|---|---|---|
| Header | `Branding` : `FleetBranding?`, `Nav` : `IReadOnlyList<SiteLink>` | Her sayfa |
| Footer | `Branding`, `Pages`, `LegalPages` : `IReadOnlyList<SiteLink>` (boş liste → sütun basılmaz) | Her sayfa |
| Home | `Model` : `HomeModel` | Ana sayfanın gövdesi |
| Fleet | `Model` : `FleetModel` | Ana sayfa, `/musaitlik`, detaydaki benzer araçlar, 404 (`Model.Placement`) |
| Card | `Card` : `ListingCard`, `Dates` : `StayDates?` | Fleet'in içinde (`<ThemedCard>` ya da kendi bileşeni) |
| DetailHero | `Model` : `DetailHeroModel` | İlan detayının üst bölümü |

Diğer sayfalar (iletişim, SSS, blog, içerik sayfası, talep formu, 404) ortak markup'tır; tema onları **css ile** kendi
dünyasına katar. Sayfa kabuğu: `<div class="page" data-tema="ufuk" data-page="home|inner">`.

### HomeModel

| Alan | Anlam |
|---|---|
| `Welcome` : `WelcomeArea` | `Title` (hiç boş değil), `CustomTitle` (firma yazdıysa), `Subtitle` (null olabilir), `Image` (null olabilir) |
| `Sections` : `IReadOnlyList<HomeSection>` | Basılacak bölümler, **firmanın sırasıyla**; gizli ve verisi olmayan bölüm listede yoktur |
| `Fleet` : `FleetModel` | Filo bölümünde olduğu gibi `<ThemedFleet>`'e verilir |
| `Cards` | Yayındaki ilanların ham hâli (ör. en düşük fiyat) |
| `Faq`, `FaqCount` | Tüm sorular ve ana sayfada GÖRÜNECEK adet (JSON-LD ile aynı; değiştirilmez) |
| `Posts` | Blog yazıları, yeniden eskiye |
| `Branches`, `BranchNames` | Şubeler (`BranchOffices.Build`) ve arama formunun seçenekleri |
| `Branding`, `BrandName`, `Area`, `TermsPage`, `Pages` | Firma bilgisi, ad, hizmet bölgesi, koşullar sayfası, içerik sayfaları; hepsi boş olabilir |
| `Anchor(kind)` | Sayfa içi bağlantı (`#fleet`); bölüm basılmıyorsa null → bağlantı da basılmaz |

### Bölümler

`HomeSection`: `Kind`, `Title`, `Text`, `Image`, `Id`, `TitleId`, `Paragraphs` (boş satırdan bölünmüş), `Steps`.

| `Kind` | Veri | Firmanın girdiği |
|---|---|---|
| `Welcome` | `Model.Welcome` | Başlık (≤120), alt başlık (≤300), görsel. Hep ilk ve görünür; `Sections` içinde **gelmez** |
| `Announcement` | `Paragraphs` | Başlık, metin |
| `Fleet` | `Model.Fleet` | Başlık, metin |
| `HowItWorks` | `Steps` (paragraf = adım, ilk satırı adım başlığı) | Başlık, metin |
| `Terms` | `SiteFactsText.Lines(Model.Branding?.Facts)`, `Model.TermsPage` | Başlık, metin |
| `About` | `Paragraphs`, `Image` | Başlık, metin, görsel |
| `Reviews` | `SiteFactsText.Rating/RatingNote/RatingMonth`, `Facts.GoogleProfilUrl` | Başlık, metin |
| `Branches` | `BranchOffices.Build(Model.Branches, Model.Branding, max)` | Başlık, metin |
| `Blog` | `Model.Posts` | Başlık, metin |
| `Faq` | `Model.Faq`, `Model.FaqCount` | Başlık, metin |
| `Contact` | Kapanış çağrısı | Başlık, metin |

Kurallar:

1. `Sections` baştan sona gezilir; sıra değiştirilmez, bölüm atlanmaz. Her sıra güzel görünmelidir: komşuya bağlı süs
   (ör. "filonun altındaki yol") css'te `section + section` gibi genel kuralla ya da bölümün kendi içinde çözülür.
2. Her bölümün `Title`, `Text` ve varsa `Image` alanı basılır (başlık + paragraflar için `<SectionHead Section="s" />`).
3. Temanın çizmediği tür `<DefaultSection Section="s" Model="Model" />` ile basılır; `switch`'te `default` şarttır.
4. Kök öğe `<section id="@s.Id" aria-labelledby="@s.TitleId">`; başlığın `id`'si `@s.TitleId`. Bölümler `<main>`'in
   doğrudan çocuğudur, sarmalayıcı öğe yok.
5. Sayfada tek `h1` vardır: karşılama başlığı (`Welcome.Title`); detayda ilan adı.
6. Yüklenen görselin boyutu bilinmez: `<SectionImage>` ya da `aspect-ratio` + `object-fit: cover`. **Görselsiz hâl tam
   görünmelidir**; çoğu firma görsel yüklemez.

### FleetModel, ListingCard, DetailHeroModel

```csharp
record FleetModel(IReadOnlyList<ListingCard> Cards, FleetPlacement Placement)   // Home | Availability | Similar | NotFound
{ StayDates? Dates; FleetSummary? Summary; string? Notice; FleetEmptyState? Empty; SiteFacts? Facts; FleetFilterModel? Filter; }

record ListingCard(string Slug, string Baslik, Guid? CoverPhotoId, string? YearRange, decimal GunlukFiyat, bool KdvDahil,
    IReadOnlyList<FeatureItem> Features, int VehicleCount, int? Days, decimal? Total, string QuoteUrl, string? Badge, bool Priority)
{ string DetailUrl; string? WhatsAppLink; IReadOnlyList<FeatureItem> AllFeatures; decimal? AylikToplam; }

record DetailHeroModel(FleetShowcaseDetail Listing, IReadOnlyList<DetailRate> Rates, string QuoteUrl, IReadOnlyList<string> BranchNames)
{ string? MetaLine; string? WhatsAppLink; FleetBranding? Branding; string VatText; }
```

- Bölüm başlığını çağıran basar; Fleet özet, uyarı, süzgeç ve listeyi ya da `Empty`'yi basar. `Live` → `role="status"`.
- `Filter` doluysa **her zaman** `<FleetFilterForm Filter="…" />` basılır, sonuç boşken de (süzgeç geri alınabilsin).
- Ana sayfada bütün filo gelir (1, 4 ya da 40+). Tema bir üst sınır koyar ve kalanı `/musaitlik`'e bağlar.
- `Days`/`Dates` null iken "müsait" denmez; fiyat günlüktür. Doluysa `Total` seçilen günlerin toplamıdır.
- `Priority` işaretli kartın görseli tembel yüklenmez (`fetchpriority="high"`). Görsel: küçük
  `VehiclePhotoUrls.Thumb(id)`, büyük `.Medium(id)`, ikisi birden `.SrcSet(id)` + `sizes`. Yüklenen aslı (`/foto/{id}`) sayfaya
  konmaz; yayındaki her ilanın fotoğrafı vardır ama `CoverPhotoId` tipi
  boş olabilir → `<VehicleSilhouette />`.
- Sınıf (`sinif`), vites, yakıt, koltuk: `FleetFilter.ValueOf(card.AllFeatures, "sinif")`; yoksa null. Sınıf ilan
  özelliğinden gelir ve **çoğu firmada girilmemiştir**: sınıfa dayanan parçanın yedeği olmalı. Süzülmüş liste adresi
  `/musaitlik?sinif=SUV` (değer `Uri.EscapeDataString` ile).
- DetailHero kendi `wrap`'ini basar; tarih formu `<SearchForm Action="/musaitlik" Listing="@Model.Listing.Slug" … />`.
  Tarife satırları (`Rates`) o gün aralığının GÜNLÜK fiyatıdır, hesaplanmış gelir; tema hesap yapmaz.

### Ortak bileşenler ve yardımcılar

| Ad | Kullanım |
|---|---|
| `SearchForm` | Arama formu; **kendi formunu yazma**. `Branches`, `Listing`, `Inline`, `ButtonText` |
| `BrandMark` | Logo ya da ad: `Name`, `LogoVersion` |
| `SectionHead`, `SectionImage`, `DefaultSection` | Bölüm başlığı + metni; görsel (`Class`, `Sizes`, `Priority`); hazır bölüm |
| `FaqSection`, `PostList`, `CtaSection`, `TrustSection` | Hazır parçalar |
| `FleetFilterForm`, `FleetFilter` | Süzgeç formu; `ValueOf`, `SpecLine(card)` ("Manuel, Dizel, 5 kişilik") |
| `VehicleSilhouette` | Fotoğrafsız ilan |
| `SiteFactsText` | Firma beyanları: `Lines` (etiket + metin), `Short`, `Chips`, `Founded`, `Rating`, `RatingNote`, `RatingMonth` |
| `BranchOffices` | `Ordered`, `Build`, `TodayHours(branch, SiteDate.TodayDayOfWeek)` (yalnız metinden kesin okunuyorsa) |
| `ContactLinks.From(Branding)` | `Phone`, `TelLink`, `WaLink`, `Email`; her biri null olabilir |
| `PriceText` | Para biçimi; elle biçimleme yok |

### Değişmez kurallar

- **T1 — Firma adına söz verilmez.** "Ücretsiz iptal", "7/24", "en ucuz" gibi cümle yalnız firmanın girdiği alandan gelir.
- **T2 — Veri yoksa öğe yok.** Boş kutu, "—" ya da örnek metin basılmaz. Marka adı bile boş olabilir.
- **JS yok**; `<script>`, `on…` özniteliği ve dış kaynak yok. CSP: `script-src 'self'`, `font-src 'self'`,
  `img-src 'self' data:`. Açılır menü `<details>` ile. Çizimler satır içi SVG, renkleri token'dan.
- **Arama formu ilk karede kullanılabilir**: giriş animasyonu formu ya da metni gizlemez, geciktirmez. Hareket serbest ama
  hiçbir içerik onu beklemez; `prefers-reduced-motion: reduce` altında durur.
- Ham `FleetBranding.AccentColor` / `Palette` hiçbir yere basılmaz; yalnız `SitePaletteCss` çıktısı basılır (CSS enjeksiyonu).
- SEO (başlık, meta, JSON-LD, breadcrumb) sayfada kalır.
- `/rezervasyon-talebi?bas&bit&kurumsal=1` kurumsal teklif başlığıyla açılır; serbest metin adrese yazılmaz (KVKK).

## CSS

Sayfaya `base.css` + aktif temanın dosyası, ardından **palet bloğu** yüklenir.

- `base.css`: reset, düzen, erişilebilirlik ve ortak bileşenlerin yapısı. Renk literali yok.
- `tema-<ad>.css`: **ilk** `:root` bloğu primitive'ler (`--p-…`; renk literali yalnız burada), sonra semantik ve bileşen
  token'ları, koyu şema ezmeleri, tema stilleri.
- Primitive'e yalnız palet ve sahne yedekleri ile test içindeki gerekçeli muafiyetler (`PrimitiveExemptions`: `--danger`,
  `--ok`, `--shadow-*`, `--wa-*`) bağlanır. Geri kalan her şey semantik token kullanır ki set değişince site değişsin;
  ara tonlar `color-mix(in oklab, …)` ile.

Palet token'ları (açık ve koyu şema için ayrı): `--bg --bg-alt --surface --surface-raised --ink --ink-muted --ink-subtle
--line --line-strong --brand --on-brand --brand-fill --on-brand-fill --brand-text --brand-soft --accent --accent-ink`. Şemadan bağımsız: `--day-bg
--day-ink --night-bg --night-ink`. Blok `color-scheme`'i de yazar.

Her tema ayrıca hepsini tanımlar: `--brand-ink --focus --danger --ok --font-display --font-body --step--1 … --step-5
--space-1 … --space-8 --radius-s --radius-m --radius-l --shadow-1 --shadow-2 --measure` ve `--btn-bg --btn-ink --btn-radius
--card-bg --card-radius --card-border --field-bg --field-border --price-ink --price-mark`.

**Kontrast güvencesi** (üretici, tutmayan rengi düzeltir): 4.5:1 — ink / bg, surface, bg-alt, surface-raised; ink-muted ve
ink-subtle / bg, surface, bg-alt; brand-text / bg, surface, brand-soft; on-brand / brand; on-brand-fill / brand-fill; accent-ink / accent. 3:1 — brand /
bg, surface. Listede olmayan çift güvencede **değildir**: ör. `--brand-text` `--accent` üstünde kullanılmaz.

**Firmanın rengi:** `--brand` çizgi ve yazısız şekil içindir, gerekirse koyulaşır ya da açılır (3:1). Düğme gibi yazılı
dolgular `--brand-fill` + `--on-brand-fill` kullanır; bu renk firmanın seçtiğinin aynısıdır (sarı sarı kalır). Zeminle 3:1
güvencesi olmadığı için kenarı `--btn-edge: var(--brand)` ya da temanın kendi çizgisi çizer. `--btn-bg`'yi değiştiren blok
`--btn-edge`'i de yazar.

**Yatay taşma** (320 px dahil): ızgara izi `minmax(0, Nfr)`, çıplak `1fr` yok; `grid-template-areas` yazan kural sütununu da
yazar; dönen öğe varsa `main { overflow-x: clip }`; 45+ harfli firma adı ve ilan adı bölünebilir.

Yalnız ana sayfada üst barı görselin üstüne bindirmek için: `.page[data-page="home"] …`.

## Renk setleri

Bej, krem, kum, kahverengi ve ılık gri yasaktır; koyu şemada da (`SitePaletteNoBeigeTests`). Sıcak ton ancak canlıysa girer
(sarı, turuncu, kırmızı).

```csharp
public static readonly SitePalette Ege = new("ege", "Ege",
    new SchemeColors(Bg, Surface, Ink, Primary, Accent) { Extras = Scene(…) },    // açık
    new SchemeColors(…) { Extras = Scene(…) });                                    // koyu
```

- Anahtar kalıcıdır (veritabanı + adres), tema içinde tekildir; **ilk set varsayılandır**. Renkler küçük harf `#rrggbb`.
- `Accent` null → vurgu ana rengi izler. İkincil tonlar türetilir; istenirse `BgAlt SurfaceRaised InkMuted InkSubtle Line
  LineStrong AccentInk` elle verilir (yine güvenceden geçer).
- `DarkInLightMode = true`: açık şeması da koyu olan set (bugün hiçbir temada yok). O sette `--day-*` "açık levha" anlamı taşımaz; şemaya göre
  değişen tema token'ları `light-dark(a, b)` ile yazılır.
- Firma kendi ana rengini seçebilir; `Primary`'yi iki şemada da ezer. Tasarım yabancı bir ana renkle de ayakta kalmalı.
- **Sahne renkleri** (`Extras`: ad → `#rrggbb`) `--scene-<ad>` olarak iki şemada da basılır; geçersiz ad ya da değer
  basılmaz. Firmanın ana rengi bunları değiştirmez. **Kontrast güvencesi yoktur.** Üstüne yazı gelen `x` rengi için `x-ink`
  adlı renk tanımlanır; bu çift testte her set × iki şema 4.5:1 ölçülür. Bir temanın bütün setleri iki şemada da aynı
  adları taşır. Başka bir yazı/zemin çifti gerekirse teste satır eklenir.
- `SitePaletteKeys.<Ad>.cs` satırları ve `tema-<ad>.css` yedekleri setlerle aynı değerdedir (test uyuşmazlığı yazar).

## Yazı tipleri

Kendi barındırılır: `wwwroot/fonts/` altında woff2, `latin` ve `latin-ext` (₺ latin-ext'te) ve lisans dosyası
(`OFL-<Ad>.txt`). `<Ad>Theme.cs` içindeki `Fonts` listesine yazılır; `@font-face`'i `App.razor` basar, css'e yazılmaz. İlk
karede görünen dosyalar `FontPreloads`'a girer. Hiçbir temanın kullanmadığı dosya klasörde kalmaz (`Every_font_file_belongs_to_a_theme`).

## Seçim, önizleme, eski anahtarlar

- Çözüm sırası (`ThemeAccessor`): önizleme → firmanın kaydı → temanın varsayılanı.
- `?tema=<anahtar>&palet=<set>&renk=%23rrggbb`: yalnız o istekte geçerli, `noindex`, kanonik adres değişmez, 404 sayfası da
  taşır. Geçersiz değer yok sayılır; başka temanın seti varsayılana düşer.
- `?taslak=<kimlik>`: paneldeki "Kaydetmeden önizle". Bölüm yazıları, sırası ve gizlemesi `SiteDesignDrafts`'tan gelir (kiracı
  başına bir satır, 1 saat); yayındaki site değişmez.
- Eski anahtarlar kalıcı eş anlamlıdır (`SiteThemeKeys.LegacyAliases`): `anahtar`, `pazar`, `tarife` → `ufuk`; `kiyas`,
  `rota`, `kontuar` → `tabela`; `paket`, `vitrin` → `kadran`. Kayıtlı değerleri `MoveSitesToTheFourNewThemes` taşıdı.
- Yeni tema eklemek: klasör + css + `SiteThemeKeys.All` + `SiteThemes.All` + `SitePaletteKeys.ByTheme`; SPA'da `SITE_THEMES`
  (`features/system/site-design/site-design-model.ts`) ve i18n `sistem.siteDesign.theme.<anahtar>.{name,description}`.

## Çalıştırma ve denetim

```bash
dotnet build src/RentACar.PublicSite
ConnectionStrings__Default='<racar_app bağlantısı>' ASPNETCORE_URLS=http://localhost:5321 \
  dotnet run --no-build --project src/RentACar.PublicSite
```

Firma, istek adresinden bulunur: `TenantDomains`'te adresin (ör. `kordon.localhost`) satırı olmalı ve firmanın web sitesi
modülü açık olmalı. Fotoğrafı olmayan ilan yayına çıkmaz; "fotoğrafsız site" ilanı da görseli de olmayan firmadır. Tarihsiz,
tarihli (`/musaitlik?bas=2027-01-10&bit=2027-01-13`), 1 / 4 / 40+ ilan, ilansız firma, 45+ harfli ad; açık + koyu; 1440, 390
ve 320 px denenir. Yatay taşma ölçümü (CI'da yok):

```bash
node scripts/site-tasma.mjs --genislik 320,390,768,1440 'http://kordon.localhost:5321/?tema=ufuk'
```

Testler (gerçek PostgreSQL):

```bash
dotnet test tests/RentACar.IntegrationTests --filter "FullyQualifiedName~PublicSite|FullyQualifiedName~SitePalette"
```

`PublicSiteThemeContractTests` şunları kilitler: slot imzaları, token tamlığı, literal ve primitive kuralı, css yedekleri,
sahne renkleri, setler ↔ ERP satırları, taşma kuralları, yazı tipi dosyaları; her temada bütün sayfalar, firmanın bölüm
sırası/başlığı/metni/görseli, dolu ve boş firma bilgisi, süzgeç, önizleme. `SitePaletteCssTests`: kontrast güvencesi (her set
× iki şema × 216 yabancı ana renk) ve enjeksiyon. Test, markup'ı değil davranışı ölçer: css sınıfı ve düzen serbesttir.
