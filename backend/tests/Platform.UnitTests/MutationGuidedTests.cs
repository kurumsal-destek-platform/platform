using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Platform.Api;
using Platform.Api.Controllers;
using Xunit;

namespace Platform.UnitTests;

// Mutasyon testinin (Stryker.NET) bulduğu boşluklar: kod testte çalışıyordu ama yanlış çalıştığında hiçbir test
// kırılmıyordu. Bu testler sınır değerleri ve güvenlik kararlarını tek tek sabitler (docs/MUTASYON-TESTI.md).
public class MutationGuidedTests
{
    private static IConfiguration Cfg(params (string k, string v)[] kv) =>
        new ConfigurationBuilder().AddInMemoryCollection(kv.Select(x => new KeyValuePair<string, string?>(x.k, x.v))).Build();

    // ---- Canlı ortam gizli bilgi kontrolü: sınır tam 24 karakter
    [Theory]
    [InlineData(23, 1)]
    [InlineData(24, 0)]
    [InlineData(40, 0)]
    public void Rag_key_minimum_length_is_exactly_24(int length, int problems)
    {
        var p = SecurityRules.ProductionProblems(Cfg(("Rag:ApiKey", new string('k', length)),
            ("ConnectionStrings:Default", "Host=db;Password=Uz0nVeR4stgele;Database=platform")));
        Assert.Equal(problems, p.Count);
    }

    [Theory]
    [InlineData("Host=db;Password=platform;Database=platform", 1)]
    [InlineData("Host=db;Database=platform;Password=platform", 1)]
    [InlineData("Host=db;Database=platform;Password=PLATFORM", 1)]
    [InlineData("Host=db;Database=platform;Password=platform2", 0)]
    [InlineData("Host=db;Database=platform;Password=xplatform", 0)]
    public void Default_db_password_is_detected_anywhere(string cs, int problems)
    {
        var p = SecurityRules.ProductionProblems(Cfg(("Rag:ApiKey", new string('k', 30)), ("ConnectionStrings:Default", cs)));
        Assert.Equal(problems, p.Count);
    }

    [Fact]
    public void Missing_or_blank_rag_key_is_a_problem()
    {
        Assert.Single(SecurityRules.ProductionProblems(Cfg(("ConnectionStrings:Default", "Password=Uz0nVeR4stgele"))));
        Assert.Single(SecurityRules.ProductionProblems(Cfg(("Rag:ApiKey", "   "), ("ConnectionStrings:Default", "Password=Uz0nVeR4stgele"))));
    }

    [Theory]
    [InlineData("a.htm")] [InlineData("a.xhtml")] [InlineData("a.js")] [InlineData("a.xml")] [InlineData("a.mjs")]
    public void Every_browser_executable_type_is_downloaded(string file) =>
        Assert.Equal("application/octet-stream", SecurityRules.SafeContentType(file));

    [Theory]
    [InlineData("a.txt", "text/plain")] [InlineData("a.csv", "text/csv")] [InlineData("a.jpg", "image/jpeg")]
    public void Harmless_types_keep_their_type(string file, string type) => Assert.Equal(type, SecurityRules.SafeContentType(file));

    // ---- Güvenlik başlıkları ara katmanı
    private static async Task<HttpContext> Run(string path, string query = "", bool https = false)
    {
        var app = new ApplicationBuilder(new ServiceCollection().AddLogging().BuildServiceProvider());
        app.UseSecurityHeaders();
        app.Run(c => { c.Response.StatusCode = 204; return Task.CompletedTask; });
        var ctx = new DefaultHttpContext();
        ctx.Request.Path = path;
        ctx.Request.QueryString = new QueryString(query);
        ctx.Request.IsHttps = https;
        ctx.Response.Body = new MemoryStream();
        await app.Build()(ctx);
        return ctx;
    }

    [Fact]
    public async Task Security_headers_are_set_on_api_responses()
    {
        var h = (await Run("/api/tickets")).Response.Headers;
        Assert.Equal("nosniff", h["X-Content-Type-Options"].ToString());
        Assert.Equal("DENY", h["X-Frame-Options"].ToString());
        Assert.Equal("strict-origin-when-cross-origin", h["Referrer-Policy"].ToString());
        Assert.Equal("same-origin", h["Cross-Origin-Resource-Policy"].ToString());
        Assert.Equal("same-origin", h["Cross-Origin-Opener-Policy"].ToString());
        Assert.Equal("default-src 'none'; frame-ancestors 'none'", h["Content-Security-Policy"].ToString());
        Assert.False(h.ContainsKey("Strict-Transport-Security"));
    }

