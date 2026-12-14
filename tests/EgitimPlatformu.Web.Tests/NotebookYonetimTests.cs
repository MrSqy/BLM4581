using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using EgitimPlatformu.Web.Data;
using EgitimPlatformu.Web.Models;
using EgitimPlatformu.Web.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace EgitimPlatformu.Web.Tests;

// Gerçek Razor/Identity/EF akışı, testin kendi SQLite veritabanında çalışır.
// PostgreSQL, tarayıcı veya sandbox uçtan uca kabulü değildir.
public class NotebookYonetimTests
{
    private const string Panel = "/Yonetim/Notebooklar";
    private const string Belge = """{"nbformat":4,"nbformat_minor":5,"metadata":{"koru":true},"cells":[{"cell_type":"code","source":"print('NISA-KAYIT')","metadata":{},"outputs":[],"execution_count":null}]}""";

    private static async Task<string> Giris(IdentityApplication app, HttpClient c, string email, bool admin = false)
    {
        Assert.Equal(HttpStatusCode.Redirect, (await IdentityApplication.KayitAsync(c, email)).StatusCode);
        using var scope = app.Services.CreateScope(); var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        var user = (await users.FindByEmailAsync(email))!;
        if (admin) Assert.True((await users.AddToRoleAsync(user, Roller.Yonetici)).Succeeded);
        Assert.Equal(HttpStatusCode.Redirect, (await IdentityApplication.GirisAsync(c, email)).StatusCode);
        return user.Id;
    }

    private static async Task<int> Kayit(IdentityApplication app, string user, string baslik, int? ders = 1, string? belge = null)
    {
        using var scope = app.Services.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<UygulamaDbContext>();
        var kayit = new Notebook { KullaniciId = user, EgitimId = ders, Baslik = baslik, IcerikJson = belge ?? Belge, GuncellendiUtc = DateTime.UtcNow };
        db.Notebooklar.Add(kayit); await db.SaveChangesAsync(); return kayit.Id;
    }

    private static async Task<string> Csrf(HttpClient c, string path)
    {
        var html = await c.GetStringAsync(path);
        var token = Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;
        Assert.NotEmpty(token); return WebUtility.HtmlDecode(token);
    }

    [Theory]
    [InlineData(null, null, "")]
    [InlineData("python3", "python", "python")]
    [InlineData("python3", null, "python")]
    [InlineData("belge-cekirdegi", "C#", "csharp")]
    [InlineData("belge-cekirdegi", "csharp", "csharp")]
    [InlineData("bilinmeyen", null, "")]
    [InlineData("bilinmeyen", "javascript", "")]
    [InlineData("python3", "csharp", "")]
    public async Task CekirdekSecimiMetadataGosterirVeKayitYapmaz(string? ad, string? dil, string beklenen)
    {
        using var app = new IdentityApplication(); using var admin = await app.IstemciAsync();
        var user = await Giris(app, admin, "admin@example.test", true);
        var belge = System.Text.Json.Nodes.JsonNode.Parse(Belge)!;
        if (ad is not null)
        {
            var spec = new System.Text.Json.Nodes.JsonObject { ["name"] = ad };
            if (dil is not null) spec["language"] = dil;
            belge["metadata"]!["kernelspec"] = spec;
        }
        var kaynak = belge.ToJsonString();
        var id = await Kayit(app, user, "Çekirdek bilgisi", belge: kaynak);
        using var ogrenci = await app.IstemciAsync(); await Giris(app, ogrenci, "ogrenci@example.test");
        foreach (var c in new[] { admin, ogrenci })
        {
            var html = await c.GetStringAsync($"/Notebooklar/Detay/{id}");
            var select = Regex.Match(html, "<select[^>]*id=\"notebook-kernel\"[^>]*>.*?</select>", RegexOptions.Singleline).Value;
            Assert.NotEmpty(select); Assert.Contains("disabled", select); Assert.DoesNotContain("name=", select);
            Assert.Contains("aria-describedby=\"notebook-kernel-note\"", select);
            Assert.Contains($"value=\"{beklenen}\" selected", select);
            Assert.Contains("C# çalıştırma desteği sunulmaz", WebUtility.HtmlDecode(html));
        }
        using var scope = app.Services.CreateScope();
        var kayit = await scope.ServiceProvider.GetRequiredService<UygulamaDbContext>().Notebooklar.SingleAsync();
        Assert.Equal(kaynak, kayit.IcerikJson); Assert.Equal(1, kayit.Surum);
    }

