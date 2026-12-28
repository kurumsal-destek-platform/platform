using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Platform.Infrastructure.Migrations
{
    // Akıllı atama: kişi kapasitesi, izinler, atama kararları, proje atama modu, iş bitiş zamanı
    [DbContext(typeof(AppDbContext))]
    [Migration("20261229090000_AkilliAtama")]
    public partial class AkilliAtama : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(name: "WeeklyCapacityPoints", table: "Users", type: "integer", nullable: false, defaultValue: 10);
            migrationBuilder.AddColumn<string>(name: "AssignmentMode", table: "Projects", type: "text", nullable: false, defaultValue: "suggest");
            migrationBuilder.AddColumn<DateTime>(name: "AutoAssignedAt", table: "WorkItems", type: "timestamp with time zone", nullable: true);
            migrationBuilder.AddColumn<DateTime>(name: "DoneAt", table: "WorkItems", type: "timestamp with time zone", nullable: true);
            // Mevcut bitmiş işler: bitiş anı = son güncelleme
            migrationBuilder.Sql("UPDATE \"WorkItems\" SET \"DoneAt\" = \"UpdatedAt\" WHERE \"Status\" = 'done' AND \"DoneAt\" IS NULL;");

            migrationBuilder.CreateTable(
                name: "UserAbsences",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    From = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    To = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Reason = table.Column<string>(type: "text", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                },
                constraints: table => table.PrimaryKey("PK_UserAbsences", x => x.Id));
            migrationBuilder.CreateIndex(name: "IX_UserAbsences_UserId_From", table: "UserAbsences", columns: new[] { "UserId", "From" });

            migrationBuilder.CreateTable(
                name: "AssignmentDecisions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProjectId = table.Column<Guid>(type: "uuid", nullable: false),
                    WorkItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    Mode = table.Column<string>(type: "text", nullable: false),
                    RecommendedId = table.Column<Guid>(type: "uuid", nullable: true),
                    Score = table.Column<double>(type: "double precision", nullable: true),
                    RunnerUpScore = table.Column<double>(type: "double precision", nullable: true),
                    Reasons = table.Column<string>(type: "text", nullable: false),
                    Candidates = table.Column<string>(type: "text", nullable: false),
                    Outcome = table.Column<string>(type: "text", nullable: false),
                    FinalAssigneeId = table.Column<Guid>(type: "uuid", nullable: true),
                    DecidedById = table.Column<Guid>(type: "uuid", nullable: true),
                    ChangedLater = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ResolvedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                },
                constraints: table => table.PrimaryKey("PK_AssignmentDecisions", x => x.Id));
            migrationBuilder.CreateIndex(name: "IX_AssignmentDecisions_WorkItemId_CreatedAt", table: "AssignmentDecisions", columns: new[] { "WorkItemId", "CreatedAt" });
            migrationBuilder.CreateIndex(name: "IX_AssignmentDecisions_ProjectId_CreatedAt", table: "AssignmentDecisions", columns: new[] { "ProjectId", "CreatedAt" });
            // Yeni tablolar TenantId sütunlu: RLS politikası açılışta kendiliğinden uygulanır (TenantRlsInterceptor.PolicySql);
            // burada da hemen uygulanır ki migration ile açılış arasında korumasız an olmasın.
            migrationBuilder.Sql(TenantRlsInterceptor.PolicySql);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "AssignmentDecisions");
            migrationBuilder.DropTable(name: "UserAbsences");
            migrationBuilder.DropColumn(name: "WeeklyCapacityPoints", table: "Users");
            migrationBuilder.DropColumn(name: "AssignmentMode", table: "Projects");
            migrationBuilder.DropColumn(name: "AutoAssignedAt", table: "WorkItems");
            migrationBuilder.DropColumn(name: "DoneAt", table: "WorkItems");
        }
    }
}
