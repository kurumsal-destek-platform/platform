using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Platform.Domain;

namespace Platform.Api;

// Talep türü formu: yönetici alanları tanımlar, çalışan doldurur. Sunucu her cevabı türüne göre doğrular;
// arayüz ne gönderirse göndersin tanımsız alan kaydedilmez.
public record FormField(string Key, string Label, string Type, bool Required = false, string[]? Options = null, string? Help = null);

// Onay adımı: departman yöneticisi | belirli kişi | bir roldeki herhangi biri
public record ApprovalStepDef(string Kind, Guid? UserId = null, string? Role = null, string? Label = null);

public static class RequestForms
{
    public static readonly string[] FieldTypes = { "text", "textarea", "number", "date", "select", "checkbox", "user" };
    public static readonly string[] StepKinds = { "department_manager", "user", "role" };
    public const int MaxFields = 20, MaxSteps = 5, MaxValueLength = 2000;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };
    private static readonly Regex KeyRe = new("^[a-z][a-z0-9_]{0,39}$", RegexOptions.Compiled);
    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

    public static List<FormField> ParseFields(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new();
        try { return JsonSerializer.Deserialize<List<FormField>>(json, Json) ?? new(); } catch (JsonException) { return new(); }
    }

    public static List<ApprovalStepDef> ParseSteps(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new();
        try { return JsonSerializer.Deserialize<List<ApprovalStepDef>>(json, Json) ?? new(); } catch (JsonException) { return new(); }
    }

    public static string ToJson<T>(T value) => JsonSerializer.Serialize(value, Json);

    // Yöneticinin tanımladığı form şemasını denetler; hata yoksa null
    public static string? ValidateSchema(IReadOnlyList<FormField>? fields)
    {
        fields ??= Array.Empty<FormField>();
        if (fields.Count > MaxFields) return $"Bir formda en fazla {MaxFields} alan olabilir.";
        var keys = new HashSet<string>();
        foreach (var f in fields)
        {
            if (string.IsNullOrWhiteSpace(f.Label) || f.Label.Length > 120) return "Her alanın 1–120 karakterlik bir adı olmalı.";
            if (!KeyRe.IsMatch(f.Key ?? "")) return $"\"{f.Label}\" alanının anahtarı küçük harf, rakam ve _ olmalı (örn. lisans_adi).";
            if (!keys.Add(f.Key!)) return $"\"{f.Key}\" anahtarı iki kez kullanılmış.";
            if (!FieldTypes.Contains(f.Type)) return $"\"{f.Label}\" için geçersiz alan türü: {f.Type}.";
            if (f.Type == "select")
            {
                var opts = f.Options ?? Array.Empty<string>();
                if (opts.Length is < 2 or > 30 || opts.Any(string.IsNullOrWhiteSpace) || opts.Distinct().Count() != opts.Length)
                    return $"\"{f.Label}\" seçim alanında 2–30 farklı seçenek olmalı.";
            }
        }
        return null;
    }

    public static string? ValidateSteps(IReadOnlyList<ApprovalStepDef>? steps)
    {
        steps ??= Array.Empty<ApprovalStepDef>();
        if (steps.Count > MaxSteps) return $"En fazla {MaxSteps} onay adımı olabilir.";
        foreach (var s in steps)
        {
            if (!StepKinds.Contains(s.Kind)) return $"Geçersiz onay adımı: {s.Kind}.";
            if (s.Kind == "user" && s.UserId is null) return "\"Belirli kişi\" adımında onaylayacak kişi seçilmeli.";
            if (s.Kind == "role" && s.Role is not (Roles.Manager or Roles.Admin or Roles.Agent)) return "Rol adımı Yönetici, Admin ya da Destek uzmanı olmalı.";
        }
        return null;
    }

    public static string StepLabel(ApprovalStepDef s) => !string.IsNullOrWhiteSpace(s.Label) ? s.Label! : s.Kind switch
    {
        "department_manager" => "Departman yöneticisi onayı",
        "role" => s.Role == Roles.Admin ? "Admin onayı" : s.Role == Roles.Agent ? "Destek ekibi onayı" : "Yönetici onayı",
        _ => "Onay",
    };

    // Çalışanın cevaplarını doğrular ve normalleştirir. Hata listesi boşsa Values kaydedilir, Summary açıklamaya eklenir.
    public static (List<string> Errors, Dictionary<string, string> Values, string Summary) ValidateAnswers(
        IReadOnlyList<FormField> fields, IReadOnlyDictionary<string, string?>? answers, Func<Guid, string?> userName)
    {
        answers ??= new Dictionary<string, string?>();
        var errors = new List<string>();
        var values = new Dictionary<string, string>();
        var lines = new List<string>();
        foreach (var f in fields)
        {
            answers.TryGetValue(f.Key, out var raw);
            raw = raw?.Trim();
            if (string.IsNullOrEmpty(raw) || (f.Type == "checkbox" && raw is "false" or "0"))
            {
                if (f.Required) errors.Add($"\"{f.Label}\" zorunlu.");
                if (f.Type == "checkbox" && !f.Required) { values[f.Key] = "false"; lines.Add($"{f.Label}: Hayır"); }
                continue;
            }
            if (raw.Length > MaxValueLength) { errors.Add($"\"{f.Label}\" en fazla {MaxValueLength} karakter olabilir."); continue; }
            switch (f.Type)
            {
                case "number":
                    if (!decimal.TryParse(raw.Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out var n))
                    { errors.Add($"\"{f.Label}\" sayı olmalı."); continue; }
                    values[f.Key] = n.ToString(CultureInfo.InvariantCulture);
                    lines.Add($"{f.Label}: {n.ToString("0.##", Tr)}");
                    break;
                case "date":
                    if (!DateOnly.TryParseExact(raw, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
                    { errors.Add($"\"{f.Label}\" geçerli bir tarih olmalı."); continue; }
                    values[f.Key] = d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                    lines.Add($"{f.Label}: {d.ToString("d MMMM yyyy", Tr)}");
                    break;
                case "select":
                    if (f.Options is null || !f.Options.Contains(raw)) { errors.Add($"\"{f.Label}\" için listeden bir seçenek seçin."); continue; }
                    values[f.Key] = raw;
                    lines.Add($"{f.Label}: {raw}");
                    break;
                case "checkbox":
                    if (raw is not ("true" or "1")) { errors.Add($"\"{f.Label}\" evet/hayır olmalı."); continue; }
                    values[f.Key] = "true";
                    lines.Add($"{f.Label}: Evet");
                    break;
                case "user":
                    if (!Guid.TryParse(raw, out var uid) || userName(uid) is not string name) { errors.Add($"\"{f.Label}\" için firmadan bir kişi seçin."); continue; }
                    values[f.Key] = uid.ToString();
                    lines.Add($"{f.Label}: {name}");
                    break;
                default:   // text, textarea
                    values[f.Key] = raw;
                    lines.Add($"{f.Label}: {raw}");
                    break;
            }
        }
        var summary = lines.Count == 0 ? "" : "— Form —\n" + string.Join("\n", lines);
        return (errors, values, summary);
    }
}

public static class ApprovalEmails
{
    public static string Request(string approver, string requester, string typeName, string title, string summary, string url)
    {
        var rows = string.Join("", summary.Split('\n').Skip(1).Select(l =>
        {
            var i = l.IndexOf(':');
            return i < 0 ? "" : $"<tr><td style=\"padding:4px 12px 4px 0;color:#626f86\">{WebUtility.HtmlEncode(l[..i])}</td><td style=\"padding:4px 0\">{WebUtility.HtmlEncode(l[(i + 1)..].Trim())}</td></tr>";
        }));
        var sb = new StringBuilder();
        sb.Append("<div style=\"font-family:Segoe UI,Arial,sans-serif;max-width:560px;margin:auto;padding:24px;color:#172b4d\">");
        sb.Append("<h2 style=\"margin:0 0 16px\">ESENN</h2>");
        sb.Append($"<h3 style=\"margin:0 0 12px\">Onayınız bekleniyor: {WebUtility.HtmlEncode(typeName)}</h3>");
        sb.Append($"<p style=\"line-height:1.5\">Merhaba {WebUtility.HtmlEncode(approver)}, <b>{WebUtility.HtmlEncode(requester)}</b> bir talep açtı ve sizin onayınızı bekliyor.</p>");
        sb.Append($"<p style=\"font-weight:600;margin:16px 0 6px\">{WebUtility.HtmlEncode(title)}</p>");
        if (rows.Length > 0) sb.Append($"<table style=\"font-size:14px;border-collapse:collapse\">{rows}</table>");
        sb.Append($"<p style=\"margin:24px 0\"><a href=\"{url}\" style=\"background:#1d6b63;color:#fff;padding:10px 18px;border-radius:4px;text-decoration:none\">Talebi incele ve karar ver</a></p>");
        sb.Append($"<p style=\"font-size:12px;color:#626f86\">Bağlantı 7 gün geçerli ve tek kullanımlıktır. Çalışmazsa bu adresi tarayıcıya yapıştırın:<br>{url}</p>");
        sb.Append("</div>");
        return sb.ToString();
    }
}
