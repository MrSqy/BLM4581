using System.Text.RegularExpressions;
using EgitimPlatformu.Web.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace EgitimPlatformu.Web.Tests;

public class DersBasligiTests
{
    [Fact]
    public async Task BaslikTekGosterilirBreadcrumbAnchorVeKaynakIcerikKorunur()
    {
        using var app = new IdentityApplication(); using var c = await app.IstemciAsync();
        const string kaynak = "# PY-01 — İlk Python programı\n\n## Konu anlatımı\n\nGerçek açıklama.\n\n```python\nprint(42)\n```";
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<UygulamaDbContext>();
            (await db.Egitimler.SingleAsync(e => e.Id == 1)).IcerikMarkdown = kaynak;
            await db.SaveChangesAsync();
        }
        var html = await c.GetStringAsync("/Egitimler/Detay/1");
        Assert.Single(Regex.Matches(html, "<h1\\b"));
        Assert.Contains("lesson-breadcrumb", html); Assert.Contains("lesson-task-summary", html);
        Assert.Contains("Konu anlatımı</h2>", System.Net.WebUtility.HtmlDecode(html));
        Assert.DoesNotContain("Kendi hızında öğren", System.Net.WebUtility.HtmlDecode(html));
        foreach (var anchor in new[] { "ders-icerigi", "kod-editoru", "gorevler" })
            Assert.Contains($"id=\"{anchor}\"", html);
        using var kontrol = app.Services.CreateScope();
        Assert.Equal(kaynak, await kontrol.ServiceProvider.GetRequiredService<UygulamaDbContext>().Egitimler.Where(e => e.Id == 1).Select(e => e.IcerikMarkdown).SingleAsync());
    }
}
