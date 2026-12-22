using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Platform.Domain;
using Platform.Infrastructure;

namespace Platform.Api;

// Prometheus ölçümleri (paketsiz, metin biçimi 0.0.4): GET /metrics
//  - HTTP: istek sayısı ve süre dağılımı (uç şablonu + yöntem + sonuç sınıfı; kimlikler etikete girmez)
//  - Dış çağrılar: RAG, Ollama, e-posta sunucusu süreleri ve hataları
//  - İş ölçümleri: durumlara göre talepler, SLA'sı aşılan açık talepler, onay bekleyenler, açık oturumlar
//  - Süreç: bellek, GC, iş parçacığı havuzu, çalışma süresi
// Güvenlik: nginx /metrics'i dışarı açmaz; API kapısı yalnızca bu makineye bağlı. Proxy üzerinden gelen istek
// (X-Forwarded-For) reddedilir; Metrics:Token verilirse "Authorization: Bearer <token>" de istenir.
public static class Metrics
{
    // Saniye cinsinden kova sınırları (Prometheus varsayılanlarına yakın, API için 25 ms–10 sn)
    public static readonly double[] Buckets = { 0.005, 0.01, 0.025, 0.05, 0.1, 0.25, 0.5, 1, 2.5, 5, 10 };

    public sealed class Histogram
    {
        public readonly long[] Counts = new long[Buckets.Length + 1];
        public long Count;
        public double Sum;
        private readonly object _lock = new();

        public void Observe(double seconds)
        {
            lock (_lock)
            {
                var i = 0;
                while (i < Buckets.Length && seconds > Buckets[i]) i++;
                Counts[i]++;
                Count++;
                Sum += seconds;
            }
        }

        public (long[] cumulative, long count, double sum) Snapshot()
        {
            lock (_lock)
            {
                var cum = new long[Counts.Length];
                long run = 0;
                for (var i = 0; i < Counts.Length; i++) { run += Counts[i]; cum[i] = run; }
                return (cum, Count, Sum);
            }
        }
    }

    private static readonly ConcurrentDictionary<(string Method, string Route, string Status), long> Requests = new();
    private static readonly ConcurrentDictionary<string, Histogram> Durations = new();
    private static readonly ConcurrentDictionary<(string Target, string Outcome), long> Outbound = new();
    private static readonly ConcurrentDictionary<string, Histogram> OutboundDurations = new();
    private static long _inFlight;
    private static readonly DateTime Started = DateTime.UtcNow;

    public static void RecordRequest(string method, string route, int status, double seconds)
    {
        var cls = status switch { >= 500 => "5xx", >= 400 => status is 401 or 403 or 404 or 429 ? status.ToString(CultureInfo.InvariantCulture) : "4xx", >= 300 => "3xx", _ => "2xx" };
        Requests.AddOrUpdate((method, route, cls), 1, (_, v) => v + 1);
        Durations.GetOrAdd(route, _ => new Histogram()).Observe(seconds);
    }

    public static void RecordOutbound(string target, bool ok, double seconds)
    {
        Outbound.AddOrUpdate((target, ok ? "ok" : "hata"), 1, (_, v) => v + 1);
        OutboundDurations.GetOrAdd(target, _ => new Histogram()).Observe(seconds);
    }

    // Uç şablonu: /api/tickets/{id:guid} → /api/tickets/{id}. Şablonsuz istekler (statik, 404) tek etikette toplanır.
    public static string RouteOf(HttpContext ctx)
    {
        if (ctx.GetEndpoint() is RouteEndpoint re && re.RoutePattern.RawText is { } raw)
        {
            var sb = new StringBuilder("/");
            foreach (var seg in raw.TrimStart('/').Split('/'))
            {
                if (sb.Length > 1) sb.Append('/');
                sb.Append(seg.StartsWith('{') ? "{" + seg.Trim('{', '}').Split(':', '=', '?')[0] + "}" : seg);
            }
            return sb.ToString();
        }
        var p = ctx.Request.Path.Value ?? "";
        return p.StartsWith("/hubs") ? "/hubs" : p.StartsWith("/health") ? p : "diğer";
    }

    public static IApplicationBuilder UseRequestMetrics(this IApplicationBuilder app) => app.Use(async (ctx, next) =>
    {
        if (ctx.Request.Path.StartsWithSegments("/metrics")) { await next(); return; }
        var sw = Stopwatch.StartNew();
        Interlocked.Increment(ref _inFlight);
        try { await next(); }
        finally
        {
            Interlocked.Decrement(ref _inFlight);
            RecordRequest(ctx.Request.Method, RouteOf(ctx), ctx.Response.StatusCode, sw.Elapsed.TotalSeconds);
        }
    });

    // ---- İş ölçümleri: veritabanından, en fazla 15 sn'de bir (her Prometheus okumasında sorgu atılmasın)
    private record Business(Dictionary<string, long> ByStatus, long SlaBreachedOpen, long PendingApprovals, long ActiveSessions,
        long CreatedLastHour, long Tenants, long AuditRows);
    private static Business? _cache;
    private static DateTime _cacheAt;
    private static readonly SemaphoreSlim Gate = new(1, 1);

