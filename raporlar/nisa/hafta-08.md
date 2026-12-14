# Hafta 08 — Nisa

## Yaptıklarım

- **8.2 hazırlığı:** Kayıtlı notebook'a Python/C# seçim alanı ekledim. Yalnız kernelspec metadata'sından okunabilen tür gösteriliyor; eksik/tanınmayan veya çelişkili bilgi Python varsayılmadan belirtiliyor. Seçim pasif; çekirdek değişikliği kaydedilmiyor, C# çalıştırma desteği sunulmuyor.
- Ortak yönetim menüsüne yetkili şablon hazırlık sayfası ekledim. Listeleme bağımlılığı açıklanıyor; oluşturma/düzenleme düğmeleri pasif. Kesinleşmemiş alanlar, model, API veya sahte kayıt eklenmedi.
- Mevcut asenkron hücre kodu, taslak koruması, çıkış uyarısı ve mobil hover/dokunmatik davranışı korundu; yeni bilgi alanı satıra geçebiliyor.
- Release derlemesi **0 hata/uyarıyla** tamamlandı. İlgili **69 .NET ve 15 JavaScript testi geçti**, başarısız/atlanan yok. Testler metadata, yönetici/öğrenci görünümü, yönetim yetkisi ve mevcut notebook regresyonlarını kapsıyor; gerçek API/sandbox uçtan uca testi değildir.
- Kullanıcı 8.2 manuel kontrollerini tamamladı ve sorun gözlemlemediğini bildirdi. Bu doğrulama backend entegrasyonunun veya C# çalıştırmanın tamamlandığı anlamına gelmiyor.

## Commit'ler / PR

- Commit mesajı: `8. hafta: çekirdek seçimi ve notebook şablon yönetimi arayüz hazırlığı`. Push/PR yapılmadı.

## Karşılaştığım sorunlar

- **8.2 tamamlanmadı:** Baran'ın 8.1 çekirdek seçimi ve şablon sözleşmeleri bekleniyor. Şablon listeleme, oluşturma, düzenleme formları ve kayıt işlemleri bu tanımlar olmadan bağlanmadı.
- Ramazan'ın C# çekirdeği entegrasyonu bekleniyor; yeni imaj veya çalıştırıcı geliştirilmedi. 8.5 ve 9.2'ye başlanmadı.
- Manuel kontroller kullanıcı tarafından doğrulandı; ajan tarafından ayrı bir tarayıcı/ekran genişliği matrisi uygulanmadı. Bilinen 6.3 CRLF/LF testi bu test seçimine dahil edilmedi ve değiştirilmedi.

## Gelecek hafta

- 8.1 sözleşmesi geldikten sonra mevcut arayüzleri gerçek çekirdek/şablon işlemlerine bağlamak; taslak ve sürüm kontrolünü yeniden doğrulamak.
- Backend entegrasyonu sonrası gerçek seçim/şablon akışları için manuel kontrolleri tekrarlamak.
