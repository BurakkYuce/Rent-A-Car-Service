# AGENTS.md — RentACar.Frontend

Angular 21.2 SPA, `/app/` altında servis edilir. Bu dosya bu klasörde çalışan her ajan/geliştirici için
kısa kurallardır; genel bağlam kökteki `CLAUDE.md`.

## Kurallar (lint/tip kapısı zorlar)

- **Katmanlar:** `src/app/core/` (altyapı, saf yardımcılar) ve `src/app/shared/` (ortak bileşenler)
  `src/app/features/`'ı içe aktaramaz. Özellikler core/shared'i kullanır, tersi yok. Takma adlar:
  `@core/*`, `@shared/*`, `@features/*`.
- **OnPush:** her bileşen `ChangeDetectionStrategy.OnPush`. Uygulama zoneless
  (`provideZonelessChangeDetection`); `zone.js` eklenmez, durum signal ile taşınır.
- **`any` yasak.** Bilinmeyen veri `unknown` + daraltma.
- **Türkçe güvenli metin:** ham `toLowerCase()`/`toUpperCase()`, argümansız `toLocale*Case()` ve
  `lowercase`/`uppercase`/`titlecase` pipe'ları yasak ("I/ı", "İ/i" bozulur, arama kaçar).
  `@core/text/tr-normalize` (`trLowerCase`, `trUpperCase`, `trNormalize`) kullanın.
- **Yalnız göreli URL:** `src/` içinde `http(s)://` ile başlayan metin yasak. XSRF header'ı yalnız
  göreli URL'lere eklenir; CSP `connect-src 'self'`. **Tek istisna — harici paylaşım (F4.3b):**
  `src/app/shared/external-links.ts` içinde YALNIZ `https://wa.me/` ve Gmail taslak kökü
  (`https://mail.google.com/mail/?view=cm&fs=1`) yazılabilir (lint seçicisi bu iki kökü birebir tanır; başka
  mutlak adres o dosyada da hata). Gerekçe: bunlar API çağrısı değil, kullanıcının yeni sekmede açtığı gezinme
  bağlantısıdır (`window.open`, `noopener`) — XSRF/`connect-src` kapsamına girmez; dosya `@angular/common/http`
  ve `@core/api/*` içe aktaramaz (lint). Yeni dış bağlantı gerekiyorsa kök bu dosyaya + lint seçicisine eklenir.
- **CSP `script-src 'self'`:** inline script/handler yok. Bu yüzden production'da
  `inlineCritical: false` ve `fonts.inline: false`; fontlar self-host.
- **Ekran metni Türkçe**, `lang="tr"`; kodun tamamı İngilizce (`CLAUDE.md` §2).

## Tasarım sistemi

- **Tasarım dili "Yol"** — ÖNCE `docs/tasarim/TASARIM-DILI.md` (kısa kural kitabı: ilkeler, token katmanları,
  durum sözlüğü, bileşen/düzen kullanımı, yap/yapma, ekran kalıpları); hedef görünüm `docs/tasarim/referans/`. Renk = durum. Sayfa başlığı
  `rc-sayfa-bandi` (gövdede ikinci `<h1>` yok), gövde global düzen katmanı (`src/styles/_duzen.scss`: `.rc-sayfa`,
  `.rc-bolum`, `.rc-kart`, `.rc-tablo-kap > .rc-duz-tablo`, `.rc-num`…); feature SCSS'te `.sayfa/.ust/.kart/
.tablo/.num/.bolum/.aciklama/.islemler` ya da `.rc-*` tanımlanmaz, `box-shadow` yazılmaz.
- **Stil denetimi** `npm run stil` (`scripts/stil-denetimi.mjs --kati`; `npm run lint` içinde HATA kipi): renk,
  yazı, medya, global sınıf, gölge, plaka-tr, gövde `<h1>` kuralları; bulgu varsa lint kırmızı. Feature dışındaki zorunlu
  istisna gerekçeli `// stil-denetimi: izin — <gerekçe>` yorumuyla (aynı/önceki satır); `features/**` istisna alamaz.
- **Token'lar** `src/styles/_tokenlar.scss`, önek `--rc-*`, üç katman: **ham** `--rc-ham-*` (tema
  bağımsız palet; bileşen stilinde OKUNMAZ) → **anlamsal** (`--rc-zemin`, `--rc-metin`, `--rc-vurgu`,
  `--rc-{basari,uyari,hata,bilgi,notr}-{metin,zemin,kenar}`, `--rc-satir-vurgu`, `--rc-uyari-dolgu`,
  `--rc-golge-katman`…; adlar kalıcı) → **bileşen** (`--rc-kenar-cubugu-*`, `--rc-bant-*`,
  `--rc-tabela-*`, `--rc-plaka-*`, `--rc-tablo-baslik-*`, `--rc-cip-*`; yalnız kendi bileşeninde).
  Ölçü: gövde 14 px, kontrol 34 px (30/40), tablo satırı 36 / liste 46 / panel 42, yarıçap plaka 4 ·
  kontrol 6 · kart 10 · diyalog 12 · tam. Yazı boyutu yalnız ölçekten (`--rc-yazi-2xs…3xl`), boşluk
  4 px ızgarasından (`--rc-bosluk-N` = N × 4 px). Gölge yalnız katmanlarda (`--rc-golge-katman`).
  Bileşen stilinde ham hex/px renk-boyut yazılmaz.
- **Kırılımlar** `src/styles/_kirilim.scss` (`$rc-kirilim-mobil` 900px, `-dar` 600px, `-form` 64rem,
  `-cok-dar` 30rem): bileşen SCSS'inde `@use 'kirilim';` (`includePaths: src/styles`); ham kırılım
  değeri yazılmaz.