    private static async Task<Business?> BusinessAsync(IServiceProvider sp, CancellationToken ct)
    {
        if (_cache is not null && DateTime.UtcNow - _cacheAt < TimeSpan.FromSeconds(15)) return _cache;
        await Gate.WaitAsync(ct);
        try
        {
            if (_cache is not null && DateTime.UtcNow - _cacheAt < TimeSpan.FromSeconds(15)) return _cache;
            using var scope = sp.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var now = DateTime.UtcNow;
            var open = new[] { TicketStatus.Open, TicketStatus.Assigned, TicketStatus.InProgress };
            var byStatus = await db.Tickets.IgnoreQueryFilters().GroupBy(t => t.Status)
                .Select(g => new { g.Key, N = (long)g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N, ct);
            _cache = new Business(
                byStatus,
                await db.Tickets.IgnoreQueryFilters().LongCountAsync(t => open.Contains(t.Status) && t.ResolutionDueAt != null && t.ResolutionDueAt < now, ct),
                await db.TicketApprovals.IgnoreQueryFilters().LongCountAsync(a => a.Status == ApprovalState.Pending, ct),
                await db.UserSessions.IgnoreQueryFilters().LongCountAsync(s => s.RevokedAt == null && s.ExpiresAt > now, ct),
                await db.Tickets.IgnoreQueryFilters().LongCountAsync(t => t.CreatedAt >= now.AddHours(-1), ct),
                await db.Tenants.LongCountAsync(ct),
                await db.AuditLogs.IgnoreQueryFilters().LongCountAsync(ct));
            _cacheAt = DateTime.UtcNow;
            return _cache;
        }
        catch (Exception) when (!ct.IsCancellationRequested) { return _cache; }   // veritabanı kapalıysa son bilinen
        finally { Gate.Release(); }
    }

    public static async Task<string> RenderAsync(IServiceProvider sp, CancellationToken ct)
    {
        var sb = new StringBuilder(16 * 1024);
        var inv = CultureInfo.InvariantCulture;

        Head(sb, "esenn_http_requests_total", "counter", "API'ye gelen istekler (uç şablonu, yöntem, sonuç sınıfı)");
        foreach (var ((m, r, s), v) in Requests.OrderBy(x => x.Key.Route))
            sb.Append(inv, $"esenn_http_requests_total{{method=\"{m}\",route=\"{Esc(r)}\",status=\"{s}\"}} {v}\n");

        Head(sb, "esenn_http_request_duration_seconds", "histogram", "API yanıt süresi");
        foreach (var (r, h) in Durations.OrderBy(x => x.Key)) Hist(sb, "esenn_http_request_duration_seconds", $"route=\"{Esc(r)}\"", h);

        Head(sb, "esenn_http_requests_in_flight", "gauge", "Şu an işlenen istek sayısı");
        sb.Append(inv, $"esenn_http_requests_in_flight {Interlocked.Read(ref _inFlight)}\n");

        Head(sb, "esenn_outbound_requests_total", "counter", "İç servis çağrıları (rag, ollama, posta)");
        foreach (var ((t, o), v) in Outbound.OrderBy(x => x.Key.Target))
            sb.Append(inv, $"esenn_outbound_requests_total{{target=\"{t}\",outcome=\"{o}\"}} {v}\n");
        Head(sb, "esenn_outbound_request_duration_seconds", "histogram", "İç servis çağrı süresi");
        foreach (var (t, h) in OutboundDurations.OrderBy(x => x.Key)) Hist(sb, "esenn_outbound_request_duration_seconds", $"target=\"{t}\"", h);

        if (await BusinessAsync(sp, ct) is { } b)
        {
            Head(sb, "esenn_tickets", "gauge", "Durumlarına göre talepler (tüm firmalar)");
            foreach (var (s, n) in b.ByStatus.OrderBy(x => x.Key)) sb.Append(inv, $"esenn_tickets{{status=\"{Esc(s)}\"}} {n}\n");
            Gauge(sb, "esenn_tickets_sla_breached_open", "Çözüm süresi aşılmış açık talepler", b.SlaBreachedOpen);
            Gauge(sb, "esenn_tickets_created_last_hour", "Son bir saatte açılan talepler", b.CreatedLastHour);
            Gauge(sb, "esenn_approvals_pending", "Onay bekleyen adımlar", b.PendingApprovals);
            Gauge(sb, "esenn_sessions_active", "Açık oturumlar", b.ActiveSessions);
            Gauge(sb, "esenn_tenants", "Firma sayısı", b.Tenants);
            Gauge(sb, "esenn_audit_log_rows", "Denetim kaydı satırları", b.AuditRows);
        }

        var p = Process.GetCurrentProcess();
        Gauge(sb, "process_resident_memory_bytes", "Fiziksel bellek", p.WorkingSet64);
        Head(sb, "process_cpu_seconds_total", "counter", "Toplam işlemci süresi");
        sb.Append(inv, $"process_cpu_seconds_total {p.TotalProcessorTime.TotalSeconds:0.###}\n");
        Gauge(sb, "dotnet_gc_heap_bytes", "Yönetilen bellek (GC)", GC.GetTotalMemory(false));
        Head(sb, "dotnet_gc_collections_total", "counter", "GC sayısı");
        for (var g = 0; g <= GC.MaxGeneration; g++) sb.Append(inv, $"dotnet_gc_collections_total{{generation=\"{g}\"}} {GC.CollectionCount(g)}\n");
        Gauge(sb, "dotnet_threadpool_threads", "İş parçacığı havuzu", ThreadPool.ThreadCount);
        Gauge(sb, "dotnet_threadpool_queue_length", "Bekleyen iş", ThreadPool.PendingWorkItemCount);
        Gauge(sb, "esenn_uptime_seconds", "API çalışma süresi", (long)(DateTime.UtcNow - Started).TotalSeconds);
        Head(sb, "esenn_build_info", "gauge", "Sürüm bilgisi");
        sb.Append(inv, $"esenn_build_info{{version=\"{Esc(typeof(Metrics).Assembly.GetName().Version?.ToString() ?? "?")}\",runtime=\"{Esc(Environment.Version.ToString())}\"}} 1\n");
        return sb.ToString();
    }

    private static void Head(StringBuilder sb, string name, string type, string help) =>
        sb.Append("# HELP ").Append(name).Append(' ').Append(help).Append("\n# TYPE ").Append(name).Append(' ').Append(type).Append('\n');

    private static void Gauge(StringBuilder sb, string name, string help, long v)
    {
        Head(sb, name, "gauge", help);
        sb.Append(name).Append(' ').Append(v.ToString(CultureInfo.InvariantCulture)).Append('\n');
    }

    private static void Hist(StringBuilder sb, string name, string labels, Histogram h)
    {
        var (cum, count, sum) = h.Snapshot();
        var inv = CultureInfo.InvariantCulture;
        for (var i = 0; i < Buckets.Length; i++)
            sb.Append(inv, $"{name}_bucket{{{labels},le=\"{Buckets[i].ToString(inv)}\"}} {cum[i]}\n");
        sb.Append(inv, $"{name}_bucket{{{labels},le=\"+Inf\"}} {cum[^1]}\n");
        sb.Append(inv, $"{name}_sum{{{labels}}} {sum.ToString("0.######", inv)}\n");
        sb.Append(inv, $"{name}_count{{{labels}}} {count}\n");
    }

    public static string Esc(string s) => s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", " ");

    public static IEndpointRouteBuilder MapMetrics(this IEndpointRouteBuilder app)
    {
        app.MapGet("/metrics", async (HttpContext ctx, IConfiguration cfg, CancellationToken ct) =>
        {
            // nginx üzerinden gelmiş: ForwardedHeaders ara katmanı başlığı işleyince X-Original-For'a taşır
            if (ctx.Request.Headers.ContainsKey("X-Forwarded-For") || ctx.Request.Headers.ContainsKey("X-Original-For")) return Results.NotFound();
            var token = cfg["Metrics:Token"];
            if (!string.IsNullOrEmpty(token) && ctx.Request.Headers.Authorization.ToString() != $"Bearer {token}") return Results.Unauthorized();
            return Results.Text(await RenderAsync(ctx.RequestServices, ct), "text/plain; version=0.0.4; charset=utf-8");
        }).AllowAnonymous().ExcludeFromDescription();
        return app;
    }
}

// HttpClient çağrılarını hedefe göre ölçer (RAG, Ollama, Mailpit/SMTP API)
public sealed class OutboundMetricsHandler : DelegatingHandler
{
    private readonly string? _rag, _ollama, _mail;

    public OutboundMetricsHandler(IConfiguration cfg)
    {
        _rag = Host(cfg["Rag:Url"]); _ollama = Host(cfg["Ollama:Url"]); _mail = Host(cfg["Mail:Inbound:MailpitUrl"]);
    }

    private static string? Host(string? u) => Uri.TryCreate(u, UriKind.Absolute, out var x) ? x.Authority : null;

    public string Target(Uri? u) => u?.Authority is not { } a ? "diğer" : a == _rag ? "rag" : a == _ollama ? "ollama" : a == _mail ? "posta" : "dış";

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        var target = Target(req.RequestUri);
        try
        {
            var res = await base.SendAsync(req, ct);
            Metrics.RecordOutbound(target, (int)res.StatusCode < 500, sw.Elapsed.TotalSeconds);
            return res;
        }
        catch
        {
            Metrics.RecordOutbound(target, false, sw.Elapsed.TotalSeconds);
            throw;
        }
    }
}
