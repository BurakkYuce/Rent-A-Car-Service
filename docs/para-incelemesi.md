# Para ve yetki değişikliğinde bağımsız inceleme

Kodu yazan ajan kendi işini inceleyemez. Ayrı bir ajan, PR'ın son commit'inde ayrı bir detached worktree'de çalışır. Commit ve
push yapmaz; denemelerini izlenmeyen test dosyası olarak yazar. Yerel `racar` veritabanına yazmaz: `WebFixture` kullanır.

Critical/High/Medium sıfırlanana kadar düzeltilir ve **aynı** inceleyici yeniden doğrular; düzeltmenin yeni açık getirmediğine
özellikle bakar. İşe yarayan denemeler kalıcı teste çevrilir.

## İstem şablonu
> Sen bağımsız inceleyicisin. PR #<no> (<özet>) için görevin çürütmek. Açıklamaya güvenme, çalıştırarak kanıtla.
> Worktree: `<yol>` (detached, `<sha>`).
>
> 1. **Çift sayım:** aynı anahtar aynı/farklı içerik, aynı anda N gönderim, iki kullanıcı, iki sekme, yanıtı kaybolan isteğin tekrarı.
> 2. **Defter:** borç = alacak, işaret, cari bakiye. Beklenen değeri elle kur.
> 3. **Döviz:** TRY'de kur 1'den farklı, kur değişince iade.
> 4. **Yetki:** başka şube 403, başka kiracı 404, izinsiz rol, RLS.
> 5. **Girdi:** taşma, uzun metin, negatif, sıfır; 500 dönen girdi var mı.
> 6. **Hata kodu:** `dogrulama`, `yetki_yok`, `cakisma`, `mukerrer`, CSRF.
> 7. **Ekran:** "1.500,50" yazımı, satır değişince eski tutar, bayat sürüm, dokunmadan kaydet-aç-kaydet kayması, tarayıcıda
>    kalan kişisel veri.
>
> Her bulgu: önem (Critical/High/Medium/Low), kanıt (deneme + çıktı), dosya:satır, öneri. Son satır
> "Critical/High/Medium: N" ve doğruladığın SHA.