- **Tema:** `:root` açık; `prefers-color-scheme: dark` + `:root:not([data-theme=light])` koyu;
  `[data-theme=dark]` her durumda koyu. `TemaServisi` (`@core/theme`) modu yazar/saklar
  (`localStorage` `rc.tema`, yalnız mod — kişisel veri değil) ve kiracı rengini `--rc-kiraci-*`
  değişkenlerine uygular; üstündeki metin ve okunur ton otomatik seçilir.
- **Kontrast kapısı:** `npm run kontrast` iki temada metin ≥ 4.5, kontrol kenarı ve odak ≥ 3 denetler
  (`var(--rc-ham-*)` zincirini çözer; kenar çubuğu, bant, tabela, plaka, tablo başlığı, çip çiftleri
  dahil; `rgba()` token'lar hariç) ve `TEMA_ZEMINLERI` kopyasının SCSS'le aynı olduğunu doğrular. Renk değiştiren PR tabloyu yeşil
  tutmak zorunda (`npm run lint` bunu da koşar).
- **Font:** IBM Plex Sans 400/500/600 (`--rc-font`) + IBM Plex Sans Condensed 600 yalnız plaka
  (`--rc-font-plaka`); self-host woff2 (`src/styles/fonts/`, kaynak `@fontsource/*` devDependency,
  latin + latin-ext; ğ/Ğ/ş/Ş/İ/₺ latin-ext'te, ı/ç/ö/ü latin'de). Sayılar global `tabular-nums`.
- **Biçim:** `@core/format/format` (`formatMoney` → `1.234,56 ₺`, yarım kuruş sıfırdan uzağa;
  `tarihBicimle` → `dd.MM.yyyy`; `formatDateTime` İstanbul saatiyle) ve pipe'ları `para`, `sayi`,
  `tarih`, `tarihSaat` (`@shared/format/format-pipe`). `LOCALE_ID = 'tr'`. Kendi `toFixed`/`Intl`
  biçimi yazılmaz.
- **i18n:** Transloco, tek dil tr. Şablonda `'anahtar' | transloco`, TS'te tipli `translationFunction()`
  (anahtar birliği TÜM dosyalardan). Sözlük ikiye bölünür (çekirdek eki "rota bazlı tembel çeviri"):
  - **Çekirdek** `src/i18n/tr.json` — ilk pakete gömülü; YALNIZ kabuk/core/shared ya da birden çok
    özelliğin ortak metni (`form`, `tablo`, `kabuk`, `oturum`, `geriBildirim`…).
  - **Özellik bloğu** `src/i18n/bloklar/<blok>.json` — ayrı tembel parça, rota `canActivate`'inde bileşenden
    ÖNCE birleşir (`@core/i18n/translation-block`; anahtar yanıp sönmez, hata → parça hatası yolu). Üst düzey
    anahtar → blok eşlemesi TEK yerde: `scripts/i18n-tipleri.mjs` `BLOK_HARITASI`.
  - **Yeni faz/özellik:** (1) `BLOK_HARITASI`'na `<ustAnahtar>: '<blok>'`; (2) metinleri
    `src/i18n/bloklar/<blok>.json`'a (üst düzey anahtar altında) yaz — `tr.json`'a yazılırsa `npm run i18n:tipler`
    taşır; (3) rotaya `canActivate: [ceviriBlogu('<blok>')]` ya da rota dizisine `withTranslationBlock('<blok>', [...])`
    (ör. `rental-form.routes.ts`); başka özelliğin bloğunu kullanan sayfa onu da listeler; (4) `npm run i18n:tipler`.
    Bloğu yüklemeyen rotada anahtar eksik anahtar gibi görünür (geliştirmede `EKSİK: …`) — e2e yakalar.
  - Birim testleri rotadan geçmez: `src/test-providers.ts` (üretilir, `angular.json` `test.providersFile`)
    tüm blokları önyükler. Rota yükleme davranışı `translation-block.spec.ts`'te.
  - `npm run i18n:tipler` üretir/taşır (`translation-keys.ts`, `translation-blocks.ts`, `test-providers.ts`, blok
    sırası); `lint` (`--kontrol`) bayatlığı ve `tr.json`'da kalmış blok anahtarını reddeder.
- **İkonlar:** `<rc-ikon ad="…" />`, Tabler alt kümesi. Yeni ikon: `icon-list.json`'a ekle,
  `npm run ikonlar`. Üretilen `icon-registry.ts` ve `translation-keys.ts` elle düzenlenmez; lint
  bayatlığı yakalar.
- **Primitifler:** sınıf tabanlı `rc-dugme` (`--birincil`, `--hayalet`, `--kucuk`, `--buyuk`,
  `--ikon`, `rc-dugme-grubu`), `rc-rozet` (`--basari|uyari|hata|bilgi`), `rc-iskelet`; bileşen
  `rc-bos-durum`. Yerel `<button>`/`<a>` üstünde kullanılır.

## Veri katmanı

- **HTTP yalnız `ApiIstemcisi`** (`@core/api/api-client`): yol tip düzeyinde `/api/ui/v1/...`,
  `withCredentials`, XSRF (`XSRF-TOKEN` → `X-XSRF-TOKEN`), her hata tipli `ApiHatasi { status, kod,
detay, alanlar? }`. `features/**` içinde `HttpClient` içe aktarımı lint'le yasak. Otomatik yeniden
  deneme yok (`mukerrer`'de kayıt yeniden yüklenir, yeni anahtarla tekrar gönderilmez).
- **Store verisi yalnız `TemelStore<T, P>`** (`@core/data/base-store`): dört durum
  `bos | yukleniyor | hazir | hata`; `switchMap` ile son istek kazanır; hata ASLA boş liste değildir
  ("Kayıt bulunamadı" için `noRecord(durum)`). `features/**/store/**` ve `*.store.ts` içinde ham
  `.subscribe(` lint'le yasak.
- **Ne zaman yüklenir:** sayfanın `providers`'ında `FetchPolicy` (`ilk | sorgu | baglam | elle`);
  bağlam `SESSION_CONTEXT` (F3.3: `SessionService.context`).
- **Liste sorgusu:** `listDefinition({ filtreler, siralanabilir, varsayilanSirala })` + sayfada
  `listQueryUrlSync(tanim)`. URL tek doğruluk kaynağı; bozuk parametre varsayılana düşer,
  `boyut` 1..200, `sirala` beyaz listeden. Yazarken `{ yaziyor: true }` (replaceUrl).
- Katlanır filtre: `<rc-katlanir-filtre>` (`@shared/collapsible-filter`); kap stilsiz, aç/kapa düğmesi `rc-dugme`.
- İlk gerçek liste ekranı: `features/rentals/rental-list` (F4.2) — `listDefinition` + URL senkronu + üç
  `FetchPolicy` bağı (liste, özet, öneriler) + `CollectionAttempt`'lı "Tahsil Et" (`collect-panel.ts`). Yeni liste
  ekranı bu kablolamayı örnek alır.

## Oturum ve geri bildirim

- **Oturum:** `SessionService` (`@core/session/session-service`) — `ben()` (üretilen `MeResponse`), `loggedIn()`,
  `izinVar('FinanceWrite')`, `context()` (= `SESSION_CONTEXT`), `login`, `logout` (tam temizlik: kayıtlı
  temizleyiciler + `rc.*` localStorage/sessionStorage, `rc.tema` hariç), `registerCleanup(fn)` (sekmeler, önbellekler
  çıkışta silinsin diye buraya kaydolur). Kimlik (kiracı|kullanıcı) sayfa açıkken değişirse — başka pencerede başka
  kullanıcı girdi — sayfa Panel'e TAM yenilenir (`adopt`); aynı kimlikte hiçbir şey sıfırlanmaz. Rotalar: `canMatch: [sessionGuard]` ya da `[permissionGuard('FinanceWrite')]`
  (`@core/session/session-guard`); `/giris` `guestGuard`. Dönüş adresi yalnız uygulama içi (`safeReturnUrl`).
- **Hatalar `kod`'a göre** (`sessionInterceptor`, `provideApiClient(sessionInterceptor)`): `oturum_yok` → yerinde
  yeniden giriş diyaloğu + AYNI isteğin taze XSRF ile tekrarı (sayfadan gidilmez); `xsrf_gecersiz` → belirteç
  yenilenip BİR kez tekrar; `yetki_yok`/`pilot_degil`/alansız `cakisma` → uyarı bandı; `mukerrer` → tekrar YOK,
  `REFRESH_ON_DUPLICATE` çağrılır + bilgi toast'u; `cok_istek` → uyarı toast'u; 5xx/ağ → hata toast'u;
  `kiraci_kapali` → giriş sayfası. İstek bayrakları: `requestContext({ sessiz, yenidenGirisYok, mukerrerdeYenile })`
  (`@core/session/request-context`) → `ApiIstemcisi` `context`.
- **Form hatası:** F3.6 `formSubmission` alanları kontrollere yazar; interceptor'ın sayfa düzeyinde gösterdiği
  kodlar (`genelGosterilir`: `yetki_yok`, `pilot_degil`, `mukerrer`, `cok_istek`, 5xx, ağ, `kiraci_kapali`) forma ikinci kez yazılmaz. `CONFIRM_PROMPT` (kaydedilmemiş değişiklik) = CDK onay diyaloğu
  (`cdkConfirmPrompt`). Form değerlerine hiçbir dalda dokunulmaz.
- **Geri bildirim:** `ToastService` (6 durum: `basari|bilgi|uyari|hata|notr|bekleme`; hata/uyarı `role="alert"`,
  diğerleri `role="status"`; `wait` → `finish`), `WarningBannerService.show({ tur, mesaj, kod?, kalici? })`,
  `await ConfirmService.ask({ baslik, mesaj, tehlikeli? })` → `boolean` (CDK, odak kilidi, Esc = vazgeç).
  CDK diyalog tembel yüklenir. Genel sınıflar (`src/styles/_geri-bildirim.scss`): `rc-diyalog*`,
  `rc-dugme--tehlike`, `rc-form-mesaji(--hata|--uyari)`; alan/girdi sınıfları F3.6 `_form.scss`'te.
- `?bilgi=` → başarı toast'u, `?hata=` → hata bandı; bir kez gösterilip URL'den silinir. Yeni sürüm: `index.html`'deki
  ana paket adı 5 dk'da bir (ve sekme görünür olunca) karşılaştırılır → "Yenile" bildirimi; ChunkLoadError → hedef
  adrese tek kontrollü yenileme (`rc.parcaYenileme`, 60 sn döngü koruması). Yakalanmamış hata oturum açıkken
  `POST /api/ui/v1/istemci-hata`'ya raporlanır (yalnız yol, sorgu dizesi yok; sayfa başına 10).
- e2e: `e2e/session.spec.ts` `/api/ui/v1`'i Playwright ile sahteler (`e2e/common.ts`); vitrin formu
  `/app/vitrin/geri-bildirim` bu sözleşmeyi gösterir (canlıda uç yok).

## Form seti

- **Typed Reactive Forms** (`FormGroup`/`FormControl<T | null>`); Signal Forms yok (deneysel).
- **Kontroller** (`@shared/form/...`, hepsi CVA): `rc-metin-girdisi`, `rc-metin-alani`, `rc-sayi-girdisi`
  (`number`), `rc-para-girdisi` (değer invariant METİN `"1234.56"`, görüntü `1.234,56`; JSON sayısı da
  yazılabilir; programatik değer yarım kuruş sıfırdan uzağa yuvarlanır), `rc-secim` (yerel select), `rc-arama-secim` (CDK
  overlay + listbox; kaynak `serverSelectionSource('musteri')` → `/api/ui/v1/secim/*`, `limit ≤ 20`,
  gecikmeli, değer seçilen öğe `{ id, etiket, … }`), `rc-onay-kutusu`, `rc-anahtar`, `rc-radyo-grubu`,
  `rc-tarih-secici` (değer takvim günü `"2026-09-22"`, `aralik` ile `{ baslangic, bitis }` + hazır
  aralıklar), `rc-tarih-saat-secici` (değer UTC anı; İstanbul saatiyle gösterilir). Tarih günü `Date`
  / `toISOString` yoluna SOKULMAZ; an yerel saate çevrilip UTC sayılmaz.
- **Para girdisi kuralı (F4.2 adversarial):** KULLANICININ yazdığı tutarda 2'den (`kesir`) fazla anlamlı ondalık
  YUVARLANMAZ → `paraFazlaHane` ("En fazla 2 ondalık hane girilebilir."). Odakta (Tab, programatik, otomatik
  doldurma) metnin TAMAMI seçilir ve düzenleme yazımı DOM'a eşzamanlı yazılır — HER para girdisinde varsayılan
  (F4.4; eski `odaktaSec` seçeneği kalktı): yazılan önceden dolu tutarın sonuna eklenmez, yerine geçer.
- **Alan:** her kontrol `<rc-alan etiket="…" ipucu="…">` içinde: etiket `for`, zorunlu `*` (doğrulayıcıdan),
  hata yuvası, `aria-invalid`/`aria-describedby`/`aria-required`. Radyo grubunda `grup`.
- **Gönderim yalnız `formSubmission()`** (`@shared/form/form-submission`): çift tık tek istek, istemci
  doğrulaması geçmezse istek gitmez, `Idempotency-Key` kuralı `SubmitLock`'ta (mantıksal gönderim
  başına anahtar, yeniden denemede aynı, her 2xx ve `mukerrer` sonrası yeni; deterministik sunucu
  anahtarı `deterministikAnahtar` ile dokunulmadan önce gelir), hata alanlara (`alanlar`), değerler
  korunur, 2xx'te form `pristine`.
- **Seç veya yaz:** `<rc-metin-girdisi liste="dl-kimlik">` + sayfada `<datalist id="dl-kimlik">` (serbest
  metin de kabul).
- **Kaydedilmemiş değişiklik:** sayfa `UnsavedChangesOwner` uygular, rotaya
  `canDeactivate: [unsavedChangesGuard]`, kurucuda `pageLeaveGuard(() => form.dirty)`.
- **Yerleşim:** `rc-sekmeli-form` + `rcSekmePaneli` (derin bağlantı `#sekme=…`, gizli sekmedeki hatalı
  alana geçip odaklanır: `goToFirstInvalid()`) + `rcYanPanel` (sabit yan panel); `rc-tanim-crud`
  (`TanimAlani[]` + `DefinitionSource`, REST için `restDefinitionSource('/api/ui/v1/…')`); form ızgarası
  `.rc-form-izgara`. Yazdırma: `_yazdir.scss` (gizli sekmeler başlığıyla basılır, `.rc-yazdirma-gizle`).
- Vitrin: `/app/vitrin/form`, `/app/vitrin/tanim` (e2e bunların üstünde).

## Para formları

Her kural gerçek bir çift tahsilattan ya da yanlış tutardan geldi. Tek çekirdek `core/form/money-submission.ts`; kendi
gönderimini yazma.

- İşlem başına bir `Idempotency-Key`; yalnız başarılı yanıttan sonra yenilenir. Sonucu belirsiz deneme **aynı anahtar ve
  aynı gövdeyle** tekrarlanır.
- 409 `mukerrer`'de otomatik yeniden gönderim yok. `mevcut` gelmediyse de "yazılmadı" denmez: "daha önce kaydedildi,
  hareketleri kontrol edin". Kullanıcıyı ikinci tahsilata yönlendiren metin yasak.
- İstek uçuştayken form kilitlidir ve onu yok edebilecek düğmeler (Kapat, başka satır, süzgeç) pasiftir.
- Döviz değişince kur, dövizi uymayan hesap ve bakiye önerisi temizlenir.
- Satır değişince form yeniden oluşturulur (`@for (…; track id)`); `@if (x(); as y)` eski satırın tutarını taşır.
- İşlemden sonra detay ve `surum` tazelenir; tazeleme bitene kadar Kaydet pasiftir. 409 `cakisma`'da kullanıcının
  dokunmadığı alanlara sunucu değeri yazılır, dokundukları korunur.
- Para formunda üç senaryo testi zorunlu: doğrulama hatasında form kalır, oturum düşünce form kalır, `cakisma` formu silmez.

## Kira formu

- `features/rental-form/`: TEK bileşen iki rotada (`/kiralar/yeni`, `/kiralar/:id`) + `/kiralar/:id/yazdir`
  (sunucu PDF ucuna tam sayfa). Durum/eylemler `RentalFormState`'te (sayfa `providers`), saf kurallar
  `rental-form-model.ts`'te (sorgu sözleşmesi `?varac&vfrom&vto&vgrup&musteriId`, `#sekme=…&alt=…`,
  gövdeler: POST whitelist, PUT 58 alanın HEPSİ). Tutar formülü YOK — `hesapla` / `donus-hesapla`.
