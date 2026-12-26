# Prompt — firma siteleri

Araç kiralama firmalarına, panelden yönetecekleri **gerçek, çok sayfalı** bir web sitesi yap. Üç ayrı tasarım olacak; firma
panelden birini seçer. Üçü de aynı sayfalara ve aynı veriye sahiptir, görünüşleri farklıdır.

## Önceki denemeler neden kötüydü
- Tek sayfalık site gibiydiler. "Araçlar" diye bir sayfa bile yoktu; her şey ana sayfaya yığılmıştı.
- Tabela, gösterge, otopark gibi **zoraki fikirler** sitenin önüne geçti: oyuncak gibi, karışık ve ucuz durdular.

Bu sefer fikir satma, **iyi bir kiralama sitesi yap**. Derinlik sayfalardan gelir, süsten değil.

## Örnek alınan siteler
Tasarımı kopyalanmaz; yapıları örnek alınır.

| Site | Alınacak | Alınmayacak |
|---|---|---|
| Kayak | Sonuç sayfası: süzgeç, sıralama, küçük ve okunaklı araç kartı, **toplam** fiyat, iptal koşulu kartın üstünde | Reklam, "fiyat artacak" baskısı |
| Avis | Menü düzeni; araç sınıfı, ofis, kampanya, hizmet ve rehber sayfaları; rezervasyonu görme ve iptal | Üç ayrı üyelik girişi, dönen kampanya bandı |
| rentacarss.com | Solda süzgeç, sağda araç ızgarası, "neredeyim" satırı, sınıfa göre araçlar | "Fiyat sorunuz", özensiz fotoğraf |
| AD Rent a Car | Her aracın kendi sayfası ve özellik tablosu, hizmet sayfaları, çok dil | Açılışta çıkan pencere, araya giren sohbet kutusu |

## Sayfalar

| Sayfa | İçinde ne var |
|---|---|
| **Ana sayfa** | Arama, öne çıkan araçlar, sınıflar, neden biz, ofisler, kampanya, yorum puanı. Kısa tutulur, her bölüm kendi sayfasına götürür |
| **Araçlar** | Bütün filo. Süzgeç: sınıf, vites, yakıt, kişi, fiyat. Sıralama, sayfalama |
| **Araç sınıfı** | Ekonomik, SUV, otomatik… Sınıfı anlatan kısa yazı ve o sınıfın araçları |
| **Arama sonucu** | Seçilen tarih ve yerde uygun araçlar, gün sayısı ve toplam fiyat, aynı süzgeçler |
| **Araç** | Fotoğraf galerisi, özellik tablosu, fiyat kademeleri, koşullar (yaş, ehliyet, depozito, km), benzer araçlar |
| **Rezervasyon** | Üç adım: ek hizmet ve güvence → bilgiler → özet. Toplam fiyat her adımda görünür |
| **Rezervasyonum** | Talep numarası ve telefonla durumunu görme, iptal isteme |
| **Ofisler** | Liste; her ofis ve havalimanı için ayrı sayfa: adres, harita bağlantısı, çalışma saatleri, telefon, oradaki araçlar |
| **Kampanyalar** | Liste ve her kampanyanın sayfası: koşul, bitiş tarihi, "bu kampanyayla ara" |
| **Hizmetler** | Havalimanı teslimi, uzun dönem, kurumsal, şoförlü… Firma hangilerini veriyorsa |
| **Kiralama koşulları** | Yaş, ehliyet, depozito, km, yakıt, iptal; başlıklara bölünmüş, okunabilir |
| **Güvence ve ek hizmetler** | Her paketin neyi kapsadığı, fiyatı |
| **Rehber (blog)** | Kategoriler, yazı sayfası, ilgili yazılar ve araçlar |
| **Sık sorulanlar** | Konulara ayrılmış |
| **Hakkımızda, İletişim, yasal sayfalar** | Gerçek adres, telefon, WhatsApp, form |

Kurallar:
- **Boş sayfa yok.** Firmanın verisi yoksa sayfa menüde çıkmaz. Uydurma yorum, puan ya da kampanya yazılmaz.
- Her sayfadan bir araca ya da aramaya tek dokunuşla geçilir. Her iç sayfada "neredeyim" satırı vardır.
- Her sayfanın kendi başlığı, açıklaması ve adresi olur; Google'da ayrı ayrı bulunur.