    [Fact]
    public async Task SablonHazirlikSayfasiYalnizYoneticideVeIslemlerPasif()
    {
        const string path = "/Yonetim/NotebookSablonlari";
        using var app = new IdentityApplication(); using var c = await app.IstemciAsync();
        Assert.Equal(HttpStatusCode.Redirect, (await c.GetAsync(path)).StatusCode);
        await Giris(app, c, "ogrenci@example.test");
        Assert.Equal(HttpStatusCode.Redirect, (await c.GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await c.PostAsync(path, new FormUrlEncodedContent([]))).StatusCode);
        using var admin = await app.IstemciAsync(); await Giris(app, admin, "admin@example.test", true);
        var html = await admin.GetStringAsync(path);
        var section = Regex.Match(html, "<section[^>]*aria-labelledby=\"template-list-title\"[^>]*>.*?</section>", RegexOptions.Singleline).Value;
        Assert.NotEmpty(section); Assert.Contains("Şablon servisi henüz bağlanmadı", WebUtility.HtmlDecode(section));
        var buttons = Regex.Matches(section, "<button[^>]*>");
        Assert.Equal(2, buttons.Count); Assert.All(buttons.Cast<Match>(), b => Assert.Contains("disabled", b.Value));
        Assert.DoesNotContain("<form", section); Assert.DoesNotContain("<input", section);
        using var scope = app.Services.CreateScope();
        Assert.Empty(await scope.ServiceProvider.GetRequiredService<UygulamaDbContext>().Notebooklar.ToListAsync());
    }

