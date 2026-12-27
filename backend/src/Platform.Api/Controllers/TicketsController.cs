using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Platform.Domain;
using Platform.Infrastructure;

namespace Platform.Api.Controllers;

public record CreateTicketRequest(string Title, string? Description, string? Category, string? Priority, Guid? IncidentId = null, Guid[]? MentionedUserIds = null,
    Guid? RequestTypeId = null, Dictionary<string, string?>? Fields = null);
public record TicketStatusRequest(string Status, string? ResolutionNote);
public record CsatRequest(int Rating, string? Comment);
public record MergeRequest(Guid TargetId);
public record WatchRequest(Guid UserId, bool Watch = true);
public record ConvertTicketRequest(string ProjectKey, string? Type, Guid? AssigneeId, string? Priority);

[Route("api/tickets")]
public class TicketsController : ApiControllerBase
{
    private readonly IEmailSender _mail;
    private readonly IConfiguration _cfg;

    public TicketsController(AppDbContext db, IEmailSender mail, IConfiguration cfg) : base(db) { _mail = mail; _cfg = cfg; }

    private static object ToDto(Ticket t, Dictionary<Guid, string> names, Dictionary<Guid, string>? itemKeys = null) => new
    {
        t.Id, t.Title, t.Description, t.Category, t.Priority, t.Status, t.ResolutionNote, t.CreatedAt,
        t.ReporterId, reporterName = names.GetValueOrDefault(t.ReporterId),
        t.AssigneeId, assigneeName = t.AssigneeId is Guid a ? names.GetValueOrDefault(a) : null,
        t.WorkItemId, t.IncidentId, t.ResolvedAt, t.MergedIntoId, t.WaitingSince, t.RequestTypeId, t.ApprovalStatus, t.ProblemId,
        watchers = t.Watchers.Select(w => new { id = w, name = names.GetValueOrDefault(w) }),
        workItemKey = t.WorkItemId is Guid wid && itemKeys is not null ? itemKeys.GetValueOrDefault(wid) : null,
        sla = Sla.Dto(t, DateTime.UtcNow),
        slaRisk = t.SlaRisk,   // SLA'yı aşma olasılığı (0–1), model yoksa null
        csat = t.CsatRating is int r ? new { rating = r, comment = t.CsatComment, at = t.CsatAt } : null,
    };

