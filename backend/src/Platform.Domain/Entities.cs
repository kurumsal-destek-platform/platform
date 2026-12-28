namespace Platform.Domain;

// Bu arayüzü taşıyan her tablo firmaya (tenant) aittir ve otomatik filtrelenir.
public interface ITenantEntity
{
    Guid TenantId { get; set; }
}

public static class Roles
{
    public const string Employee = "Employee";
    public const string Agent = "Agent";        // Destek uzmanı: tüm ticketları görür ve çözer, yönetim ekranlarına girmez
    public const string Manager = "Manager";
    public const string Admin = "Admin";
}

public static class ProjectRoles
{
    public const string Manager = "Manager";
    public const string Member = "Member";
}

public static class WorkItemStatus
{
    public const string Todo = "todo";
    public const string InProgress = "in_progress";
    public const string InReview = "in_review";
    public const string Done = "done";
    public static readonly string[] All = { Todo, InProgress, InReview, Done };
}

public static class WorkItemTypes
{
    public static readonly string[] All = { "Epic", "Story", "Task", "Bug", "Subtask" };
}

public static class TicketStatus
{
    public const string Open = "open";
    public const string Assigned = "assigned";
    public const string InProgress = "in_progress";
    public const string Waiting = "waiting";      // çalışandan yanıt bekleniyor: SLA süresi durur
    // Yönetici onayı bekleniyor (talep türü onay istiyorsa). Destek kuyruğuna onaydan sonra düşer; SLA durur.
    // Elle bu duruma geçilemez, bu yüzden All listesinde yok.
    public const string PendingApproval = "pending_approval";
    public const string Resolved = "resolved";
    public const string Closed = "closed";
    public static readonly string[] All = { Open, Assigned, InProgress, Waiting, Resolved, Closed };
}

public class Tenant
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    // company: şirket · workspace: okul/kişisel Microsoft hesabıyla açılan grup çalışma alanı (docs/CALISMA-ALANI.md)
    public string Kind { get; set; } = TenantKinds.Company;
    public string? JoinCodeHash { get; set; }        // katılma kodunun SHA-256 özeti (kodun kendisi saklanmaz)
    public DateTime? JoinCodeCreatedAt { get; set; }
}

public static class TenantKinds
{
    public const string Company = "company";
    public const string Workspace = "workspace";
}

public class User : ITenantEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public string Email { get; set; } = "";
    public string FullName { get; set; } = "";
    public string PasswordHash { get; set; } = "";   // davet edilip henüz şifre koymamışsa boş
    public string Role { get; set; } = Roles.Employee;
    public string? Department { get; set; }          // "Muhasebe", "IT Destek"… (firma kendi listesini oluşturur)
    // Uzmanlık alanları (destek ekibi): kategoriler ve serbest etiketler ("VIP", "SAP"…). "Kimler ilgilenir?" ekranı kullanır.
    public string[] Expertise { get; set; } = Array.Empty<string>();
    // Akıllı atama: haftalık iş kapasitesi (hikâye puanı). Sprint (2 hafta) kapasitesi bunun iki katı.
    public int WeeklyCapacityPoints { get; set; } = 10;
    // Görünüm tercihi (Profil > Görünüm). Hesapta saklanır: hangi bilgisayardan girilirse girilsin aynı tema gelir.
    // ThemeColor: hazır renk adı ("esenn", "kelebek"…) ya da özel renk "#rrggbb"; ThemeMode: system | light | dark
    public string ThemeColor { get; set; } = "esenn";
    public string ThemeMode { get; set; } = "system";
    public bool IsActive { get; set; } = true;
    public bool EmailConfirmed { get; set; }
    public int FailedLoginCount { get; set; }
    public DateTime? LockoutEnd { get; set; }
    // İki adımlı doğrulama (TOTP). MfaSecret şifreli saklanır; kurulum bitene kadar MfaEnabled=false.
    public bool MfaEnabled { get; set; }
    public string? SsoSubject { get; set; }   // kurumsal kimlik sağlayıcıdaki değişmez kimlik (Entra: oid)
    public string? MfaSecret { get; set; }
    public string[] MfaRecoveryCodes { get; set; } = Array.Empty<string>();   // tek kullanımlık kodların özetleri
    public long MfaLastStep { get; set; }                                     // aynı kod iki kez kullanılamasın
    public DateTime? MfaEnabledAt { get; set; }
    // Şifre değişince yenilenir; eski JWT'ler geçersiz olur
    public string SecurityStamp { get; set; } = Guid.NewGuid().ToString("N");
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? LastLoginAt { get; set; }
}

