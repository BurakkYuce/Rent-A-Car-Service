# CLAUDE.md

Bu depoda çalışan her oturumun ilk okuduğu dosya. Yalnız **bugün geçerli kuralları** taşır; geçmiş git'tedir, kararların
gerekçesi `docs/KARARLAR.md`'dedir. Bölüm numaraları kod yorumlarından atıf alır: numarayı değiştirme.
Buraya PR günlüğü ya da "şu tarihte şu bitti" yazma; bir satır artık doğru değilse sil.

## 1. Proje
Çok kiracılı (SaaS) araç kiralama ve filo yönetimi ERP'si. Her kiralama firması kendi verisiyle yalıtılmış çalışır ve
kendi halka açık web sitesine sahiptir.
- **Pazar:** önce Türkiye, sonra yurt dışı. Türkiye'ye özel olan (KDV, TC kimlik, e-Fatura, KABİS, HGS) kendi modülünde
  kalır; ortak koda "ülke Türkiye'dir" varsayımı ekleme.
- **Ürün adı belli değil.** Panelde "RentACar", site ve e-postalarda "RentPro" yazar; kullanıcı adı verene kadar ikisine
  de dokunma, yeni yer ekleme.
- **Canlıda kullanan yok.** İlk yayın boş veritabanıyla yapılacak. Eski veri ya da eski adres uyumluluğu için kod yazma.

## 2. Yığın (değiştirme)
- **.NET 10**, temiz mimari: `RentACar.Domain` ← `Application` ← `Infrastructure` ← `Web` / `Api` / `PublicSite`.
  Bağımlılık içe doğru; Domain hiçbir şeye bağlı değil.
- **EF Core 10 + PostgreSQL.** Para `decimal` / `numeric(19,4)`.
- **`RentACar.Web`:** ERP sunucusu. Arayüz üretmez; `/api/ui/v1` JSON API, dosya uçları ve `/app` altında SPA barındırır.
- **`RentACar.Frontend`:** Angular 21 SPA. Kurallar `src/RentACar.Frontend/AGENTS.md`.
- **`RentACar.Api`:** JWT'li dış API `/api/v1`. Sözleşme `docs/api/dis-api.md`.
- **`RentACar.PublicSite`:** firma siteleri, Blazor statik SSR, JavaScript'siz.
- Paket sürümleri `Directory.Packages.props`, çözüm `RentACar.slnx`.

**Kodun dili İngilizce (kullanıcı kararı, 2026-12-26).** Sınıf, metot, değişken, dosya, test adı, yorum **ve veri alanları**
(entity, kolon, JSON, form alanı) İngilizce. Türkçe kalan: kullanıcının gördüğü metin, belgeler, commit mesajları ve
çevirisi olmayan resmî adlar (KDV beyanı, TC kimlik, KABİS, HGS gibi).
Mevcut Türkçe alanlar toplu çevrilecek; sıradaki ilk büyük iş budur (`docs/KARARLAR.md` "Sıradaki işler"). O ana kadar da
**yeni** alan İngilizce açılır, çevredeki Türkçe ad örnek alınmaz.

## 3. Çalışma modeli
Kullanıcı C# kodunu incelemez. Doğruluk şuradan gelir:
1. **Gerçek PostgreSQL'e karşı testler.** Her modül testiyle gelir.
2. **Bağımsız oracle:** testteki beklenen değer elle kurulmuş senaryodan gelir ("3 gün × 100 = 300"), servis kodundan asla.
3. **Çalıştırıp bakmak:** değişiklik gerçek uygulamada denenir. Arayüz işi, müşteri gibi baştan sona kullanılarak biter.
4. **Para ve yetki değişikliğinde bağımsız inceleme:** kodu yazmayan bir ajan çürütmeye çalışır (`docs/para-incelemesi.md`).
   Critical/High/Medium bulgu kapanmadan birleştirme yok.
5. **Küçük, tek konulu PR.**

Akış:
- Yeni iş `main`'den dal açılarak yapılır. Commit mesajı Türkçe: ne, neden, test özeti.
  Son satır `Co-Authored-By: Claude Opus 4.8 <noreply@anthropic.com>`.
