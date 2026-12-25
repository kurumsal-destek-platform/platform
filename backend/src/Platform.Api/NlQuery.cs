using System.Globalization;
using System.Text.RegularExpressions;
using Platform.Domain;

namespace Platform.Api;

// Doğal dille sorgu: "geçen ay muhasebede SLA'yı aşan yazıcı talepleri" → yapılandırılmış filtre.
// Kurallar Türkçe ekleri tolere eder (muhasebeDE, ali'NİN, yazıcıLAR). Model (RAG /parse-query) varsa ondan gelen
// filtre de aynı yapıya çevrilir; veritabanına sadece bu beyaz listedeki alanlar uygulanır, asla ham sorgu değil.
public sealed class NlFilter
{
    public DateTime? From { get; set; }            // UTC, dahil
    public DateTime? To { get; set; }              // UTC, hariç
    public string? DateLabel { get; set; }
    public List<string> Statuses { get; set; } = new();
    public List<string> Priorities { get; set; } = new();
    public List<string> Categories { get; set; } = new();
    public List<string> Departments { get; set; } = new();
    public Guid? AssigneeId { get; set; }
    public Guid? ReporterId { get; set; }
    public bool Unassigned { get; set; }
    public bool SlaBreached { get; set; }
    public string? GroupBy { get; set; }           // category | department | assignee | priority | status | day | week | month
    public string Metric { get; set; } = "count";  // count | avg_resolution_hours | csat
    public List<string> Chips { get; set; } = new();   // kullanıcıya "şöyle anladım" diye gösterilir, düzeltebilir
    public List<string> Ignored { get; set; } = new(); // anlaşılamayan kelimeler: arayüz "şunu dikkate almadım" der
    public bool Understood => Chips.Count > 0 || GroupBy is not null || Metric != "count";
}

public static class NlQuery
{
    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");
    public static readonly TimeSpan TrOffset = TimeSpan.FromHours(3);
    private static readonly string[] Months = { "ocak", "şubat", "mart", "nisan", "mayıs", "haziran", "temmuz", "ağustos", "eylül", "ekim", "kasım", "aralık" };

    // Kategori anahtar kelimeleri (kök hâlinde): firmanın kategori adı da kendi başına eşleşir
    private static readonly (string Cat, string[] Words)[] CategoryWords =
    {
        ("Ağ/VPN", new[] { "vpn", "ağ", "internet", "wifi", "wi-fi", "kablosuz", "bağlantı" }),
        ("E-posta", new[] { "e-posta", "eposta", "mail", "outlook", "posta" }),
        ("Yazılım/Lisans", new[] { "yazılım", "lisans", "program", "uygulama", "office", "excel" }),
        ("Donanım", new[] { "donanım", "yazıcı", "bilgisayar", "laptop", "monitör", "klavye", "fare", "telefon" }),
        ("Erişim/Hesap", new[] { "erişim", "hesap", "yetki", "şifre", "parola", "giriş" }),
    };

    public record Person(Guid Id, string FullName);