public static class TokenPurposes
{
    public const string ResetPassword = "reset";
    public const string Invite = "invite";
    public const string VerifyEmail = "verify";
    public const string MfaChallenge = "mfa";   // şifre doğru, kod bekleniyor (5 dk, tek kullanımlık)
}

// Şifre sıfırlama / davet / e-posta doğrulama bağlantıları. Token'ın kendisi değil, SHA-256 özeti saklanır.
// Kurumsal giriş (Microsoft Entra ID ya da başka bir OpenID Connect sağlayıcı). Firma başına bir kayıt.
public class SsoConfig : ITenantEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public bool Enabled { get; set; }
    public string Provider { get; set; } = "entra";        // entra | oidc
    public string Authority { get; set; } = "";            // https://login.microsoftonline.com/<dizin-id>/v2.0
    public string ClientId { get; set; } = "";
    public string? ClientSecret { get; set; }              // Data Protection ile şifreli
    public string AllowedDomains { get; set; } = "";       // "anka.com,anka.com.tr" — bu alan adlarıyla girilebilir
    public bool AutoProvision { get; set; } = true;        // ilk girişte hesap yoksa Çalışan olarak oluştur
    public bool Required { get; set; }                     // açıksa şifreyle giriş kapalı (Admin'ler hariç: acil durum)
    public string GroupRoleMap { get; set; } = "[]";       // [{group: "<grup-id>", role: "Agent"}]
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

// Oturum (cihaz başına bir satır). Tarayıcıda httpOnly çerezde duran yenileme anahtarının sadece özeti tutulur;
// her yenilemede anahtar değişir (rotation). Eski anahtar tekrar gelirse çalınmış sayılır ve oturum kapanır.
public class UserSession
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public Guid TenantId { get; set; }
    public string CurrentHash { get; set; } = "";
    public string? PreviousHash { get; set; }
    public DateTime? RotatedAt { get; set; }
    public string Stamp { get; set; } = "";          // açılıştaki SecurityStamp: şifre değişince yenileme de geçersiz
    public bool Remember { get; set; }
    public string? UserAgent { get; set; }
    public string? Ip { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime LastUsedAt { get; set; } = DateTime.UtcNow;
    public DateTime ExpiresAt { get; set; }
    public DateTime? RevokedAt { get; set; }
    public string? RevokedReason { get; set; }
}

public class AuthToken
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public string Purpose { get; set; } = TokenPurposes.ResetPassword;
    public string TokenHash { get; set; } = "";
    public DateTime ExpiresAt { get; set; }
    public DateTime? UsedAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class Project : ITenantEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public int NextItemNumber { get; set; } = 1;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    // Akıllı atama modu: off (kapalı) | suggest (öner) | auto (otomatik ata) — docs/AKILLI-ATAMA.md
    public string AssignmentMode { get; set; } = AssignmentModes.Suggest;
}

public class ProjectMember : ITenantEntity
{
    public Guid ProjectId { get; set; }
    public Guid UserId { get; set; }
    public Guid TenantId { get; set; }
    public string Role { get; set; } = ProjectRoles.Member;
}

