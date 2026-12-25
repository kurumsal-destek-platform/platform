using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Platform.Domain;
using Platform.Infrastructure;

namespace Platform.Api.Controllers;

public record DocumentForm(IFormFile? File, string? Category = null, string? AccessScope = null, bool? Publish = null);

// Belge yaşam döngüsü: yükle → bölümlere ayır → bilgi bankası + asistan indeksi; yeni sürüm yükle; sil.
// Okuma destek ekibine, değişiklik yöneticiye açıktır. (Önizlemeli, bölüm seçmeli eski akış KbImportController'da durur.)
[Route("api/kb/documents")]
public class KbDocumentsController : ApiControllerBase
{
    private readonly DocumentReader _reader;
    private readonly RagClient _rag;
    public KbDocumentsController(AppDbContext db, DocumentReader reader, RagClient rag) : base(db) { _reader = reader; _rag = rag; }

    private static object Dto(KbDocument d, Dictionary<Guid, string> names) => new
    {
        d.Id, d.FileName, d.Size, d.Pages, d.SectionCount, d.Status, d.Error, d.Category, d.AccessScope, d.Published, d.Version,
        d.CreatedAt, updatedAt = d.UpdatedAt ?? d.CreatedAt, createdBy = d.CreatedBy is Guid u ? names.GetValueOrDefault(u) : null,
    };