- Yerelde yalnız dokunulan şeyin testleri koşar; tam paket CI'da.
- CI yalnız `scripts/pr-izle.sh <pr> 6 <sha>` ile izlenir, çıktısı okunur. Yeşil ve testli PR sormadan `main`'e birleştirilir,
  ama **ayrı komutta**: `gh pr merge <no> --merge --match-head-commit <sha>`.
- `gh` hesabı `BurakkYuce` olmalı (`gh auth switch --user BurakkYuce`).
- **Depo herkese açık (kullanıcı kararı).** Commit, PR ve belgeye şifre, anahtar, müşteri verisi ya da rakip ürünün adı
  yazılmaz; "referans sistem" denir. Testlerde sabit parola yok, çalışma anında üretilir (GitGuardian geçmişi de tarar).
- Yayın kullanıcıya aittir: ajan `deploy/yayinla.sh` çalıştırmaz. Adımlar `docs/ops/ilk-yayin.md`.
- Gerçek dış bağlantı (e-Fatura, KABİS, banka/POS) kullanıcıya sorulmadan açılmaz; kimlik bilgisi sohbete yazılmaz.
- Aynı anda en fazla 4 ajan. Paralel derlemede `UseSharedCompilation=false DOTNET_CLI_USE_MSBUILD_SERVER=0`.

## 4. Kilitli teknik kararlar
### Çok kiracılık
- Kiracı verisi `ITenantOwned` (`Guid TenantId`). İki bağımsız savunma: EF global filtresi (merkezî döngü ekler) ve
  Postgres RLS (`ENABLE` + `FORCE` + `tenant_isolation`).
- `racar_owner` yalnız migration; uygulama daima `racar_app` (`NOSUPERUSER NOBYPASSRLS`) ile bağlanır.
- Kiracı kimliği bağlantı başına `set_config('app.tenant_id', …)` ile taşınır (`TenantConnectionInterceptor`).
- `Tenants` ve `Users` platform tablosudur, RLS yok: owner yazar, app okur.
- Migration `racar_owner` ile koşar ve RLS'e tabidir: düz `UPDATE` **sessizce 0 satır** değiştirir. Kiracı döngüsü kur,
  etkilenen satırı say (`docs/ops/deploy-checklist.md` §10.2).

### Para ve muhasebe
- `Money(Amount, Currency, Rate)`, `AmountInBase = Amount × Rate`. TRY'de kur 1'den farklıysa reddedilir.
- Çift taraflı defter `AccountLedgerEntry`. Her işlem dengeli küme yazar, `LedgerPoster` zorlar. Cari bakiye = Borç(+) − Alacak(−).
- Kâr/zarar **yalnız defterden** okunur; kaynak belgenin tutarı rapora eklenmez (çift sayım).
- Yeni tutar alanı bilgi alanıdır, deftere yazmaz (`docs/KARARLAR.md` genel politika).
- Düzeltme ters kayıtla yapılır; fatura/defter tablolarını `rc_prevent_mutation()` tetikleyicisi korur.
- **Çift gönderim:** aynı anahtar + aynı içerik sessiz başarı, aynı anahtar + farklı içerik 409 `mukerrer`. Uç uç liste
  `docs/api/idempotency-envanteri.md`.
- **Belge no** `{yyyy}{dd}{MM}{TT}{sss}` (`DocumentNo`); gün bir kez hesaplanır, sayaç kayıtla aynı transaction'dadır. Fatura no
  GİB biçimindedir (seri + yıl + 9 hane). Numaraya göre **sıralama yapılmaz**, `CreatedAtUtc` kullanılır.
- Kasa/banka eksiye düşebilir; bu bilinçlidir, engel eklenmez.

### Yetki
- Roller Admin, Yonetici, Operator, Muhasebe. İzinler `ManageUsers`, `OperationsWrite`, `OperationsDelete`, `FinanceWrite`,
  `FinanceReverse`, `ViewReports`. Matris `RolePermissions`; kullanıcı bazında istisna verilebilir.
