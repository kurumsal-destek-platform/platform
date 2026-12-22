using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Platform.Infrastructure;

namespace Platform.Api.Controllers;

// Firma ayrımının kanıtı (sunum ve denetim için): uygulama filtresi devre dışı bırakılıp filtresiz ham SQL
// çalıştırıldığında bile veritabanı yalnızca oturumdaki firmanın satırlarını döndürür (docs/RLS.md).
[ApiController]
[Authorize]
[Route("api/security")]
public class SecurityController : ApiControllerBase
{
    public SecurityController(AppDbContext db) : base(db) { }

    [HttpGet("isolation")]
    public async Task<IActionResult> Isolation()
    {
        if (!IsManagerOrAdmin) return Forbidden("Sadece yöneticiler.");
        // 1) Uygulama filtresiyle (normal yol)
        var filtered = await Db.Tickets.CountAsync();
        // 2) Uygulama filtresi kapalı: IgnoreQueryFilters
        var unfiltered = await Db.Tickets.IgnoreQueryFilters().CountAsync();
        // 3) Ham SQL, WHERE yok: tüm tabloyu ister
        var raw = await Db.Database.SqlQueryRaw<int>("SELECT count(*)::int AS \"Value\" FROM \"Tickets\"").FirstAsync();
        var rawTenants = await Db.Database.SqlQueryRaw<int>("SELECT count(DISTINCT \"TenantId\")::int AS \"Value\" FROM \"Tickets\"").FirstAsync();
        var users = await Db.Database.SqlQueryRaw<int>("SELECT count(DISTINCT \"TenantId\")::int AS \"Value\" FROM \"Users\"").FirstAsync();
        var role = await Db.Database.SqlQueryRaw<string>("SELECT current_user::text AS \"Value\"").FirstAsync();
        // Firmaya ait (TenantId sütunlu) olup politikası olmayan tablo kalmasın
        var unprotected = await Db.Database.SqlQueryRaw<string>("""
            SELECT c.table_name::text AS "Value" FROM information_schema.columns c
            JOIN pg_class k ON k.relname = c.table_name AND k.relkind = 'r'
            WHERE c.table_schema = 'public' AND c.column_name = 'TenantId'
              AND (NOT k.relrowsecurity OR NOT EXISTS (SELECT 1 FROM pg_policies p WHERE p.tablename = c.table_name AND p.policyname = 'esenn_firma'))
            """).ToListAsync();
        var protectedCount = await Db.Database.SqlQueryRaw<int>(
            "SELECT count(*)::int AS \"Value\" FROM pg_policies WHERE schemaname = 'public' AND policyname = 'esenn_firma'").FirstAsync();
        var ok = rawTenants <= 1 && users <= 1 && raw == filtered && unfiltered == filtered && unprotected.Count == 0;
        return Ok(new
        {
            ok,
            message = ok
                ? $"Filtresiz ham SQL bile yalnızca bu firmanın {raw} talebini görüyor; {protectedCount} tablo veritabanı düzeyinde korunuyor."
                : "Firma ayrımında sorun var: veritabanı başka firmanın satırlarını gösteriyor ya da korumasız tablo var.",
            dbRole = role,
            tickets = new { appFilter = filtered, filterDisabled = unfiltered, rawSql = raw, tenantsVisible = rawTenants },
            usersTenantsVisible = users,
            protectedTables = protectedCount,
            unprotectedTables = unprotected,
        });
    }
}