    [HttpGet]
    public async Task<IActionResult> List([FromQuery] string? status, CancellationToken ct)
    {
        if (!IsSupport) return Forbidden("Belge listesi destek ekibi içindir.");
        var q = Db.KbDocuments.AsQueryable();
        if (!string.IsNullOrWhiteSpace(status)) q = q.Where(d => d.Status == status);
        var names = await UserNamesAsync();
        return Ok((await q.OrderByDescending(d => d.UpdatedAt ?? d.CreatedAt).Take(500).ToListAsync(ct)).Select(d => Dto(d, names)));
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(Guid id, CancellationToken ct)
    {
        if (!IsSupport) return Forbidden("Belge ayrıntısı destek ekibi içindir.");
        var d = await Db.KbDocuments.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (d is null) return NotFound();
        var parts = await Db.Articles.Where(a => a.DocumentId == id).OrderBy(a => a.PageNumber).ThenBy(a => a.CreatedAt)
            .Select(a => new { articleId = a.Id, a.Title, section = a.SectionTitle, page = a.PageNumber, a.Published, a.Version, characters = a.Body.Length }).ToListAsync(ct);
        return Ok(new { document = Dto(d, await UserNamesAsync()), sections = parts });
    }

    [HttpPost]
    [RequestSizeLimit(DocumentRules.MaxBytes + 1024 * 1024)]
    [Consumes("multipart/form-data")]
    public async Task<IActionResult> Upload([FromForm] DocumentForm form, CancellationToken ct)
    {
        if (!IsManagerOrAdmin) return Forbidden("Belge yüklemek için yönetici olmalısınız.");
        if (Check(form) is IActionResult bad) return bad;
        var (data, name, hash) = await ReadFormAsync(form.File!, ct);
        if (await DuplicateAsync(hash, null, ct) is IActionResult dup) return dup;

        var r = await _reader.ReadAsync(data, name, ct);
        if (r.Status == 503) return StatusCode(503, new { message = r.Error, code = "reader_unavailable" });
        var doc = new KbDocument
        {
            TenantId = Db.CurrentTenantId!.Value, FileName = Clean(name), ContentHash = hash, Size = data.Length, CreatedBy = Me,
            Category = ArticleRules.CleanCategory(form.Category), AccessScope = form.AccessScope ?? AccessScopes.Everyone, Published = form.Publish ?? true,
        };
        Db.KbDocuments.Add(doc);
        if (r.Document is null)
        {
            // Okunamayan dosya da listede görünür: yükleyen kişi neyin neden eklenmediğini sonradan da bulabilsin
            doc.Status = KbDocumentStatus.Failed; doc.Error = r.Error; doc.Published = false;
            await Db.SaveChangesAsync(ct);
            return UnprocessableEntity(new { message = r.Error, code = "document_unreadable", documentId = doc.Id });
        }

        var sections = DocumentReader.Sections(r.Document.Value);
        var known = (await Db.Articles.Select(a => a.Body).ToListAsync(ct)).Select(DocumentRules.Normalize).ToHashSet();
        var titles = await TitlesAsync(ct);
        int skipped = 0;
        foreach (var s in sections)
        {
            // Aynı metin zaten bilgi bankasındaysa ikinci kez eklenmez: arama sonuçlarını kopyalar doldurmasın
            if (!known.Add(DocumentRules.Normalize(Clean(s.Body)))) { skipped++; continue; }
            Db.Articles.Add(NewArticle(doc, s, titles));
            doc.SectionCount++;
        }
        doc.Pages = r.Document.Value.TryGetProperty("pages", out var p) ? p.TryGetIntOrNull() : null;
        if (await SaveAsync(ct) is IActionResult conflict) return conflict;
        _rag.ReindexInBackground(doc.TenantId);
        return Ok(new { document = Dto(doc, await UserNamesAsync()), added = doc.SectionCount, skippedDuplicates = skipped, truncated = Truncated(r) });
    }

    // Belgenin yeni sürümü. Değişmeyen bölümler aynen kalır; değişenlerin eski hâli makale geçmişinde durur.
    [HttpPut("{id:guid}")]
    [RequestSizeLimit(DocumentRules.MaxBytes + 1024 * 1024)]
    [Consumes("multipart/form-data")]
    public async Task<IActionResult> Replace(Guid id, [FromForm] DocumentForm form, CancellationToken ct)
    {
        if (!IsManagerOrAdmin) return Forbidden("Belge güncellemek için yönetici olmalısınız.");
        if (Check(form) is IActionResult bad) return bad;
        var doc = await Db.KbDocuments.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (doc is null) return NotFound();
        var (data, name, hash) = await ReadFormAsync(form.File!, ct);
        if (await DuplicateAsync(hash, id, ct) is IActionResult dup) return dup;
        var r = await _reader.ReadAsync(data, name, ct);
        // Yeni dosya okunamazsa eski sürüm yayında kalır
        if (r.Document is null) return StatusCode(r.Status, new { message = r.Error, code = r.Status == 503 ? "reader_unavailable" : "document_unreadable" });

        doc.Category = form.Category is null ? doc.Category : ArticleRules.CleanCategory(form.Category);
        doc.AccessScope = form.AccessScope ?? doc.AccessScope;
        doc.Published = form.Publish ?? (doc.Status == KbDocumentStatus.Failed || doc.Published);
        doc.FileName = Clean(name); doc.ContentHash = hash; doc.Size = data.Length; doc.Status = KbDocumentStatus.Ready; doc.Error = null;
        doc.Pages = r.Document.Value.TryGetProperty("pages", out var p) ? p.TryGetIntOrNull() : null;
        doc.Version++; doc.UpdatedAt = DateTime.UtcNow;

        var old = await Db.Articles.Where(a => a.DocumentId == id).ToListAsync(ct);
        var sections = DocumentReader.Sections(r.Document.Value).Select(s => s with { Body = Clean(s.Body) }).ToList();
        var diff = DocumentRules.Diff(old, sections);
        var titles = await TitlesAsync(ct);
        foreach (var (a, s) in diff.Updated)
        {
            Db.ArticleRevisions.Add(KbController.RevisionOf(a));
            a.Body = s.Body; a.PageNumber = s.Page; a.Version++; a.UpdatedAt = DateTime.UtcNow; a.UpdatedBy = Me;
        }
        foreach (var a in diff.Updated.Select(x => x.Old).Concat(diff.Unchanged))
        {
            a.DocumentName = doc.FileName; a.Category = doc.Category; a.AccessScope = doc.AccessScope; a.Published = doc.Published;
        }
        foreach (var s in diff.Added) Db.Articles.Add(NewArticle(doc, s, titles));
        foreach (var a in diff.Removed) ArchiveArticle(a);
        doc.SectionCount = sections.Count;
        if (await SaveAsync(ct) is IActionResult conflict) return conflict;
        _rag.ReindexInBackground(doc.TenantId);
        return Ok(new
        {
            document = Dto(doc, await UserNamesAsync()), added = diff.Added.Count, updated = diff.Updated.Count,
            unchanged = diff.Unchanged.Count, removed = diff.Removed.Count, truncated = Truncated(r),
        });
    }

    // Belge kaydı silinir; bölümleri arşive gider (yanlışlıkla silinirse geri alınabilir) ve asistan artık kullanmaz
    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        if (!IsManagerOrAdmin) return Forbidden("Belge silmek için yönetici olmalısınız.");
        var doc = await Db.KbDocuments.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (doc is null) return NotFound();
        foreach (var a in await Db.Articles.Where(a => a.DocumentId == id).ToListAsync(ct)) ArchiveArticle(a);
        Db.KbDocuments.Remove(doc);
        await Db.SaveChangesAsync(ct);
        _rag.ReindexInBackground(doc.TenantId);
        return NoContent();
    }

