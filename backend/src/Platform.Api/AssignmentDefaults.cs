using Microsoft.EntityFrameworkCore;
using Platform.Infrastructure;

namespace Platform.Api;

// Demo verisindeki uzmanlıklar yalnızca destek kategorileriydi (proje işleri için boş). Akıllı atamanın demoda anlamlı
// öneri yapabilmesi için yalnızca DEMO firmalarındaki (Anka Lojistik, Mavi Holding) kişilere eksik proje alanları EKLENİR
// (mevcutlar korunur, tekrar çalışınca bir şey değişmez). Gerçek firmalara dokunulmaz.
public static class AssignmentDefaults
{
    private static readonly Dictionary<string, string[]> Demo = new()
    {
        ["ali@anka.com"] = new[] { "altyapı", "ağ", "sunucu", "VPN" },
        ["mehmet@anka.com"] = new[] { "güvenlik", "windows", "veritabanı", "entegrasyon" },
        ["ayse@anka.com"] = new[] { "doküman", "kullanıcı", "muhasebe", "ERP" },
        ["emre@anka.com"] = new[] { "kurulum", "cihaz", "planlama" },
        ["yonetici@anka.com"] = new[] { "planlama", "raporlama" },
    };

    public static void Ensure(AppDbContext db)
    {
        var emails = Demo.Keys.ToList();
        var demoTenants = db.Tenants.Where(t => t.Name == "Anka Lojistik" || t.Name == "Mavi Holding").Select(t => t.Id).ToList();
        var users = db.Users.IgnoreQueryFilters().Where(u => emails.Contains(u.Email) && demoTenants.Contains(u.TenantId)).ToList();
        var changed = false;
        foreach (var u in users)
        {
            var missing = Demo[u.Email].Where(e => !u.Expertise.Contains(e, StringComparer.OrdinalIgnoreCase)).ToArray();
            if (missing.Length == 0) continue;
            u.Expertise = u.Expertise.Concat(missing).ToArray();
            changed = true;
        }
        if (changed) db.SaveChanges();
    }
}