public class WorkItem : ITenantEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid ProjectId { get; set; }
    public string Key { get; set; } = "";
    public string Type { get; set; } = "Task";
    public Guid? ParentId { get; set; }
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public string Status { get; set; } = WorkItemStatus.Todo;
    public string Priority { get; set; } = "Medium";
    public Guid? AssigneeId { get; set; }
    public Guid ReporterId { get; set; }
    public DateTime? StartDate { get; set; }   // zaman çizelgesi için
    public DateTime? DueDate { get; set; }
    public string[] Labels { get; set; } = Array.Empty<string>();
    public int? StoryPoints { get; set; }
    public Guid? SprintId { get; set; }      // null = backlog
    public int Rank { get; set; }            // backlog sırası
    public DateTime? AutoAssignedAt { get; set; }   // sistem tarafından atandıysa ("Otomatik atandı" etiketi, geri alınabilir)
    public DateTime? DoneAt { get; set; }           // "bitti"ye geçtiği an (hız ve süre ölçümü)
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public class Comment : ITenantEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid WorkItemId { get; set; }
    public Guid AuthorId { get; set; }
    public string Body { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class Ticket : ITenantEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public string Category { get; set; } = "Diğer";
    public string Priority { get; set; } = "Medium";
    public string Status { get; set; } = TicketStatus.Open;
    public Guid ReporterId { get; set; }
    public Guid? AssigneeId { get; set; }
    public string? ResolutionNote { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ResolvedAt { get; set; }
    public Guid? WorkItemId { get; set; }   // göreve çevrildiyse
    public Guid? IncidentId { get; set; }   // büyük bir olaya bağlandıysa
    public Guid? MergedIntoId { get; set; } // başka bir ticket ile birleştirildiyse (bu ticket kapanır)
    public Guid? ProblemId { get; set; }     // tekrarlayan bir sorunun (problem kaydının) parçası
    public Guid? RequestTypeId { get; set; } // talep türü (Arıza, Yeni donanım, Yazılım lisansı…)
    public string? FormData { get; set; }    // türün formundaki cevaplar (JSON: alan anahtarı → değer)
    public string? ApprovalStatus { get; set; } // null (onay gerekmez) | pending | approved | rejected
    public DateTime? RedactedAt { get; set; }   // saklama süresi dolup içeriği silindiyse
    public Guid[] Watchers { get; set; } = Array.Empty<Guid>();  // ek takipçiler: görür ve bildirim alır
    public DateTime? WaitingSince { get; set; }  // "yanıt bekleniyor" durumuna geçiş anı (SLA durur)

    // ---- SLA ----
    public DateTime? ResponseDueAt { get; set; }    // ilk yanıt için son an (mesai saatine göre)
    public DateTime? ResolutionDueAt { get; set; }  // çözüm için son an
    public DateTime? FirstResponseAt { get; set; }  // ilk kez atandığı / işleme alındığı an
    public bool SlaWarned { get; set; }             // "süre dolmak üzere" bildirimi gönderildi
    public bool SlaBreachNotified { get; set; }     // "süre aşıldı" bildirimi gönderildi

    // ---- Memnuniyet anketi ----
    public int? CsatRating { get; set; }            // 1-5
    public string? CsatComment { get; set; }
    public DateTime? CsatAt { get; set; }

    // ---- SLA ihlali tahmini (SlaRisk): açılışta hesaplanan 0–1 olasılık; model yoksa boş
    public double? SlaRisk { get; set; }
}

// SLA tahmin modeli (firma başına; en yeni geçerli). Ağırlıklar ve test ölçümleri JSON.
public class SlaModel : ITenantEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public DateTime TrainedAt { get; set; } = DateTime.UtcNow;
    public string Source { get; set; } = "gece";   // gece | elle | simulasyon
    public int SampleCount { get; set; }
    public string ModelJson { get; set; } = "{}";
    public string MetricsJson { get; set; } = "{}";
}

// Problem kaydı (ITIL): aynı sorun tekrar tekrar geliyorsa her talebi ayrı çözmek yerine kök neden aranır.
// Talepler probleme bağlanır; geçici çözüm herkese duyurulur, kalıcı çözüm için projeye görev açılır.
public static class ProblemStatus
{
    public const string Analysis = "analysis", KnownError = "known_error", Resolved = "resolved", Closed = "closed";
    public static readonly string[] All = { Analysis, KnownError, Resolved, Closed };
}