- Hızlı Giriş alanları AYNA: aynı `FormControl` iki girdiye bağlanamaz → `form.ayna` + `bindMirrors`.
  Formu sıfırlarken YALNIZ `resetForm` (ayna değerleriyle birlikte; düz `reset` aynayı null'layıp
  kanoniği siler — e2e yakaladı).
- **İyimser eşzamanlılık:** detaydaki `kira.surum` PUT'a zorunlu gider; bayatsa 409 `cakisma` → güncel kayıt
  okunur ve KİRLİ forma birleştirilir (`mergeServerValues`: dokunulmayan alan sunucu değerine çekilir,
  dokunulan korunur, ikisi de değiştiyse alan işaretlenir). İşlem sonrası ve sekmeye dönüşte de aynı yol.
  Dokunulmayan provizyon tarihi sunucunun orijinal anıyla geri gider (gün yuvarlaması yok).
- Sayfada `<form>` yok (iç içe form + Enter'la yanlış gönderim olmasın); mini işlemler düğmeyle.
- Sabit yan paneldeki finans paneli (F4.4) `finance-panel/`: tembel parça (`rc-kira-finans-yuvasi` dinamik
  `import()`; `@defer` ilk pakete ~7 kB defer çalışma zamanı ekliyordu), durum/eylemler `RentalFinanceState`'te.
  Para kuralları `docs/api/idempotency-envanteri.md` "SPA uygulaması" (tahsilat satır kopyası, 409 `mukerrerBasligi`).
- **F4.3b parite ekleri:**
  - Müşteri sekmesi cari özeti `GET /kiralar/{id}/musteri-ozet`. Müşteri PII'sinin TEK sunucu kuralı
    `CustomerView` (özet + detay taraf adı + paylaşım barı + hazır mesaj): TC kimlik HİÇ dönmez (Blazor gibi
    "şifreli — cari kartında"); ehliyet/pasaport numarası yalnız sunucuda maskeli (≥ 8 → son 4, 5–7 → son 2, ≤ 4
    tamamen yıldız; maske istemcide YAPILMAZ); KVKK `Anonim*` bayrakları grubu boşaltır (`AnonimAd` → özette
    `ad: null`, detayda "Anonim müşteri", mesajda "Sayın müşterimiz"; tel/e-posta paylaşım ön-doldurmasında da `null`).
  - Hızlı Giriş "Ceza" rozeti ve kayıtlı kiradaki "Ek hizmet tutarı" detayın `toplamlar` alanından (sunucu toplar;
    SPA toplamaz).
  - `?musteriId=` / penceresiz `?varac=` etiketi `GET /secim/musteri/{id}` / `/secim/arac/{id}` ile çözülür (hata →
    geçici etiket kalır; kayıt yalnız kimlikle).
  - Ek hizmet matrisi `GET /kiralar/ek-hizmet-katalogu` (birim net + KDV yalnız gösterim; satır tutarı `hesapla`'dan).
    Katalog kesikse (`toplam > ogeler`) listede olmayan tanım sunucu aramasıyla (`q`) eklenir.
  - Kaynak / özel kod datalist önerileri yazılanla `q` ile sunucuda aranır (`suggestionSearch`, 250 ms).
  - Paylaş barı (`rc-kf-paylas-bari`): hazır metin sunucudan (`paylasim.mesaj`), link varsa kendi kökünden eklenir;
    bağlantılar `@shared/external-links`.

## Tablo motoru

- **`<rc-tablo>`** (`@shared/table/table`), TanStack `table-core` + `virtual-core` doğrudan (bağdaştırıcı
  yok, sürümler sabit). Rota ile TEMBEL yüklenen sayfada kullanılır (ilk pakete girmez). Örnek kablolama:
  `features/showcase/table-showcase` (`/app/vitrin/tablo`, 49 sütun × 5.000 kayıt).
- Girdiler: `etiket`, `sutunlar: TabloSutunu<T>[]` (`kod` kalıcı; `tur: para|sayi|tarih|tarihSaat|metin`,
  `sirala: true | 'apiAlani'`, `sabit`, `gizli`, `gizlenemez`, `genislik`), `kaynak` = `store.liste.durum()`
  (TemelStore; `Sayfa<T>` → sunucu sayfalaması), `satirKimligi`, `tabloKodu` (kullanıcı düzeni),
  `sirala`/`varsayilanSirala` (F3.4 sorgusu), `secilebilir` + `[(secim)]`, `disaAktarma`.
  Çıktılar: `siralaDegisti`/`sayfaDegisti`/`boyutDegisti` → `liste.degistir({...})`, `satirAc`, `yenidenDene`.
- Özel hücre: `<ng-template rcTabloHucre="kod" [rcTabloHucreSutunlar]="sutunlar" let-satir>`. Hücredeki
  bağlantı/düğme/form denetiminde Enter ve çift tıklama satırı AÇMAZ (denetimin kendi işi; F4.2). Hücrede
  `rc-gorunmez` (position: absolute) kullanan şablon kabına `position: relative` verir — yoksa görünmez metin
  kaydırıcının dışına konumlanıp sayfayı yatay taşırır.
- Dört durum ayrı: `bos` mesajsız, `yukleniyor` iskelet/soluk önceki veri + `aria-busy`, `hata` bandı +
  yeniden dene (ASLA "kayıt yok" değil), "Kayıt bulunamadı" yalnız başarılı sıfır kayıtta.
- Kullanıcı düzeni (sıra/görünürlük/genişlik/sıralama) `GET/PUT/DELETE /api/ui/v1/tablo-duzenleri/{kod}`;
  bayat/bozuk kayıt tanımla uzlaşır (bilinmeyen kod düşer, yeni sütun tanımdaki yerine girer).
- Klavye (APG Data Grid): oklar, Home/End, Ctrl+Home/End, PageUp/Down; satırda Enter açar, Boşluk
  seçer; başlıkta Enter sıralar, Alt+←/→ genişlik, Alt+Shift+←/→ sıra. Roving tabindex.
- Dışa aktarma yalnız sunucu uçlarıyla (`/listeler/export/*`, `/raporlar/export/*`); istemcide dosya üretilmez.

## Kabuk ve sekmeli çalışma alanı

- **Rotalar:** `/giris` kabuk DIŞINDA; geri kalan her şey `canMatch: [sessionGuard]` olan kabuk rotasının
  (`shell/shell.routes.ts`, tembel) çocuğu. **Sayfa eklemek = `src/app/pages.ts`'e satır:** `title`
  zorunlu (`'<Ad> — RentACar'` → belge başlığı + sekme etiketi), `loadComponent`, kirli form varsa
  `canDeactivate: [unsavedChangesGuard]`, izin varsa `canMatch: [permissionGuard(...)]`. Kayıt sayfası
  yol parametresi olarak YALNIZ `:id` kullanır (`kiralar/:id`); başka parametreli sayfa yenilemede geri gelmez.
- **Kök, 404, izin reddi:** kök (`/app/`) → `/panel`; bilinmeyen adres → kabuğun `**` 404 sayfası
  (`shell/not-found`, adres korunur, sekme açmaz); `permissionGuard`/`anyPermissionGuard` reddi → uyarı bandı + `/panel`
  (sunucunun `?hata=yetki_yok` hedefiyle aynı). Yer tutucu sayfa yok; vitrin rotaları gizli (bağlantısız) kalır —
  CI e2e/görsel kapıları onları üretim derlemesinde koşar. Veri istemeyen e2e sayfası: `/app/vitrin`.
- **Menü:** `GET /api/ui/v1/menu`'den (`MenuStore` + `FetchPolicy`, 5 dk'da bir ve bağlam değişince tazelenir).
  İstemci SÜZMEZ (izin/modül sunucuda). `sahip: 'spa'` → router (`rota` router yolu; `/app` öneki de kabul),
  diğer her sahip → **tam sayfa** (`/app` dışı Blazor adresi). Blazor'a geçmeden önce TÜM sekmelerdeki
  kaydedilmemiş değişiklik tek soruyla sorulur (`TabService.confirmLeave`), onaydan sonra `beforeunload`
  ikinci kez sormaz (`PageLeave`). Faz kesişinde (F5+) menü kaydında `sahip` `spa` olunca öğe kendiliğinden
  SPA'ya döner — kabukta kod değişmez. Etkin sayfa: en uzun `/`-sınırlı önek, `aria-current="page"`, grubu açılır.
- **Ctrl+K / ⌘K:** komut paleti (tembel parça, CDK diyaloğu). Arama `trSearchKey` (`@core/text/tr-normalize`:
  `İş` = `iş` = `is`, `Işık` = `isik`). **CDK'yı dinamik `import('@angular/cdk/overlay')` ile ALMAYIN**: dinamik
  içe aktarılan modülün tüm dışa aktarımları canlı sayılır, `core.mjs` ve rxjs'in paylaşılan kısmı ilk pakete
  şişer (+12 kB ölçüldü). CDK tembel modülün içinde STATİK içe aktarılır, kabuk o modülü dinamik yükler.
- **Mobil (≤ 900 px):** yan menü çekmece; açıkken içerik sütunu `inert`, Esc/perde kapatır, odak menü düğmesine döner.
- **Görünüm:** lacivert kenar çubuğu (`--rc-kenar-cubugu-*`; 240 px ↔
  56 px şerit, `rc.kabuk.dar`), akordeon tek grup (`rc.menu.acik`), grup ikonu `menu-icons.ts` (grup ADI →
  ikon; yeni sunucu grubu buraya). Kısayol çifti `+ Kira`/`+ Rezervasyon` sunucunun HIZLI bağlantılarından
  (`shortcuts.ts`; izin süzmesi sunucuda). SPA kira listesi Kira grubunda kayıtlı görünümlerle
  (`kiralar?gorunum=…`) açılır; sayaçlar `@core/counters/shell-counters` (kabuk istek ATMAZ — Panel yanıtı yayımlar).
  Kullanıcı kartı/çıkış kenar çubuğunun altında; üst çubukta tekrar yok. Üst çubuk erişilebilir adlarında
  "Plaka" GEÇMEZ ("Hızlı araç arama") — e2e'deki `getByLabel('Plaka')` form alanlarıyla çakışır.
- **Sayfa bandı** `shell/page-band` (`rc-sayfa-bandi`): sayfanın TEK `<h1>`'i; `[eylemler]` çerçeveli ikinciller
  (≤ 900 px "…" menüsüne iner), `[birincil]` tek dolu birincil. Stil kapsüllenmez (projeksiyondaki `.rc-dugme`
  bantta yeniden boyanır).
- **Sekmeler** (`@core/tabs` ilk pakette küçük çekirdek + `shell/tabs` tembel): her kabuk sayfası (desen +
  yol parametreleri; sorgu/fragment HARİÇ) bir sekme. Başka sekmeye geçince bileşen YOK EDİLMEZ
  (`TabRouteStrategy`, `RouteReuseStrategy`): form, kaydırma, sayfa store'u yaşar. Bu yüzden
  `unsavedChangesGuard` sekme DEĞİŞİMİNDE sormaz, sekme KAPATILIRKEN sorar (arka plandaki kirli sekme
  için de). En fazla 10 sekme: doluyken en uzun süredir kullanılmayan TEMİZ sekme kapanır (bilgi toast'u),
  hepsi kirliyse gezinme durur (uyarı). Tek seferlik akış `data: { sekme: false }` ile sekme dışı kalır.
- **KVKK:** `localStorage['rc.sekmeler']` = yalnız `[{ rota: '/kiralar/:id', id: '…' }]`. Sorgu, filtre, form
  değeri, müşteri adı ASLA yazılmaz; sayfanın verdiği etiket (`tabContext().etiketAyarla('Kira 2026…')`)
  yalnız bellekte. Çıkışta `SessionService.registerCleanup` ile sekmeler + arka plandaki bileşenler silinir.
- **FetchPolicy + sekme:** `aktif` verilmezse sayfanın sekmesi görünür mü (`tabContext().aktif`); arka plandaki
  sekme yüklemez, değişiklik biriktirir, öne gelince tek yükleme. `sekmeyeDonunce: 'yenile'` her dönüşte
  yeniden yükler (canlı pano, rozetli liste); form sayfası varsayılanda (`degisirse`) kalır.
- Sayfa kendi `<main>`'ini açmaz (kabukta var); sayfa başlığı `h1`. Sayfa yüksekliği `100vh` değil (kabuk üst
  çubuğu + sekme çubuğu ≈ 5 rem).
- e2e: `logIn` menüyü de sahteler (`e2e/common.ts` `MENU`); Blazor ekranı `page.route('**/<yol>')` ile sahte
  HTML. `e2e/shell.spec.ts` menü/etkin sayfa/Ctrl+K/390 px çekmece/sekmeler.

## Vitrin ve kontroller

- **Vitrin** `/app/vitrin` (dizin) → `tokenlar`, `primitifler`, `form`, `tanim`, `tablo`, `geri-bildirim`, `kabuk`.
  Yeni çekirdek parçası = vitrinde sayfa + `pages.ts` satırı + dizine bağlantı + `e2e/showcase-pages.ts`
  satırı. Liste uygulamadan türetilmez; `e2e/showcase.spec.ts` dizinin bu listeyle birebir olduğunu denetler.
- **Her vitrin sayfası (CI `e2e` işi):** açık + koyu temada axe ciddi/kritik 0 ve konsol hatası yok; 320/390/768
  (dokunmatik öykünme) ve 1440 px'te gövde yatay taşması 0 (`measureOverflow`, suçlu elemanı
  raporlar); görsel regresyon açık/koyu × 320/390/768/1440, tam sayfa (`e2e/visual.spec.ts`).
