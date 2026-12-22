using System.Text.RegularExpressions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Platform.Api;
using Xunit;

namespace Platform.UnitTests;

public class MetricsTests
{
    private static Task<string> Render() => Metrics.RenderAsync(new ServiceCollection().BuildServiceProvider(), CancellationToken.None);

    [Fact]
    public async Task Requests_are_counted_by_route_method_and_status_class()
    {
        var sayac = $"/api/test-sayac-{Guid.NewGuid():N}";
        Metrics.RecordRequest("GET", sayac, 200, 0.02);
        Metrics.RecordRequest("GET", sayac, 204, 0.03);
        Metrics.RecordRequest("POST", sayac, 503, 1.2);
        Metrics.RecordRequest("GET", sayac, 404, 0.001);
        var text = await Render();
        Assert.Contains($"esenn_http_requests_total{{method=\"GET\",route=\"{sayac}\",status=\"2xx\"}} 2", text);
        Assert.Contains($"esenn_http_requests_total{{method=\"POST\",route=\"{sayac}\",status=\"5xx\"}} 1", text);
        Assert.Contains($"esenn_http_requests_total{{method=\"GET\",route=\"{sayac}\",status=\"404\"}} 1", text);
    }

    [Fact]
    public async Task Histogram_buckets_are_cumulative_and_end_with_count()
    {
        var kova = $"/api/test-kova-{Guid.NewGuid():N}";
        foreach (var s in new[] { 0.004, 0.02, 0.3, 7.0, 30.0 }) Metrics.RecordRequest("GET", kova, 200, s);
        var text = await Render();
        string B(string le) => Regex.Match(text, $"esenn_http_request_duration_seconds_bucket\\{{route=\"{Regex.Escape(kova)}\",le=\"{Regex.Escape(le)}\"\\}} (\\d+)").Groups[1].Value;
        Assert.Equal("1", B("0.005"));
        Assert.Equal("2", B("0.025"));
        Assert.Equal("3", B("0.5"));
        Assert.Equal("4", B("10"));
        Assert.Equal("5", B("+Inf"));
        Assert.Contains($"esenn_http_request_duration_seconds_count{{route=\"{kova}\"}} 5", text);
    }

    [Fact]
    public async Task Output_is_valid_prometheus_text_format()
    {
        Metrics.RecordOutbound("rag", true, 0.4);
        Metrics.RecordOutbound("rag", false, 5);
        var text = await Render();
        var sample = new Regex(@"^[a-zA-Z_:][a-zA-Z0-9_:]*(\{([a-zA-Z_][a-zA-Z0-9_]*=""([^""\\]|\\.)*"",?)*\})? -?[0-9.eE+]+$");
        foreach (var line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            Assert.True(line.StartsWith("# HELP ") || line.StartsWith("# TYPE ") || sample.IsMatch(line), $"geçersiz satır: {line}");
        Assert.Contains("esenn_outbound_requests_total{target=\"rag\",outcome=\"hata\"} 1", text);
        Assert.Contains("process_resident_memory_bytes", text);
    }

    [Fact]
    public void Label_values_are_escaped()
    {
        Assert.Equal("a\\\"b\\\\c d", Metrics.Esc("a\"b\\c\nd"));
    }

    [Fact]
    public void Outbound_target_is_named_by_configured_host()
    {
        var cfg = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Rag:Url"] = "http://rag:8000", ["Ollama:Url"] = "http://host.docker.internal:11434", ["Mail:Inbound:MailpitUrl"] = "http://mailpit:8025/mail",
        }).Build();
        var h = new OutboundMetricsHandler(cfg);
        Assert.Equal("rag", h.Target(new Uri("http://rag:8000/ask")));
        Assert.Equal("ollama", h.Target(new Uri("http://host.docker.internal:11434/api/generate")));
        Assert.Equal("posta", h.Target(new Uri("http://mailpit:8025/mail/api/v1/messages")));
        Assert.Equal("dış", h.Target(new Uri("https://login.microsoftonline.com/x")));
    }
}
