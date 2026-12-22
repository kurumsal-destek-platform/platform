using System.Net.Security;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;

namespace Platform.Api;

// Gelen kutusu için küçük IMAP4rev1 istemcisi (RFC 3501): giriş, klasör seçme, okunmamışları arama, ham e-postayı
// okundu işaretlemeden çekme, okundu işaretleme. Varsayılan 993 (TLS); "none" sadece yerel test için.
public sealed class ImapClient : IAsyncDisposable
{
    private Stream? _s;
    private TcpClient? _tcp;
    private int _tag;
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(60);

    public async Task ConnectAsync(string host, int port, string security, CancellationToken ct)
    {
        _tcp = new TcpClient();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(Timeout);
        await _tcp.ConnectAsync(host, port, cts.Token);
        _s = _tcp.GetStream();
        if (security != "none")
        {
            var ssl = new SslStream(_s, false);
            await ssl.AuthenticateAsClientAsync(new SslClientAuthenticationOptions { TargetHost = host }, cts.Token);   // sertifika doğrulanır
            _s = ssl;
        }
        var greet = await ReadLineAsync(ct);
        if (!greet.StartsWith("* OK") && !greet.StartsWith("* PREAUTH")) throw new IOException($"IMAP sunucusu karşılamadı: {greet}");
    }

    public static string Quote(string s) => "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";

    // Şifrede Türkçe karakter (ş, ğ…) varsa LOGIN'in tırnaklı metni 7-bit olduğundan AUTHENTICATE PLAIN (UTF-8, base64) kullanılır
    public Task LoginAsync(string user, string password, CancellationToken ct) =>
        user.All(c => c < 0x80) && password.All(c => c < 0x80)
            ? RunAsync($"LOGIN {Quote(user)} {Quote(password)}", ct, redact: true)
            : RunAsync("AUTHENTICATE PLAIN", ct, redact: true,
                continuation: Convert.ToBase64String(Encoding.UTF8.GetBytes($"\0{user}\0{password}")));
    public Task SelectAsync(string folder, CancellationToken ct) => RunAsync($"SELECT {Quote(folder)}", ct);
    public Task MarkSeenAsync(long uid, CancellationToken ct) => RunAsync($"UID STORE {uid} +FLAGS.SILENT (\\Seen)", ct);
    public Task LogoutAsync(CancellationToken ct) => RunAsync("LOGOUT", ct);

    public async Task<List<long>> SearchUnseenAsync(CancellationToken ct)
    {
        var (lines, _) = await RunAsync("UID SEARCH UNSEEN", ct);
        return lines.Where(l => l.StartsWith("* SEARCH")).SelectMany(l => l[8..].Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Select(x => long.TryParse(x, out var n) ? n : 0).Where(n => n > 0).ToList();
    }

    public async Task<long?> SizeAsync(long uid, CancellationToken ct)
    {
        var (lines, _) = await RunAsync($"UID FETCH {uid} (RFC822.SIZE)", ct);
        var m = lines.Select(l => Regex.Match(l, @"RFC822\.SIZE (\d+)")).FirstOrDefault(x => x.Success);
        return m is null ? null : long.Parse(m.Groups[1].Value);
    }

    // BODY.PEEK: çekmek e-postayı okundu yapmaz; işlendikten sonra MarkSeenAsync çağrılır
    public async Task<byte[]?> FetchAsync(long uid, CancellationToken ct)
    {
        var (_, literals) = await RunAsync($"UID FETCH {uid} (BODY.PEEK[])", ct);
        return literals.FirstOrDefault();
    }

    private async Task<(List<string> Lines, List<byte[]> Literals)> RunAsync(string command, CancellationToken ct, bool redact = false, string? continuation = null)
    {
        var tag = $"A{++_tag:D4}";
        var bytes = Encoding.UTF8.GetBytes($"{tag} {command}\r\n");
        await _s!.WriteAsync(bytes, ct);
        await _s.FlushAsync(ct);
        var lines = new List<string>();
        var literals = new List<byte[]>();
        while (true)
        {
            var line = await ReadLineAsync(ct);
            if (line.StartsWith("+") && continuation is not null)
            {
                await _s.WriteAsync(Encoding.ASCII.GetBytes(continuation + "\r\n"), ct);
                await _s.FlushAsync(ct);
                continuation = null;
                continue;
            }
            // Literal: "... {1234}" → arkasından 1234 bayt ham veri gelir
            var lit = Regex.Match(line, @"\{(\d+)\}$");
            if (lit.Success)
            {
                var n = int.Parse(lit.Groups[1].Value);
                if (n > 60 * 1024 * 1024) throw new IOException("IMAP: e-posta çok büyük");
                literals.Add(await ReadExactAsync(n, ct));
                lines.Add(line);
                continue;
            }
            if (line.StartsWith(tag + " "))
            {
                var rest = line[(tag.Length + 1)..];
                if (rest.StartsWith("OK")) return (lines, literals);
                throw new IOException($"IMAP komutu başarısız ({(redact ? command.Split(' ')[0] : command)}): {rest}");
            }
            lines.Add(line);
        }
    }

    private readonly byte[] _buf = new byte[8192];
    private int _bufLen, _bufPos;

    private async Task<int> ReadByteAsync(CancellationToken ct)
    {
        if (_bufPos >= _bufLen)
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(Timeout);
            _bufLen = await _s!.ReadAsync(_buf, cts.Token);
            _bufPos = 0;
            if (_bufLen == 0) throw new IOException("IMAP bağlantısı kapandı");
        }
        return _buf[_bufPos++];
    }