    [Fact]
    public async Task Hsts_only_over_https_and_swagger_has_no_strict_csp()
    {
        Assert.StartsWith("max-age=31536000", (await Run("/api/x", https: true)).Response.Headers["Strict-Transport-Security"].ToString());
        Assert.False((await Run("/swagger/index.html")).Response.Headers.ContainsKey("Content-Security-Policy"));
    }

    [Fact]
    public async Task Nul_in_query_is_rejected_before_reaching_the_app()
    {
        Assert.Equal(400, (await Run("/api/problems", "?status=open%00")).Response.StatusCode);
        Assert.Equal(204, (await Run("/api/problems", "?status=open%2500")).Response.StatusCode);   // "%2500" = metin "%00", NUL değil
        Assert.Equal(204, (await Run("/api/problems", "?status=open")).Response.StatusCode);
    }

    // ---- Girdi sınırları: tam sınırda kabul, bir fazlasında red
    [Theory]
    [InlineData(200, true)] [InlineData(201, false)]
    public void Title_limit_is_inclusive(int len, bool ok) =>
        Assert.Equal(ok, InputLimitsFilter.Check(new CreateTicketRequest(new string('a', len), null, null, null)) is null);

    [Theory]
    [InlineData(20000, true)] [InlineData(20001, false)]
    public void Description_limit_is_inclusive(int len, bool ok) =>
        Assert.Equal(ok, InputLimitsFilter.Check(new CreateTicketRequest("VPN", new string('a', len), null, null)) is null);

    [Fact]
    public void Limit_message_names_the_field()
    {
        var msg = InputLimitsFilter.Check(new CreateTicketRequest(new string('a', 201), null, null, null));
        Assert.Equal("Başlık en fazla 200 karakter olabilir.", msg);
    }

    [Fact]
    public void Primitive_and_enum_arguments_are_ignored()
    {
        Assert.Null(InputLimitsFilter.Check(42));
        Assert.Null(InputLimitsFilter.Check(Guid.NewGuid()));
        Assert.Null(InputLimitsFilter.Check(DayOfWeek.Monday));
        Assert.Null(InputLimitsFilter.Check(null));
    }

    // ---- Ölçümler: sonuç sınıfları
    [Theory]
    [InlineData(200, "2xx")] [InlineData(204, "2xx")] [InlineData(302, "3xx")] [InlineData(400, "4xx")] [InlineData(409, "4xx")]
    [InlineData(401, "401")] [InlineData(403, "403")] [InlineData(404, "404")] [InlineData(429, "429")] [InlineData(500, "5xx")] [InlineData(503, "5xx")]
    public async Task Status_classes_keep_security_relevant_codes_separate(int status, string cls)
    {
        var route = $"/api/sinif-{status}-{Guid.NewGuid():N}";
        Metrics.RecordRequest("GET", route, status, 0.01);
        var text = await Metrics.RenderAsync(new ServiceCollection().BuildServiceProvider(), CancellationToken.None);
        Assert.Contains($"esenn_http_requests_total{{method=\"GET\",route=\"{route}\",status=\"{cls}\"}} 1", text);
    }

    [Fact]
    public void Unrouted_paths_are_grouped_to_limit_label_count()
    {
        string R(string p) { var c = new DefaultHttpContext(); c.Request.Path = p; return Metrics.RouteOf(c); }
        Assert.Equal("/hubs", R("/hubs/live/negotiate"));
        Assert.Equal("/health/ready", R("/health/ready"));
        Assert.Equal("diğer", R("/rastgele/bir/adres/123"));
    }

    [Fact]
    public async Task Histogram_sum_and_boundary_bucket_are_exact()
    {
        var sinir = $"/api/test-sinir-{Guid.NewGuid():N}";
        Metrics.RecordRequest("GET", sinir, 200, 0.005);   // tam sınır: 0.005 kovasına girer (le = "küçük ya da eşit")
        Metrics.RecordRequest("GET", sinir, 200, 0.0051);
        var text = await Metrics.RenderAsync(new ServiceCollection().BuildServiceProvider(), CancellationToken.None);
        Assert.Contains($"esenn_http_request_duration_seconds_bucket{{route=\"{sinir}\",le=\"0.005\"}} 1", text);
        Assert.Contains($"esenn_http_request_duration_seconds_bucket{{route=\"{sinir}\",le=\"0.01\"}} 2", text);
        Assert.Contains($"esenn_http_request_duration_seconds_sum{{route=\"{sinir}\"}} 0.0101", text);
    }

