# Hafta 07 — Nisa

## Yaptıklarım

- **7.2:** Mevcut notebook tasarımını ve asenkron akışı koruyarak dokunmatik hücre araçlarını ve ekleme butonlarını 44 px hedef boyutuna getirdim; masaüstü hover davranışı korundu.
- Ders paneline İçerik ile Kod editörü arasına Notebook kısayolu ekledim. Yalnız erişilebilir notebook bulunan derste gösteriliyor ve mevcut notebook bölümüne gidiyor; mobil satıra geçme davranışı korundu.
- Kullanıcı manuel mobil kontrollerde hücre yerleşimi, dokunmatik araçlar, asenkron kayıt, taslak koruma, sayfadan çıkış uyarısı ve öğrenci görünümünü başarıyla doğruladı.
- Release derlemesi başarılı. Mobil düzenleme sonrası **55 .NET ve 11 JavaScript**, son navigasyon düzenlemesinde **32 .NET ve 4 JavaScript testi** geçti; ilgili çalıştırmalarda başarısız/atlanan yok. Sayılar ayrı çalıştırmalara aittir.

## Commit'ler / PR

- Commit mesajı: `7. hafta: notebook mobil uyumluluğu ve ders navigasyonu`. PR kullanıcı tarafından açılacak.

## Karşılaştığım sorunlar

- Tarayıcı aracına Chrome erişimi verilmedi; ajan 360/390/768/1024/1440 px görsel matrisini doğrulamadı. Manuel başarılar kullanıcının bildirdiği kontrollerle sınırlıdır.
- İlk .NET denemesinde testhost bağlantısı zaman aşımına uğradı; normal süreç ortamında tekrar başarılı oldu. Bilinen 6.3 CRLF/LF testi bu seçime dahil edilmedi ve değiştirilmedi.
- **7.5 ortak görevi tamamlanmadı;** ML çekirdek imajı ve eğitim notebook'ları için ekip koordinasyonu bekleniyor.

## Gelecek hafta

- 7.5 kapsamındaki ML imajı ve notebook içeriklerinin sorumluluklarını ekiple netleştirmek.
