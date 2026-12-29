using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Platform.Domain;
using Platform.Infrastructure;

namespace Platform.Api.Controllers;

// Grup çalışma alanı (okul/kişisel Microsoft hesabıyla açılan): bilgi ve katılma kodu (docs/CALISMA-ALANI.md)
[Route("api/workspace")]
public class WorkspaceController : ApiControllerBase
{
    public WorkspaceController(AppDbContext db) : base(db) { }

    private Task<Tenant> MineAsync() => Db.Tenants.FirstAsync(t => t.Id == Db.CurrentTenantId);

    [HttpGet]
    public async Task<IActionResult> Get()
    {
        var t = await MineAsync();
        return Ok(new
        {
            t.Id, t.Name, t.Kind, isWorkspace = t.Kind == TenantKinds.Workspace,
            members = await Db.Users.CountAsync(u => u.IsActive),
            joinCodeActive = t.JoinCodeHash != null, t.JoinCodeCreatedAt,
            canManage = MyRole == Roles.Admin,
        });
    }

    // Yeni katılma kodu üretir (eskisi geçersiz olur). Kod yalnızca bu yanıtta görünür; veritabanında özeti tutulur.
    [HttpPost("join-code")]
    public async Task<IActionResult> NewCode()
    {
        if (MyRole != Roles.Admin) return Forbidden("Sadece çalışma alanı yöneticisi.");
        var t = await MineAsync();
        if (t.Kind != TenantKinds.Workspace) return BadRequest(new { message = "Katılma kodu yalnızca grup çalışma alanlarında kullanılır; şirketler davet ya da kurumsal giriş kullanır." });
        var code = PersonalMicrosoft.NewJoinCode();
        t.JoinCodeHash = PersonalMicrosoft.HashJoinCode(PersonalMicrosoft.NormalizeJoinCode(code)!);
        t.JoinCodeCreatedAt = DateTime.UtcNow;
        await Db.SaveChangesAsync();
        return Ok(new { code, createdAt = t.JoinCodeCreatedAt, message = "Bu kodu grup arkadaşlarınla paylaş: Microsoft ile giriş → \"Koda katıl\"." });
    }

    [HttpDelete("join-code")]
    public async Task<IActionResult> DisableCode()
    {
        if (MyRole != Roles.Admin) return Forbidden("Sadece çalışma alanı yöneticisi.");
        var t = await MineAsync();
        t.JoinCodeHash = null;
        t.JoinCodeCreatedAt = null;
        await Db.SaveChangesAsync();
        return NoContent();
    }

    [HttpPut("name")]
    public async Task<IActionResult> Rename([FromBody] RenameWorkspaceRequest req)
    {
        if (MyRole != Roles.Admin) return Forbidden("Sadece çalışma alanı yöneticisi.");
        var name = Clean(req.Name).Trim();
        if (name.Length is < 2 or > 80) return BadRequest(new { message = "Ad 2–80 karakter olmalı." });
        var t = await MineAsync();
        t.Name = name;
        await Db.SaveChangesAsync();
        return Ok(new { t.Name });
    }
}

public record RenameWorkspaceRequest(string Name);
