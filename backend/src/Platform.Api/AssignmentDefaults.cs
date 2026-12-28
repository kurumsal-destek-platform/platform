using Microsoft.EntityFrameworkCore;
using Platform.Infrastructure;

namespace Platform.Api;

// Demo verisinde uzmanlık alanları boş geliyordu; akıllı atamanın demoda anlamlı öneri yapabilmesi için yalnızca
// DEMO firmalarındaki (Anka Lojistik, Mavi Holding) uzmanlığı boş kişilere örnek alanlar yazılır. Gerçek firmalara dokunulmaz.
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
        var users = db.Users.IgnoreQueryFilters().Where(u => emails.Contains(u.Email) && u.Expertise.Length == 0).ToList();
        if (users.Count == 0) return;
        var demoTenants = db.Tenants.Where(t => t.Name == "Anka Lojistik" || t.Name == "Mavi Holding").Select(t => t.Id).ToHashSet();
        foreach (var u in users.Where(u => demoTenants.Contains(u.TenantId))) u.Expertise = Demo[u.Email];
        db.SaveChanges();
    }
}