    // ---- Kısa önbellek: sadece önekle eşleşenler silinir
    [Fact]
    public async Task Invalidate_keeps_other_tenants()
    {
        var a = "names:" + Guid.NewGuid();
        var b = "names:" + Guid.NewGuid();
        await ShortCache.GetOrAddAsync(a, TimeSpan.FromMinutes(1), () => Task.FromResult("a1"));
        await ShortCache.GetOrAddAsync(b, TimeSpan.FromMinutes(1), () => Task.FromResult("b1"));
        ShortCache.Invalidate(a);
        Assert.Equal("a2", await ShortCache.GetOrAddAsync(a, TimeSpan.FromMinutes(1), () => Task.FromResult("a2")));
        Assert.Equal("b1", await ShortCache.GetOrAddAsync(b, TimeSpan.FromMinutes(1), () => Task.FromResult("b2")));
    }

    // ---- SLA modeli: değerlendirme ve özellik vektörü
    [Fact]
    public void Evaluate_computes_exact_confusion_metrics()
    {
        // 4 ihlal, 4 normal; eşik 0.5: TP=3, FN=1, FP=1, TN=3
        var p = new[] { 0.9, 0.8, 0.7, 0.2, 0.6, 0.4, 0.3, 0.1 };
        var y = new[] { 1.0, 1, 1, 1, 0, 0, 0, 0 };
        var m = SlaRisk.Evaluate(p, y, 0.5, 100);
        Assert.Equal(0.75, m.Precision);
        Assert.Equal(0.75, m.Recall);
        Assert.Equal(0.75, m.F1);
        Assert.Equal(0.75, m.Accuracy);
        Assert.Equal(0.5, m.BaselineAccuracy);
        Assert.Equal(0.5, m.PositiveRate);
        Assert.Equal(100, m.Train);
        Assert.Equal(8, m.Test);
        Assert.Equal(0.812, m.Auc);   // 16 ihlal–normal çiftinin 13ü doğru sıralı
        Assert.Equal(Math.Round((0.01 + 0.04 + 0.09 + 0.64 + 0.36 + 0.16 + 0.09 + 0.01) / 8, 3), m.Brier);
    }

    [Fact]
    public void Evaluate_threshold_is_inclusive()
    {
        var m = SlaRisk.Evaluate(new[] { 0.5, 0.49 }, new[] { 1.0, 0 }, 0.5, 1);
        Assert.Equal(1.0, m.Recall);
        Assert.Equal(1.0, m.Precision);
    }

    [Fact]
    public void Feature_vector_places_each_signal_in_its_slot()
    {
        var cats = new[] { "ERP", "Donanım" };
        var depts = new[] { "Muhasebe" };
        var sat = new DateTime(2026, 12, 19, 20, 0, 0, DateTimeKind.Utc);   // cumartesi 23:00 TR
        var v = SlaRisk.Vector(new SlaRisk.Row(sat, "High", "Donanım", "Muhasebe", 99, 9, false), cats, depts);
        Assert.Equal(new double[] { 0, 0, 1, 0, 0, 1, 1, 1, 1, Math.Log(100), Math.Log(10) }, v);
        var names = SlaRisk.FeatureNames(cats, depts);
        Assert.Equal(v.Length, names.Length);
        Assert.Equal("kategori:Donanım", names[5]);
        var other = SlaRisk.Vector(new SlaRisk.Row(sat, "Bilinmeyen", "Başka", null, 0, 0, false), cats, depts);
        Assert.Equal(0, other.Take(7).Sum());
        Assert.Equal(0, other[^1]);
        Assert.Equal(0, other[^2]);
    }

    [Theory]
    [InlineData("oncelik:Low", "Öncelik: Düşük")] [InlineData("oncelik:Medium", "Öncelik: Orta")] [InlineData("oncelik:High", "Öncelik: Yüksek")]
    [InlineData("oncelik:Critical", "Öncelik: Kritik")] [InlineData("kategori:ERP", "Kategori: ERP")] [InlineData("departman:Satış", "Departman: Satış")]
    [InlineData("mesai_disi", "Mesai dışında açıldı")] [InlineData("hafta_sonu", "Hafta sonu açıldı")]
    [InlineData("aciklama_uzunlugu", "Uzun açıklama")] [InlineData("kuyruk", "Destek kuyruğu yoğun")] [InlineData("bilinmeyen", "bilinmeyen")]
    public void Feature_labels_are_readable(string f, string label) => Assert.Equal(label, SlaRisk.Label(f));

    [Theory]
    [InlineData(5, 59, true)] [InlineData(6, 0, false)] [InlineData(14, 59, false)] [InlineData(15, 0, true)] [InlineData(5, 0, true)]
    public void Working_hours_boundaries(int utcHour, int minute, bool afterHours) =>
        Assert.Equal(afterHours, SlaRisk.AfterHours(new DateTime(2026, 12, 15, utcHour, minute, 0, DateTimeKind.Utc)));
}

