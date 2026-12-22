using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Platform.Infrastructure.Migrations
{
    // Değiştirilemez denetim kaydı: sıra no + önceki özet + özet; saklama sonrası zincir başlangıcı
    [DbContext(typeof(AppDbContext))]
    [Migration("20261223090000_DenetimZinciri")]
    public partial class DenetimZinciri : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(name: "Seq", table: "AuditLogs", type: "bigint", nullable: false, defaultValue: 0L);
            migrationBuilder.AddColumn<string>(name: "PrevHash", table: "AuditLogs", type: "character varying(64)", maxLength: 64, nullable: true);
            migrationBuilder.AddColumn<string>(name: "Hash", table: "AuditLogs", type: "character varying(64)", maxLength: 64, nullable: true);
            migrationBuilder.AddColumn<long>(name: "AuditPrunedThroughSeq", table: "TenantSettings", type: "bigint", nullable: false, defaultValue: 0L);
            migrationBuilder.AddColumn<string>(name: "AuditPrunedHash", table: "TenantSettings", type: "character varying(64)", maxLength: 64, nullable: true);
            migrationBuilder.CreateIndex(name: "IX_AuditLogs_TenantId_Seq", table: "AuditLogs", columns: new[] { "TenantId", "Seq" },
                unique: true, filter: "\"Seq\" > 0");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(name: "IX_AuditLogs_TenantId_Seq", table: "AuditLogs");
            migrationBuilder.DropColumn(name: "Seq", table: "AuditLogs");
            migrationBuilder.DropColumn(name: "PrevHash", table: "AuditLogs");
            migrationBuilder.DropColumn(name: "Hash", table: "AuditLogs");
            migrationBuilder.DropColumn(name: "AuditPrunedThroughSeq", table: "TenantSettings");
            migrationBuilder.DropColumn(name: "AuditPrunedHash", table: "TenantSettings");
        }
    }
}
