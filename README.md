# BLM4581 — Etkileşimli Eğitim Platformu (Web Portalı)

ASP.NET Core Razor Pages + PostgreSQL + EF Core ile geliştirilen eğitim platformu.

Ekip: Ramazan, Nisa, Baran

## Gereksinimler

- .NET 10 SDK (`dotnet --version` ile 10.0.1xx veya üstü)
- Docker ve Docker Compose (PostgreSQL için)

## Kurulum

1. Depoyu klonlayın ve klasöre girin.

2. Veritabanı şifresini oluşturun. `.env` dosyası depoya gönderilmez.

   ```bash
   cp .env.example .env
   ```

   Windows PowerShell’de bu adım için `Copy-Item .env.example .env` komutunu kullanın.

   `.env` içindeki `POSTGRES_PASSWORD` değerini kendinize göre değiştirin.

3. PostgreSQL'i başlatın (bilgisayarın 5433 portunda çalışır):

   ```bash
   docker compose up -d
   ```

4. Bağlantı dizesini user-secrets'a kaydedin. `SIFRE` yerine `.env`'deki şifreyi yazın:

   ```bash
   dotnet user-secrets set "ConnectionStrings:Varsayilan" "Host=localhost;Port=5433;Database=egitim;Username=egitim;Password=SIFRE" --project src/EgitimPlatformu.Web
   ```

5. Proje araçlarını (dotnet-ef) yükleyin:

   ```bash
   dotnet tool restore
   ```

6. Veritabanını migration'larla oluşturun:

   ```bash
   dotnet ef database update --project src/EgitimPlatformu.Web
   ```

