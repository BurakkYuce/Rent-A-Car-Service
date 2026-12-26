# KARARLAR — kullanıcı kararları, sıradaki işler, bilinçli "yapılmaz"lar

Tek doğruluk kaynağı burasıdır; koddaki "KARARLAR.md FAZ-xx" notları buraya bakar, FAZ numaralarını değiştirme.
Karar değişirse eski satırı düzelt, altına yenisini ekleme.

## Sıradaki işler

1. **Bütün veri alanlarını İngilizceye çevir** (karar 2026-12-26). Entity, kolon, JSON, form alanı ve enum değerleri; yaklaşık
   120 tablo, 745 API şeması. Canlı veri olmadığı için eski kolon adı ya da eski API adı **taşınmaz**; migration zinciri tek
   temiz başlangıç migration'ına indirilir. Resmî Türkçe adlar (KABİS, HGS, e-Fatura alanları) kendi modülünde kalır.
   Aynı işte silinebilecekler: eski Blazor adres haritası (`Spa/Cutover.cs`), saat kayması düzeltmesi
   (`FixBlazorSaatKaymasi`, `scripts/saat-kaymasi/`), eski tema eşlemeleri.
2. **Firma siteleri yeniden yapılacak:** çok sayfalı, üç tasarım (Kurumsal, Premium, Modern). Tarif `docs/firma-siteleri-prompt.md`;
   kullanıcı üç tıklanabilir örneği onaylamadan uygulamaya geçilmez.
3. **Firma siteleri Türkçe ve İngilizce** (karar 2026-12-26). Sabit yazılar iki dilde hazır gelir, firma kendi metninin
   İngilizcesini isterse girer.
4. **İlk yayın:** `docs/ops/ilk-yayin.md`, kullanıcıyla birlikte.

## Kullanıcıdan cevap bekleyen sorular