- **Görsel tabanlar** `e2e/gorsel-tabanlari/` YALNIZ `mcr.microsoft.com/playwright:v<@playwright/test>-noble`
  imajında, linux/amd64 üretilir (macOS çizimi farklı; `gorsel` projesi Linux dışında atlanır). CI `e2e` işi
  bu imajın içinde koşar. Doğrula `npm run e2e:gorsel`, güncelle `npm run e2e:gorsel:guncelle` (ikisi de
  Docker; önce derler) → PNG farkını gözle incele → commit'le. Docker yoksa: Actions → "Görsel tabanlar"
  (elle) → artifact. Eşik `maxDiffPixelRatio` 0,005; animasyon kapalı, imleç gizli, fontlar self-host.
  Kasıtlı görünüm değişikliği yapan PR tabanları AYNI PR'da günceller. `@playwright/test` yükseltmesi =
  `ci.yml` + `gorsel-taban.yml` imaj etiketi + tabanların yeniden üretimi (etiket uyuşmazsa CI tarayıcıyı
  bulamayıp kırılır).
- **Faz çıkışı e2e:** "doğrulama hatasında form korunur" (`form.spec.ts`, `session.spec.ts` (a)), "oturum
  düşünce form kaybolmaz" (`session.spec.ts` (b)/(b2)), "`cakisma` formu silmez" (`session.spec.ts` (c)) —
  hepsi `npm run e2e` ile CI'da.

