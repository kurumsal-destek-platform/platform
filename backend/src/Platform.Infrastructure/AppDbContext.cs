using Microsoft.EntityFrameworkCore;
using Platform.Application;
using Platform.Domain;

namespace Platform.Infrastructure;

public partial class AppDbContext : DbContext
{
    private readonly ITenantProvider _tenant;

    public AppDbContext(DbContextOptions<AppDbContext> options, ITenantProvider tenant) : base(options)
    {
        _tenant = tenant;
    }

    // Query filter'lar her sorguda bu değeri okur.
    public Guid? CurrentTenantId => _tenant.TenantId;

    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<User> Users => Set<User>();
    public DbSet<Project> Projects => Set<Project>();
    public DbSet<ProjectMember> ProjectMembers => Set<ProjectMember>();
    public DbSet<WorkItem> WorkItems => Set<WorkItem>();
    public DbSet<Comment> Comments => Set<Comment>();
    public DbSet<Ticket> Tickets => Set<Ticket>();
    public DbSet<Article> Articles => Set<Article>();
    public DbSet<KbDocument> KbDocuments => Set<KbDocument>();
    public DbSet<KbFeedback> KbFeedbacks => Set<KbFeedback>();
    public DbSet<Sprint> Sprints => Set<Sprint>();
    public DbSet<ActivityLog> ActivityLogs => Set<ActivityLog>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<WorkItemLink> WorkItemLinks => Set<WorkItemLink>();
    public DbSet<SavedFilter> SavedFilters => Set<SavedFilter>();
    public DbSet<Attachment> Attachments => Set<Attachment>();
    public DbSet<AuthToken> AuthTokens => Set<AuthToken>();
    public DbSet<UserSession> UserSessions => Set<UserSession>();
    public DbSet<SsoConfig> SsoConfigs => Set<SsoConfig>();
    public DbSet<Problem> Problems => Set<Problem>();
    public DbSet<RequestType> RequestTypes => Set<RequestType>();
    public DbSet<TicketApproval> TicketApprovals => Set<TicketApproval>();
    public DbSet<Incident> Incidents => Set<Incident>();
    public DbSet<AssistantQuery> AssistantQueries => Set<AssistantQuery>();
    public DbSet<SlaPolicy> SlaPolicies => Set<SlaPolicy>();
    public DbSet<TicketMessage> TicketMessages => Set<TicketMessage>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<TenantSettings> TenantSettings => Set<TenantSettings>();
    public DbSet<SlaModel> SlaModels => Set<SlaModel>();
    public DbSet<UserAbsence> UserAbsences => Set<UserAbsence>();
    public DbSet<AssignmentDecision> AssignmentDecisions => Set<AssignmentDecision>();
    public DbSet<AutomationRule> AutomationRules => Set<AutomationRule>();
    public DbSet<CannedResponse> CannedResponses => Set<CannedResponse>();
    public DbSet<ArticleRevision> ArticleRevisions => Set<ArticleRevision>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<ProjectMember>().HasKey(x => new { x.ProjectId, x.UserId });
        b.Entity<Project>().HasIndex(x => new { x.TenantId, x.Key }).IsUnique();
        b.Entity<WorkItem>().HasIndex(x => new { x.TenantId, x.Key }).IsUnique();
        b.Entity<User>().HasIndex(x => x.Email).IsUnique();

        // Çoklu firma izolasyonu: hiçbir sorgu başka firmanın satırını göremez.
        b.Entity<User>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        b.Entity<Project>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        b.Entity<ProjectMember>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        b.Entity<WorkItem>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        b.Entity<Comment>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        b.Entity<Ticket>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        b.Entity<SlaModel>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        b.Entity<UserAbsence>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        b.Entity<Tenant>().HasIndex(x => x.JoinCodeHash).IsUnique().HasFilter("\"JoinCodeHash\" IS NOT NULL");
        b.Entity<UserAbsence>().HasIndex(x => new { x.UserId, x.From });
        b.Entity<AssignmentDecision>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        b.Entity<AssignmentDecision>().HasIndex(x => new { x.WorkItemId, x.CreatedAt });
        b.Entity<AssignmentDecision>().HasIndex(x => new { x.ProjectId, x.CreatedAt });