    public static NlFilter Parse(string question, DateTime nowUtc, IReadOnlyCollection<string> categories, IReadOnlyCollection<string> departments, IReadOnlyCollection<Person> people)
    {
        var f = new NlFilter();
        var q = " " + Regex.Replace(question.ToLower(Tr).Replace('’', '\'').Replace("‘", "'"), @"[^\p{L}\p{N}'\-\s/]", " ") + " ";
        q = Regex.Replace(q, @"\s+", " ");
        var words = q.Trim().Split(' ').Select(w => w.Split('\'')[0]).ToArray();   // "ali'nin" → "ali"
        bool Has(string pattern) => Regex.IsMatch(q, pattern);
        bool StartsAny(params string[] stems) => words.Any(w => stems.Any(s => w.StartsWith(s, StringComparison.Ordinal)));

        // ---- Tarih (Türkiye saatine göre) ----
        var local = nowUtc + TrOffset;
        var today = local.Date;
        void Range(DateTime fromLocal, DateTime toLocal, string label)
        {
            f.From = DateTime.SpecifyKind(fromLocal - TrOffset, DateTimeKind.Utc);
            f.To = DateTime.SpecifyKind(toLocal - TrOffset, DateTimeKind.Utc);
            f.DateLabel = label;
        }
        var monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
        var monthStart = new DateTime(today.Year, today.Month, 1);
        var lastN = Regex.Match(q, @"\bson (\d{1,3}) (gün|hafta|ay)");
        if (lastN.Success)
        {
            var n = int.Parse(lastN.Groups[1].Value);
            var start = lastN.Groups[2].Value switch { "gün" => today.AddDays(-n + 1), "hafta" => today.AddDays(-7 * n + 1), _ => today.AddMonths(-n).AddDays(1) };
            Range(start, today.AddDays(1), $"Son {n} {lastN.Groups[2].Value}");
        }
        else if (Has(@"\bbugün")) Range(today, today.AddDays(1), "Bugün");
        else if (Has(@"\bdün")) Range(today.AddDays(-1), today, "Dün");
        else if (Has(@"\bbu hafta")) Range(monday, today.AddDays(1), "Bu hafta");
        else if (Has(@"\bgeçen hafta")) Range(monday.AddDays(-7), monday, "Geçen hafta");
        else if (Has(@"\bbu ay")) Range(monthStart, today.AddDays(1), "Bu ay");
        else if (Has(@"\bgeçen ay")) Range(monthStart.AddMonths(-1), monthStart, "Geçen ay");
        else if (Has(@"\bbu yıl|\bbu sene")) Range(new DateTime(today.Year, 1, 1), today.AddDays(1), "Bu yıl");
        else if (Has(@"\bgeçen yıl|\bgeçen sene")) Range(new DateTime(today.Year - 1, 1, 1), new DateTime(today.Year, 1, 1), "Geçen yıl");
        else
        {
            for (var i = 0; i < 12; i++)
            {
                var m = Regex.Match(q, $@"\b{Months[i]}\w*(?: (\d{{4}}))?");
                if (!m.Success) continue;
                var year = m.Groups[1].Success ? int.Parse(m.Groups[1].Value) : (i + 1 > today.Month ? today.Year - 1 : today.Year);
                var s = new DateTime(year, i + 1, 1);
                Range(s, s.AddMonths(1), $"{CultureInfo.GetCultureInfo("tr-TR").DateTimeFormat.GetMonthName(i + 1)} {year}");
                break;
            }
        }
        if (f.DateLabel is not null) f.Chips.Add($"Tarih: {f.DateLabel}");

        // ---- Durum ----
        if (Has(@"onay bekle")) { f.Statuses.Add(TicketStatus.PendingApproval); f.Chips.Add("Durum: Onay bekliyor"); }
        else if (Has(@"yanıt bekle|\bbekleyen|\bbekliyor")) { f.Statuses.Add(TicketStatus.Waiting); f.Chips.Add("Durum: Yanıt bekleniyor"); }
        else if (StartsAny("çözül", "çözüme", "çözdü", "kapan", "kapalı", "kapatıl", "biten", "bitmiş", "tamamlan"))
        { f.Statuses.AddRange(new[] { TicketStatus.Resolved, TicketStatus.Closed }); f.Chips.Add("Durum: Çözülen"); }
        else if (StartsAny("açık", "çözülmemiş", "çözülmeyen", "devam"))
        { f.Statuses.AddRange(Sla.OpenStatuses); f.Chips.Add("Durum: Açık"); }
        if (StartsAny("atanmamış", "atanmayan", "sahipsiz")) { f.Unassigned = true; f.Chips.Add("Atanmamış"); }

        // ---- Öncelik ----
        if (StartsAny("kritik", "acil")) { f.Priorities.AddRange(new[] { "Critical", "High" }); f.Chips.Add("Öncelik: Kritik/Yüksek"); }
        else if (StartsAny("yüksek")) { f.Priorities.Add("High"); f.Chips.Add("Öncelik: Yüksek"); }
        else if (StartsAny("düşük")) { f.Priorities.Add("Low"); f.Chips.Add("Öncelik: Düşük"); }

        // ---- SLA ----
        if (Has(@"\bsla") && StartsAny("aş", "geç", "kaçır", "ihlal") || StartsAny("geciken", "gecikmiş", "süresi geçen", "süresini aşan"))
        { f.SlaBreached = true; f.Chips.Add("SLA aşıldı"); }

        // ---- Kategori ----
        foreach (var c in categories)
        {
            var name = c.ToLower(Tr);
            var parts = name.Split('/', ' ').Where(p => p.Length >= 3).ToArray();
            var known = CategoryWords.FirstOrDefault(x => x.Cat.Equals(c, StringComparison.OrdinalIgnoreCase)).Words ?? Array.Empty<string>();
            if (parts.Concat(known).Any(k => words.Any(w => w.StartsWith(k, StringComparison.Ordinal) && (w.Length - k.Length) <= 5)))
                f.Categories.Add(c);
        }
        if (f.Categories.Count > 0) f.Chips.Add("Kategori: " + string.Join(", ", f.Categories));

        // ---- Departman (ek tolere: muhasebede, muhasebenin, satıştan) ----
        foreach (var d in departments)
        {
            var dl = d.ToLower(Tr);
            var first = dl.Split(' ')[0];
            if (q.Contains(" " + dl + " ") || q.Contains(" " + dl + "'") ||
                (first.Length >= 4 && words.Any(w => w.StartsWith(first, StringComparison.Ordinal) && w.Length - first.Length <= 5)))
                f.Departments.Add(d);
        }
        if (f.Departments.Count > 0) f.Chips.Add("Departman: " + string.Join(", ", f.Departments));

        // ---- Kişi: "ali'nin açtığı" → talep eden; "ali'ye atanan / ali'nin baktığı" → atanan ----
        var reporterWords = StartsAny("açtığı", "açtıkları", "açılan", "bildirdiği", "bildirdikleri", "gönderdiği", "yazdığı");
        foreach (var p in people)
        {
            var parts = p.FullName.ToLower(Tr).Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) continue;
            var full = q.Contains(" " + string.Join(' ', parts));
            var firstOnly = parts[0].Length >= 3 && words.Any(w => w == parts[0] || (w.StartsWith(parts[0], StringComparison.Ordinal) && w.Length - parts[0].Length <= 4 && q.Contains(" " + parts[0] + "'")));
            if (!full && !firstOnly) continue;
            if (reporterWords) { f.ReporterId = p.Id; f.Chips.Add($"Talep eden: {p.FullName}"); }
            else { f.AssigneeId = p.Id; f.Chips.Add($"Atanan: {p.FullName}"); }
            break;
        }

        // ---- Gruplama ve ölçü ----
        if (Has(@"kategori\w* (göre|bazında)|hangi kategori")) f.GroupBy = "category";
        else if (Has(@"departman\w* (göre|bazında)|hangi departman|birim\w* göre")) f.GroupBy = "department";
        else if (Has(@"(kişi|uzman|çalışan)\w* (göre|bazında)|kim ne kadar|kimler")) f.GroupBy = "assignee";
        else if (Has(@"öncelik\w* (göre|bazında)")) f.GroupBy = "priority";
        else if (Has(@"durum\w* (göre|bazında)")) f.GroupBy = "status";
        else if (Has(@"\bgünlük|güne göre|gün gün")) f.GroupBy = "day";
        else if (Has(@"\bhaftalık|haftaya göre")) f.GroupBy = "week";
        else if (Has(@"\baylık|aya göre")) f.GroupBy = "month";
        if (Has(@"ortalama (çözüm|süre)|ne kadar sürede|kaç saatte|çözüm süresi")) f.Metric = "avg_resolution_hours";
        else if (Has(@"memnuniyet|puan")) f.Metric = "csat";
        return f;
    }
}
