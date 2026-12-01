using Ganss.Xss;
using Markdig;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using System.Text;
using System.Text.RegularExpressions;

namespace EgitimPlatformu.Web.Services;

public sealed class MarkdownServisi
{
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
        .UsePipeTables()
        .DisableHtml()
        .Build();
    private readonly HtmlSanitizer sanitizer = new();

    public MarkdownServisi()
    {
        // Dar izin listesi: HTML/CSS, olay işleyicileri, SVG, iframe ve resim izleyicileri yok.
        sanitizer.AllowedTags.Clear();
        sanitizer.AllowedTags.UnionWith(new[]
        {
            "p", "br", "hr", "h1", "h2", "h3", "h4", "h5", "h6", "strong", "em",
            "blockquote", "ul", "ol", "li", "pre", "code", "a", "table", "thead", "tbody", "tr", "th", "td"
        });
        sanitizer.AllowedAttributes.Clear();
        sanitizer.AllowedAttributes.UnionWith(new[] { "href", "title", "start" });
        sanitizer.AllowedSchemes.Clear();
        sanitizer.AllowedSchemes.UnionWith(new[] { "https", "http", "mailto" });
        sanitizer.AllowDataAttributes = false;
    }

    // Html.Raw yalnızca bu metottan dönen temizlenmiş HTML üzerinde kullanılmalı.
    public string Html(string? markdown) => sanitizer.Sanitize(Markdown.ToHtml(markdown ?? "", Pipeline));

    // Yalnız ders görünümünde, ilk H1'in zaten sayfada gösterilen başlığı yinelemesini önler.
    // HTML'e regex uygulanmaz; kaynak metin/veritabanı ve anlamlı bölüm başlıkları değişmez.
    public string DersHtml(string? markdown, string kod, string baslik)
    {
        var belge = Markdown.Parse(markdown ?? "", Pipeline);
        if (!string.IsNullOrWhiteSpace(baslik) && belge.FirstOrDefault() is HeadingBlock { Level: 1 } ilk &&
            DuzBaslik(ilk.Inline) is { } metin)
        {
            var adaylar = new[] { baslik, $"{kod} — {baslik}", $"{kod} – {baslik}", $"{kod} - {baslik}", $"{kod}: {baslik}" };
            if (adaylar.Any(aday => string.Equals(Normalize(aday), Normalize(metin), StringComparison.OrdinalIgnoreCase)))
                belge.RemoveAt(0);
        }
        return sanitizer.Sanitize(Markdown.ToHtml(belge, Pipeline));
    }

    private static string Normalize(string metin) => Regex.Replace(metin, @"\s+", " ").Trim();

    private static string? DuzBaslik(ContainerInline? baslik)
    {
        if (baslik is null) return null;
        var sonuc = new StringBuilder();
        for (var parca = baslik.FirstChild; parca is not null; parca = parca.NextSibling)
        {
            switch (parca)
            {
                case LiteralInline yazi: sonuc.Append(yazi.Content.ToString()); break;
                case CodeInline kod: sonuc.Append(kod.Content); break;
                case EmphasisInline vurgu when DuzBaslik(vurgu) is { } vurguMetni: sonuc.Append(vurguMetni); break;
                default: return null; // Bağlantı/resim/diğer içerik taşıyan başlığı silme.
            }
        }
        return sonuc.ToString();
    }
}