    // Firmadaki her çalışan ticket açabilir.
    [HttpPost]
    public async Task<IActionResult> Create(CreateTicketRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.Title)) return BadRequest(new { message = "Başlık gerekli." });
        var t = new Ticket
        {
            Title = Clean(req.Title.Trim()), Description = Clean(req.Description),
            Category = req.Category ?? "Diğer", Priority = req.Priority ?? "Medium", ReporterId = Me,
        };
        t.TenantId = Db.CurrentTenantId!.Value;

        // Talep türü: form cevapları doğrulanır, açıklamaya okunur özet olarak eklenir (destek ekibi ve yapay zekâ da görür)
        RequestType? type = null;
        List<ApprovalStepDef> steps = new();
        var formSummary = "";
        if (req.RequestTypeId is Guid rtId)
        {
            type = await Db.RequestTypes.FirstOrDefaultAsync(r => r.Id == rtId && r.Active);
            if (type is null) return BadRequest(new { message = "Talep türü bulunamadı." });
            var names0 = await UserNamesAsync();
            var (errors, values, summary) = RequestForms.ValidateAnswers(RequestForms.ParseFields(type.FormSchema), req.Fields, id => names0.GetValueOrDefault(id));
            if (errors.Count > 0) return BadRequest(new { message = string.Join(" ", errors), errors });
            formSummary = Clean(summary);
            t.RequestTypeId = type.Id;
            t.FormData = RequestForms.ToJson(values.ToDictionary(kv => kv.Key, kv => Clean(kv.Value)));
            if (formSummary.Length > 0) t.Description = string.IsNullOrWhiteSpace(t.Description) ? formSummary : $"{t.Description}\n\n{formSummary}";
            if (req.Category is null) t.Category = type.Category;
            if (req.Priority is null) t.Priority = type.Priority;
            steps = RequestForms.ParseSteps(type.ApprovalSteps);
        }

        // "Ben de etkileniyorum": bilinen bir olaya katıl
        if (req.IncidentId is Guid incId)
        {
            var inc = await Db.Incidents.FirstOrDefaultAsync(i => i.Id == incId && i.Status == IncidentStatus.Active);
            if (inc is not null)
            {
                t.IncidentId = inc.Id;
                t.Status = TicketStatus.InProgress;
                t.AssigneeId = inc.OwnerId;
                t.FirstResponseAt = DateTime.UtcNow; // bilinen olay: ekip zaten çalışıyor
            }
        }

        // Otomasyon kuralları, SLA hedefleri, bildirimler ve olası büyük olay uyarısı (e-postayla gelenlerle ortak)
        var myEmail = await Db.Users.Where(u => u.Id == Me).Select(u => u.Email).FirstOrDefaultAsync();
        await TicketIntake.CreateAsync(Db, t, Me, myEmail, awaitingApproval: steps.Count > 0 && t.IncidentId is null);
        await SlaRisk.ScoreAsync(Db, t);   // SLA ihlali olasılığı (model varsa)
        var approvalMails = steps.Count > 0 && t.IncidentId is null
            ? await Approvals.StartAsync(Db, _cfg, t, type!, steps, formSummary)
            : new List<Approvals.Mail>();
        var names = await UserNamesAsync();
        await People.ApplyMentionsAsync(Db, t, Me, t.Description, req.MentionedUserIds, false, names.GetValueOrDefault(Me) ?? "Bir çalışan");
        await Db.SaveChangesAsync();
        foreach (var m in approvalMails) await _mail.SendAsync(m.To, m.Subject, m.Html);
        return Ok(ToDto(t, names));
    }

    // Açtığım veya bana atanan ticketlar
    // Sayfasız çağrıda en yeni MineLimit talep döner (toplam X-Total-Count başlığında); page verilirse sayfalı cevap:
    // { items, total, page, pageSize, pages }. Yük testi: 100.000 talepte destek personelinin geçmişi binlerce talep (docs/YUK-TESTI.md)
    public const int MineLimit = 500;

    [HttpGet("mine")]
    public async Task<IActionResult> Mine([FromQuery] int? page, [FromQuery] int? pageSize)
    {
        // Takip edilenler ayrı bulunur: "Watchers dizisi içerir" koşulu VEYA'nın içinde indeks kullanamaz.
        // cardinality koşulu kısmi indeksi (IX_Tickets_TenantId_Takipcili) devreye sokar; kaldırılırsa tüm tablo taranır
        var me = Me;
        var watched = await Db.Database.SqlQueryRaw<Guid>(
            "SELECT \"Id\" AS \"Value\" FROM \"Tickets\" WHERE \"TenantId\" = {0} AND cardinality(\"Watchers\") > 0 AND \"Watchers\" @> ARRAY[{1}]::uuid[]",
            Db.CurrentTenantId ?? Guid.Empty, me).ToListAsync();
        var q = Db.Tickets.Where(t => t.ReporterId == me || t.AssigneeId == me || watched.Contains(t.Id)).OrderByDescending(t => t.CreatedAt);
        var total = await q.CountAsync();
        var names = await UserNamesAsync();
        if (page is int p)
        {
            var size = Math.Clamp(pageSize ?? 25, 1, 100);
            p = Math.Max(1, p);
            var items = await q.Skip((p - 1) * size).Take(size).ToListAsync();
            var k = await ItemKeysAsync(items);
            return Ok(new { items = items.Select(t => ToDto(t, names, k)), total, page = p, pageSize = size,
                            pages = Math.Max(1, (int)Math.Ceiling(total / (double)size)) });
        }
        var list = await q.Take(MineLimit).ToListAsync();
        var keys = await ItemKeysAsync(list);
        Response.Headers["X-Total-Count"] = total.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return Ok(list.Select(t => ToDto(t, names, keys)));
    }

    // Tüm ticketlar: yönetici görünümü
    [HttpGet]
    // page verilirse sayfalı cevap döner: { items, total, page, pageSize, pages, counts }; verilmezse eski davranış (tüm liste).
    // Filtreler: status, open=true (açık/atandı/işlemde), search (başlık+açıklama), sla=at_risk|breached
    public async Task<IActionResult> All([FromQuery] string? status, [FromQuery] string? search,
        [FromQuery] int? page, [FromQuery] int? pageSize, [FromQuery] bool open = false, [FromQuery] string? sla = null)
    {
        if (!IsSupport) return Forbidden("Tüm ticketları sadece destek ekibi görebilir.");
        var q = Db.Tickets.AsQueryable();
        if (!string.IsNullOrEmpty(status)) q = q.Where(t => t.Status == status);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim().ToLower();
            q = q.Where(t => t.Title.ToLower().Contains(s) || t.Description.ToLower().Contains(s));
        }
        var searched = q;
        if (open) q = q.Where(t => Sla.OpenStatuses.Contains(t.Status));
        q = q.OrderByDescending(t => t.CreatedAt);

        if (page is int p)
        {
            var size = Math.Clamp(pageSize ?? 25, 1, 100);
            p = Math.Max(1, p);
            var now = DateTime.UtcNow;
            int total;
            List<Ticket> pageItems;
            if (sla is "at_risk" or "breached")
            {
                // SLA durumu zamana bağlı hesaplandığı için bellekte süzülür (sadece bu filtre seçiliyken)
                var filtered = (await q.ToListAsync()).Where(t => Sla.Summary(t, now) == sla).ToList();
                total = filtered.Count;
                pageItems = filtered.Skip((p - 1) * size).Take(size).ToList();
            }
            else
            {
                total = await q.CountAsync();
                pageItems = await q.Skip((p - 1) * size).Take(size).ToListAsync();
            }
            // Filtre düğmelerindeki sayılar: açık ticketlar arasında. Bütün açık talepleri okur; arama yokken 10 sn önbellekte
            async Task<object> CountsAsync()
            {
                var openOnes = await searched.Where(t => Sla.OpenStatuses.Contains(t.Status)).ToListAsync();
                return new
                {
                    breached = openOnes.Count(t => Sla.Summary(t, now) == "breached"),
                    atRisk = openOnes.Count(t => Sla.Summary(t, now) == "at_risk"),
                };
            }
            var counts = string.IsNullOrWhiteSpace(search) && (string.IsNullOrEmpty(status) || TicketStatus.All.Contains(status))
                ? await ShortCache.GetOrAddAsync($"ticketcounts:{Db.CurrentTenantId}:{status}", TimeSpan.FromSeconds(10), CountsAsync)
                : await CountsAsync();
            var n = await UserNamesAsync();
            var k = await ItemKeysAsync(pageItems);
            return Ok(new { items = pageItems.Select(t => ToDto(t, n, k)), total, page = p, pageSize = size,
                            pages = Math.Max(1, (int)Math.Ceiling(total / (double)size)), counts });
        }

        var list = await q.ToListAsync();
        var names = await UserNamesAsync();
        var keys = await ItemKeysAsync(list);
        return Ok(list.Select(t => ToDto(t, names, keys)));
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(Guid id)
    {
        var t = await Db.Tickets.FirstOrDefaultAsync(x => x.Id == id);
        if (t is null || !(t.ReporterId == Me || t.AssigneeId == Me || t.Watchers.Contains(Me) || IsSupport)) return NotFound();
        return Ok(ToDto(t, await UserNamesAsync(), await ItemKeysAsync(new List<Ticket> { t })));
    }

    // Atama: yönetici
    [HttpPut("{id:guid}/assignee")]
    public async Task<IActionResult> Assign(Guid id, AssignRequest req)
    {
        if (!IsSupport) return Forbidden("Ticket atamak için destek ekibinde olmalısınız.");
        var t = await Db.Tickets.FirstOrDefaultAsync(x => x.Id == id);
        if (t is null) return NotFound();
        if (req.AssigneeId is Guid a && !await Db.Users.AnyAsync(u => u.Id == a))
            return BadRequest(new { message = "Kullanıcı bulunamadı." });

        t.AssigneeId = req.AssigneeId;
        if (t.Status == TicketStatus.Open && req.AssigneeId is not null) t.Status = TicketStatus.Assigned;
        if (req.AssigneeId is not null) t.FirstResponseAt ??= DateTime.UtcNow; // SLA: ilk yanıt
        if (req.AssigneeId is Guid to)
            Events.Notify(Db, t.TenantId, to, Me, "Size bir ticket atandı", t.Title, "/tickets");
        await Db.SaveChangesAsync();
        return Ok(ToDto(t, await UserNamesAsync()));
    }

    // Durum: atanan kişi veya yönetici
    [HttpPatch("{id:guid}/status")]
    public async Task<IActionResult> ChangeStatus(Guid id, TicketStatusRequest req)
    {
        var t = await Db.Tickets.FirstOrDefaultAsync(x => x.Id == id);
        if (t is null) return NotFound();
        if (t.AssigneeId != Me && !IsSupport) return Forbidden("Durumu sadece destek ekibi değiştirebilir.");
        if (!TicketStatus.All.Contains(req.Status)) return BadRequest(new { message = "Geçersiz durum." });
        // Onay bekleyen talep onay akışını atlayarak kuyruğa alınamaz; sadece kapatılabilir (iptal)
        if (t.Status == TicketStatus.PendingApproval && req.Status != TicketStatus.Closed)
            return Conflict(new { message = "Bu talep yönetici onayı bekliyor. Onaylanınca destek kuyruğuna düşer." });

        if (t.Status != req.Status)
            Events.Notify(Db, t.TenantId, t.ReporterId, Me, "Ticket durumunuz güncellendi",
                $"{t.Title} → {Events.StatusLabel(req.Status)}", "/tickets");
        var wasOpen = Sla.OpenStatuses.Contains(t.Status);
        // "Yanıt bekleniyor": SLA süresi durur; çıkınca geçen mesai süresi kadar hedef ileri kayar
        if (req.Status == TicketStatus.Waiting && t.Status != TicketStatus.Waiting) Sla.EnterWaiting(t, DateTime.UtcNow);
        else if (t.Status == TicketStatus.Waiting && req.Status != TicketStatus.Waiting)
            Sla.LeaveWaiting(t, DateTime.UtcNow, (await Sla.LoadAsync(Db, t.TenantId)).Settings);
        t.Status = req.Status;
        if (req.ResolutionNote is not null) t.ResolutionNote = Clean(req.ResolutionNote);
        if (req.Status != TicketStatus.Open) t.FirstResponseAt ??= DateTime.UtcNow; // SLA: ilk yanıt
        if (req.Status is TicketStatus.Resolved or TicketStatus.Closed)
        {
            t.ResolvedAt ??= DateTime.UtcNow;
            if (wasOpen && t.CsatRating is null)
                Events.Notify(Db, t.TenantId, t.ReporterId, Me, "⭐ Destek nasıldı?",
                    $"\"{t.Title}\" çözüldü. 10 saniyenizi ayırıp değerlendirir misiniz?", $"/tickets?rate={t.Id}");
        }
        else t.ResolvedAt = null;
        await Db.SaveChangesAsync();
        return Ok(ToDto(t, await UserNamesAsync()));
    }

    // Birleştirme: aynı sorun için açılmış ikinci ticket ana ticket'a taşınır; yazışma ve ekler de taşınır.
    // Kaynak ticket kapanır, açan kişi ana ticket'ı takip etmeye başlar (görür ve bildirim alır).
    [HttpPost("{id:guid}/merge")]
    public async Task<IActionResult> Merge(Guid id, MergeRequest req)
    {
        if (!IsSupport) return Forbidden("Birleştirme için destek ekibinde olmalısınız.");
        if (id == req.TargetId) return BadRequest(new { message = "Ticket kendisiyle birleştirilemez." });
        var src = await Db.Tickets.FirstOrDefaultAsync(x => x.Id == id);
        var dst = await Db.Tickets.FirstOrDefaultAsync(x => x.Id == req.TargetId);
        if (src is null || dst is null) return NotFound();
        if (src.MergedIntoId is not null) return BadRequest(new { message = "Bu ticket zaten birleştirilmiş." });
        if (dst.MergedIntoId is not null || dst.Status is TicketStatus.Closed)
            return BadRequest(new { message = "Hedef ticket kapalı ya da başka bir ticket ile birleştirilmiş." });

        var me = await Db.Users.Where(u => u.Id == Me).Select(u => u.FullName).FirstAsync();
        foreach (var m in await Db.TicketMessages.Where(m => m.TicketId == src.Id).ToListAsync()) m.TicketId = dst.Id;
        foreach (var a in await Db.Attachments.Where(a => a.TicketId == src.Id).ToListAsync()) a.TicketId = dst.Id;

        // Kaynağın açıklaması ana ticket'ta da görünsün (bilgi kaybolmasın)
        Db.TicketMessages.Add(new TicketMessage
        {
            TenantId = dst.TenantId, TicketId = dst.Id, AuthorId = src.ReporterId,
            Body = $"🔗 Birleştirilen ticket \"{src.Title}\":\n{src.Description}",
        });
        Db.TicketMessages.Add(new TicketMessage
        {
            TenantId = dst.TenantId, TicketId = dst.Id, AuthorId = TicketIntake.System, Internal = true,
            Body = $"🔗 {me}, \"{src.Title}\" ticket'ını bununla birleştirdi.",
        });
        var watchers = dst.Watchers.ToHashSet();
        foreach (var w in src.Watchers.Append(src.ReporterId))
            if (w != dst.ReporterId && w != dst.AssigneeId) watchers.Add(w);
        dst.Watchers = watchers.ToArray();

        src.MergedIntoId = dst.Id;
        src.Status = TicketStatus.Closed;
        src.ResolvedAt ??= DateTime.UtcNow;
        src.WaitingSince = null;
        src.ResolutionNote = $"\"{dst.Title}\" ile birleştirildi.";
        if (src.ReporterId != dst.ReporterId)
            Events.Notify(Db, src.TenantId, src.ReporterId, Me, "Talebiniz birleştirildi",
                $"\"{src.Title}\" aynı sorun için açılmış \"{dst.Title}\" ile birleştirildi; gelişmeleri oradan takip edebilirsiniz.", $"/tickets?open={dst.Id}");
        await Db.SaveChangesAsync();
        return Ok(ToDto(dst, await UserNamesAsync()));
    }

    // Takipçi ekle/çıkar: destek ekibi başkasını, herkes kendini ekleyebilir
    [HttpPost("{id:guid}/watchers")]
    public async Task<IActionResult> Watch(Guid id, WatchRequest req)
    {
        var t = await Db.Tickets.FirstOrDefaultAsync(x => x.Id == id);
        if (t is null || !(t.ReporterId == Me || t.AssigneeId == Me || t.Watchers.Contains(Me) || IsSupport)) return NotFound();
        if (req.UserId != Me && !IsSupport) return Forbidden("Başkasını sadece destek ekibi ekleyebilir.");
        if (!await Db.Users.AnyAsync(u => u.Id == req.UserId && u.IsActive)) return BadRequest(new { message = "Kullanıcı bulunamadı." });
        var set = t.Watchers.ToHashSet();
        if (req.Watch) set.Add(req.UserId); else set.Remove(req.UserId);
        t.Watchers = set.ToArray();
        await Db.SaveChangesAsync();
        return Ok(ToDto(t, await UserNamesAsync()));
    }

    // Memnuniyet anketi: sadece ticket'ı açan kişi, çözüldükten sonra (değiştirebilir)
    [HttpPost("{id:guid}/csat")]
    public async Task<IActionResult> Csat(Guid id, CsatRequest req)
    {
        var t = await Db.Tickets.FirstOrDefaultAsync(x => x.Id == id);
        if (t is null) return NotFound();
        if (t.ReporterId != Me) return Forbidden("Sadece ticket'ı açan kişi değerlendirebilir.");
        if (t.Status is not (TicketStatus.Resolved or TicketStatus.Closed)) return BadRequest(new { message = "Ticket henüz çözülmedi." });
        if (req.Rating is < 1 or > 5) return BadRequest(new { message = "Puan 1 ile 5 arasında olmalı." });
        t.CsatRating = req.Rating;
        t.CsatComment = string.IsNullOrWhiteSpace(req.Comment) ? null : TextUtil.Snip(req.Comment.Trim(), 1000);
        t.CsatAt = DateTime.UtcNow;
        if (req.Rating <= 2 && t.AssigneeId is not null)
        {
            // Düşük puan: yöneticiye haber ver, hızlıca dönülebilsin
            var managers = await Db.Users.Where(u => u.Role == Roles.Manager || u.Role == Roles.Admin).Select(u => u.Id).ToListAsync();
            foreach (var m in managers)
                Events.Notify(Db, t.TenantId, m, Me, $"Düşük memnuniyet puanı ({req.Rating}/5)", $"\"{t.Title}\": {t.CsatComment ?? "yorum yok"}", "/performance");
        }
        await Db.SaveChangesAsync();
        return Ok(ToDto(t, await UserNamesAsync()));
    }

    private async Task<Dictionary<Guid, string>> ItemKeysAsync(List<Ticket> list)
    {
        var ids = list.Where(t => t.WorkItemId != null).Select(t => t.WorkItemId!.Value).ToList();
        return ids.Count == 0 ? new() : await Db.WorkItems.Where(w => ids.Contains(w.Id)).ToDictionaryAsync(w => w.Id, w => w.Key);
    }

    // Ticket'ı proje görevine çevir: destek talebi geliştirme işine dönüşür, ikisi birbirine bağlı kalır.
    [HttpPost("{id:guid}/convert")]
    public async Task<IActionResult> Convert(Guid id, ConvertTicketRequest req)
    {
        var t = await Db.Tickets.FirstOrDefaultAsync(x => x.Id == id);
        if (t is null) return NotFound();
        if (t.WorkItemId is not null) return Conflict(new { message = "Bu ticket zaten bir göreve çevrilmiş." });

        var p = await Db.Projects.FirstOrDefaultAsync(x => x.Key == req.ProjectKey.ToUpper());
        if (p is null) return NotFound(new { message = "Proje bulunamadı." });
        var me = await MembershipAsync(p.Id);
        if (me is null || me.Role != ProjectRoles.Manager)
            return Forbidden("Ticket'ı göreve çevirmek için o projenin yöneticisi olmalısınız.");
        var type = req.Type ?? "Task";
        if (!WorkItemTypes.All.Contains(type) || type == "Epic") return BadRequest(new { message = "Geçersiz tür." });
        if (req.AssigneeId is Guid a && !await Db.ProjectMembers.AnyAsync(m => m.ProjectId == p.Id && m.UserId == a))
            return BadRequest(new { message = "Atanan kişi proje üyesi değil." });

        var maxRank = await Db.WorkItems.Where(w => w.ProjectId == p.Id).Select(w => (int?)w.Rank).MaxAsync() ?? 0;
        var item = new WorkItem
        {
            TenantId = p.TenantId, ProjectId = p.Id, Key = $"{p.Key}-{p.NextItemNumber}", Type = type,
            Title = t.Title,
            Description = $"{t.Description}\n\n— Ticket'tan oluşturuldu (kategori: {t.Category})".Trim(),
            Priority = req.Priority ?? t.Priority, AssigneeId = req.AssigneeId, ReporterId = Me,
            Labels = new[] { "ticket" }, Rank = maxRank + 1,
        };
        p.NextItemNumber++;
        Db.WorkItems.Add(item);
        Events.Log(Db, Me, item, "created");

        // Ticket'ın ekleri göreve de görünsün
        var attachments = await Db.Attachments.Where(x => x.TicketId == t.Id).ToListAsync();
        foreach (var at in attachments) at.WorkItemId = item.Id;

        t.WorkItemId = item.Id;
        if (t.Status is TicketStatus.Open or TicketStatus.Assigned) t.Status = TicketStatus.InProgress;

        var link = Events.ItemLink(p.Key, item.Key);
        Events.Notify(Db, t.TenantId, t.ReporterId, Me, "Ticket'ınız geliştirme ekibine aktarıldı",
            $"{t.Title} → {item.Key}", link);
        if (item.AssigneeId is Guid to)
            Events.Notify(Db, t.TenantId, to, Me, $"{item.Key} size atandı", item.Title, link);

        await Db.SaveChangesAsync();
        return Ok(new { workItemKey = item.Key, projectKey = p.Key });
    }

    // Çözülen ticket'tan bilgi bankası makalesi taslağı: aynı sorunu yaşayan bir sonraki kişi
    // ticket açmadan çözüme ulaşır, RAG asistanı da yayınlandıktan sonra bu bilgiyi kullanır.
    [HttpPost("{id:guid}/to-article")]
    public async Task<IActionResult> ToArticle(Guid id)
    {
        if (!IsSupport) return Forbidden("Makale oluşturmak için destek ekibinde olmalısınız.");
        var t = await Db.Tickets.FirstOrDefaultAsync(x => x.Id == id);
        if (t is null) return NotFound();
        if (t.Status is not (TicketStatus.Resolved or TicketStatus.Closed))
            return BadRequest(new { message = "Sadece çözülmüş ticket'lardan makale oluşturulabilir." });
        if (string.IsNullOrWhiteSpace(t.ResolutionNote))
            return BadRequest(new { message = "Önce ticket'a bir çözüm notu yazın." });
        var existing = await Db.Articles.FirstOrDefaultAsync(a => a.SourceTicketId == t.Id);
        if (existing is not null) return Ok(new { existing.Id, existing.Title, existing.Published, alreadyExists = true });

        var a = new Article
        {
            TenantId = t.TenantId, Title = t.Title, Category = t.Category, Published = false, SourceTicketId = t.Id, CreatedBy = Me,
            Body = $"Sorun: {t.Description}\n\nÇözüm: {t.ResolutionNote}".Trim(),
        };
        Db.Articles.Add(a);
        await Db.SaveChangesAsync();
        return Ok(new { a.Id, a.Title, a.Published, alreadyExists = false });
    }
}
