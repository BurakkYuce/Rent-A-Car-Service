# Dış API sözleşmesi (`/api/v1`)

`src/RentACar.Api`: JWT korumalı, ayrı host. OpenAPI belgesi (`/openapi/v1.json`) yalnız Development ortamında sunulur.
İş kuralı, yetki ve kiracı yalıtımı web ile **aynı** servislerden geçer; API'ye özel iş mantığı yazılmaz.

Yetkilendirme uçta `RequirePermission(Permission.X)` ile ve servisin istediği izinle aynı (silme/iptal
`OperationsDelete`, ters kayıt `FinanceReverse`); rate limiter burada da kurulu.

**Sözleşme (`/api/v1`):**

- **Hata zarfı** `{ error, message, field? }`: 400 `validation` (alan/başlık belliyse `field`), 403 `forbidden`,
  404 `not_found`, 409 `conflict` (müsaitlik ya da kayıt bu sırada değişti), 409 `duplicate` (TC/vergi no/plaka zaten
  kayıtlı), 409 `duplicate_submission` (aynı işlem ikinci kez gönderildi). Kolona sığmayan sayı/metin de 400
  `validation`'dır (`ColumnOverflow`; uçta sınırı olmayan alanda `field` yok).
- **Para:** tahsilat, ödeme ve virman `Idempotency-Key` başlığı ister; ayrıntı `docs/api/idempotency-envanteri.md`.
  `rentalId` taşıyan işlemde şube kapsamı, "cari = kiranın müşterisi" ve tutar/kur/metin sınırları web ile ortak kuraldır
  (`Application/Finance/CashEntryRules.cs`, `MoneyInputRules.cs`; `CashService` şubeyi denetlemez).
- **Raporlar:** hepsi firma geneli; şubeye bağlı kullanıcıya 403 (`BranchScope.RequireFirmWide`, web ile aynı).
- **Okuma izinleri** web'deki karşılığıyla aynı: cari = işlem, finans ya da rapor; araç = işlem ya da rapor; kira = işlem ya da
  finans; rezervasyon ve ek hizmet = işlem.
- **Fatura okuma:** şubeye bağlı kullanıcı yalnız kendi şubesinin kiralarına ait faturaları görür; başka şubenin ya da kirasız
  (firma geneli) faturanın detayı 403. Kural web ile ortak: `InvoiceService.VisibleIdsAsync` / `RequireInScopeAsync`.
- **KVKK:** cari yanıtında TC numarası yok (`tcKimlikVar`), bireysel caride vergi no yok (`vergiNoVar`), anonim carinin
  ad/iletişim/adresi `null` ve görünen adı "Anonim müşteri" (raporlarda da).
- **Cari `PUT`:** görünen alanlar tam değiştirilir (`null` = boşalt). Yanıtta gösterilmeyen alanda `null` = koru,
  `""` = temizle. Sözleşmede olmayan alanlar (ehliyet/pasaport no, KVKK rızası, IBAN…) olduğu gibi kalır.
