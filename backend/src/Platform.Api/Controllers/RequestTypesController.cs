using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Platform.Domain;
using Platform.Infrastructure;

namespace Platform.Api.Controllers;

public record RequestTypeRequest(string Name, string? Description, string? Icon, string? Category, string? Priority,
    List<FormField>? Fields, List<ApprovalStepDef>? ApprovalSteps, bool Active = true, int SortOrder = 0);

// Talep türleri: herkes listeyi görür (yeni talep ekranı), sadece Yönetici/Admin tanımlar
[Route("api/request-types")]
public class RequestTypesController : ApiControllerBase
{
    public RequestTypesController(AppDbContext db) : base(db) { }

    private static readonly string[] Priorities = { "Low", "Medium", "High", "Critical" };

    private static object Dto(RequestType r) => new
    {
        r.Id, r.Name, r.Description, r.Icon, r.Category, r.Priority, r.Active, r.SortOrder,
        fields = RequestForms.ParseFields(r.FormSchema),
        approvalSteps = RequestForms.ParseSteps(r.ApprovalSteps).Select(s => new { s.Kind, s.UserId, s.Role, label = RequestForms.StepLabel(s) }),
        needsApproval = RequestForms.ParseSteps(r.ApprovalSteps).Count > 0,
    };

    [HttpGet]
    public async Task<IActionResult> List(bool all = false)
    {
        var q = Db.RequestTypes.AsQueryable();
        if (!(all && IsManagerOrAdmin)) q = q.Where(r => r.Active);
        var list = await q.OrderBy(r => r.SortOrder).ThenBy(r => r.Name).ToListAsync();
        return Ok(list.Select(Dto));
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(Guid id)
    {
        var r = await Db.RequestTypes.FirstOrDefaultAsync(x => x.Id == id);
        return r is null || (!r.Active && !IsManagerOrAdmin) ? NotFound() : Ok(Dto(r));
    }

    [HttpPost]
    public async Task<IActionResult> Create(RequestTypeRequest req)
    {
        if (!IsManagerOrAdmin) return Forbidden("Talep türlerini sadece yönetici tanımlayabilir.");
        var r = new RequestType { TenantId = Db.CurrentTenantId!.Value };
        if (await ApplyAsync(r, req) is string err) return BadRequest(new { message = err });
        Db.RequestTypes.Add(r);
        await Db.SaveChangesAsync();
        return Ok(Dto(r));
    }

    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Update(Guid id, RequestTypeRequest req)
    {
        if (!IsManagerOrAdmin) return Forbidden("Talep türlerini sadece yönetici düzenleyebilir.");
        var r = await Db.RequestTypes.FirstOrDefaultAsync(x => x.Id == id);
        if (r is null) return NotFound();
        if (await ApplyAsync(r, req) is string err) return BadRequest(new { message = err });
        r.UpdatedAt = DateTime.UtcNow;
        await Db.SaveChangesAsync();
        return Ok(Dto(r));
    }

    // Silmek yerine pasif yapılır: geçmiş talepler türünü kaybetmesin
    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Deactivate(Guid id)
    {
        if (!IsManagerOrAdmin) return Forbidden("Talep türlerini sadece yönetici kaldırabilir.");
        var r = await Db.RequestTypes.FirstOrDefaultAsync(x => x.Id == id);
        if (r is null) return NotFound();
        r.Active = false;
        r.UpdatedAt = DateTime.UtcNow;
        await Db.SaveChangesAsync();
        return NoContent();
    }

    private async Task<string?> ApplyAsync(RequestType r, RequestTypeRequest req)
    {
        var name = req.Name?.Trim() ?? "";
        if (name.Length is < 2 or > 80) return "Tür adı 2–80 karakter olmalı.";
        if (await Db.RequestTypes.AnyAsync(x => x.Id != r.Id && x.Active && x.Name.ToLower() == name.ToLower()))
            return "Bu adda bir talep türü zaten var.";
        if (RequestForms.ValidateSchema(req.Fields) is string fe) return fe;
        if (RequestForms.ValidateSteps(req.ApprovalSteps) is string se) return se;
        foreach (var s in req.ApprovalSteps ?? new())
            if (s.Kind == "user" && !await Db.Users.AnyAsync(u => u.Id == s.UserId && u.IsActive))
                return "Onay adımındaki kişi bulunamadı.";
        var prio = req.Priority ?? "Medium";
        if (!Priorities.Contains(prio)) return "Geçersiz öncelik.";
        r.Name = name;
        r.Description = string.IsNullOrWhiteSpace(req.Description) ? null : req.Description.Trim();
        r.Icon = string.IsNullOrWhiteSpace(req.Icon) ? "help" : req.Icon.Trim();
        r.Category = string.IsNullOrWhiteSpace(req.Category) ? "Diğer" : req.Category.Trim();
        r.Priority = prio;
        r.FormSchema = RequestForms.ToJson(req.Fields ?? new());
        r.ApprovalSteps = RequestForms.ToJson(req.ApprovalSteps ?? new());
        r.Active = req.Active;
        r.SortOrder = req.SortOrder;
        return null;
    }
}
