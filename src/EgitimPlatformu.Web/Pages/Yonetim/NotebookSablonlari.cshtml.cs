using EgitimPlatformu.Web.Data;

namespace EgitimPlatformu.Web.Pages.Yonetim;

// Mevcut yönetici yetkilendirmesini kullanır; 8.1 sözleşmesi gelene kadar veri işlemi yoktur.
public sealed class NotebookSablonlariModel(UygulamaDbContext db) : YonetimPageModel(db)
{
    public void OnGet() { }
}
