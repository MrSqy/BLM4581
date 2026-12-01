using EgitimPlatformu.Web.Services;
using Xunit;

namespace EgitimPlatformu.Web.Tests;

public sealed class MarkdownTests
{
    [Theory]
    [InlineData("<script>alert(1)</script>")]
    [InlineData("<img src=x onerror=alert(1)>")]
    [InlineData("[tıkla](javascript:alert%281%29)")]
    [InlineData("[tıkla](data:text/html;base64,PHNjcmlwdD4=)")]
    [InlineData("[tıkla](vbscript:msgbox%281%29)")]
    [InlineData("<svg onload=alert(1)><a href='javascript:alert(1)'>x</a></svg>")]
    [InlineData("<iframe srcdoc='<script>alert(1)</script>'></iframe>")]
    [InlineData("![izleyici](https://example.test/tracker.png)")]
    public void TehlikeliHtmlVeLinklerCalistirilabilirOlmaz(string markdown)
    {
        var html = new MarkdownServisi().Html(markdown);
        Assert.DoesNotContain("<script", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<img", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<svg", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<iframe", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("href=\"javascript:", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("href=\"data:", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("href=\"vbscript:", html, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void NormalMarkdownVeKodKorunur()
    {
        var html = new MarkdownServisi().Html("# Ders\n\n**Kalın** ve `kod`\n\n```python\nprint('<script>')\n```\n\n[Kaynak](https://example.test)");
        Assert.Contains("<h1>Ders</h1>", html);
        Assert.Contains("<strong>Kalın</strong>", html);
        Assert.Contains("<pre><code>", html);
        Assert.Contains("&lt;script&gt;", html);
        Assert.Contains("href=\"https://example.test\"", html);
    }

    [Theory]
    [InlineData("# İlk Python programı")]
    [InlineData("# PY-01 — İlk Python programı")]
    [InlineData("# PY-01 – İlk Python programı")]
    [InlineData("# PY-01 - İlk Python programı")]
    [InlineData("# PY-01: İlk Python programı")]
    [InlineData("# **PY-01 — İlk Python programı**")]
    [InlineData("# `PY-01` — İlk Python programı")]
    [InlineData("İlk Python programı\n==================")]
    public void YalnizIlkVeEslesenDersBasligiGorunumdenCikarilir(string baslik)
    {
        var kaynak = baslik + "\n\n## Konu anlatımı\n\nÖzgün açıklama.\n\n```python\nprint(42)\n```";
        var html = new MarkdownServisi().DersHtml(kaynak, "PY-01", "İlk Python programı");
        Assert.DoesNotContain("<h1>", html);
        Assert.Contains("<h2>Konu anlatımı</h2>", html);
        Assert.Contains("Özgün açıklama.", html);
        Assert.Contains("print(42)", html);
    }

    [Theory]
    [InlineData("# Anlamlı farklı başlık\n\nAçıklama")]
    [InlineData("# PY-01 — İlk Python programı: görevler\n\nAçıklama")]
    [InlineData("## İlk Python programı\n\nAçıklama")]
    [InlineData("Giriş açıklaması\n\n# İlk Python programı")]
    [InlineData("```python\n# İlk Python programı\n```\n\n# İlk Python programı")]
    [InlineData("# [İlk Python programı](https://example.test)\n\nAçıklama")]
    public void AnlamliBolumlerSonrakiBasliklarVeKodBloklariAynenKorunur(string kaynak)
    {
        var servis = new MarkdownServisi();
        Assert.Equal(servis.Html(kaynak), servis.DersHtml(kaynak, "PY-01", "İlk Python programı"));
    }

    [Fact]
    public void DersBasligiKaldirilirkenXssKorumasinaDevamEdilir()
    {
        var html = new MarkdownServisi().DersHtml("# Ders\n\n<script>alert(1)</script>\n\n[tıkla](javascript:alert%281%29)\n\n![resim](https://example.test/izle.png)", "D-01", "Ders");
        Assert.DoesNotContain("<h1>", html);
        Assert.DoesNotContain("<script", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<img", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("href=\"javascript:", html, StringComparison.OrdinalIgnoreCase);
    }
}