## Paket bütçesi

- İlk paket (production) ≈ 403 kB ham / 116 kB aktarım (2026-12 ölçümü): Angular çatısı
  ~302 kB (core 138, router 73, common+http 42, rxjs 22, transloco 14, platform-browser 13) ve uygulama çekirdeği
  ile CSS. Bütçe `angular.json`'da uyarı **410 kB**, hata **430 kB** (gerekçe dosyada yorum
  olarak). Uyarı aşılırsa eşiği yükseltmeden önce ilk pakete neyin girdiğini ölçün.
- İlk pakete yalnız her ekranda gereken çekirdek girer. Sayfa/özellik, CDK, diyaloglar, komut paleti,
  sekme makinesi, tablo motoru tembel. **İkon kaydı** (`icon-registry.ts`, ~10 kB) de tembel: `<rc-ikon>` ilk
  çizimde yükler (kutu boyutu korunur), `PendingTasks`'e kayıtlı. Çekirdek `tr.json` bilinçli gömülü (~8 kB;
  ilk çizimde anahtar yanıp sönmez); özellik metinleri rota parçasıyla gelen bloklarda (yukarıdaki "i18n").
- Ölçüm: `npx ng build --stats-json` → `dist/rentacar-frontend/stats.json` (esbuild metafile).