    // ---------------- Yardımcılar ----------------
    private IActionResult? Check(DocumentForm form)
    {
        if (form.File is null) return BadRequest(new { message = "Dosya seçilmedi." });
        if (DocumentRules.Validate(form.File.FileName, form.File.Length) is string err) return BadRequest(new { message = err });
        if (form.AccessScope is not null && !AccessScopes.All.Contains(form.AccessScope)) return BadRequest(new { message = "Erişim kapsamı 'everyone' ya da 'support' olmalı." });
        return ArticleRules.CleanCategory(form.Category).Length > ArticleRules.CategoryMax ? BadRequest(new { message = $"Kategori adı en fazla {ArticleRules.CategoryMax} karakter olabilir." }) : null;
    }

    private static async Task<(byte[] Data, string Name, string Hash)> ReadFormAsync(IFormFile file, CancellationToken ct)
    {
        using var ms = new MemoryStream((int)file.Length);
        await file.CopyToAsync(ms, ct);
        var data = ms.ToArray();
        return (data, DocumentRules.SafeName(file.FileName), DocumentRules.Hash(data));
    }

    private async Task<IActionResult?> DuplicateAsync(string hash, Guid? self, CancellationToken ct)
    {
        var d = await Db.KbDocuments.FirstOrDefaultAsync(x => x.ContentHash == hash && x.Status == KbDocumentStatus.Ready, ct);
        if (d is null) return null;
        return Conflict(new { message = d.Id == self ? "Dosya mevcut sürümle aynı; değişiklik yok." : $"Bu dosya zaten yüklü: {d.FileName}", code = "duplicate_document", documentId = d.Id });
    }

    private async Task<IActionResult?> SaveAsync(CancellationToken ct)
    {
        try { await Db.SaveChangesAsync(ct); return null; }
        catch (DbUpdateException e) when (e.InnerException is Npgsql.PostgresException { SqlState: "23505" })
        {
            return Conflict(new { message = "Bu dosya aynı anda başka biri tarafından yüklendi.", code = "duplicate_document" });
        }
    }

    private async Task<HashSet<string>> TitlesAsync(CancellationToken ct) =>
        (await Db.Articles.Select(a => a.Title).ToListAsync(ct)).ToHashSet(StringComparer.OrdinalIgnoreCase);

    private Article NewArticle(KbDocument doc, DocumentRules.Section s, HashSet<string> titles)
    {
        var title = TextUtil.Snip(Clean(s.Title.Trim()), 150);
        for (var n = 1; !titles.Add(title); n++)
            title = $"{TextUtil.Snip(Clean(s.Title.Trim()), 120)} ({TextUtil.Snip(Path.GetFileNameWithoutExtension(doc.FileName), 40)}{(n > 1 ? $" {n}" : "")})";
        return new Article
        {
            TenantId = doc.TenantId, Title = title, Body = Clean(s.Body), Category = doc.Category, Published = doc.Published, CreatedBy = Me,
            AccessScope = doc.AccessScope, DocumentId = doc.Id, DocumentName = doc.FileName, SectionTitle = s.Path is null ? null : Clean(s.Path), PageNumber = s.Page,
        };
    }

    private void ArchiveArticle(Article a) { a.Archived = true; a.ArchivedAt = DateTime.UtcNow; a.ArchivedBy = Me; a.Published = false; }

    // Bölüm sınırı aşıldıysa kaç bölümün alınmadığı
    private static int Truncated(DocumentReader.Result r) => r.Document!.Value.TryGetProperty("truncated", out var t) ? t.TryGetIntOrNull() ?? 0 : 0;
}