- Çift savunma: serviste `PermissionGuard.Require`, uçta `RequirePermission`. Her `/api/ui` ucunda `IzinMetadata` ya da `IzinMuaf`.
- **Şube kapsamı** `BranchScope` tek kuraldır: operatör yalnız atandığı şubeyi görür. Şubeye bağlı kullanıcıya firma geneli
  rapor kapalıdır.

### Kişisel veri (KVKK)
- TC, ehliyet, pasaport, maaş şifreli saklanır (`*Enc`, `ISecretProtector`). TC araması yalnız tam eşleşme (`TcKimlikHash`,
  HMAC). `Pii:HmacKey` üretimde zorunlu; anahtar kaybı veri kaybıdır (`docs/ops/yedekleme.md`).
- TC hiçbir API yanıtında dönmez. Anonim cari her listede, aramada, dosyada ve dış API'de maskelidir.
- Loga, metrik etiketine ve `localStorage`'a kişisel veri yazılmaz.

### Diğer
- `/api/ui` hataları ProblemDetails + `kod`: `cakisma` (form korunur) ile `mukerrer` (kayıt yenilenir) farklıdır.
- Yapılandırma yoksa entegrasyon stub'ı **başarı dönmez** (`IntegrationStubTests`).
- JSON'dan sayfa ya da form üreten kurucu yapılmaz; ekran kodla yazılır.
- Arayüzde, belgede ve yanıtta emoji yok.

## 5. Yeni kiracı tablosu ekleme reçetesi
1. `Domain/Entities/X.cs`: `ITenantOwned, IAuditable`, `Id` Guid (`ValueGeneratedNever`).
2. `AppDbContext`'e `DbSet<X>`, `Persistence/Configurations/` altına `IEntityTypeConfiguration<X>`; `numeric(19,4)`,
   `(TenantId, doğal anahtar)` unique. **`HasQueryFilter` yazma**, merkezî döngü ekler (`ModelGuardTests`).
3. `dotnet ef migrations add AddX --project src/RentACar.Infrastructure --startup-project src/RentACar.Infrastructure`
4. **RLS bloğunu migration'a elle ekle** (EF üretmez): `ENABLE` + `FORCE ROW LEVEL SECURITY` + `tenant_isolation`
   (`USING` ve `WITH CHECK`: `NULLIF(current_setting('app.tenant_id',true),'')::uuid`) + `GRANT … TO racar_app`.
   Mali belgeyse değişmezlik tetikleyicisi de.
5. `IXRepository` (Application) + `XRepository` (Infrastructure, `IDbContextFactory`, okumada `AsNoTracking`).
6. `XService`: doğrulama, yetki guard'ı, iş kuralı.
7. DI: `Application/DependencyInjection.cs` ve `Infrastructure/DependencyInjection.cs`.
8. API: `src/RentACar.Web/Api/<Modül>/`. İzin, üst kaydın şube kapsamı (durum kontrolünden **önce**), alan hataları
   `errors[alan]`, kolon sınırları, tam değiştirmede sürüm + 409 `cakisma`. Sonra `RACAR_OPENAPI_GUNCELLE=1` ile
   `UiApiOpenApiTests` ve frontend'de `npm run tipler`.
9. Ekran: `src/RentACar.Frontend/src/app/features/<modül>/`, rota `pages.ts`, menü `Api/Menu/MenuRegistry.cs`.
10. Test: CRUD, benzersizlik, `racar_app` ile kiracı yalıtımı, yetki (başka şube 403, başka kiracı 404), ekran testi.

## 6. Kalıcı dersler (her biri gerçek bir hatadan)
**Para ve eşzamanlılık**
- Önce "bu anahtarla kayıt var mı", sonra bayatlık ve durum kontrolü. Ters sıra ikinci tahsilat yazdırdı.
- Kontrol kilidin arkasında, yazmayla aynı transaction'da. Dışarıda kalan kontrol dönem tahsilatını ikiye katladı.
- Deterministik anahtarda artan bir bileşen olmalı; yalnız tutar ve tarih iki meşru aylık tahsilatı birbirine yutturur.
- Oranlar yalnız pozitif paydayla. Dönem süzgeci kâr/zararı daraltır, ömür boyu göstergeleri daraltmaz.
- Araç kârlılığında gelir doğru araca atfedilir; "(Atanmamış)" satırı büyürse atıf bozulmuştur.