## Üç tasarım

| | **Kurumsal** | **Premium** | **Modern** |
|---|---|---|---|
| His | Büyük kiralama markası: net, hızlı, güvenilir | Otomobil markası: sinematik, sakin, pahalı | Uygulama gibi: sade, açık, çok kolay |
| İlk ekran | Büyük araç fotoğrafı ve arama kutusu | Firmanın vaadi ve puanı, tam ekran fotoğraf | Doğrudan araçlar ve fiyatlar, üstte ince tarih satırı |
| Zemin | Beyaz ve firmanın ana rengi | Koyu | Açık, bol boşluk |
| Araç listesi | Solda süzgeç, sağda ızgara | Az sayıda, büyük fotoğraflı satırlar | Kaydırılan kartlar, üstte süzgeç düğmeleri |
| Kime | Havalimanı ve şehir firması | Lüks ve az araçlı filo | Genç müşteri, telefondan kiralayan |

Fark yalnız renkte değil: menü, araç kartı, liste düzeni, araç sayfası ve yazı tipi üçünde de ayrı olsun. Logoları kapatınca
üç ayrı firmanın sitesi gibi dursunlar. Ama hiçbiri bir "tema fikri" anlatmasın.

## Görünüş kuralları
- Modern ve pürüzsüz, **boğucu değil**: ekranda tek ana iş, bol boşluk, kısa cümle.
- Küçük tatlı dokunuşlar yalnız işe yaradığı yerde: kart açılışı, süzgeç değişimi, tarih seçimi, "talebiniz alındı" anı.
- Fotoğraf başroldedir. Kötü ya da eksik fotoğraf da düzgün görünsün: aynı oran, aynı zemin, sınıfa göre çizim.
- Bej, krem ve kahverengi yok. Açılış penceresi, kendi kendine dönen bant, baskı yapan sayaç yok.
- Önce telefon: 390 px'te kusursuz, sonra masaüstü.

## Teknik sınırlar
- Tek uygulama kalır (`RentACar.PublicSite`). Yeni servis, yeni sunucu, arayüz kütüphanesi yok.
- **Modüler:** her sayfa grubu kendi klasöründe (araçlar, ofisler, kampanyalar, rezervasyon…). Sayfa ve veri ortaktır; tasarım
  yalnız çizer. Yeni sayfa eklemek üç tasarımı baştan yazdırmaz.
- **Hafif:** ilk açılış fotoğraflar hariç en çok 150 KB; telefonda ana içerik 2,5 saniyeden önce görünür; dış betik yok.
  Site JavaScript kapalıyken de çalışır, kendi küçük betiğimiz en çok 15 KB.
- Fiyat ve müsaitlik panelle aynı motordan gelir.
- Türkçe ve İngilizce; her sayfanın iki dilde adresi vardır.
- Panelden yönetilir: tasarım, renk, logo, menüde hangi sayfalar var, her sayfanın yazısı ve fotoğrafı, kampanya, hizmet,
  ofis bilgisi. Kaydetmeden önizleme.
- Ödeme alınmaz; rezervasyon panele **talep** olarak düşer.

## Çalışma sırası
1. **Üç tıklanabilir örnek.** Her tasarım için ana sayfa, araç listesi ve araç sayfası; gerçek araç adları ve fiyatlarla.
   Kullanıcı bakar, seçer, düzeltir. **Onay gelmeden devam etme.**
2. Ortak sayfaları ve veriyi yaz; tasarımsız hâliyle baştan sona gezilsin.
3. Onaylanan tasarımları sırayla uygula. Birini tamamen bitir, göster, sonra diğerine geç.
4. Eski dört tasarımı kaldır.

## Bitti sayılması için
- Telefonda, üç tasarımda da: ana sayfa → araçlar → süzgeç → araç → rezervasyon → "Rezervasyonum" baştan sona yapıldı ve
  talep panelde görüldü.
- 3 araçlı, 40 araçlı, fotoğrafsız ve kampanyasız firmayla denendi; hiçbirinde boş ya da bozuk sayfa yok.
- Sayfa ağırlığı ve hızı ölçüldü, sınırların içinde.
- Bağımsız biri müşteri gözüyle gezdi. Soru şu: **"Buradan araba kiralar mıydın, bu firmaya kartını verir miydin?"** Cevap hayırsa
  iş bitmemiştir.