public class Problem : ITenantEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public int Number { get; set; }                    // PRB-12
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public string? RootCause { get; set; }
    public string? Workaround { get; set; }            // geçici çözüm: kalıcı düzelene kadar ne yapılmalı
    public string? Resolution { get; set; }
    public string Status { get; set; } = ProblemStatus.Analysis;
    public string Category { get; set; } = "Diğer";
    public string Priority { get; set; } = "Medium";
    public Guid? OwnerId { get; set; }
    public Guid CreatedById { get; set; }
    public Guid? WorkItemId { get; set; }              // kalıcı çözüm görevi
    public Guid? ArticleId { get; set; }               // geçici çözüm bilgi bankasında
    public string Source { get; set; } = "manual";     // manual | recurring (tekrarlayan sorun önerisinden)
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ResolvedAt { get; set; }
}

// Talep türü: kurumun kendi süreçleri ("Yazılım lisansı" → departman yöneticisi onayı → destek).
// Form alanları ve onay adımları JSON olarak saklanır; yönetici kod yazmadan yeni tür tanımlar.
public class RequestType : ITenantEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public string Icon { get; set; } = "help";          // arayüzdeki simge adı
    public string Category { get; set; } = "Diğer";     // açılan talebin kategorisi
    public string Priority { get; set; } = "Medium";
    public string FormSchema { get; set; } = "[]";      // [{key,label,type,required,options,help}]
    public string ApprovalSteps { get; set; } = "[]";   // [{kind: department_manager|user|role, userId?, role?, label?}]
    public bool Active { get; set; } = true;
    public int SortOrder { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }
}

// Bir talebin onay adımı. Sırayla ilerler: önceki onaylanınca sıradaki "pending" olur.
public static class ApprovalState
{
    public const string Waiting = "waiting", Pending = "pending", Approved = "approved", Rejected = "rejected", Skipped = "skipped";
}

public class TicketApproval : ITenantEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid TicketId { get; set; }
    public int Step { get; set; }
    public string Label { get; set; } = "";          // "Departman yöneticisi onayı"
    public Guid? ApproverId { get; set; }            // belirli kişi
    public string? ApproverRole { get; set; }        // ya da bu roldeki herhangi biri
    public string Status { get; set; } = ApprovalState.Waiting;
    public Guid? DecidedById { get; set; }
    public string? Note { get; set; }
    public DateTime? DecidedAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public string? TokenHash { get; set; }           // e-postadaki tek kullanımlık onay bağlantısı (özeti)
    public DateTime? TokenExpiresAt { get; set; }
}

// Ticket yazışması: destek ekibi ↔ çalışan. Internal = ekip içi not (çalışan görmez)
public class TicketMessage : ITenantEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid TicketId { get; set; }
    public Guid AuthorId { get; set; }
    public string Body { get; set; } = "";
    public bool Internal { get; set; }
    public bool AiAssisted { get; set; }   // yapay zekâ taslağından yazıldı (raporlama için)
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

// Denetim kaydı (KVKK / iç denetim): kim, neyi, ne zaman yaptı. İçerik değil, işlem kaydedilir.
public class AuditLog : ITenantEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid? UserId { get; set; }
    public string UserName { get; set; } = "";   // o anki ad (kullanıcı silinse de kayıt okunur kalsın)
    public string Action { get; set; } = "";     // "Ticket oluşturdu", "Giriş başarısız" …
    public string Method { get; set; } = "";
    public string Path { get; set; } = "";
    public int StatusCode { get; set; }
    public string? Ip { get; set; }
    public DateTime At { get; set; } = DateTime.UtcNow;
    // Değiştirilemezlik zinciri (AuditChain): firmaya özel sıra no, önceki kaydın özeti ve bu kaydın özeti.
    // Özet, anahtarı veritabanında olmayan HMAC-SHA256'dır; satırı değiştiren ya da silen biri zinciri onaramaz.
    public long Seq { get; set; }
    public string? PrevHash { get; set; }
    public string? Hash { get; set; }
}

// Önceliğe göre SLA hedefleri (mesai saati cinsinden)
public class SlaPolicy : ITenantEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public string Priority { get; set; } = "Medium";
    public double ResponseHours { get; set; }
    public double ResolutionHours { get; set; }
}

