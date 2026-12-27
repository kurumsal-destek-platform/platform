using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;

namespace Platform.Api;

// KVKK veri kalkanı: çalışanlar destek talebine farkında olmadan TC kimlik no, kart, IBAN, şifre yazar.
// Bu veriler kaydedilmeden önce yakalanır ve maskelenir; veritabanına, yapay zekâya, e-postaya ve
// dışa aktarmaya hiç ulaşmaz. Rastgele 11 haneli sayıları yakalamamak için her tür kendi doğrulamasıyla
// (TC algoritması, Luhn, IBAN mod-97) kontrol edilir. Telefon kişisel veridir ama geri arama için gerekir: sadece uyarılır.
public record PiiFinding(string Type, string Label, int Start, int Length, bool Masked);

public static class PiiShield
{
    public const string Tc = "tc", Card = "card", Iban = "iban", Password = "password", Phone = "phone";
    public static readonly IReadOnlyDictionary<string, string> Labels = new Dictionary<string, string>
    {
        [Tc] = "TC kimlik no", [Card] = "Kart numarası", [Iban] = "IBAN", [Password] = "Şifre", [Phone] = "Telefon",
    };

    private static readonly Regex TcRe = new(@"(?<!\d)[1-9]\d{10}(?!\d)", RegexOptions.Compiled);
    private static readonly Regex CardRe = new(@"(?<![\d-])\d(?:[ -]?\d){12,18}(?![\d-])", RegexOptions.Compiled);
    private static readonly Regex IbanRe = new(@"\b[A-Z]{2}\d{2} ?[A-Z0-9]{4}(?: ?\d{4}){2,7}(?: ?\d{1,3})?\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    // "şifre: X", "parola = X", "password: X" → değer; "şifrem Abc123" → sadece rakam/simge içeren değer ("şifrem çalışmıyor" yakalanmaz)
    // Cümle sonundaki nokta/soru işareti simge sayılmaz ("şifresi gerekmez."), süre ve uzunluk da şifre değildir ("şifre 180 günde bir")
    private static readonly Regex PwdRe = new(
        @"(?<k>\b(?:şifre(?:si|m|miz)?|parola(?:sı|m)?|password|passwd|pwd|pin(?: kodu?)?)\b)\s*(?:[:=]\s*|(?:de|da|ise|şu|is)?\s+(?!(?:e-posta|wi-fi)[^\W\d_]*[.?]?(?:\s|$)|\d{3}\s+(?:gün|hafta|ay|yıl|saat|dakika|saniye|karakter|hane|kez|kere|defa))(?=\S*(?:[\d!@#$%^&*_+]|[.?-]\w)))(?<v>[^\s,;]{3,64})",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex PhoneRe = new(@"(?<!\d)(?:\+?90[\s-]?|0)?\(?5\d{2}\)?[\s-]?\d{3}[\s-]?\d{2}[\s-]?\d{2}(?!\d)", RegexOptions.Compiled);

    public static bool ValidTc(string s)
    {
        if (s.Length != 11 || s[0] == '0' || !s.All(char.IsAsciiDigit)) return false;
        var d = s.Select(c => c - '0').ToArray();
        var odd = d[0] + d[2] + d[4] + d[6] + d[8];
        var even = d[1] + d[3] + d[5] + d[7];
        if (((odd * 7 - even) % 10 + 10) % 10 != d[9]) return false;
        return d.Take(10).Sum() % 10 == d[10];
    }

    public static bool Luhn(string digits)
    {
        if (digits.Length is < 13 or > 19 || digits.Distinct().Count() == 1) return false;
        int sum = 0; bool dbl = false;
        for (int i = digits.Length - 1; i >= 0; i--)
        {
            int n = digits[i] - '0';
            if (dbl) { n *= 2; if (n > 9) n -= 9; }
            sum += n; dbl = !dbl;
        }
        return sum % 10 == 0;
    }

    public static bool ValidIban(string raw)
    {
        var s = raw.Replace(" ", "").ToUpperInvariant();
        if (s.Length is < 15 or > 34) return false;
        if (s.StartsWith("TR") && s.Length != 26) return false;
        var r = s[4..] + s[..4];
        var sb = new StringBuilder();
        foreach (var c in r)
        {
            if (char.IsAsciiDigit(c)) sb.Append(c);
            else if (c is >= 'A' and <= 'Z') sb.Append(c - 'A' + 10);
            else return false;
        }
        return BigInteger.Parse(sb.ToString()) % 97 == 1;
    }

    private static string Digits(string s) => new(s.Where(char.IsAsciiDigit).ToArray());

    public static List<PiiFinding> Scan(string? text)
    {
        var found = new List<PiiFinding>();
        if (string.IsNullOrEmpty(text)) return found;
        bool Free(int start, int len) => !found.Any(f => start < f.Start + f.Length && f.Start < start + len);
        void Add(string type, int start, int len, bool masked) { if (Free(start, len)) found.Add(new(type, Labels[type], start, len, masked)); }

        foreach (Match m in PwdRe.Matches(text)) { var v = m.Groups["v"]; Add(Password, v.Index, v.Length, true); }
        foreach (Match m in IbanRe.Matches(text)) if (ValidIban(m.Value)) Add(Iban, m.Index, m.Length, true);
        foreach (Match m in CardRe.Matches(text)) if (Luhn(Digits(m.Value))) Add(Card, m.Index, m.Length, true);
        foreach (Match m in TcRe.Matches(text)) if (ValidTc(m.Value)) Add(Tc, m.Index, m.Length, true);
        foreach (Match m in PhoneRe.Matches(text)) Add(Phone, m.Index, m.Length, false);
        return found.OrderBy(f => f.Start).ToList();
    }

    // Son 2-4 hane görünür kalır: destek ekibi "hangi kart/hesap" olduğunu çalışanla teyit edebilir
    private static string MaskValue(string type, string v) => type switch
    {
        Password => "[gizlendi]",
        Tc => new string('•', 9) + v[^2..],
        Card => "•••• •••• •••• " + Digits(v)[^4..],
        Iban => v.Replace(" ", "")[..2].ToUpperInvariant() + "•• •••• •••• •••• •••• " + v.Replace(" ", "")[^4..],
        _ => v,
    };

    public static (string Text, List<PiiFinding> Findings) Mask(string? text)
    {
        var findings = Scan(text);
        if (text is null || findings.All(f => !f.Masked)) return (text ?? "", findings);
        var sb = new StringBuilder(text);
        foreach (var f in findings.Where(f => f.Masked).OrderByDescending(f => f.Start))
            sb.Remove(f.Start, f.Length).Insert(f.Start, MaskValue(f.Type, text.Substring(f.Start, f.Length)));
        return (sb.ToString(), findings);
    }

    // Kaydedilen metinleri tek noktadan temizler, maskelenenleri sayar; denetim kaydına "ne bulundu" yazılır (değerin kendisi asla)
    public sealed class Session
    {
        public readonly Dictionary<string, int> Counts = new();
        public string Clean(string? text)
        {
            var (t, f) = Mask(text);
            foreach (var x in f.Where(x => x.Masked)) Counts[x.Type] = Counts.GetValueOrDefault(x.Type) + 1;
            return t;
        }
        public int Total => Counts.Values.Sum();
        public string Summary => string.Join(", ", Counts.Select(kv => $"{Labels[kv.Key]} ×{kv.Value}"));

    }

    public const string ActionPrefix = "KVKK kalkanı: ";
}