**Tarih**
- DB'ye giden her `DateTimeOffset` UTC; gün sınırı İstanbul takvimiyle (`TenantDay`). `+03:00` parametre bildirimleri beş
  hafta durdurdu.
- Test tarihleri tam saniyeye hizalı ve bugüne göre kurulur (Linux'ta 100 ns, Postgres'te 1 µs).

**Form ve doğrulama**
- Guard giriş noktasına konur, sonraki adıma değil; yoksa eskiyen kayıt akışta kilitlenir.
- "Bu form o alanı göndermiyor" yorumu bayatlar; güvence kodda guard olarak durur.
- Bir alanı bağlarken onu yazan **bütün** formları tara. Formu değiştirmeden iki kez kaydet, hiçbir alan kaymamalı.
- Personel seçim listesi `ListForSelectAsync`'ten gelir (kişisel veri taşımaz, operatörde çalışır).
- Tam değiştirme isteği sürüm taşır; bayat sekme başkasının para değişikliğini sessizce ezmişti. Kolon sınırı uçta denetlenir.
- Kayıt için müşteri ve araç varlığı servis girişinde denetlenir (`BookingPartyCheck`).

**Test ve süreç**
- "Bazen kırmızı" para testi gerçek hata olabilir: yeniden koşmadan önce nedenini bul.
- Açılış uyarılarını say; 200 dönmesi yetmez.
- `ThrowsAsync<T>` tipi birebir ister; yetki reddi `NoPermissionException`.
- Betikle toplu değişiklikten sonra çıktıyı gözle tara; başarı ve hata dalı makineye aynı görünür.
- İnceleyen ajan yerel `racar` veritabanına yazmaz.

## 7. Yerelde çalıştırma (Mac)
```bash
brew services start postgresql@15                      # roller: scripts/db-init-roles.sql
ASPNETCORE_URLS=http://localhost:5220 dotnet run --project src/RentACar.Web   # migration + seed açılışta
```
- Arayüz `http://localhost:5220/app/`; önce `src/RentACar.Frontend` içinde `npm run watch` (Node 22).
- Giriş: firma `yucerent`, kullanıcı `umit` (Admin) ya da `operator`. Parola depoda yok: `Seed:Parola` user-secret'ı, verilmezse
  ilk açılış logunda bir kez basılır. Seed yalnız boş veritabanında koşar.
- Platform konsolu `/app/platform`: kullanıcı `admin`, parola açılış logunda (`Platform:AdminPasswordHash` yoksa).

## 8. Test
```bash
RACAR_TEST_PG_ADMIN="Host=localhost;Port=5432;Username=burak;Database=postgres" \
  dotnet test tests/RentACar.IntegrationTests -c Debug --filter "FullyQualifiedName~<Sınıf>"
```
- `PostgresFixture` gerçek veritabanı ve rolleri kurar; `[Collection("postgres")]`.
- Servis çağrısı `host.ScopeFor(tenant, userId, userName, role, assignedBranch)`. Yalıtım testi mutlaka `racar_app` ile.

## 9. Nereye bakılır
| Soru | Yer |
|---|---|
| "X nerede?" | `docs/harita.md`, satır yoksa `graphify query "<soru>"`, en son arama |
| Verilmiş kararlar, sıradaki ve açık işler | `docs/KARARLAR.md` |
| Sistemin bütünü nasıl çalışıyor | `docs/MIMARI.md` |
| Arayüz kuralları, panelin görünümü | `src/RentACar.Frontend/AGENTS.md`, `docs/tasarim/TASARIM-DILI.md` |
| Firma sitesi temaları | `src/RentACar.PublicSite/Components/Themes/README.md` |
| Kurulum, yayın, yedek, izleme | `docs/ops/` |
