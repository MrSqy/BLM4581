using System.Security.Claims;
using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using EgitimPlatformu.Web.Data;
using EgitimPlatformu.Web.Models;
using EgitimPlatformu.Web.Services;
using NotebookKaydi = EgitimPlatformu.Web.Models.Notebook;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace EgitimPlatformu.Web.Pages.Notebooklar;

[Authorize, ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[RequestSizeLimit(2 * 1024 * 1024)]
public sealed class DetayModel(UygulamaDbContext db, MarkdownServisi markdown, ILogger<DetayModel> logger) : PageModel
{
    private string Kullanici => User.FindFirstValue(ClaimTypes.NameIdentifier)!;
    private IQueryable<NotebookKaydi> Yazilabilir => db.Notebooklar.Duzenlenebilir(Kullanici, User.IsInRole(Roller.Yonetici));
    public NotebookKaydi Kayit { get; private set; } = null!;
    public IReadOnlyList<NotebookHucreGorunumu> Hucreler { get; private set; } = [];
    public bool Duzenlenebilir { get; private set; }
    public string? CekirdekTuru { get; private set; }
    public string? CekirdekAdi { get; private set; }
    public string? Hata { get; private set; }
    public int? Odak { get; private set; }
    public string? IslemMesaji { get; private set; }
    private bool Asenkron => Request.Headers["X-Notebook-Request"] == "1";
    [TempData(Key = "NotebookBildirim")] public string? Bildirim { get; set; }
    [TempData(Key = "NotebookBildirimTuru")] public string? BildirimTuru { get; set; }

    public string MarkdownHtml(string kaynak) => markdown.Html(kaynak);

    public async Task<IActionResult> OnGetAsync(int id, CancellationToken ct)
    {
        try
        {
            var kayit = await db.Notebooklar.AsNoTracking().Okunabilir(Kullanici).SingleOrDefaultAsync(n => n.Id == id, ct);
            if (kayit is null) return NotFound();
            Kayit = kayit;
            Duzenlenebilir = await Yazilabilir.AnyAsync(n => n.Id == id, ct);
            Hucreler = NotebookBelgesiDuzenleyici.Oku(kayit.IcerikJson).OkuHucreler();
            CekirdekBilgisiniOku(kayit.IcerikJson);
            return Page();
        }
        catch (Exception ex) when (GonderimGecmisiHatasi.VeritabaniHatasiMi(ex)) { return ServisHatasi(ex); }
        catch (Exception ex) when (ex is JsonException or ArgumentException) { return BelgeHatasi(ex); }
    }

    // Yalnız görünüm bilgisi; çekirdek değiştirme veya çalıştırma sözleşmesi değildir.
    private void CekirdekBilgisiniOku(string json)
    {
        using var belge = JsonDocument.Parse(json);
        if (!belge.RootElement.TryGetProperty("metadata", out var metadata) ||
            metadata.ValueKind != JsonValueKind.Object ||
            !metadata.TryGetProperty("kernelspec", out var spec) || spec.ValueKind != JsonValueKind.Object) return;
        CekirdekAdi = spec.TryGetProperty("name", out var ad) && ad.ValueKind == JsonValueKind.String ? ad.GetString() : null;
        if (spec.TryGetProperty("language", out var dilAlani) && dilAlani.ValueKind != JsonValueKind.String) return;
        var dil = spec.TryGetProperty("language", out var language) && language.ValueKind == JsonValueKind.String
            ? language.GetString()?.Trim().ToLowerInvariant() : null;
        // Bilinmeyen dillerde Python varsayma; çelişkili Python adı/dilini de seçili gösterme.
        if (string.Equals(CekirdekAdi, "python3", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(dil) && dil != "python") return;
        CekirdekTuru = dil switch
        {
            "python" => "python",
            "c#" or "csharp" => "csharp",
            null or "" when string.Equals(CekirdekAdi, "python3", StringComparison.OrdinalIgnoreCase) => "python",
            _ => null
        };
    }

    public async Task<IActionResult> OnPostHucreAsync(int id, [Range(1, int.MaxValue - 1)] int surum,
        int sira, string islem, CancellationToken ct, [Range(0, int.MaxValue)] int? ekleSira = null)
    {
        if (!ModelState.IsValid) return IstekHatasi();
        try
        {
            var sorgu = Yazilabilir.Where(n => n.Id == id);
            var kayit = await sorgu.AsNoTracking().SingleOrDefaultAsync(ct);
            if (kayit is null) return NotFound();
            if (kayit.Surum != surum) return Cakisma(id);
            var belge = NotebookBelgesiDuzenleyici.Oku(kayit.IcerikJson);
            var kaynak = islem is "kaydet" or "onizle" ? Request.Form["kaynak"].ToString() : null;
            if (islem == "onizle" && Asenkron)
            {
                var hucreler = belge.OkuHucreler();
                if (sira < 0 || sira >= hucreler.Count || hucreler[sira].Tur != "markdown") return IstekHatasi();
                Response.Headers["X-Notebook-Preview"] = "1";
                return Content(MarkdownHtml(kaynak ?? ""), "text/html; charset=utf-8");
            }
            var oncekiAdet = belge.OkuHucreler().Count;
            if (!belge.Degistir(islem, sira, kaynak, ekleSira)) return IstekHatasi();
            var icerik = belge.Yaz();
            if (System.Text.Encoding.UTF8.GetByteCount(icerik) > 2 * 1024 * 1024)
            {
                if (Asenkron) return JsonHata(413, "Notebook boyut sınırını aşıyor. Yazdıkların korunuyor.");
                Bildirim = "Notebook boyut sınırını aşıyor.";
                BildirimTuru = "warning";
                return RedirectToPage(new { id });
            }
            var zaman = DateTime.UtcNow;
            var degisen = await sorgu.Where(n => n.Surum == surum).ExecuteUpdateAsync(u => u
                .SetProperty(n => n.IcerikJson, icerik).SetProperty(n => n.Surum, n => n.Surum + 1)
                .SetProperty(n => n.GuncellendiUtc, zaman), ct);
            if (degisen == 0) return Cakisma(id);
            if (Asenkron)
            {
                // Başarılı CAS yazmasının tam karşılığı; yeni GET ya da TempData bildirimi yok.
                kayit.IcerikJson = icerik;
                kayit.Surum = surum + 1;
                kayit.GuncellendiUtc = zaman;
                Kayit = kayit;
                Hucreler = belge.OkuHucreler();
                Duzenlenebilir = true;
                Odak = islem switch
                {
                    "kod" or "markdown" => ekleSira ?? oncekiAdet,
                    "yukari" => sira - 1,
                    "asagi" => sira + 1,
                    _ => Hucreler.Count == 0 ? null : Math.Min(sira, Hucreler.Count - 1)
                };
                IslemMesaji = islem switch
                {
                    "kod" or "markdown" => "Hücre eklendi.", "sil" => "Hücre silindi.",
                    "yukari" or "asagi" => "Hücre taşındı.", _ => "Notebook kaydedildi."
                };
                ModelState.Clear();
                return Partial("_Hucreler", this);
            }
            Bildirim = "Notebook kaydedildi.";
            BildirimTuru = "success";
            return RedirectToPage(new { id });
        }
        catch (Exception ex) when (GonderimGecmisiHatasi.VeritabaniHatasiMi(ex)) { return ServisHatasi(ex); }
        catch (Exception ex) when (ex is JsonException or ArgumentException) { return BelgeHatasi(ex); }
    }

    private IActionResult ServisHatasi(Exception ex)
    {
        logger.LogWarning(ex, "Kayıtlı notebook'a ulaşılamadı.");
        Hata = "Notebook’a şu anda ulaşılamıyor. Daha sonra yeniden deneyin.";
        if (Asenkron) return JsonHata(503, Hata);
        Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        return Page();
    }

    private IActionResult BelgeHatasi(Exception ex)
    {
        logger.LogWarning(ex, "Kayıtlı notebook belgesi okunamadı.");
        Hata = "Kayıtlı notebook belgesi okunamadı. Yöneticiyle iletişime geçin.";
        if (Asenkron) return JsonHata(422, Hata);
        Response.StatusCode = StatusCodes.Status422UnprocessableEntity;
        return Page();
    }

    private IActionResult Cakisma(int id)
    {
        if (Asenkron) return JsonHata(409, "Notebook başka bir oturumda değişti. Yazdıkların korundu. Kodunu kopyaladıktan sonra sayfayı yenileyip güncel kaydı aç.", "surum_cakismasi");
        Bildirim = "Notebook değişmiş. Güncel sürüm açıldı.";
        BildirimTuru = "warning";
        return RedirectToPage(new { id });
    }

    private IActionResult IstekHatasi() => Asenkron
        ? JsonHata(400, "Hücre işlemi veya konumu geçersiz. Yazdıkların korunuyor.") : BadRequest();

    private static JsonResult JsonHata(int kod, string mesaj, string durum = "hata") =>
        new(new { mesaj, durum }) { StatusCode = kod };
}