7. Uygulamayı çalıştırın ve terminalde yazan adresi açın (http://localhost:5080):

   ```bash
   dotnet run --project src/EgitimPlatformu.Web --launch-profile http
   ```

## Üyelik ve içerik aktarımı (2. hafta)

İlk kurulumda migration adımından sonra, normal kayıt kabul etmeden önce
Yönetici/Öğrenci rollerini ve başlangıç yönetici hesabını hazırlayın:
[Linux/Zsh hazırlık adımları ve hesap kuralları](docs/UYELIK.md).

Kayıt, giriş ve çıkış Nisa'nın mevcut `/Hesap` sayfaları üzerinden gerçek Identity
oturumuyla çalışır. Yöneticiye özel JSON aktarım ucu ve terminal aracı için
[içerik aktarımı sözleşmesine](docs/ICERIK_AKTARIMI.md) bakın.

Testler (gerçek PostgreSQL'e dokunmadan SQLite kullanır):

```bash
dotnet test EgitimPlatformu.slnx
```

## Yeni migration ekleme

Model sınıflarında değişiklik yaptıktan sonra:

```bash
dotnet ef migrations add DegisiklikAdi --project src/EgitimPlatformu.Web
dotnet ef database update --project src/EgitimPlatformu.Web
```

## Gönderim geçmişi (4.1)

Yeni sürümü başlatmadan önce hedef ortamın yedeğini alın ve Kurulum bölümündeki
`dotnet ef database update` adımını o ortamın bağlantı ayarıyla uygulayın.
`GonderimGecmisi` migration'ı gönderim tablosunu ekler. Sunucu açılışında
migration çalıştırılmaz. Tablo henüz yoksa web ve API geçmişi 503 ile bildirir.
Demo için ayrı bir veritabanı kullanın.

Oturum açıp bir kod görevinde **Test Et** seçeneğiyle gönderim oluşturabilir,
**Gönderimlerim** sayfasında sonucu açabilirsiniz. Misafir denemeleri,
**Çalıştır** işlemleri ve otomatik test bulunmayan denemeler geçmişe eklenmez.
Mobil istemci sözleşmesi [Flutter devir metninde](docs/FLUTTER_DEVAM_PROMPTU.txt).

## Python kod çalıştırma sandbox'ı

Öğrenci kodu Docker’ın Linux konteynerinde çalışır. Sandbox, çalışan Docker Engine ve cgroup v2 gerektirir. Başlatıcı için Bash, `setsid` ve GNU `timeout` gerekir.

### Linux

Docker ve başlatıcı araçlarını uygulamayı çalıştıran ortamda kurun.

### Windows

1. Docker Desktop’ta **Use the WSL 2 based engine** ayarını açın ve Linux konteyner modunu seçin. [Docker Desktop ve WSL 2](https://docs.docker.com/desktop/features/wsl/)
2. `wsl --list --verbose` ile varsayılan dağıtımın WSL 2 olduğunu kontrol edin. Docker Desktop’ta **Settings → Resources → WSL Integration** altında bu dağıtımı etkinleştirin.
3. PowerShell’de `wsl --exec docker info --format '{{.OSType}} {{.CgroupVersion}}'` komutunun `linux 2` döndürdüğünü kontrol edin. Uygulamayı Kurulum bölümündeki `dotnet run` komutuyla PowerShell’den başlatabilirsiniz. Uygulama sandbox betiğini varsayılan WSL dağıtımında çalıştırır.

### İmaj ve doğrulama

Hafta 01 imajını depo kökünden Linux terminalinde veya Windows PowerShell’de oluşturun.

```bash
docker build -t egitim-python-sandbox:hafta-01 sandbox/python
```

Örnek pytest çalışmasını ve güvenlik sınırlarını Linux terminalinde doğrulayın. Windows’ta komutları WSL terminalinde, deponun bulunduğu klasörde çalıştırın.

```bash
bash scripts/test-python-sandbox-hata-yollari.sh
bash scripts/test-python-sandbox.sh
```

İlk betik Docker hata yollarını, Windows dosya yollarının dönüşümünü ve WSL iptal temizliğini sahte Docker ile sınar. İkinci betik pytest çıkış kodlarını ve izolasyon sınırlarını gerçek konteyner üzerinde denetler.

Paylaşılan çalıştırıcıyla aynı güvenli profilde örnek testleri elle çalıştırmak için:

```bash
SANDBOX_RUN_ID=elle-deneme bash scripts/run-python-sandbox.sh \
  --timeout 5 \
  --volume "$PWD/sandbox/python/ornek:/workspace:ro" \
  --workdir /workspace \
  -- \
  python -m pytest -q -p no:cacheprovider
```

Çalıştırıcı konteyneri önce oluşturur, süre aşımında açıkça zorla durdurup siler ve yalnızca temizlik doğrulandıktan sonra `124` koduyla çıkar. Normal tamamlanmada uygulamanın gerçek çıkış kodunu korur; Docker veya temizlik hatalarını `125` ile bildirir.

| Sınır | Amaç |
|---|---|
| `--network none` | Kullanıcı kodunun ağ erişimini kapatır. |
| `--cpus 0.5` | İşlemi yarım CPU çekirdeğiyle sınırlar. |
| `--memory 128m`, `--memory-swap 128m` | RAM'i 128 MiB ile sınırlar ve ek swap kullanımını engeller. |
| `--pids-limit 64` | Süreç çoğaltma saldırılarının etkisini sınırlar. |
| `--read-only` | Konteyner kök dosya sistemini salt okunur yapar. |
| `--tmpfs /tmp:...` | `/tmp` için 16 MiB geçici alan verir; çalıştırılabilir dosya ve ayrıcalık bitlerini engeller. Docker'ın `/dev/shm` gibi standart çalışma zamanı bağlamaları ayrıca bulunur. |
| `--cap-drop ALL` | Linux yeteneklerinin tamamını kaldırır. |
| `--security-opt no-new-privileges` | Sürecin yeni ayrıcalık kazanmasını engeller. |
| `--user 10001:10001` | Kodu root olmayan sabit kullanıcıyla çalıştırır. |
| `run-python-sandbox.sh --timeout 5` | Beş saniyeyi aşan çalışmayı durdurur, konteyneri siler ve geride çalışan iş bırakmadığını denetler. |

Bu hafta yalnızca imaj ve çalışma sözleşmesi hazırlanmıştır. ASP.NET Core tarafından konteyner başlatma, öğrenci kodu/testi aktarma ve çıktıyı API'ye döndürme işi 2.5 kapsamındadır.

## Klasör yapısı

```
EgitimPlatformu.slnx          Solution
src/EgitimPlatformu.Web/      Razor Pages uygulaması
  Models/                     Varlık sınıfları (Kategori, Egitim, Gorev)
  Data/                       DbContext ve örnek veri
  Migrations/                 EF Core migration dosyaları
  Pages/                      Sayfalar
docker-compose.yml            PostgreSQL
sandbox/python/               Python + pytest sandbox imajı ve örnek test
scripts/test-python-sandbox.sh Sandbox güvenlik ve davranış doğrulaması
scripts/run-python-sandbox.sh  Süre ve konteyner yaşam döngüsünü yöneten ortak çalıştırıcı
```

## Çalışma düzeni

- `main` korumalıdır; doğrudan push yapılamaz, değişiklikler yalnızca pull request ile girer.
- Her üyenin kendi dalı vardır: `baran`, `nisa`, `ramazan`. Herkes kendi dalında, kendi GitHub hesabıyla commit atar.
- Bir işi bitirince kendi dalından `main`'e pull request açın. Birleştirme yöntemi "Create a merge commit"tir;
  böylece her commit kendi yazarı ve tarihiyle `main`'de görünür.
- Başkasının işinin üzerine çalışmadan önce `main`'i kendi dalınıza alın:

  ```bash
  git switch <adiniz>
  git pull
  git fetch origin
  git merge origin/main
  ```

- Her hafta `raporlar/<adiniz>/hafta-NN.md` dosyasına kısa bir rapor yazın (şablon: [raporlar/README.md](raporlar/README.md)).

## Hafta 3 API ve mobil entegrasyon

JWT başlatma, erişim kuralları, Swagger ve mobil uçların sözleşmesi: [API_HAFTA_03](docs/API_HAFTA_03.md).

## Görev bazlı Python kaynağı

Güncel PY-01 (5 kod + 2 açıklama), görev bazlı sandbox, v2 içerik sözleşmesi ve mevcut DB için açık migration/plan/aktarım adımları: [GOREV_AKTARIMI_V2](docs/GOREV_AKTARIMI_V2.md). Normal açılışta migration veya içerik aktarımı yapılmaz.

Teknik Mülakat ve C# derslerini geri alınabilir şekilde yükleme/kaldırma: [DEMO_ICERIK](docs/DEMO_ICERIK.md).

## Jupyter çalıştırma (5. hafta)

Jupyter imajını oluşturmadan önce yukarıdaki Python sandbox imajını hazırlayın.
Notebook hizmeti tek çağrıda birden çok Python hücresini aynı çekirdekte çalıştırabilir.
Her çağrı kendi çekirdeğini ve konteynerini kullanır. Jupyter portu yayımlanmaz.

```bash
docker build -t egitim-jupyter:hafta-05 sandbox/jupyter
dotnet test EgitimPlatformu.slnx -e NOTEBOOK_DOCKER_TEST=1 --filter FullyQualifiedName~NotebookCalistirmaTests
```

Bu komutları Linux terminalinde veya Windows PowerShell’de çalıştırabilirsiniz. Test, .NET uygulamasının kullandığı başlatıcı üzerinden gerçek bir konteyner açar.

`INotebookCalistirmaServisi` uygulama içinden çağrılır. Hücre çıktıları Jupyter
`output_type` biçiminde döner. Çalıştırma sonucu tamamlanma, süre aşımı, çıktı
sınırı veya altyapı hatasını bildirir.

Notebook yönetimi, mobil yönetici API’si ve artımlı aktarım sözleşmesi için [API_HAFTA_06](docs/API_HAFTA_06.md).
