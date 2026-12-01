using System.Text;
using System.Text.Json;
using EgitimPlatformu.Web.Services;
using Xunit;

namespace EgitimPlatformu.Web.Tests;

// Yalnız hücre çalıştırma sözleşmesi: Docker, kayıt API'si ve UI entegrasyonu değildir.
public sealed class NotebookCalistirmaBirimTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(33)]
    public async Task GecersizHucreSayisindaCalistiriciCagrilmaz(int adet)
    {
        var islem = new IzlenenIslem();
        var servis = new NotebookCalistirmaServisi(islem);
        var hata = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            servis.CalistirAsync(Enumerable.Repeat("pass", adet).ToArray()));
        Assert.Equal("hucreler", hata.ParamName);
        Assert.Equal(0, islem.CagriSayisi);
        Assert.Null(islem.IstekYolu);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(32)]
    public async Task HucreSayisiSinirlariDahildirVeHucreSirasiKorunur(int adet)
    {
        var hucreler = Enumerable.Range(1, adet).Select(i => $"print({i})").ToArray();
        var islem = new IzlenenIslem((_, _) => Task.FromResult(new KodCalistirmaSonucu(0,
            JsonSerializer.Serialize(new { durum = "tamamlandi", hucreler = hucreler.Select(_ => new { durum = "ok", ciktilar = Array.Empty<object>() }) }), "")));
        var sonuc = await new NotebookCalistirmaServisi(islem).CalistirAsync(hucreler);
        Assert.Equal("tamamlandi", sonuc.Durum);
        Assert.Equal(1, islem.CagriSayisi);
        Assert.Equal(hucreler, JsonSerializer.Deserialize<string[]>(islem.IstekBaytlari!));
        TemizlikDogrula(islem);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(1)]
    public async Task BoyutSiniriSerilestirilmisUtf8Icin256KiBDahilOlacakSekildeUygulanir(int fark)
    {
        const int sinir = 256 * 1024;
        var hedefBayt = sinir + fark;
        // Unicode ve satır sonu JSON kaçışlarının da hesaba katılmasını gerektirir.
        const string baslangic = "# ölçüm 😀\n";
        var temelBoyut = JsonSerializer.SerializeToUtf8Bytes(new[] { baslangic }).Length;
        var hucreler = new[] { baslangic + new string('a', hedefBayt - temelBoyut) };
        var veri = JsonSerializer.SerializeToUtf8Bytes(hucreler);
        Assert.Equal(hedefBayt, veri.Length);
        Assert.Equal(hedefBayt, Encoding.UTF8.GetByteCount(JsonSerializer.Serialize(hucreler)));
        // Ham kod bu boyutta sınırın altında kalır; yalnız ham metni ölçmek yeterli değildir.
        Assert.True(Encoding.UTF8.GetByteCount(hucreler[0]) < sinir);
        var islem = new IzlenenIslem();
        var servis = new NotebookCalistirmaServisi(islem);
        if (fark > 0)
        {
            var hata = await Assert.ThrowsAsync<ArgumentException>(() => servis.CalistirAsync(hucreler));
            Assert.Equal("hucreler", hata.ParamName);
            Assert.Equal(0, islem.CagriSayisi);
            Assert.Null(islem.IstekYolu);
        }
        else
        {
            Assert.Equal("tamamlandi", (await servis.CalistirAsync(hucreler)).Durum);
            Assert.Equal(1, islem.CagriSayisi);
            Assert.Equal(veri, islem.IstekBaytlari);
            TemizlikDogrula(islem);
        }
    }

    [Theory]
    [InlineData("tamamlandi")]
    [InlineData("cikti_siniri")]
    public async Task DesteklenenDurumVeJupyterCiktilariKorunur(string durum)
    {
        var json = $$"""
            {"durum":"{{durum}}","hucreler":[
              {"durum":"ok","ciktilar":[{"output_type":"stream","name":"stdout","text":"çıktı\n"}]},
              {"durum":"error","ciktilar":[{"output_type":"error","ename":"ValueError","evalue":"deneme","traceback":["satır 1"]}]}
            ]}
            """;
        var islem = new IzlenenIslem((_, _) => Task.FromResult(new KodCalistirmaSonucu(0, json, "")));
        var sonuc = await new NotebookCalistirmaServisi(islem).CalistirAsync(["print('çıktı')", "raise ValueError('deneme')"]);
        Assert.Equal(durum, sonuc.Durum);
        Assert.Collection(sonuc.Hucreler,
            hucre =>
            {
                Assert.Equal("ok", hucre.Durum);
                var cikti = Assert.Single(hucre.Ciktilar);
                Assert.Equal("stream", cikti.GetProperty("output_type").GetString());
                Assert.Equal("çıktı\n", cikti.GetProperty("text").GetString());
            },
            hucre =>
            {
                Assert.Equal("error", hucre.Durum);
                var cikti = Assert.Single(hucre.Ciktilar);
                Assert.Equal("error", cikti.GetProperty("output_type").GetString());
                Assert.Equal("ValueError", cikti.GetProperty("ename").GetString());
                Assert.Equal("deneme", cikti.GetProperty("evalue").GetString());
                Assert.Equal("satır 1", Assert.Single(cikti.GetProperty("traceback").EnumerateArray()).GetString());
            });
        TemizlikDogrula(islem);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("{\"durum\":\"tamamlandi\"}")]
    [InlineData("{\"durum\":\"tamamlandi\",\"hucreler\":null}")]
    [InlineData("{\"durum\":\"bilinmeyen\",\"hucreler\":[]}")]
    public async Task GecersizYanitBasariOlarakSunulmaz(string json)
    {
        var islem = new IzlenenIslem((_, _) => Task.FromResult(new KodCalistirmaSonucu(0, json, "")));
        var sonuc = await new NotebookCalistirmaServisi(islem).CalistirAsync(["pass"]);
        Assert.Equal("altyapi_yok", sonuc.Durum);
        Assert.Empty(sonuc.Hucreler);
        TemizlikDogrula(islem);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(137)]
    public async Task DigerBasarisizCikisKodlariAltyapiHatasidir(int kod)
    {
        var islem = new IzlenenIslem((_, _) => Task.FromResult(new KodCalistirmaSonucu(kod,
            "{\"durum\":\"tamamlandi\",\"hucreler\":[]}", "çalıştırıcı hatası")));
        var sonuc = await new NotebookCalistirmaServisi(islem).CalistirAsync(["pass"]);
        Assert.Equal("altyapi_yok", sonuc.Durum);
        Assert.Empty(sonuc.Hucreler);
        TemizlikDogrula(islem);
    }

    [Fact]
    public async Task IptalBelirteciAktarilirIptalYayilirVeIsteginKlasoruTemizlenir()
    {
        using var iptal = new CancellationTokenSource();
        var islem = new IzlenenIslem((_, ct) =>
        {
            Assert.Equal(iptal.Token, ct);
            iptal.Cancel();
            return Task.FromCanceled<KodCalistirmaSonucu>(ct);
        });
        var hata = await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new NotebookCalistirmaServisi(islem).CalistirAsync(["pass"], iptal.Token));
        Assert.Equal(iptal.Token, hata.CancellationToken);
        Assert.Equal(1, islem.CagriSayisi);
        TemizlikDogrula(islem);
    }

    [Fact]
    public async Task CalistiriciIstisnasiYayilirVeIsteginKlasoruTemizlenir()
    {
        var beklenen = new IOException("Yalnız test çalıştırıcısının hatası.");
        var islem = new IzlenenIslem((_, _) => Task.FromException<KodCalistirmaSonucu>(beklenen));
        var hata = await Assert.ThrowsAsync<IOException>(() => new NotebookCalistirmaServisi(islem).CalistirAsync(["pass"]));
        Assert.Same(beklenen, hata);
        Assert.Equal(1, islem.CagriSayisi);
        TemizlikDogrula(islem);
    }

    private static void TemizlikDogrula(IzlenenIslem islem)
    {
        // Başka testlerin veya uygulamanın klasörleri taranmaz, silinmez, sayılmaz.
        Assert.NotNull(islem.IstekYolu);
        Assert.False(File.Exists(islem.IstekYolu));
        Assert.False(Directory.Exists(Path.GetDirectoryName(islem.IstekYolu)));
    }

    private sealed class IzlenenIslem(
        Func<IReadOnlyList<string>, CancellationToken, Task<KodCalistirmaSonucu>>? cevap = null) : IHariciIslemCalistirici
    {
        public int CagriSayisi { get; private set; }
        public string? IstekYolu { get; private set; }
        public byte[]? IstekBaytlari { get; private set; }

        public Task<KodCalistirmaSonucu> CalistirAsync(string dosyaAdi, IReadOnlyList<string> argumanlar,
            CancellationToken cancellationToken = default)
        {
            CagriSayisi++;
            const string hedef = ":/istek.json:ro";
            IstekYolu = Assert.Single(argumanlar, a => a.EndsWith(hedef, StringComparison.Ordinal))[..^hedef.Length];
            Assert.Equal("istek.json", Path.GetFileName(IstekYolu));
            Assert.StartsWith("egitim-notebook-", Path.GetFileName(Path.GetDirectoryName(IstekYolu)));
            Assert.True(Directory.Exists(Path.GetDirectoryName(IstekYolu)));
            IstekBaytlari = File.ReadAllBytes(IstekYolu);
            return cevap?.Invoke(argumanlar, cancellationToken)
                ?? Task.FromResult(new KodCalistirmaSonucu(0, "{\"durum\":\"tamamlandi\",\"hucreler\":[{\"durum\":\"ok\",\"ciktilar\":[]}]}", ""));
        }
    }
}
