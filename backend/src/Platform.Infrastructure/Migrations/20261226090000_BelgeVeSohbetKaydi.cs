using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Platform.Infrastructure.Migrations
{
    // Yüklenen belgeler, makalenin belge/sayfa/erişim bilgisi ve asistan sohbet kaydı.
    // Yalnızca ekleme yapar: mevcut satırlar değişmez, eski makaleler herkese açık kalır.
    [DbContext(typeof(AppDbContext))]
    [Migration("20261226090000_BelgeVeSohbetKaydi")]
    public partial class BelgeVeSohbetKaydi : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "KbDocuments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    FileName = table.Column<string>(type: "text", nullable: false),
                    ContentHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Size = table.Column<long>(type: "bigint", nullable: false),
                    Pages = table.Column<int>(type: "integer", nullable: true),
                    SectionCount = table.Column<int>(type: "integer", nullable: false),
                    Status = table.Column<string>(type: "text", nullable: false),
                    Error = table.Column<string>(type: "text", nullable: true),
                    Category = table.Column<string>(type: "text", nullable: false),
                    AccessScope = table.Column<string>(type: "text", nullable: false),
                    Published = table.Column<bool>(type: "boolean", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                },
                constraints: table => table.PrimaryKey("PK_KbDocuments", x => x.Id));
            migrationBuilder.CreateIndex(name: "IX_KbDocuments_TenantId_ContentHash", table: "KbDocuments",
                columns: new[] { "TenantId", "ContentHash" }, unique: true, filter: "\"Status\" = 'ready'");

            migrationBuilder.AddColumn<string>(name: "AccessScope", table: "Articles", type: "text", nullable: false, defaultValue: "everyone");
            migrationBuilder.AddColumn<Guid>(name: "DocumentId", table: "Articles", type: "uuid", nullable: true);
            migrationBuilder.AddColumn<string>(name: "DocumentName", table: "Articles", type: "text", nullable: true);
            migrationBuilder.AddColumn<string>(name: "SectionTitle", table: "Articles", type: "text", nullable: true);
            migrationBuilder.AddColumn<int>(name: "PageNumber", table: "Articles", type: "integer", nullable: true);
            migrationBuilder.CreateIndex(name: "IX_Articles_DocumentId", table: "Articles", column: "DocumentId");

            migrationBuilder.AddColumn<Guid>(name: "ConversationId", table: "AssistantQueries", type: "uuid", nullable: true);
            migrationBuilder.AddColumn<string>(name: "Answer", table: "AssistantQueries", type: "text", nullable: true);
            migrationBuilder.AddColumn<string>(name: "Outcome", table: "AssistantQueries", type: "text", nullable: true);
            migrationBuilder.AddColumn<string>(name: "Sources", table: "AssistantQueries", type: "text", nullable: true);
            migrationBuilder.AddColumn<int>(name: "LatencyMs", table: "AssistantQueries", type: "integer", nullable: true);
            migrationBuilder.CreateIndex(name: "IX_AssistantQueries_UserId_ConversationId", table: "AssistantQueries",
                columns: new[] { "UserId", "ConversationId" });

            // Yeni tablo da satır düzeyi güvenlik altına girsin
            migrationBuilder.Sql("GRANT SELECT, INSERT, UPDATE, DELETE ON \"KbDocuments\" TO esenn_app;");
            migrationBuilder.Sql(TenantRlsInterceptor.PolicySql);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "KbDocuments");
            migrationBuilder.DropIndex(name: "IX_Articles_DocumentId", table: "Articles");
            foreach (var c in new[] { "AccessScope", "DocumentId", "DocumentName", "SectionTitle", "PageNumber" })
                migrationBuilder.DropColumn(name: c, table: "Articles");
            migrationBuilder.DropIndex(name: "IX_AssistantQueries_UserId_ConversationId", table: "AssistantQueries");
            foreach (var c in new[] { "ConversationId", "Answer", "Outcome", "Sources", "LatencyMs" })
                migrationBuilder.DropColumn(name: c, table: "AssistantQueries");
        }
    }
}