// Firma ayarları: mesai saatleri ve tasarruf hesabı için maliyet varsayımları
public class TenantSettings : ITenantEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public int WorkStartHour { get; set; } = 9;
    public int WorkEndHour { get; set; } = 18;
    public string WorkDays { get; set; } = "1,2,3,4,5";   // 1=Pazartesi … 7=Pazar
    public double UtcOffsetHours { get; set; } = 3;       // Türkiye
    public double HourlyCost { get; set; } = 450;         // destek personelinin saatlik maliyeti (TL)
    public double MinutesPerTicket { get; set; } = 35;    // bir ticket'ın ortalama destek emeği
    public bool WeeklyDigest { get; set; } = true;        // pazartesi 09:00 yönetici özeti e-postası
    public bool RequireMfa { get; set; }                  // açıksa herkes iki adımlı doğrulama kurmadan çalışamaz
    // Saklama politikası (KVKK: "amaç için gerekli süre kadar"). Denetim kaydı varsayılan 2 yıl;
    // kapanmış talep içerikleri istenirse N gün sonra anonimleştirilir (sayılar ve raporlar kalır, metin ve ekler silinir).
    public int AuditRetentionDays { get; set; } = 730;
    public int? TicketRetentionDays { get; set; }
    // Saklama politikası eski denetim kayıtlarını sildiğinde zincirin kaldığı yer (doğrulama buradan başlar)
    public long AuditPrunedThroughSeq { get; set; }
    public string? AuditPrunedHash { get; set; }
    public DateTime? LastDigestAt { get; set; }           // son gönderim (aynı hafta tekrar gitmesin)
}

// Otomasyon kuralı: "ŞU olursa ŞUNU yap". Yeni ticket açılınca (portal veya e-posta) sırayla çalışır.
// Boş koşul = her ticket'a uyar. Koşullar VE ile bağlanır; anahtar kelimelerden biri geçmesi yeterli.
public class AutomationRule : ITenantEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public string Name { get; set; } = "";
    public bool Enabled { get; set; } = true;
    public int SortOrder { get; set; }

    // ---- Koşullar ----
    public string? WhenCategory { get; set; }
    public string? WhenPriority { get; set; }
    public string? WhenKeywords { get; set; }        // virgülle: "vpn, uzak bağlantı"
    public string? WhenSenderDomain { get; set; }    // ör. "anka.com" (e-postayla gelenler dahil)

    // ---- Eylemler ----
    public Guid? SetAssigneeId { get; set; }
    public string? SetPriority { get; set; }
    public string? SetCategory { get; set; }
    public bool NotifyManagers { get; set; }
    public bool StopProcessing { get; set; }         // bu kural çalışırsa sonrakilere bakma

    public int RunCount { get; set; }
    public DateTime? LastRunAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public static class IncidentStatus
{
    public const string Active = "active";
    public const string Resolved = "resolved";
}

// Büyük olay: aynı sorun için açılan çok sayıda ticket tek çatı altında toplanır
public class Incident : ITenantEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public string Severity { get; set; } = "High";
    public string Status { get; set; } = IncidentStatus.Active;
    public Guid CreatedById { get; set; }
    public Guid? OwnerId { get; set; }
    public string? ResolutionNote { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ResolvedAt { get; set; }
}

