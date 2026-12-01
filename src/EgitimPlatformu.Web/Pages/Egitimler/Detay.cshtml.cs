using System.Data.Common;
using System.Security.Claims;
using EgitimPlatformu.Web.Data;
using EgitimPlatformu.Web.Models;
using EgitimPlatformu.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using EgitimPlatformu.Web.Controllers;
using Microsoft.AspNetCore.RateLimiting;

namespace EgitimPlatformu.Web.Pages.Egitimler;

[EnableRateLimiting("mobil")]
[RequestSizeLimit(256 * 1024)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class DetayModel(UygulamaDbContext db, MarkdownServisi markdown, ILogger<DetayModel> logger,
    DersErisimi erisim, IGorevKodServisi gorevRunner, IMobilKodServisi dersRunner, GonderimServisi gonderimler,
    IlerlemeServisi ilerleme, IConfiguration configuration) : PageModel
{
    public Egitim? Egitim { get; private set; }
    public string IcerikHtml { get; private set; } = "";
    public List<GorevIcerigi> Gorevler { get; private set; } = [];
    public string? Hata { get; private set; }
    public bool CalistirmayaIzinVar { get; private set; }
    public DersIlerlemesi? Ilerleme { get; private set; }
    public List<NotebookBaglantisi> Notebooklar { get; private set; } = [];
    public string? NotebookHatasi { get; private set; }
    [TempData] public string? IlerlemeMesaji { get; set; }
    // Kuyruk ve çalıştırıcı üst sınırından sonra yanıt/kayıt için 15 saniye ayır.
    public int IstekZamanAsimiMs => (int)Math.Clamp(
        1000L * (15L + configuration.GetValue("Sandbox:BeklemeSaniye", 15)
                     + configuration.GetValue("Sandbox:IslemUstSiniriSaniye", 30)), 20000L, int.MaxValue);
    public bool GorevBazli => Gorevler.Any(g => g.Tur != "eski-pytest");
    public List<DersBaglantisi> KategoriDersleri { get; private set; } = [];
    public DersBaglantisi? OncekiDers { get; private set; }
    public DersBaglantisi? SonrakiDers { get; private set; }

    public async Task<IActionResult> OnGetAsync(int? id, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid || id is null or <= 0) return Bulunamadi();
        try
        {
            Egitim = await db.Egitimler.AsNoTracking().Include(e => e.Kategori).Include(e => e.Gorevler)
                .SingleOrDefaultAsync(e => e.Id == id, cancellationToken);
            if (Egitim is null) return Bulunamadi();
            // Metin erişimi mevcut davranışta herkese açıktır. Çalıştırma/test kontrolleri değişmez.
            if (Egitim.KategoriId.HasValue)
            {
                KategoriDersleri = await db.Egitimler.AsNoTracking().Where(e => e.KategoriId == Egitim.KategoriId)
                    .OrderBy(e => e.Sira).ThenBy(e => e.Id)
                    .Select(e => new DersBaglantisi(e.Id, e.Kod, e.Baslik)).ToListAsync(cancellationToken);
                var konum = KategoriDersleri.FindIndex(e => e.Id == Egitim.Id);
                if (konum > 0) OncekiDers = KategoriDersleri[konum - 1];
                if (konum >= 0 && konum + 1 < KategoriDersleri.Count) SonrakiDers = KategoriDersleri[konum + 1];
            }
            IcerikHtml = markdown.DersHtml(Egitim.IcerikMarkdown, Egitim.Kod, Egitim.Baslik);
            Gorevler = Egitim.Gorevler.Where(g => g.Aktif).OrderBy(g => g.No).ThenBy(g => g.Id)
                .Select(g => new GorevIcerigi(g.Id, g.No, g.Baslik, markdown.Html(g.Aciklama),
                    g.Tur, g.BaslangicKodu, g.Tur == "kod" && g.KontrolJson != null)).ToList();
            CalistirmayaIzinVar = User.Identity?.IsAuthenticated == true || await erisim.IlkDers(Egitim, cancellationToken);
            if (User.FindFirstValue(ClaimTypes.NameIdentifier) is { } kullaniciId)
            {
                try
                {
                    Notebooklar = await db.Notebooklar.AsNoTracking().Okunabilir(kullaniciId).Where(n => n.EgitimId == Egitim.Id)
                    .OrderBy(n => n.Baslik).ThenBy(n => n.Id)
                    .Select(n => new NotebookBaglantisi(n.Id, n.Baslik)).ToListAsync(cancellationToken);
                }
                catch (Exception ex) when (GonderimGecmisiHatasi.VeritabaniHatasiMi(ex))
                {
                    logger.LogWarning(ex, "Ders notebook'ları okunamadı: {EgitimId}", id);
                    NotebookHatasi = "Bu dersin notebook’larına şu anda ulaşılamıyor. Ders içeriğini kullanmaya devam edebilirsin.";
                }
                try { Ilerleme = (await ilerleme.ListeAsync(kullaniciId, cancellationToken, Egitim.Id)).SingleOrDefault(); }
                catch (Exception ex) when (GonderimGecmisiHatasi.VeritabaniHatasiMi(ex))
                {
                    logger.LogWarning(ex, "Ders ilerlemesi okunamadı: {EgitimId}", id);
                }
            }
        }
        catch (Exception ex) when (ex is DbException || ex is InvalidOperationException { InnerException: DbException })
        {
            logger.LogError(ex, "Ders okunamadı: {EgitimId}", id);
            Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            Hata = "Ders içeriğine şu anda ulaşılamıyor. Lütfen daha sonra yeniden deneyin.";
        }
        return Page();
    }

    public async Task<IActionResult> OnPostTamamlaAsync(int id, CancellationToken ct)
    {
        var kullaniciId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(kullaniciId)) return Challenge();
        try
        {
            var sonuc = await ilerleme.ElleTamamlaAsync(kullaniciId, id, ct);
            if (sonuc == TamamlamaSonucu.Bulunamadi) return NotFound();
            IlerlemeMesaji = sonuc == TamamlamaSonucu.TestGerekli
                ? "Bu dersi tamamlamak için otomatik testleri geç."
                : "Ders tamamlandı.";
        }
        catch (Exception ex) when (ex is DbUpdateException || GonderimGecmisiHatasi.VeritabaniHatasiMi(ex))
        {
            logger.LogWarning(ex, "Ders tamamlanamadı: {EgitimId}", id);
            IlerlemeMesaji = "İlerleme kaydedilemedi. Tekrar dene.";
        }
        return RedirectToPage(new { id });
    }

    private IActionResult Bulunamadi()
    {
        Response.StatusCode = StatusCodes.Status404NotFound;
        Hata = "Aradığın ders bulunamadı.";
        return Page();
    }

    // Cookie + Razor antiforgery adaptörü. Mobil controller/JWT ve sandbox değiştirilmez.
    // İstek DTO'su ve sonuçlar mevcut çalıştırma servislerinin sözleşmesidir.
    public Task<IActionResult> OnPostCalistirAsync(int? id, int? no, [FromBody] MobilKodIstegi? input, CancellationToken ct)
        => KoduGonderAsync(id, no, input, false, ct);

    public Task<IActionResult> OnPostTestAsync(int? id, int? no, [FromBody] MobilKodIstegi? input, CancellationToken ct)
        => KoduGonderAsync(id, no, input, true, ct);

    private async Task<IActionResult> KoduGonderAsync(int? id, int? no, MobilKodIstegi? input, bool test, CancellationToken ct)
    {
        if (id is null or <= 0) return NotFound(new { mesaj = "Ders bulunamadı." });
        if (!ModelState.IsValid || string.IsNullOrWhiteSpace(input?.Kod) || input.Kod.Length > 32000)
            return BadRequest(new { mesaj = "1–32000 karakter arasında çalıştırılacak kod yazın; görev numarasını kontrol edin." });
        try
        {
            var ders = await db.Egitimler.AsNoTracking().Include(e => e.Gorevler).SingleOrDefaultAsync(e => e.Id == id, ct);
            if (ders is null) return NotFound(new { mesaj = "Ders bulunamadı." });
            if (User.Identity?.IsAuthenticated != true && !await erisim.IlkDers(ders, ct))
                return StatusCode(401, new { mesaj = "Bu derste kod çalıştırmak için oturum açın." });

            var aktifGorevler = ders.Gorevler.Where(g => g.Aktif).ToArray();
            if (aktifGorevler.Any(g => g.Tur != "eski-pytest"))
            {
                var gorev = aktifGorevler.SingleOrDefault(g => g.No == no);
                if (gorev is null) return NotFound(new { mesaj = "Aktif görev bulunamadı." });
                if (gorev.Tur != "kod" || gorev.KontrolJson is null)
                    return StatusCode(409, new { mesaj = "Bu görevde otomatik program kontrolü yok." });
                var baslangic = System.Diagnostics.Stopwatch.GetTimestamp();
                var sonuc = await gorevRunner.CalistirAsync(gorev, input.Kod, test, ct);
                var sure = System.Diagnostics.Stopwatch.GetElapsedTime(baslangic);
                if (!test) return new JsonResult(sonuc);
                var gonderimId = await gonderimler.KaydetAsync(User.FindFirstValue(ClaimTypes.NameIdentifier),
                    ders, gorev, input.Kod, new(sonuc.Basarili, sonuc.Durum, sonuc.Cikti, sonuc.Hata, sonuc.CikisKodu), sure, ct);
                return new JsonResult(sonuc with { GonderimId = gonderimId });
            }

            if (no.HasValue) return StatusCode(409, new { mesaj = "Bu derste dersin tamamı için kod yazın." });
            if (test && string.IsNullOrWhiteSpace(ders.TestKodu))
                return StatusCode(409, new { mesaj = "Bu derse henüz otomatik test eklenmemiş." });
            var dersBaslangic = System.Diagnostics.Stopwatch.GetTimestamp();
            var dersSonucu = await dersRunner.CalistirAsync(input.Kod, ders.TestKodu, test,
                aktifGorevler.Where(g => g.No.HasValue).Select(g => g.No!.Value).ToArray(), ct);
            var dersSuresi = System.Diagnostics.Stopwatch.GetElapsedTime(dersBaslangic);
            if (!test) return new JsonResult(dersSonucu);
            var dersGonderimId = await gonderimler.KaydetAsync(User.FindFirstValue(ClaimTypes.NameIdentifier),
                ders, null, input.Kod, new(dersSonucu.Basarili, dersSonucu.Durum, dersSonucu.Cikti, dersSonucu.Hata,
                    AtlananTestVar: dersSonucu.Gorevler.Any(g => g.Durum == "atlanmis")), dersSuresi, ct);
            return new JsonResult(dersSonucu with { GonderimId = dersGonderimId });
        }
        catch (DbUpdateException ex)
        {
            logger.LogWarning(ex, "Gönderim kaydedilemedi: {Id}", id);
            return StatusCode(503, new { mesaj = GonderimGecmisiHatasi.KayitMesaji, durum = "gonderim_kayit_hatasi" });
        }
        catch (Exception ex) when (ex is DbException || ex is InvalidOperationException { InnerException: DbException })
        {
            logger.LogWarning(ex, "Editör için ders okunamadı: {Id}", id);
            return StatusCode(503, new { mesaj = "Derse şu anda ulaşılamıyor. Daha sonra yeniden deneyin." });
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or IOException)
        {
            logger.LogWarning(ex, "Editör sandbox servisine ulaşamadı: {Id}", id);
            return SandboxHataYaniti.Olustur(ex);
        }
    }

    public sealed record GorevIcerigi(int Id, int? No, string Baslik, string AciklamaHtml,
        string Tur, string BaslangicKodu, bool OtomatikKontrolVar);
    public sealed record DersBaglantisi(int Id, string Kod, string Baslik);
    public sealed record NotebookBaglantisi(int Id, string Baslik);
}