## Kapılar

Node **22** zorunlu (`.nvmrc`, `engines`). Başka sürümde: `npx -y -p node@22 npm run <betik>`.

```bash
npm ci
npm run tipler:kontrol # API tiplerini yeniden üret; commit'lenenden farklıysa hata (kayma)
npm run format:check   # Prettier
npm run lint           # ESLint (uyarı da hata) + üretilen dosyalar güncel mi + kontrast tablosu
npm run typecheck      # ngc (strictTemplates) + spec + e2e tsc
npm test               # Vitest, @angular/build:unit-test, tek koşu
npm run build          # (önce tipler) production, dist/rentacar-frontend/browser, bütçeler angular.json'da
npm run e2e            # build + Playwright (chromium projesi) /app/ altında, üretim CSP'siyle + axe + taşma
npm run e2e:gorsel     # build + görsel regresyon Docker'da (CI imajı); güncelleme: e2e:gorsel:guncelle
```

CI (`.github/workflows/ci.yml`): `frontend` işi tipler:kontrol → format:check → lint → typecheck → test →
build; `e2e` işi Playwright Linux imajının İÇİNDE `npm run e2e` + `npm run e2e:gorsel:ci` koşar (hata
durumunda `test-results/` — iz, gerçek/fark PNG'leri — artifact). Yerelde ilk seferde
`npx playwright install --only-shell chromium`.

## API tipleri (`/api/ui/v1`)

- Kaynak: `docs/api/ui-v1.json` (.NET testi `UiApiOpenApiTests` canlı OpenAPI ile birebir kilitler).
- `npm run tipler` → `src/app/core/api/generated/ui-v1.ts` (openapi-typescript, sabit sürüm; Prettier'dan
  geçer). **Üretilen dosya commit'lenir ve elle düzenlenmez**; ESLint onu yok sayar. `prebuild`/`prewatch`
  her derlemede yeniden üretir.
- Kod tipleri **doğrudan üretilen dosyadan değil** `@core/api/ui-types`'nden alır (`MeResponse`,
  `MenuResponse`…). Özellik kendi takma adlarını kendi klasöründe `Schema<'KiraDetayYaniti'>` ile kurar
  (ör. `features/rental-form/rental-types.ts`). API'de alan adı/tipi değişirse: .NET testi JSON'u güncelletir → `npm run tipler` →
  kullanan kod `typecheck`'te kırılır. JSON değişip tipler üretilmezse CI `tipler:kontrol` kırmızı.
