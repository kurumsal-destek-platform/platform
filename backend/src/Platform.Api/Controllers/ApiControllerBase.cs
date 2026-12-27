using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Platform.Domain;
using Platform.Infrastructure;

namespace Platform.Api.Controllers;

[ApiController]
[Authorize]
public abstract class ApiControllerBase : ControllerBase
{
    protected readonly AppDbContext Db;
    protected ApiControllerBase(AppDbContext db) { Db = db; }

    protected Guid Me => Guid.Parse(User.FindFirst("sub")!.Value);
    protected string MyRole => User.FindFirst("role")?.Value ?? Roles.Employee;
    protected bool IsManagerOrAdmin => MyRole is Roles.Manager or Roles.Admin;
    // Destek ekibi: ticket kuyruğu, olaylar, bilgi bankası yazımı (yönetim ekranları hariç)
    protected bool IsSupport => MyRole is Roles.Agent or Roles.Manager or Roles.Admin;

    // Bu kullanıcının görebileceği makaleler: "yalnızca destek ekibi" işaretliler çalışana hiçbir ekranda görünmez
    protected IQueryable<Article> VisibleArticles =>
        IsSupport ? Db.Articles : Db.Articles.Where(a => a.AccessScope == AccessScopes.Everyone);

    // Kullanıcının bu projedeki üyeliği (yoksa null). Tenant filtresi zaten uygulanır.
    protected Task<ProjectMember?> MembershipAsync(Guid projectId) =>
        Db.ProjectMembers.FirstOrDefaultAsync(m => m.ProjectId == projectId && m.UserId == Me);

    // Firmadaki kişi adları (görüntüleme için): 10 sn önbellekte. Ad değişikliği en geç 10 sn içinde görünür.
    // Dönen sözlük paylaşılır: değiştirilmemeli.
    protected Task<Dictionary<Guid, string>> UserNamesAsync() =>
        ShortCache.GetOrAddAsync($"names:{Db.CurrentTenantId}", TimeSpan.FromSeconds(10),
            () => Db.Users.ToDictionaryAsync(u => u.Id, u => u.FullName));

    // KVKK kalkanı: kaydedilecek her serbest metin buradan geçer; maskelenenler istek sonunda denetim kaydına yazılır (AuditFilter)
    public PiiShield.Session Shield { get; } = new();
    protected string Clean(string? text) => Shield.Clean(text);

    protected ObjectResult Forbidden(string message) =>
        StatusCode(StatusCodes.Status403Forbidden, new { message });
}
