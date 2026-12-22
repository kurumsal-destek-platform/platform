using Microsoft.EntityFrameworkCore;
using Platform.Domain;
using Platform.Infrastructure;

namespace Platform.Api;

// Her firmaya hazır gelen talep türleri (yönetici değiştirebilir, kapatabilir, yenisini ekleyebilir)
public static class RequestTypeDefaults
{
    private static readonly ApprovalStepDef DeptManager = new("department_manager");

    public static List<RequestType> For(Guid tenantId) => new()
    {
        Make(tenantId, 0, "Arıza / sorun bildir", "Çalışmayan bir şey mi var? Kısaca anlatın.", "build", "Diğer", "Medium", new(), new()),
        Make(tenantId, 1, "Yeni donanım", "Bilgisayar, monitör, telefon gibi cihaz talepleri. Yöneticinizin onayından sonra hazırlanır.", "computer", "Donanım", "Low",
            new()
            {
                new("cihaz", "Cihaz", "select", true, new[] { "Dizüstü bilgisayar", "Masaüstü bilgisayar", "Monitör", "Klavye / fare", "Telefon", "Diğer" }),
                new("gerekce", "Neden gerekli?", "textarea", true),
                new("ihtiyac_tarihi", "Ne zamana kadar gerekli?", "date"),
            },
            new() { DeptManager }),
        Make(tenantId, 2, "Yazılım lisansı", "Ücretli bir program ya da abonelik. Önce yöneticiniz, sonra BT yönetimi onaylar.", "apps", "Yazılım/Lisans", "Low",
            new()
            {
                new("yazilim", "Yazılım adı", "text", true),
                new("kullanici_sayisi", "Kaç kişi kullanacak?", "number", true),
                new("sure", "Süre", "select", true, new[] { "1 ay", "1 yıl", "Süresiz" }),
                new("gerekce", "Hangi iş için gerekli?", "textarea", true),
            },
            new() { DeptManager, new ApprovalStepDef("role", Role: Roles.Admin, Label: "BT yönetimi (Admin) onayı") }),
        Make(tenantId, 3, "Erişim yetkisi", "Bir sisteme, klasöre ya da uygulamaya erişim. Veri sahibinin yöneticisi onaylar.", "key", "Erişim/Hesap", "Medium",
            new()
            {
                new("sistem", "Hangi sistem / klasör?", "text", true),
                new("seviye", "Erişim seviyesi", "select", true, new[] { "Okuma", "Yazma", "Yönetici" }),
                new("kisi", "Kimin için?", "user", false, Help: "Boş bırakılırsa sizin için"),
                new("bitis", "Ne zamana kadar?", "date", false, Help: "Geçici erişimse"),
            },
            new() { DeptManager }),
    };

    private static RequestType Make(Guid tid, int order, string name, string desc, string icon, string cat, string prio,
        List<FormField> fields, List<ApprovalStepDef> steps) => new()
    {
        TenantId = tid, Name = name, Description = desc, Icon = icon, Category = cat, Priority = prio, SortOrder = order,
        FormSchema = RequestForms.ToJson(fields), ApprovalSteps = RequestForms.ToJson(steps),
    };

    // Hiç talep türü olmayan firmalara varsayılanları ekler (mevcut kurulumlar güncellenince de gelsin)
    public static void Ensure(AppDbContext db)
    {
        var withTypes = db.RequestTypes.IgnoreQueryFilters().Select(r => r.TenantId).Distinct().ToList();
        var missing = db.Tenants.Select(t => t.Id).ToList().Where(id => !withTypes.Contains(id)).ToList();
        foreach (var tid in missing) db.RequestTypes.AddRange(For(tid));
        if (missing.Count > 0) db.SaveChanges();
    }
}