- API değiştiğinde akış: `RACAR_OPENAPI_GUNCELLE=1 dotnet test --filter UiApiOpenApiTests` →
  `npm run tipler` → ikisini birlikte commit'le.

## Geliştirme akışı (Web uygulaması içinde, `:5220`)

```bash
# 1. terminal (src/RentACar.Frontend): development derlemesi, değişiklikte yeniden yazar
npm run watch
# 2. terminal (repo kökü): Development ortamı Spa:Dizin'i bu derlemeye çevirir
ASPNETCORE_URLS=http://localhost:5220 dotnet run --project src/RentACar.Web
# → http://localhost:5220/app/  (gerçek CSP, gerçek cookie/XSRF, /api/ui aynı origin)
```

- Dizin ayarı `src/RentACar.Web/appsettings.Development.json` içinde (content root'a göreli):
  `"Spa": { "Dizin": "../RentACar.Frontend/dist/rentacar-frontend/browser" }`. Üretimde bu ayar yok;
  varsayılan `../app/browser` (release'in kendi SPA'sı).
- Değişiklikten sonra tarayıcıyı yenile (canlı yeniden yükleme yok; kabuk `no-cache`, dev çıktısı
  hash'siz). `npm start` (`:4200`) yalnız saf arayüz işi içindir: `/api/ui` orada yok.
- Web açılışta `Yeni arayüz /app altında sunuluyor: …` loglar; dizin yoksa `/app` 404 döner (önce
  `npm run watch`).

## Dağıtım

Sunucuda Node yok. `main`'e her push'ta (tüm CI kapıları yeşilse) `spa-surum` işi production derlemesini
`spa-<sha>.tar.gz` + `.sha256` + `chunks.txt` olarak `spa-<sha>` GitHub release'ine yükler;
`deploy/yayinla.sh` checkout edilen SHA'nınkini salt-okur token ile indirip doğrular. Ayrıntı:
`docs/ops/deploy-checklist.md` §10, sunucu adımları `docs/ops/ilk-yayin.md`.

## Bilinçli kararlar

- **Sürümler sabit** (`^`/`~` yok). Güncelleme ayrı PR, `package-lock.json` ile birlikte.
- **Tek tolere edilen deneysel araç:** `@angular/build:unit-test` (Vitest). Sürümü sabit. Signal Forms,
  `resource()`, `@angular/aria` gibi deneysel çalışma zamanı API'leri kullanılmaz.
- **Husky yok, `core.hooksPath` değiştirilmez:** repodaki yerel `.git/hooks` graphify'ı tazeler;
  `hooksPath` onları devre dışı bırakır. Kapılar CI'da zorlanır, yerelde betiklerle koşulur.
- Frontend `RentACar.slnx`'e eklenmez; `dotnet build/test` onu görmez.
