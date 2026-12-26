# Araç kiralama ERP'si

Çok kiracılı araç kiralama ve filo yönetimi ERP'si: fiyat motoru, rezervasyon → kira → dönüş, fatura, tahsilat, çift taraflı
defter ve her firmaya kendi halka açık sitesi.

.NET 10 · EF Core · PostgreSQL (Row Level Security) · Angular 21

| Proje | Sorumluluk |
|---|---|
| `src/RentACar.Domain` | Varlıklar, `Money`, saf kurallar |
| `src/RentACar.Application` | İş kuralı, doğrulama, yetki |
| `src/RentACar.Infrastructure` | EF Core, migration, RLS, arka plan üreticileri, dış adaptörler |
| `src/RentACar.Web` | Yönetim sunucusu: `/api/ui/v1` ve `/app` altında arayüz |
| `src/RentACar.Frontend` | Yönetim arayüzü (Angular) |
| `src/RentACar.Api` | JWT'li dış API (`/api/v1`) |
| `src/RentACar.PublicSite` | Firmaların halka açık siteleri |
| `tests/RentACar.IntegrationTests` | Gerçek PostgreSQL'e karşı testler |

## Başlangıç

Önkoşul: .NET 10 SDK, PostgreSQL 15+, Node 22 (yalnız arayüz için).

```bash
bash scripts/setup.sh                                                          # ortamı hazırlar, tekrar çalıştırılabilir
ASPNETCORE_URLS=http://localhost:5220 dotnet run --project src/RentACar.Web    # migration ve seed açılışta
cd src/RentACar.Frontend && npm ci && npm run watch                            # http://localhost:5220/app/
```

Kullanıcı adları ve parolanın nereden geldiği: `CLAUDE.md` §7. Testler: `CLAUDE.md` §8.

## Belgeler

| Belge | İçerik |
|---|---|
| [CLAUDE.md](CLAUDE.md) | Geçerli kurallar ve kilitli teknik kararlar |
| [docs/KARARLAR.md](docs/KARARLAR.md) | Kullanıcı kararları, sıradaki işler, açık sorular |
| [docs/MIMARI.md](docs/MIMARI.md) | Sistemin bütünü ve nedenleri |
| [docs/harita.md](docs/harita.md) | "X nerede?" |
| [docs/ops/](docs/ops/) | Kurulum, ilk yayın, yedek, izleme, KVKK notu |

## .NET sürümünü değiştirme

Birlikte güncellenir: `Directory.Build.props` (`TargetFramework`), `Directory.Packages.props` (EF Core / Npgsql),
`scripts/setup.sh`, `.github/workflows/ci.yml`.