// Asistana sorulan her soru: cevaplanamayanlar "bilgi boşluğu radarı"nı besler
public class AssistantQuery : ITenantEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid UserId { get; set; }
    public string Question { get; set; } = "";
    public bool Answered { get; set; }
    public Guid? DraftArticleId { get; set; }  // bu soru için taslak yazıldıysa radar tekrar göstermesin
    // Sohbet geçmişi ve kalite ölçümü. Outcome: AssistantOutcome; Sources: cevabın dayandığı kaynakların kısa JSON listesi
    public Guid? ConversationId { get; set; }
    public string? Answer { get; set; }
    public string? Outcome { get; set; }
    public string? Sources { get; set; }
    public int? LatencyMs { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public static class AssistantOutcome
{
    public const string Answered = "answered";          // kaynağa dayalı cevap verildi
    public const string Insufficient = "insufficient";  // ilgili belge var ama cevabı içermiyor
    public const string NoSource = "no_source";         // konuyla ilgili kaynak yok
    public const string Conflict = "conflict";          // kaynaklar farklı bilgi veriyor
    public const string Blocked = "blocked";            // talimat enjeksiyonu / başka firmanın verisi
    public const string Error = "error";                // arama servisi çalışmıyor
}

// Kim görebilir: herkes ya da yalnızca destek ekibi
public static class AccessScopes
{
    public const string Everyone = "everyone", Support = "support";
    public static readonly string[] All = { Everyone, Support };
}

// Bilgi bankasına yüklenen belge. Metni bölümler hâlinde Articles'ta durur (Article.DocumentId); dosyanın kendisi saklanmaz.
public class KbDocument : ITenantEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public string FileName { get; set; } = "";
    public string ContentHash { get; set; } = "";   // SHA-256: aynı dosya ikinci kez yüklenmesin
    public long Size { get; set; }
    public int? Pages { get; set; }
    public int SectionCount { get; set; }
    public string Status { get; set; } = KbDocumentStatus.Ready;
    public string? Error { get; set; }              // okunamadıysa nedeni (kullanıcıya gösterilebilir)
    public string Category { get; set; } = "Diğer";
    public string AccessScope { get; set; } = AccessScopes.Everyone;
    public bool Published { get; set; }
    public int Version { get; set; } = 1;
    public Guid? CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }
}

public static class KbDocumentStatus
{
    public const string Ready = "ready", Failed = "failed";
}

public class Article : ITenantEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public string Title { get; set; } = "";
    public string Body { get; set; } = "";
    public string Category { get; set; } = "Diğer";
    public bool Published { get; set; } = true;
    public Guid? SourceTicketId { get; set; }  // çözülen ticket'tan üretildiyse
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    // Yönetim bilgileri: kim yazdı/değiştirdi, kaçıncı sürüm, etiketler, okunma, arşiv (silinen makale geri alınabilir)
    public Guid? CreatedBy { get; set; }
    public Guid? UpdatedBy { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public int Version { get; set; } = 1;
    public string[] Tags { get; set; } = Array.Empty<string>();
    public int ViewCount { get; set; }
    public bool Archived { get; set; }
    public DateTime? ArchivedAt { get; set; }
    public Guid? ArchivedBy { get; set; }
    public string AccessScope { get; set; } = AccessScopes.Everyone;
    // Yüklenen belgeden geldiyse: hangi belgenin hangi bölümü, hangi sayfada başlıyor
    public Guid? DocumentId { get; set; }
    public string? DocumentName { get; set; }
    public string? SectionTitle { get; set; }
    public int? PageNumber { get; set; }
}

// Makalenin eski sürümleri: her düzenlemeden önce önceki hal saklanır, istenirse geri yüklenir
public class ArticleRevision : ITenantEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid ArticleId { get; set; }
    public int Version { get; set; }
    public string Title { get; set; } = "";
    public string Body { get; set; } = "";
    public string Category { get; set; } = "";
    public string[] Tags { get; set; } = Array.Empty<string>();
    public Guid? EditedBy { get; set; }
    public DateTime EditedAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class KbFeedback : ITenantEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid UserId { get; set; }
    public Guid? ArticleId { get; set; }
    public bool Solved { get; set; }
    public string Source { get; set; } = "article";   // article | wizard | assistant
    public int? StepsTried { get; set; }               // sihirbazda kaç adım denendi
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public static class SprintStatus
{
    public const string Planned = "planned";
    public const string Active = "active";
    public const string Closed = "closed";
}

public class Sprint : ITenantEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid ProjectId { get; set; }
    public string Name { get; set; } = "";
    public string Goal { get; set; } = "";
    public string Status { get; set; } = SprintStatus.Planned;
    public DateTime? StartDate { get; set; }
    public DateTime? EndDate { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

// Kim, neyi, ne zaman değiştirdi
public class ActivityLog : ITenantEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid? ProjectId { get; set; }
    public Guid? WorkItemId { get; set; }
    public Guid UserId { get; set; }
    public string Action { get; set; } = "";     // created, status, assignee, comment, updated, sprint
    public string? Field { get; set; }
    public string? OldValue { get; set; }
    public string? NewValue { get; set; }
    public DateTime At { get; set; } = DateTime.UtcNow;
}

