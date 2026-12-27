using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Platform.Domain;
using Platform.Infrastructure;

namespace Platform.Api.Controllers;

// Asistan sohbet geçmişi (yalnızca kişinin kendisi) ve cevap kalitesi özeti (yönetici). Soru sorma ucu KbController'dadır.
[Route("api/assistant")]
public class AssistantController : ApiControllerBase
{
    public AssistantController(AppDbContext db) : base(db) { }

    [HttpGet("conversations")]
    public async Task<IActionResult> Conversations(CancellationToken ct, int take = 30)
    {
        var rows = await Db.AssistantQueries.Where(q => q.UserId == Me && q.ConversationId != null)
            .OrderByDescending(q => q.CreatedAt).Take(1000).Select(q => new { q.ConversationId, q.Question, q.CreatedAt }).ToListAsync(ct);
        return Ok(rows.GroupBy(r => r.ConversationId!.Value).Take(Math.Clamp(take, 1, 100)).Select(g => new
        {
            id = g.Key, title = TextUtil.Snip(g.Last().Question, 80), questionCount = g.Count(), startedAt = g.Last().CreatedAt, lastAt = g.First().CreatedAt,
        }));
    }

    [HttpGet("conversations/{id:guid}")]
    public async Task<IActionResult> Conversation(Guid id, CancellationToken ct)
    {
        var rows = await Db.AssistantQueries.Where(q => q.UserId == Me && q.ConversationId == id).OrderBy(q => q.CreatedAt).Take(200).ToListAsync(ct);
        if (rows.Count == 0) return NotFound();
        return Ok(new
        {
            id,
            messages = rows.Select(q => new
            {
                queryId = q.Id, q.Question, q.Answer, q.Answered, outcome = q.Outcome, q.CreatedAt,
                sources = q.Sources is null ? (JsonElement?)null : JsonSerializer.Deserialize<JsonElement>(q.Sources),
            }),
        });
    }

    [HttpDelete("conversations/{id:guid}")]
    public async Task<IActionResult> DeleteConversation(Guid id, CancellationToken ct)
    {
        var rows = await Db.AssistantQueries.Where(q => q.UserId == Me && q.ConversationId == id).ToListAsync(ct);
        if (rows.Count == 0) return NotFound();
        Db.AssistantQueries.RemoveRange(rows);
        await Db.SaveChangesAsync(ct);
        return NoContent();
    }

    // Kişi adı ve soru metni içermez; konu bazlı eksikler bilgi boşluğu radarındadır
    [HttpGet("quality")]
    public async Task<IActionResult> Quality(CancellationToken ct, int days = 30)
    {
        if (!IsManagerOrAdmin) return Forbidden("Asistan kalite özeti yöneticiler içindir.");
        days = Math.Clamp(days, 1, 365);
        var since = DateTime.UtcNow.AddDays(-days);
        var rows = await Db.AssistantQueries.Where(q => q.CreatedAt >= since && q.Outcome != null)
            .Select(q => new { q.Outcome, q.LatencyMs }).ToListAsync(ct);
        var ms = rows.Where(r => r.LatencyMs != null).Select(r => r.LatencyMs!.Value).ToList();
        var votes = await Db.KbFeedbacks.Where(f => f.Source == "assistant" && f.CreatedAt >= since)
            .GroupBy(f => f.Solved).Select(g => new { g.Key, N = g.Count() }).ToListAsync(ct);
        return Ok(new
        {
            days, total = rows.Count,
            outcomes = AssistantAnswer.Outcomes.Select(o => new { outcome = o, count = rows.Count(r => r.Outcome == o) }),
            latency = new { averageMs = ms.Count == 0 ? (double?)null : Math.Round(ms.Average()), p95Ms = AssistantAnswer.Percentile(ms, 0.95) },
            feedback = new { solved = votes.Where(v => v.Key).Sum(v => v.N), notSolved = votes.Where(v => !v.Key).Sum(v => v.N) },
        });
    }
}