    [Fact]
    public async Task YonetimAnonimVeOgrenciyeKapaliKisiselKayitBaskaHesabaGizli()
    {
        using var app = new IdentityApplication(); using var a = await app.IstemciAsync();
        Assert.Equal(HttpStatusCode.Redirect, (await a.GetAsync(Panel)).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await a.PostAsync(Panel, new FormUrlEncodedContent([]))).StatusCode);
        var sahip = await Giris(app, a, "sahip@example.test");
        Assert.Equal(HttpStatusCode.Redirect, (await a.GetAsync(Panel)).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await a.PostAsync(Panel, new FormUrlEncodedContent([]))).StatusCode);
        var id = await Kayit(app, sahip, "Kişisel kayıt", null);
        Assert.Equal(HttpStatusCode.OK, (await a.GetAsync($"/Notebooklar/Detay/{id}")).StatusCode);
        using var b = await app.IstemciAsync(); await Giris(app, b, "admin@example.test", true);
        Assert.Equal(HttpStatusCode.NotFound, (await b.GetAsync($"/Notebooklar/Detay/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await b.GetAsync(Panel + $"?SilId={id}")).StatusCode);
    }

    [Fact]
    public async Task BosNotebookOlusturmaAcmaVeOnayliSilmeGercekKaydiKullanir()
    {
        using var app = new IdentityApplication(); using var c = await app.IstemciAsync(); await Giris(app, c, "admin@example.test", true);
        var html = WebUtility.HtmlDecode(await c.GetStringAsync(Panel));
        Assert.Contains("Henüz derse bağlı notebook yok", html);
        Assert.Contains("jquery.validate.unobtrusive", html); Assert.Contains("data-val-required", html);
        var olustur = await IdentityApplication.FormAsync(c, Panel, new() { ["Baslik"] = "Boş ders defteri", ["EgitimId"] = "1" });
        Assert.Equal(HttpStatusCode.Redirect, olustur.StatusCode);
        var adres = olustur.Headers.Location!.OriginalString;
        Assert.StartsWith("/Notebooklar/Detay/", adres);
        var id = int.Parse(adres.Split('/').Last());
        Assert.Contains("henüz hücre yok", WebUtility.HtmlDecode(await c.GetStringAsync(adres)));
        Assert.Contains("Boş ders defteri", WebUtility.HtmlDecode(await c.GetStringAsync(Panel)));
        Assert.Equal(HttpStatusCode.OK, (await IdentityApplication.FormAsync(c, Panel + "?handler=Sil", new() { ["id"] = id.ToString() })).StatusCode);
        using (var scope = app.Services.CreateScope()) Assert.True(await scope.ServiceProvider.GetRequiredService<UygulamaDbContext>().Notebooklar.AnyAsync(n => n.Id == id));
        Assert.Contains("Silme onayı", WebUtility.HtmlDecode(await c.GetStringAsync(Panel + $"?SilId={id}")));
        Assert.Equal(HttpStatusCode.Redirect, (await IdentityApplication.FormAsync(c, Panel + "?handler=Sil", new() { ["id"] = id.ToString(), ["Onay"] = "true" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync(adres)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync(Panel + "?SilId=999999")).StatusCode);
    }

    [Theory]
    [InlineData("", "1", "Notebook başlığı zorunludur")]
    [InlineData("   ", "1", "Notebook başlığı zorunludur")]
    [InlineData("Başlık", "0", "Geçerli bir ders seçin")]
    [InlineData("Başlık", "99999", "Ders bulunamadı")]
    public async Task GecersizFormKayitOlusturmaz(string baslik, string ders, string mesaj)
    {
        using var app = new IdentityApplication(); using var c = await app.IstemciAsync(); await Giris(app, c, "admin@example.test", true);
        var response = await IdentityApplication.FormAsync(c, Panel, new() { ["Baslik"] = baslik, ["EgitimId"] = ders });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(mesaj, WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync()));
        using var scope = app.Services.CreateScope(); Assert.Empty(await scope.ServiceProvider.GetRequiredService<UygulamaDbContext>().Notebooklar.ToListAsync());
    }

    [Theory]
    [InlineData("json")][InlineData("boyut")][InlineData("bos")]
    public async Task GecersizVeBuyukDosyaKaydedilmez(string tur)
    {
        using var app = new IdentityApplication(); using var c = await app.IstemciAsync(); await Giris(app, c, "admin@example.test", true);
        var icerik = tur switch { "boyut" => new string('x', 2 * 1024 * 1024 + 1), "bos" => "", _ => "{\"nbformat\":3}" };
        using var form = new MultipartFormDataContent
        {
            { new StringContent(await Csrf(c, Panel)), "__RequestVerificationToken" },
            { new StringContent("Dosya denemesi"), "Baslik" }, { new StringContent("1"), "EgitimId" },
            { new StringContent(icerik, Encoding.UTF8, "application/json"), "Belge", "ders.ipynb" }
        };
        var response = await c.PostAsync(Panel, form);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(tur == "json" ? "Geçerli bir nbformat 4" : "1 bayt ile 2 MiB", WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync()));
        using var scope = app.Services.CreateScope(); Assert.Empty(await scope.ServiceProvider.GetRequiredService<UygulamaDbContext>().Notebooklar.ToListAsync());
    }

    [Fact]
    public async Task CsrfOlmadanOlusturmaSilmeVeHucreKaydetmeReddedilir()
    {
        using var app = new IdentityApplication(); using var c = await app.IstemciAsync(); var user = await Giris(app, c, "admin@example.test", true);
        var id = await Kayit(app, user, "Korunan kayıt");
        foreach (var path in new[] { Panel, Panel + "?handler=Sil", $"/Notebooklar/Detay/{id}?handler=Hucre" })
            Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsync(path, new FormUrlEncodedContent(new Dictionary<string,string>
            { ["id"] = id.ToString(), ["Onay"] = "true", ["Baslik"] = "Sahte", ["EgitimId"] = "1", ["surum"] = "1", ["sira"] = "0", ["islem"] = "kaydet", ["kaynak"] = "değişmemeli" }))).StatusCode);
        using var scope = app.Services.CreateScope(); var kayit = await scope.ServiceProvider.GetRequiredService<UygulamaDbContext>().Notebooklar.SingleAsync();
        Assert.Equal(Belge, kayit.IcerikJson); Assert.Equal(1, kayit.Surum);
    }

    [Fact]
    public async Task DersYalnizKendiNotebooklariniKayitliEditordeAcarOgrenciYazamaz()
    {
        using var app = new IdentityApplication(); using var admin = await app.IstemciAsync(); var user = await Giris(app, admin, "admin@example.test", true);
        var bir = await Kayit(app, user, "Birinci defter"); var iki = await Kayit(app, user, "İkinci defter");
        var diger = await Kayit(app, user, "Diğer ders defteri", 2); var kisisel = await Kayit(app, user, "Kişisel defter", null);
        using var ogrenci = await app.IstemciAsync(); await Giris(app, ogrenci, "ogrenci@example.test");
        var html = await ogrenci.GetStringAsync("/Egitimler/Detay/1");
        Assert.Contains($"href=\"/Notebooklar/Detay/{bir}\"", html); Assert.Contains($"href=\"/Notebooklar/Detay/{iki}\"", html);
        Assert.DoesNotContain($"href=\"/Notebooklar/Detay/{diger}\"", html); Assert.DoesNotContain($"href=\"/Notebooklar/Detay/{kisisel}\"", html);
        Assert.DoesNotContain("href=\"/Notebook\"", html);
        foreach (var istemci in new[] { admin, ogrenci })
        {
            var dersHtml = await istemci.GetStringAsync("/Egitimler/Detay/1");
            var kisayollar = Regex.Match(dersHtml, "<div class=\"curriculum-anchors\">(.*?)</div>", RegexOptions.Singleline).Groups[1].Value;
            Assert.Equal(new[] { "ders-icerigi", "ders-notebooklari", "kod-editoru", "gorevler" },
                Regex.Matches(kisayollar, "href=\"#([^\"]+)\"").Select(m => m.Groups[1].Value));
            Assert.Contains("<section id=\"ders-notebooklari\"", dersHtml);
            var bosDers = await istemci.GetStringAsync("/Egitimler/Detay/3");
            Assert.DoesNotContain("href=\"#ders-notebooklari\"", bosDers);
            Assert.DoesNotContain("id=\"ders-notebooklari\"", bosDers);
        }
        var adres = $"/Notebooklar/Detay/{bir}";
        Assert.Contains("NISA-KAYIT", await ogrenci.GetStringAsync(adres));
        Assert.DoesNotContain("name=\"islem\"", await ogrenci.GetStringAsync(adres));
        var denied = await IdentityApplication.FormAsync(ogrenci, adres + "?handler=Hucre", new() { ["surum"] = "1", ["sira"] = "0", ["islem"] = "kaydet", ["kaynak"] = "sızmamalı" });
        Assert.Equal(HttpStatusCode.NotFound, denied.StatusCode);
        Assert.DoesNotContain("notebook-title", await ogrenci.GetStringAsync("/Egitimler/Detay/3"));
        using var misafir = await app.IstemciAsync();
        var misafirHtml = await misafir.GetStringAsync("/Egitimler/Detay/1");
        Assert.DoesNotContain("notebook-title", misafirHtml);
        Assert.DoesNotContain("href=\"#ders-notebooklari\"", misafirHtml);
        Assert.Equal(HttpStatusCode.Redirect, (await misafir.GetAsync(adres)).StatusCode);
    }

    [Fact]
    public async Task SurumCakismasindaSonKayitKorunurGecersizSurumReddedilir()
    {
        using var app = new IdentityApplication(); using var c = await app.IstemciAsync(); var user = await Giris(app, c, "admin@example.test", true);
        var id = await Kayit(app, user, "Sürümlü kayıt"); var adres = $"/Notebooklar/Detay/{id}";
        async Task<HttpResponseMessage> Yaz(int surum, string kaynak) => await IdentityApplication.FormAsync(c, adres + "?handler=Hucre", new()
        { ["surum"] = surum.ToString(), ["sira"] = "0", ["islem"] = "kaydet", ["kaynak"] = kaynak });
        Assert.Equal(HttpStatusCode.Redirect, (await Yaz(1, "güncel kod")).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await Yaz(1, "eski kod")).StatusCode);
        Assert.Contains("Notebook değişmiş", WebUtility.HtmlDecode(await c.GetStringAsync(adres)));
        Assert.Equal(HttpStatusCode.BadRequest, (await Yaz(0, "geçersiz kod")).StatusCode);
        using var scope = app.Services.CreateScope(); var kayit = await scope.ServiceProvider.GetRequiredService<UygulamaDbContext>().Notebooklar.SingleAsync(n => n.Id == id);
        Assert.Equal(2, kayit.Surum); Assert.Contains("güncel kod", System.Text.Json.JsonDocument.Parse(kayit.IcerikJson).RootElement.GetProperty("cells")[0].GetProperty("source").GetString());
    }

    [Fact]
    public async Task EksikNotebookTablosu503GosterirAmaDersIceriginiKapatmaz()
    {
        using var app = new IdentityApplication(); using var c = await app.IstemciAsync(); var user = await Giris(app, c, "admin@example.test", true);
        var id = await Kayit(app, user, "Kayıt"); var token = await Csrf(c, Panel);
        using (var scope = app.Services.CreateScope()) await scope.ServiceProvider.GetRequiredService<UygulamaDbContext>().Database.ExecuteSqlRawAsync("DROP TABLE Notebooklar");
        foreach (var path in new[] { Panel, $"/Notebooklar/Detay/{id}" })
        {
            var response = await c.GetAsync(path); Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
            Assert.Contains("şu anda ulaşılamıyor", WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync()));
        }
        var sil = await c.PostAsync(Panel + "?handler=Sil", new FormUrlEncodedContent(new Dictionary<string,string>
        { ["id"] = id.ToString(), ["Onay"] = "true", ["__RequestVerificationToken"] = token }));
        Assert.Equal(HttpStatusCode.ServiceUnavailable, sil.StatusCode);
        var ders = await c.GetAsync("/Egitimler/Detay/1"); Assert.Equal(HttpStatusCode.OK, ders.StatusCode);
        var html = WebUtility.HtmlDecode(await ders.Content.ReadAsStringAsync());
        Assert.Contains("notebook’larına şu anda ulaşılamıyor", html); Assert.Contains("id=\"monaco-host\"", html); Assert.Contains("id=\"gorevler\"", html);
    }

    [Fact]
    public async Task BozukKayitliBelgeAcikHataGosterir()
    {
        using var app = new IdentityApplication(); using var c = await app.IstemciAsync(); var user = await Giris(app, c, "admin@example.test", true);
        var id = await Kayit(app, user, "Bozuk kayıt", belge: "{}");
        var response = await c.GetAsync($"/Notebooklar/Detay/{id}");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Contains("Kayıtlı notebook belgesi okunamadı", WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync()));
        Assert.Contains("alert-danger", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task NotebookBasariVeUyariBildirimleriTekKezDogruRenkleGosterilir()
    {
        using var app = new IdentityApplication(); using var c = await app.IstemciAsync(); var user = await Giris(app, c, "admin@example.test", true);
        var id = await Kayit(app, user, "Bildirim sınaması"); var adres = $"/Notebooklar/Detay/{id}";
        async Task Yaz(int surum) => Assert.Equal(HttpStatusCode.Redirect,
            (await IdentityApplication.FormAsync(c, adres + "?handler=Hucre", new()
            { ["surum"] = surum.ToString(), ["sira"] = "0", ["islem"] = "kaydet", ["kaynak"] = "print(42)" })).StatusCode);
        await Yaz(1);
        var html = WebUtility.HtmlDecode(await c.GetStringAsync(adres));
        Assert.Single(Regex.Matches(html, Regex.Escape("Notebook kaydedildi.")));
        var bildirim = Regex.Match(html, "<p[^>]*id=\"notebook-feedback\"[^>]*>.*?</p>", RegexOptions.Singleline).Value;
        Assert.Contains("alert-success", bildirim); Assert.DoesNotContain("alert-warning", bildirim);
        Assert.DoesNotContain("Notebook kaydedildi.", WebUtility.HtmlDecode(await c.GetStringAsync(adres)));
        await Yaz(1); // Eski sürüm, kaydı değiştirmeden uyarı gösterir.
        html = WebUtility.HtmlDecode(await c.GetStringAsync(adres));
        Assert.Single(Regex.Matches(html, Regex.Escape("Notebook değişmiş. Güncel sürüm açıldı.")));
        bildirim = Regex.Match(html, "<p[^>]*id=\"notebook-feedback\"[^>]*>.*?</p>", RegexOptions.Singleline).Value;
        Assert.Contains("alert-warning", bildirim); Assert.DoesNotContain("alert-success", bildirim);
    }

    private static Task<HttpResponseMessage> Asenkron(HttpClient c, string adres, string token, string islem,
        int surum = 1, int sira = 0, string kaynak = "", int? ekleSira = null)
    {
        var alanlar = new Dictionary<string, string> { ["__RequestVerificationToken"] = token, ["islem"] = islem,
            ["surum"] = surum.ToString(), ["sira"] = sira.ToString(), ["kaynak"] = kaynak };
        if (ekleSira.HasValue) alanlar["ekleSira"] = ekleSira.Value.ToString();
        var istek = new HttpRequestMessage(HttpMethod.Post, adres + "?handler=Hucre") { Content = new FormUrlEncodedContent(alanlar) };
        istek.Headers.Add("X-Notebook-Request", "1");
        return c.SendAsync(istek);
    }

    [Theory]
    [InlineData(0, "kod")][InlineData(1, "markdown")][InlineData(2, "kod")]
    public async Task AsenkronArayaHucreEklerVeYalnizListeyiYeniSurumleDondurur(int yer, string tur)
    {
        using var app = new IdentityApplication(); using var c = await app.IstemciAsync(); var user = await Giris(app, c, "admin@example.test", true);
        var belge = NotebookBelgesiDuzenleyici.Oku(Belge); belge.Degistir("markdown", 0, null);
        var id = await Kayit(app, user, "Araya ekleme", belge: belge.Yaz()); var adres = $"/Notebooklar/Detay/{id}";
        var response = await Asenkron(c, adres, await Csrf(c, adres), tur, ekleSira: yer);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("id=\"notebook-cells\"", html); Assert.Contains("data-version=\"2\"", html); Assert.Contains($"data-focus=\"{yer}\"", html);
        Assert.DoesNotContain("<html", html, StringComparison.OrdinalIgnoreCase); Assert.DoesNotContain("site-header", html);
        Assert.Equal(4, Regex.Matches(html, "data-insert-form").Count);
        using var scope = app.Services.CreateScope(); var kayit = await scope.ServiceProvider.GetRequiredService<UygulamaDbContext>().Notebooklar.SingleAsync();
        Assert.Equal(2, kayit.Surum);
        var hucreler = NotebookBelgesiDuzenleyici.Oku(kayit.IcerikJson).OkuHucreler();
        Assert.Equal(3, hucreler.Count); Assert.Equal(tur == "kod" ? "code" : "markdown", hucreler[yer].Tur); Assert.Empty(hucreler[yer].Kaynak);
        Assert.Contains(hucreler, h => h.Kaynak == "print('NISA-KAYIT')");
    }

    [Fact]
    public async Task AsenkronKaydetTasiSilSurumleriVeDigerHucreleriKorur()
    {
        using var app = new IdentityApplication(); using var c = await app.IstemciAsync(); var user = await Giris(app, c, "admin@example.test", true);
        var id = await Kayit(app, user, "İşlem zinciri"); var adres = $"/Notebooklar/Detay/{id}"; var token = await Csrf(c, adres);
        async Task Islem(string action, int surum, int sira = 0, string kaynak = "", int? yer = null)
        {
            var r = await Asenkron(c, adres, token, action, surum, sira, kaynak, yer);
            Assert.Equal(HttpStatusCode.OK, r.StatusCode);
            Assert.Contains($"data-version=\"{surum + 1}\"", await r.Content.ReadAsStringAsync());
        }
        await Islem("kod", 1, yer: 1); await Islem("kaydet", 2, 1, "print('ikinci')");
        await Islem("yukari", 3, 1); await Islem("asagi", 4, 0); await Islem("sil", 5, 1);
        using var scope = app.Services.CreateScope(); var kayit = await scope.ServiceProvider.GetRequiredService<UygulamaDbContext>().Notebooklar.SingleAsync();
        Assert.Equal(6, kayit.Surum);
        Assert.Equal("print('NISA-KAYIT')", Assert.Single(NotebookBelgesiDuzenleyici.Oku(kayit.IcerikJson).OkuHucreler()).Kaynak);
        Assert.True(System.Text.Json.JsonDocument.Parse(kayit.IcerikJson).RootElement.GetProperty("metadata").GetProperty("koru").GetBoolean());
        Assert.DoesNotContain("Notebook kaydedildi.", WebUtility.HtmlDecode(await c.GetStringAsync(adres))); // Async başarı TempData'ya yazılmaz.
    }

    [Fact]
    public async Task AsenkronEskiSurum409DonerVeIcerigiDegistirmez()
    {
        using var app = new IdentityApplication(); using var c = await app.IstemciAsync(); var user = await Giris(app, c, "admin@example.test", true);
        var id = await Kayit(app, user, "Çakışma"); var adres = $"/Notebooklar/Detay/{id}"; var token = await Csrf(c, adres);
        Assert.Equal(HttpStatusCode.OK, (await Asenkron(c, adres, token, "kaydet", kaynak: "güncel")).StatusCode);
        var response = await Asenkron(c, adres, token, "kaydet", kaynak: "eski taslak");
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var hata = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal("surum_cakismasi", hata.GetProperty("durum").GetString()); Assert.False(hata.TryGetProperty("html", out _));
        using var scope = app.Services.CreateScope(); var kayit = await scope.ServiceProvider.GetRequiredService<UygulamaDbContext>().Notebooklar.SingleAsync();
        Assert.Equal(2, kayit.Surum); Assert.Equal("güncel", Assert.Single(NotebookBelgesiDuzenleyici.Oku(kayit.IcerikJson).OkuHucreler()).Kaynak);
    }

    [Fact]
    public async Task AsenkronMarkdownOnizlemeGuvenlidirVeKayitYapmaz()
    {
        using var app = new IdentityApplication(); using var c = await app.IstemciAsync(); var user = await Giris(app, c, "admin@example.test", true);
        var belge = NotebookBelgesiDuzenleyici.Oku(Belge); belge.Degistir("markdown", 0, null); belge.Degistir("kaydet", 1, "# Kayıtlı metin");
        var orijinal = belge.Yaz(); var id = await Kayit(app, user, "Önizleme", belge: orijinal); var adres = $"/Notebooklar/Detay/{id}";
        var response = await Asenkron(c, adres, await Csrf(c, adres), "onizle", sira: 1, kaynak: "# Yeni metin\n\n<script>alert(1)</script>\n\n[tıkla](javascript:alert%281%29)");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode); Assert.Equal("1", Assert.Single(response.Headers.GetValues("X-Notebook-Preview")));
        var html = await response.Content.ReadAsStringAsync(); Assert.Contains("<h1>Yeni metin</h1>", html);
        Assert.DoesNotContain("<script", html, StringComparison.OrdinalIgnoreCase); Assert.DoesNotContain("href=\"javascript:", html, StringComparison.OrdinalIgnoreCase);
        using var scope = app.Services.CreateScope(); var kayit = await scope.ServiceProvider.GetRequiredService<UygulamaDbContext>().Notebooklar.SingleAsync();
        Assert.Equal(1, kayit.Surum); Assert.Equal(orijinal, kayit.IcerikJson);
    }

    [Theory]
    [InlineData(-1)][InlineData(2)][InlineData(int.MaxValue)]
    public async Task AsenkronGecersizEklemeKonumu400VeDegismeyenKayit(int yer)
    {
        using var app = new IdentityApplication(); using var c = await app.IstemciAsync(); var user = await Giris(app, c, "admin@example.test", true);
        var id = await Kayit(app, user, "Geçersiz konum"); var adres = $"/Notebooklar/Detay/{id}";
        Assert.Equal(HttpStatusCode.BadRequest, (await Asenkron(c, adres, await Csrf(c, adres), "kod", ekleSira: yer)).StatusCode);
        using var scope = app.Services.CreateScope(); var kayit = await scope.ServiceProvider.GetRequiredService<UygulamaDbContext>().Notebooklar.SingleAsync();
        Assert.Equal(1, kayit.Surum); Assert.Equal(Belge, kayit.IcerikJson);
    }

    [Fact]
    public async Task AsenkronIsteklerOgrenciVeCsrfKontrolleriniAsamaz()
    {
        using var app = new IdentityApplication(); using var admin = await app.IstemciAsync(); var user = await Giris(app, admin, "admin@example.test", true);
        var id = await Kayit(app, user, "Korunan notebook"); var adres = $"/Notebooklar/Detay/{id}";
        Assert.Equal(HttpStatusCode.BadRequest, (await Asenkron(admin, adres, "", "sil")).StatusCode);
        using var ogrenci = await app.IstemciAsync(); await Giris(app, ogrenci, "ogrenci@example.test");
        Assert.Equal(HttpStatusCode.NotFound, (await Asenkron(ogrenci, adres, await Csrf(ogrenci, adres), "kaydet", kaynak: "izinsiz")).StatusCode);
        var adminHtml = await admin.GetStringAsync(adres); var ogrenciHtml = await ogrenci.GetStringAsync(adres);
        Assert.DoesNotContain("saved-notebook-code\"", adminHtml); Assert.Contains("saved-notebook-code", ogrenciHtml);
        Assert.Contains("spellcheck=\"false\"", adminHtml); Assert.DoesNotContain("data-cell-form", ogrenciHtml);
        Assert.Contains("title=\"Yukarı taşı\"", adminHtml);
        using var scope = app.Services.CreateScope(); Assert.Equal(1, (await scope.ServiceProvider.GetRequiredService<UygulamaDbContext>().Notebooklar.SingleAsync()).Surum);
    }

    [Fact]
    public async Task AsenkronVeritabaniHatasiJson503Doner()
    {
        using var app = new IdentityApplication(); using var c = await app.IstemciAsync(); var user = await Giris(app, c, "admin@example.test", true);
        var id = await Kayit(app, user, "Servis hatası"); var adres = $"/Notebooklar/Detay/{id}"; var token = await Csrf(c, adres);
        using (var scope = app.Services.CreateScope()) await scope.ServiceProvider.GetRequiredService<UygulamaDbContext>().Database.ExecuteSqlRawAsync("DROP TABLE Notebooklar");
        var response = await Asenkron(c, adres, token, "kaydet", kaynak: "taslak");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        var hata = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        Assert.Contains("şu anda ulaşılamıyor", hata.GetProperty("mesaj").GetString());
    }
}