public class Notification : ITenantEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid UserId { get; set; }             // bildirimi alan
    public string Title { get; set; } = "";
    public string Body { get; set; } = "";
    public string? Link { get; set; }            // frontend adresi, ör. /projects/ANK?item=ANK-3
    public bool IsRead { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public static class LinkTypes
{
    public const string Blocks = "blocks";       // kaynak, hedefi engeller
    public const string Relates = "relates";     // ilişkili
    public const string Duplicates = "duplicates"; // kaynak, hedefin kopyası
    public static readonly string[] All = { Blocks, Relates, Duplicates };
}

public class WorkItemLink : ITenantEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid SourceId { get; set; }
    public Guid TargetId { get; set; }
    public string Type { get; set; } = LinkTypes.Relates;
    public Guid CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

// "Bana atanan açık buglar" gibi kaydedilmiş liste/pano filtreleri
public class SavedFilter : ITenantEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid ProjectId { get; set; }
    public Guid OwnerId { get; set; }
    public string Name { get; set; } = "";
    public string Query { get; set; } = "{}";   // filtre alanları (JSON)
    public bool Shared { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class Attachment : ITenantEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid? WorkItemId { get; set; }
    public Guid? TicketId { get; set; }
    public string FileName { get; set; } = "";
    public string ContentType { get; set; } = "application/octet-stream";
    public long Size { get; set; }
    public string StoredName { get; set; } = "";  // diskteki adı
    public Guid UploadedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

// Hazır yanıt: destek ekibinin sık yazdığı cevaplar. {ad}, {ticket}, {benim_adim} yer tutucuları doldurulur.
public class CannedResponse : ITenantEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public string Title { get; set; } = "";
    public string Body { get; set; } = "";
    public string? Category { get; set; }
    public Guid CreatedBy { get; set; }
    public bool Shared { get; set; } = true;     // tüm destek ekibi kullanır (değilse sadece oluşturan)
    public int UsageCount { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public static class AssignmentModes
{
    public const string Off = "off";
    public const string Suggest = "suggest";
    public const string Auto = "auto";
    public static readonly string[] All = { Off, Suggest, Auto };
}

// İzin / yokluk (izinli kişiye iş atanmaz). Tarihler gün olarak, iki uç dahil.
public class UserAbsence : ITenantEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid UserId { get; set; }
    public DateTime From { get; set; }
    public DateTime To { get; set; }
    public string Reason { get; set; } = "İzin";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

// Her atama kararının kaydı: ne önerildi, neden, ne oldu. Ölçüm ve hesap verebilirlik için.
public class AssignmentDecision : ITenantEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid ProjectId { get; set; }
    public Guid WorkItemId { get; set; }
    public string Mode { get; set; } = "suggest";          // suggest | auto | distribute
    public Guid? RecommendedId { get; set; }               // en yüksek puanlı aday (yoksa null)
    public double? Score { get; set; }                     // önerilen kişinin mutlak puanı (0–1)
    public double? RunnerUpScore { get; set; }             // ikinci adayın puanı (fark kararı için)
    public string Reasons { get; set; } = "[]";            // önerilen kişi için gerekçeler (JSON dizi)
    public string Candidates { get; set; } = "[]";         // tüm adaylar ve elenenler (JSON)
    public string Outcome { get; set; } = AssignmentOutcomes.Pending;
    public Guid? FinalAssigneeId { get; set; }
    public Guid? DecidedById { get; set; }                 // null = sistem
    public bool ChangedLater { get; set; }                 // kabul/otomatik atamadan sonra başka birine verildi ya da geri alındı
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ResolvedAt { get; set; }
}

public static class AssignmentOutcomes
{
    public const string Pending = "pending";      // öneri gösterildi, henüz karar yok
    public const string Accepted = "accepted";    // önerilen kişi atandı
    public const string Overridden = "overridden"; // başka biri atandı
    public const string Auto = "auto";            // sistem atadı
    public const string Undone = "undone";        // otomatik atama geri alındı
}
