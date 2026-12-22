using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace Platform.Api;

// E-posta (RFC 5322 / MIME) çözücü: başlıklar, Türkçe kodlanmış konu satırları (=?UTF-8?B?…?=, =?iso-8859-9?Q?…?=),
// çok parçalı gövdeler, quoted-printable / base64, karakter setleri ve ekler. IMAP'ten gelen ham e-posta için.
public record MimeAttachment(string FileName, string ContentType, byte[] Data);
public record MimeMessage(string From, string Subject, string Text, string? MessageId, string? AuthResults, List<MimeAttachment> Attachments);

public static class Mime
{
    static Mime() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);   // windows-1254, iso-8859-9

    public const int MaxParts = 50, MaxDepth = 6;

    public static MimeMessage Parse(byte[] raw)
    {
        var (headers, body) = Split(raw);
        var text = new StringBuilder();
        string? html = null;
        var atts = new List<MimeAttachment>();
        var parts = 0;
        Walk(headers, body, 0, text, ref html, atts, ref parts);
        var plain = text.ToString().Trim();
        if (plain.Length == 0 && html is not null) plain = HtmlToText(html);
        return new MimeMessage(
            DecodeWords(Header(headers, "From") ?? ""),
            DecodeWords(Header(headers, "Subject") ?? ""),
            plain,
            Header(headers, "Message-ID")?.Trim(),
            Header(headers, "Authentication-Results"),
            atts);
    }

    private static void Walk(List<(string, string)> headers, byte[] body, int depth, StringBuilder text, ref string? html, List<MimeAttachment> atts, ref int parts)
    {
        if (++parts > MaxParts || depth > MaxDepth) return;
        var (type, ps) = ContentType(Header(headers, "Content-Type"));
        var disp = Header(headers, "Content-Disposition") ?? "";
        var fileName = Param(disp, "filename") ?? ps.GetValueOrDefault("name");
        if (fileName is not null) fileName = DecodeWords(fileName);

        if (type.StartsWith("multipart/") && ps.TryGetValue("boundary", out var boundary))
        {
            foreach (var part in Parts(body, boundary))
            {
                var (h, b) = Split(part);
                Walk(h, b, depth + 1, text, ref html, atts, ref parts);
            }
            return;
        }
        if (type == "message/rfc822" && fileName is null)
        {
            var (h, b) = Split(body);   // iletilen e-posta: içindeki metni de al
            Walk(h, b, depth + 1, text, ref html, atts, ref parts);
            return;
        }
        var data = Decode(body, Header(headers, "Content-Transfer-Encoding"));
        var isAttachment = disp.StartsWith("attachment", StringComparison.OrdinalIgnoreCase) || (fileName is not null && !type.StartsWith("text/"));
        if (isAttachment || (fileName is not null && disp.StartsWith("inline", StringComparison.OrdinalIgnoreCase) && !type.StartsWith("text/")))
        {
            atts.Add(new MimeAttachment(SafeName(fileName ?? "ek"), type, data));
            return;
        }
        var charset = Charset(ps.GetValueOrDefault("charset"));
        if (type == "text/plain") { if (text.Length > 0) text.Append("\n\n"); text.Append(charset.GetString(data)); }
        else if (type == "text/html") html ??= charset.GetString(data);
    }

    // ---- Başlıklar ----
    public static (List<(string Name, string Value)> Headers, byte[] Body) Split(byte[] raw)
    {
        var idx = IndexOf(raw, "\r\n\r\n"u8.ToArray(), 0);
        var sepLen = 4;
        var lf = IndexOf(raw, "\n\n"u8.ToArray(), 0);
        if (idx < 0 || (lf >= 0 && lf < idx)) { idx = lf; sepLen = 2; }
        var headText = Encoding.Latin1.GetString(raw, 0, idx < 0 ? raw.Length : idx);
        var body = idx < 0 ? Array.Empty<byte>() : raw[(idx + sepLen)..];
        var list = new List<(string, string)>();
        foreach (var line in headText.Replace("\r\n", "\n").Split('\n'))
        {
            if (line.Length > 0 && (line[0] == ' ' || line[0] == '\t') && list.Count > 0)
            {
                var (n, v) = list[^1];
                list[^1] = (n, v + " " + line.Trim());   // katlanmış (folded) başlık
            }
            else if (line.IndexOf(':') is var c and > 0)
                list.Add((line[..c].Trim(), line[(c + 1)..].Trim()));
        }
        // Başlık baytları Latin1 okundu; 8-bit UTF-8 başlıkları (SMTPUTF8) düzelt
        return (list.Select(h => (h.Item1, FixUtf8(h.Item2))).ToList(), body);
    }

    private static string FixUtf8(string latin1)
    {
        if (latin1.All(ch => ch < 0x80)) return latin1;
        var bytes = Encoding.Latin1.GetBytes(latin1);
        try { return new UTF8Encoding(false, true).GetString(bytes); } catch (DecoderFallbackException) { return latin1; }
    }

    public static string? Header(List<(string Name, string Value)> h, string name) =>
        h.FirstOrDefault(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).Value;

    public static (string Type, Dictionary<string, string> Params) ContentType(string? value)
    {
        var ps = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(value)) return ("text/plain", ps);
        var segs = SplitParams(value);
        foreach (var s in segs.Skip(1))
        {
            var eq = s.IndexOf('=');
            if (eq > 0) ps[s[..eq].Trim().TrimEnd('*')] = Unquote(s[(eq + 1)..].Trim());
        }
        return (segs[0].Trim().ToLowerInvariant(), ps);
    }

    private static string? Param(string header, string name) => ContentType("x/x; " + (header.Contains(';') ? header[(header.IndexOf(';') + 1)..] : "")).Params.GetValueOrDefault(name);

    private static List<string> SplitParams(string v)
    {
        var list = new List<string>(); var sb = new StringBuilder(); var q = false;
        foreach (var ch in v)
        {
            if (ch == '"') q = !q;
            if (ch == ';' && !q) { list.Add(sb.ToString()); sb.Clear(); } else sb.Append(ch);
        }
        list.Add(sb.ToString());
        return list;
    }

    private static string Unquote(string s)
    {
        if (s.StartsWith("utf-8''", StringComparison.OrdinalIgnoreCase)) return Uri.UnescapeDataString(s[7..]);   // RFC 2231
        return s.Length >= 2 && s[0] == '"' && s[^1] == '"' ? s[1..^1].Replace("\\\"", "\"") : s;
    }

    // =?UTF-8?B?…?= ve =?ISO-8859-9?Q?…?= (RFC 2047). Yan yana kodlanmış kelimeler arasındaki boşluk atılır.
    private static readonly Regex Word = new(@"=\?([^?]+)\?([BbQq])\?([^?]*)\?=", RegexOptions.Compiled);
    public static string DecodeWords(string s)
    {
        s = Regex.Replace(s, @"(\?=)\s+(=\?)", "$1$2");
        return Word.Replace(s, m =>
        {
            var enc = Charset(m.Groups[1].Value.Split('*')[0]);
            try
            {
                var bytes = m.Groups[2].Value.ToUpperInvariant() == "B"
                    ? Convert.FromBase64String(m.Groups[3].Value)
                    : QuotedPrintable(Encoding.ASCII.GetBytes(m.Groups[3].Value.Replace('_', ' ')), header: true);
                return enc.GetString(bytes);
            }
            catch (FormatException) { return m.Value; }
        });
    }

    // ---- Gövde ----
    public static byte[] Decode(byte[] body, string? cte) => (cte ?? "").Trim().ToLowerInvariant() switch
    {
        "base64" => Base64(body),
        "quoted-printable" => QuotedPrintable(body, header: false),
        _ => body,
    };

    private static byte[] Base64(byte[] body)
    {
        var s = new string(Encoding.ASCII.GetString(body).Where(c => char.IsLetterOrDigit(c) || c is '+' or '/' or '=').ToArray());
        s = s.TrimEnd('=');
        s = s.PadRight(s.Length + (4 - s.Length % 4) % 4, '=');
        try { return Convert.FromBase64String(s); } catch (FormatException) { return Array.Empty<byte>(); }
    }

    public static byte[] QuotedPrintable(byte[] src, bool header)
    {
        var o = new List<byte>(src.Length);
        for (var i = 0; i < src.Length; i++)
        {
            var b = src[i];
            if (b == '=' && i + 1 < src.Length)
            {
                if (src[i + 1] == '\r' && i + 2 < src.Length && src[i + 2] == '\n') { i += 2; continue; }   // yumuşak satır sonu
                if (src[i + 1] == '\n') { i += 1; continue; }
                if (i + 2 < src.Length && Hex(src[i + 1]) is int h && Hex(src[i + 2]) is int l) { o.Add((byte)(h * 16 + l)); i += 2; continue; }
            }
            o.Add(b);
        }
        return o.ToArray();
    }

    private static int? Hex(byte c) => c switch { >= (byte)'0' and <= (byte)'9' => c - '0', >= (byte)'A' and <= (byte)'F' => c - 'A' + 10, >= (byte)'a' and <= (byte)'f' => c - 'a' + 10, _ => null };

    private static IEnumerable<byte[]> Parts(byte[] body, string boundary)
    {
        var delim = Encoding.ASCII.GetBytes("--" + boundary);
        var pos = IndexOf(body, delim, 0);
        while (pos >= 0)
        {
            var start = pos + delim.Length;
            if (start + 1 < body.Length && body[start] == '-' && body[start + 1] == '-') yield break;   // kapanış
            while (start < body.Length && body[start] is (byte)'\r' or (byte)'\n' or (byte)' ' or (byte)'\t') { start++; if (body[start - 1] == '\n') break; }
            var next = IndexOf(body, delim, start);
            if (next < 0) yield break;
            var end = next;
            if (end > start && body[end - 1] == '\n') end--;
            if (end > start && body[end - 1] == '\r') end--;
            yield return body[start..end];
            pos = next;
        }
    }

    private static int IndexOf(byte[] hay, byte[] needle, int from)
    {
        for (var i = from; i <= hay.Length - needle.Length; i++)
        {
            var ok = true;
            for (var j = 0; j < needle.Length && ok; j++) ok = hay[i + j] == needle[j];
            if (ok) return i;
        }
        return -1;
    }

    public static Encoding Charset(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return Encoding.UTF8;
        try { return Encoding.GetEncoding(name.Trim().Trim('"').ToLowerInvariant() switch { "utf8" => "utf-8", "latin5" => "iso-8859-9", var x => x }); }
        catch (ArgumentException) { return Encoding.UTF8; }
    }

    public static string HtmlToText(string html)
    {
        var s = Regex.Replace(html, @"<(script|style|head)[^>]*>.*?</\1>", "", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        s = Regex.Replace(s, @"<\s*(br|/p|/div|/li|/tr|/h\d)\s*/?>", "\n", RegexOptions.IgnoreCase);
        s = Regex.Replace(s, "<[^>]+>", "");
        s = WebUtility.HtmlDecode(s);
        return Regex.Replace(s, @"\n\s*\n\s*\n+", "\n\n").Trim();
    }

    // Diskte yol içermesin, görünmez karakter olmasın
    public static string SafeName(string name)
    {
        var n = Path.GetFileName(name.Replace('\\', '/'));
        n = new string(n.Where(c => !char.IsControl(c) && !Path.GetInvalidFileNameChars().Contains(c)).ToArray()).Trim();
        return n.Length == 0 ? "ek" : n.Length > 150 ? n[..150] : n;
    }

    // Authentication-Results başlığı (alıcı sunucu yazar): dmarc / spf / dkim sonucu
    public enum AuthVerdict { None, Pass, Fail }
    public static AuthVerdict Verdict(string? authResults)
    {
        if (string.IsNullOrWhiteSpace(authResults)) return AuthVerdict.None;
        var a = authResults.ToLowerInvariant();
        bool Has(string k, string v) => Regex.IsMatch(a, $@"\b{k}\s*=\s*{v}\b");
        if (Has("dmarc", "fail")) return AuthVerdict.Fail;
        if (Has("dmarc", "pass")) return AuthVerdict.Pass;
        var dkim = Has("dkim", "pass");
        var spf = Has("spf", "pass");
        if (dkim || spf) return AuthVerdict.Pass;
        if (Has("spf", "fail") || Has("dkim", "fail")) return AuthVerdict.Fail;
        return AuthVerdict.None;
    }
}