        b.Entity<SlaModel>().HasIndex(x => new { x.TenantId, x.TrainedAt });
        b.Entity<Article>().HasQueryFilter(e => e.TenantId == CurrentTenantId && !e.Archived);   // arşivdekiler sadece arşiv ekranında (IgnoreQueryFilters)
        b.Entity<Article>().HasIndex(x => x.DocumentId);
        b.Entity<KbDocument>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        // Aynı dosya aynı firmada iki kez işlenemez; aynı anda iki yükleme gelse bile veritabanı ikincisini reddeder
        b.Entity<KbDocument>().HasIndex(x => new { x.TenantId, x.ContentHash }).IsUnique().HasFilter("\"Status\" = 'ready'");
        b.Entity<KbDocument>().Property(x => x.ContentHash).HasMaxLength(64);
        b.Entity<KbFeedback>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        b.Entity<Sprint>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        b.Entity<ActivityLog>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        b.Entity<Notification>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        b.Entity<WorkItemLink>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        b.Entity<SavedFilter>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        b.Entity<Attachment>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        b.Entity<Incident>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        b.Entity<AssistantQuery>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        b.Entity<AssistantQuery>().HasIndex(x => new { x.UserId, x.ConversationId });
        b.Entity<SlaPolicy>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        b.Entity<TicketMessage>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        b.Entity<TicketMessage>().HasIndex(x => x.TicketId);
        b.Entity<AuditLog>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        b.Entity<AuditLog>().HasIndex(x => new { x.TenantId, x.At });
        b.Entity<AuditLog>().HasIndex(x => new { x.TenantId, x.Seq }).IsUnique().HasFilter("\"Seq\" > 0");   // aynı sıra no iki kez verilemez
        b.Entity<AuditLog>().Property(x => x.PrevHash).HasMaxLength(64);
        b.Entity<AuditLog>().Property(x => x.Hash).HasMaxLength(64);
        b.Entity<TenantSettings>().Property(x => x.AuditPrunedHash).HasMaxLength(64);
        b.Entity<TenantSettings>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        b.Entity<AutomationRule>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        b.Entity<CannedResponse>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        b.Entity<ArticleRevision>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        b.Entity<ArticleRevision>().HasIndex(e => new { e.ArticleId, e.Version });
        b.Entity<WorkItemLink>().HasIndex(x => x.SourceId);
        b.Entity<AuthToken>().HasIndex(x => x.TokenHash).IsUnique();
        b.Entity<UserSession>().HasIndex(x => x.CurrentHash).IsUnique();
        b.Entity<UserSession>().HasIndex(x => x.PreviousHash);
        b.Entity<UserSession>().HasIndex(x => x.UserId);
        b.Entity<WorkItemLink>().HasIndex(x => x.TargetId);
        b.Entity<ActivityLog>().HasIndex(x => x.WorkItemId);
        b.Entity<Notification>().HasIndex(x => new { x.UserId, x.IsRead });
        b.Entity<RequestType>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        b.Entity<SsoConfig>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        b.Entity<Problem>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        b.Entity<Problem>().HasIndex(x => new { x.TenantId, x.Number }).IsUnique();
        b.Entity<Ticket>().HasIndex(x => x.ProblemId);
        // Performans: liste, filtre ve raporların sık kullandığı alanlar (PostgreSQL yabancı anahtarlara kendiliğinden indeks açmaz)
        b.Entity<Ticket>().HasIndex(x => new { x.TenantId, x.CreatedAt });
        b.Entity<Ticket>().HasIndex(x => new { x.TenantId, x.Status });
        b.Entity<Ticket>().HasIndex(x => x.AssigneeId);
        b.Entity<Ticket>().HasIndex(x => x.ReporterId);
        // "Takip ettiklerim": sadece takipçisi olan talepler. Dizi (GIN) indeksi satır düzeyi güvenlik altında kullanılamıyor (docs/YUK-TESTI.md)
        b.Entity<Ticket>().HasIndex(x => x.TenantId, "IX_Tickets_TenantId_Takipcili").HasFilter("cardinality(\"Watchers\") > 0");
        b.Entity<WorkItem>().HasIndex(x => x.ProjectId);
        b.Entity<Comment>().HasIndex(x => x.WorkItemId);
        b.Entity<Attachment>().HasIndex(x => x.TicketId);
        b.Entity<Attachment>().HasIndex(x => x.WorkItemId);
        b.Entity<Article>().HasIndex(x => x.TenantId);
        b.Entity<SsoConfig>().HasIndex(x => x.TenantId).IsUnique();
        b.Entity<User>().HasIndex(x => x.SsoSubject);
        b.Entity<TicketApproval>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        b.Entity<TicketApproval>().HasIndex(x => x.TicketId);
        b.Entity<TicketApproval>().HasIndex(x => new { x.ApproverId, x.Status });
        b.Entity<TicketApproval>().HasIndex(x => x.TokenHash);
    }

    // Yeni kayıtlara TenantId'yi otomatik yazar; geliştirici unutsa bile.
    public override async Task<int> SaveChangesAsync(CancellationToken ct = default)
    {
        if (CurrentTenantId is Guid tid)
        {
            foreach (var e in ChangeTracker.Entries<ITenantEntity>())
                if (e.State == EntityState.Added && e.Entity.TenantId == Guid.Empty)
                    e.Entity.TenantId = tid;
        }
        // Denetim kaydı eklendiyse: zincire bağla (firma kilidi işlem süresince tutulur)
        if (!ChangeTracker.Entries<AuditLog>().Any(e => e.State == EntityState.Added)) return await base.SaveChangesAsync(ct);
        if (!Database.IsRelational() || Database.CurrentTransaction is not null)
        {
            await AuditChain.SealPendingAsync(this, ct);
            return await base.SaveChangesAsync(ct);
        }
        await using var tx = await Database.BeginTransactionAsync(ct);
        await AuditChain.SealPendingAsync(this, ct);
        var n = await base.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return n;
    }

    public override int SaveChanges() => SaveChangesAsync().GetAwaiter().GetResult();
}