    private async Task<string> ReadLineAsync(CancellationToken ct)
    {
        var ms = new MemoryStream();
        while (true)
        {
            var b = await ReadByteAsync(ct);
            if (b == '\n') break;
            if (b != '\r') ms.WriteByte((byte)b);
            if (ms.Length > 1_000_000) throw new IOException("IMAP: satır çok uzun");
        }
        return Encoding.UTF8.GetString(ms.ToArray());
    }

    private async Task<byte[]> ReadExactAsync(int n, CancellationToken ct)
    {
        var o = new byte[n];
        for (var i = 0; i < n; i++) o[i] = (byte)await ReadByteAsync(ct);
        return o;
    }

    public async ValueTask DisposeAsync()
    {
        if (_s is not null) await _s.DisposeAsync();
        _tcp?.Dispose();
    }
}

// Gerçek posta kutusunu (Gmail, Outlook/Exchange Online, şirket sunucusu) belirli aralıkla okur ve talebe çevirir.
// Ayar: Mail:Inbound:Imap:Host boşsa çalışmaz (Mailpit kullanılıyor demektir).
public class ImapInbox : BackgroundService
{
    public static DateTime? LastRunAt { get; private set; }
    public static string? LastError { get; private set; }
    public const long MaxMessageBytes = 30 * 1024 * 1024;

    private readonly IServiceProvider _sp;
    private readonly IConfiguration _cfg;
    private readonly ILogger<ImapInbox> _log;

    public ImapInbox(IServiceProvider sp, IConfiguration cfg, ILogger<ImapInbox> log) { _sp = sp; _cfg = cfg; _log = log; }

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        var host = _cfg["Mail:Inbound:Imap:Host"];
        if (string.IsNullOrWhiteSpace(host)) return;
        var every = TimeSpan.FromSeconds(Math.Clamp(_cfg.GetValue("Mail:Inbound:Imap:PollSeconds", 60), 15, 3600));
        while (!stop.IsCancellationRequested)
        {
            try { await TickAsync(host, stop); LastError = null; }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LastError = ex.Message;
                _log.LogWarning(ex, "IMAP gelen kutusu okunamadı");
            }
            await Task.Delay(every, stop);
        }
    }

    private async Task TickAsync(string host, CancellationToken ct)
    {
        LastRunAt = DateTime.UtcNow;
        await using var imap = new ImapClient();
        await imap.ConnectAsync(host, _cfg.GetValue("Mail:Inbound:Imap:Port", 993), _cfg["Mail:Inbound:Imap:Security"] ?? "ssl", ct);
        await imap.LoginAsync(_cfg["Mail:Inbound:Imap:User"] ?? "", _cfg["Mail:Inbound:Imap:Password"] ?? "", ct);
        await imap.SelectAsync(_cfg["Mail:Inbound:Imap:Folder"] ?? "INBOX", ct);
        foreach (var uid in (await imap.SearchUnseenAsync(ct)).Take(50))
        {
            // Önce okundu işaretle: işlem hata verse bile aynı e-posta sonsuz döngüde tekrar işlenmesin
            var size = await imap.SizeAsync(uid, ct);
            await imap.MarkSeenAsync(uid, ct);
            if (size > MaxMessageBytes) { _log.LogWarning("IMAP: {Uid} çok büyük ({Size} bayt), atlandı", uid, size); continue; }
            var raw = await imap.FetchAsync(uid, ct);
            if (raw is null) continue;
            var msg = Mime.Parse(raw);
            using var scope = _sp.CreateScope();
            var proc = scope.ServiceProvider.GetRequiredService<MailProcessor>();
            var result = await proc.ProcessAsync(new InboundMail(msg.From, msg.Subject, msg.Text, msg.AuthResults, msg.Attachments), ct);
            _log.LogInformation("IMAP e-postası işlendi: {Subject} → {Result}", msg.Subject, result);
        }
        await imap.LogoutAsync(ct);
    }
}