| Soru | Bugünkü davranış | Öneri |
|---|---|---|
| Tarihli (sezonluk) tarife genel tarifeyi yensin mi? | İkisi de uyuyorsa kod sırasına göre seçilir; tarih önceliğe girmez | Yensin. Tek yer: `RateMatrixResolution.ByPreference` (para PR'ı) |
| Haftalık fiyat 8. günde başlıyor; 7 gün 8 günden pahalı çıkabilir. Böyle mi kalsın? | 8–29 gün haftalık, 30+ aylık kademe | — |
| Havalimanı teslim ücreti tahsil edilsin mi? | Tanımlı ama hiçbir yerde alınmıyor, bu yüzden sitede ücretli teslim seçilemiyor | — |
| Operatör kira seçmeden assistans talebi açabilsin mi? | Açamaz: talebin ofisi yok, şubesiz kayıt bütün şubelere görünürdü | — |
| Ürünün adı | Panelde RentACar, sitede RentPro | Ad verilince tek seferde değişir |
| "Aşağıya Yansıt" komisyon hesabına girsin mi? (FAZ-24) | Yalnız oranları diğer kaynaklara kopyalar | — |
| Rotatif kredi formülü (FAZ-74) | "Rotatif" seçimi anlaşılır mesajla reddedilir | Formül gelince küçük PR |

## Bilinen açık konular
- **Gerçek adaptörü olmayan bağlantılar:** e-Fatura/e-Arşiv ve KABİS (iç akış ve kuyruk hazır), HGS canlı sorgu (dosyadan içe
  aktarma var), banka/POS (iyzico adaptörü var, para yoluna bağlı değil), acente/broker XML (hiç yok). Hepsi kimlik bilgisi ister.
- Fiyat motoru referans sistemle kuruşu kuruşuna karşılaştırılmadı.
- Depozito iadesinde 0,01 TL tolerans; dönem kilidi transaction'dan önce kontrol edilir; kapalı dönemden ters alınan tahsilat
  o günün toplamını değiştirir.
- Bazı rapor aralıkları ve günlük durum tablosu UTC gününü kullanır.
- Pasif ve kapalı firmaların kuyruktaki işleri bekler.
- `SaatFarkiToleransDk` ayarı bağlı değil (sabit 3 saat).
- NuGet güvenlik uyarısı: `Identity.Core`, `Cryptography.Pkcs`, `Cryptography.Xml` 10.0.11.
- Denenmedi: `kurulum.sh` gerçek sunucuda, yedekten geri yükleme tatbikatı, gerçek iPhone, yük testi.

---

## GENEL POLİTİKA — yeni tutar alanları deftere yazmaz
Sonradan eklenen tutar ve oran alanları (hukuk dosyası, sigorta zeyil primi, kredi özet kartı, komisyon/önödeme/indirim/puan
oranı…) **bilgi alanıdır**. Gerçek para hareketi yalnız kasa/banka tahsilat-ödeme akışından geçer; iki yolu birden açmak çift
sayım üretir. Her böyle alan için: entity notunda gerekçe, ekranda yazılı uyarı ve alan uçuk bir değerle doluyken raporların
**değişmediğini** doğrulayan test.

FAZ-13, 15, 17, 18, 41 ve 82 bu politikanın kapsamındadır; FAZ-11, 46, 53, 57, 58 ve 67 ayrıca karar taşımaz. FAZ-17'de çok katmanlı fiyat yalnız alandır;
resmî tutar değişmez, araç siparişi deftere yazmaz.

## Para kararları

| Karar no | Konu | Karar |
|---|---|---|
| **FAZ-12** | Araç gelir-gider tablosu | "Seçenek B": Ek Hizmet raporuna araç bazlı görünüm eklenir; Kârlılık, Filo Analiz ve Ek Hizmet ayrı kalır |
| **FAZ-16** | Servis faturası ve ödemesi | Deftere **bağlanmaz**. Servis kaydı bilgidir, gerçek maliyet Giderler ekranından girilir |
| **FAZ-24** | "Aşağıya Yansıt" | Yalnız kendi tablosunda oran kopyalar (açık soru yukarıda) |
| **FAZ-29** | Tek cari toplu kapatma | Seçim güncel borcu aşamaz. Hangi tahsilat hangi kalemi ne kadar kapattı **kalıcı tahsis tablosunda** tutulur; bakiye kontrolü tek başına yetmez (100 + 900 borçta aynı kalem yeniden kapatılabiliyordu). Kısmi kapatma serbest. Kalem kira faturasından geliyorsa tahsilat o kiraya bağlanır |
| **FAZ-30** | Otomatik tahsilatı elle başlatma | `DonemselOtomatikTahsilat` ayarından bağımsız çalışır; ekranda "otomatik iş kapalı" bilgisi gösterilir |
| **FAZ-47/48** | Çok taraflı bakiye (müşteri/firma/kaynak) | **Eklenmez.** Kira bedeli bölüşülmez, kiralayan öder; acente komisyonu ayrı muhasebeleşir |
| **FAZ-49** | Rezervasyon kaynağı oranları | Oranlar bilgidir, hesaba girmez. İş kuralı bayrakları (uzatma yasağı, tarih kilidi, km sınırsızlığı) gerçekten uygulanır |
| **FAZ-50** | Hesap bazlı kasa/banka defteri | Geçmiş kayıtlara dokunulmaz; hesabı bilinmeyenler "hesap belirtilmemiş" kovasında görünür |
| **FAZ-51** | ÖTV, tevkifat, damga vergisi | Fatura üzerinde bilgi kalır; defter net + KDV + toplam yazar. Tam karşılığı istenirse ayrı para işi (tevkifatta yön hatası klasik tuzak) |
| **FAZ-56** | Bakiye düzeltme | Ayrı "Muhasebe Düzeltmesi" hesap türü; raporda ayrı satır, gelir/gider toplamına karışmaz |
| **FAZ-60** | Trafik cezasında kalan | **Satır bazında** kalan: her ceza satırının kendi ödeneni ve kalanı vardır |
| **FAZ-64** | Giderin kısmi ödemesi | Gider ilk girişte **tam** tutarıyla deftere yazılır; ödenen/kalan yalnız takip alanıdır |
| **FAZ-71** | Tarifede km | Km değeri **günlük** limittir, gün sayısıyla çarpılır (200 km × 5 gün = 1.000 km). Haftalık ve aylık kademenin ayrı km alanı vardır |
| **FAZ-73** | Doluluk çarpanı | Tavan %50 |
| **FAZ-74** | Rotatif kredi | Formül gelene kadar güvenli red |
| **FAZ-79** | "Potansiyel gelir" | Onaylı tarife matrisinden hesaplanır; `Gelir/Gider/NetKar` toplamına **asla** eklenmez |
| **FAZ-84** | Tahsilat kanalı | Tahsilat belgesine kalıcı yazılır; defter şeması değişmez |
| — | Rezervasyon düzenleme | Doluluk çarpanı **uygulanmaz**; müşteriye verilmiş fiyata zam binmez. Fiyatı etkilemeyen düzenleme kilitli fiyatı korur |
| — | Cari ekstre | `FinanceWrite` ya da `ViewReports` ister; operatör göremez |
| — | Yakıt ölçeği | Tek iç ölçek 0–12 (on ikide bir depo). Dış API yüzde konuşur, sınırda çevrilir; birim ücret de çevrilir |
| — | Kasa/banka eksi bakiye | Bilinçli olarak serbest |

## Yetki ve kişisel veri kararları
- **Menü** rolden değil izinden türer; sunucu süzer, istemci süzmez.
- **Şube** ekleme, değiştirme ve silme yalnız Admin; dönem kilidini açmak `FinanceReverse` ister.
- **Denetim izinde firmanın kendi IBAN ve VKN'si** son 4 karakteriyle görünür (`********1234`): ödeme yönlendirme dolandırıcılığı
  fark edilebilsin. Müşteri ve personel verisi, sırlar tam maskedir. İzin listesi `AuditSecretMask.PartialMaskFields`; yeni alan
  eklemek kullanıcı kararıdır. Bilinen sınır: şahıs firmasında VKN, TC olabilir.
- **Kişisel veri dışa aktarmada** bilinçli olarak vardır: `docs/ops/kvkk-export-notu.md`.

## Görünüm kararları
- **Firma sitelerinde bej, krem ve kahverengi yok.** Yönetim panelinin açık kâğıt zemini kalır; yasak panel için geçerli değil
  (karar 2026-12-26).
- **Firma sitesi panelden düzenlenir** (`/app/site-design`): metin, görsel, bölüm sırası, tema, renk. Tema motoru ve sürükle-bırak
  sayfa kurucu yapılmaz.

---

## YAPILMAZ — referans sistemde olup bilerek eklenmeyenler

| Ekran | Neden yok |
|---|---|
| Tablet yönetimi, mobil teslimat (tablet oturumu) | Sahada tablet donanımı yönetmiyoruz; tek arayüz bütün cihazlarda çalışır. Ayrı oturum tablosu kira kaydıyla çelişen ikinci kaynak olurdu |
| Uzak destek indirme sayfası | İş kuralı yok |
| Ayrı "kampanya yönetimi" ekranı | İşi kiralama kuralları ve kampanya kodu yapıyor |
| Kullanıcının kendi raporunu kurması | Ayrı bir ürün büyüklüğünde. Yeni kırılım istenirse mevcut rapora eklenir |
| 24 sekmeli tek ana sayfa | Her biri kendi raporunda; Panel özet ve bağlantı taşır |
| Kullanıcı başına 100 menü kutucuğu | Rol + izin + kullanıcı istisnası var; ikinci bir yetki kaynağı çelişki üretir |
| Para birimi tanımında elle kur | Kur tek yerden gelir (`/kurlar`: TCMB + firmanın sabit kuru) |
| Hesap tanımlama ekranı | Hesap kodları ekranıyla aynı |

Bu satırlar bir varsayıma dayanır ("sahada tablet yok" gibi). Varsayım değişirse karar da değişir: kullanıcıya sor, satırı güncelle.