// Denetim zinciri doğrulayıcısının raporladığı ayrıntılar (mutasyon testinin bulduğu boşluklar)
public class AuditChainReportTests
{
    private static readonly Guid Tenant = Guid.Parse("22222222-3333-4444-5555-666666666666");

    private static List<Platform.Domain.AuditLog> Chain(int n, long start = 0, string? hash = null)
    {
        var list = new List<Platform.Domain.AuditLog>();
        var (seq, h) = (start, hash ?? Platform.Infrastructure.AuditChain.Genesis);
        for (var i = 0; i < n; i++)
        {
            var a = new Platform.Domain.AuditLog { TenantId = Tenant, Action = $"İşlem {i}", Method = "POST", Path = "/api/x", StatusCode = 200,
                At = new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc).AddSeconds(i) };
            Platform.Infrastructure.AuditChain.Seal(a, seq, h);
            (seq, h) = (a.Seq, a.Hash!);
            list.Add(a);
        }
        return list;
    }

    private static Platform.Infrastructure.AuditChain.Report Verify(IEnumerable<Platform.Domain.AuditLog> rows, long pruned = 0, string? ph = null)
    {
        var v = new Platform.Infrastructure.AuditChain.Verifier(pruned, ph);
        foreach (var a in rows) v.Add(a);
        return v.Result();
    }

    [Fact]
    public void Missing_row_report_names_the_gap()
    {
        var rows = Chain(6);
        rows.RemoveAt(3);
        var p = Verify(rows).Problems.First(x => x.Kind == "eksik");
        Assert.Equal(5L, p.Seq);
        Assert.Equal("#4–#4 arası kayıt silinmiş", p.Detail);
    }

    [Fact]
    public void Gap_of_several_rows_is_reported_as_a_range()
    {
        var rows = Chain(9);
        rows.RemoveRange(2, 3);   // #3, #4, #5
        Assert.Equal("#3–#5 arası kayıt silinmiş", Verify(rows).Problems.First(x => x.Kind == "eksik").Detail);
    }

    [Fact]
    public void Out_of_order_row_is_reported()
    {
        var rows = Chain(5);
        rows.Add(rows[1]);   // #2 tekrar, #6 beklenirken
        var p = Verify(rows).Problems.First(x => x.Kind == "sıra dışı");
        Assert.Equal(2L, p.Seq);
        Assert.Equal("#2 beklenmeyen yerde (#6 bekleniyordu)", p.Detail);
    }

    [Fact]
    public void Report_is_capped_at_fifty_problems()
    {
        var rows = Chain(80);
        foreach (var a in rows) a.Action = "değişti";
        var r = Verify(rows);
        Assert.False(r.Ok);
        Assert.Equal(50, r.Problems.Count);
        Assert.Equal(80L, r.Checked);
    }

    [Fact]
    public void First_and_last_sequence_follow_the_retention_anchor()
    {
        var all = Chain(10);
        var r = Verify(all.Skip(4), all[3].Seq, all[3].Hash);
        Assert.True(r.Ok);
        Assert.Equal(5L, r.FirstSeq);
        Assert.Equal(10L, r.LastSeq);
        Assert.Equal(4L, r.PrunedThrough);
        Assert.Equal(all[^1].Hash, r.HeadHash);
    }

    [Fact]
    public void Empty_chain_is_sound_and_reports_anchor()
    {
        var r = Verify(Array.Empty<Platform.Domain.AuditLog>());
        Assert.True(r.Ok);
        Assert.Equal(0L, r.Checked);
        Assert.Equal(0L, r.FirstSeq);
        Assert.Equal(0L, r.LastSeq);
        Assert.Equal(Platform.Infrastructure.AuditChain.Genesis, r.HeadHash);
        Assert.Equal("abc", Verify(Array.Empty<Platform.Domain.AuditLog>(), 7, "abc").HeadHash);
    }

    [Fact]
    public void Lock_key_is_namespaced_constant_xor_tenant()
    {
        Assert.Equal(0x4155_4449_0000_0000L, Platform.Infrastructure.AuditChain.LockKey(Guid.Empty));
    }

    [Theory]
    [InlineData(299, "2xx")] [InlineData(300, "3xx")] [InlineData(399, "3xx")] [InlineData(499, "4xx")]
    public async Task Status_class_boundaries(int status, string cls)
    {
        var route = $"/api/sinir-{status}-{Guid.NewGuid():N}";
        Platform.Api.Metrics.RecordRequest("GET", route, status, 0.01);
        var text = await Platform.Api.Metrics.RenderAsync(new ServiceCollection().BuildServiceProvider(), CancellationToken.None);
        Assert.Contains($"route=\"{route}\",status=\"{cls}\"}} 1", text);
    }
}
