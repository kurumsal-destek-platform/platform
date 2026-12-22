using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Platform.Infrastructure.Migrations
{
    // Performans indeksleri + saklama politikası (denetim kaydı ve kapanmış talep içerikleri)
    [DbContext(typeof(AppDbContext))]
    [Migration("20261222180000_Saglamlastirma")]
    public partial class Saglamlastirma : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(name: "AuditRetentionDays", table: "TenantSettings", type: "integer", nullable: false, defaultValue: 730);
            migrationBuilder.AddColumn<int>(name: "TicketRetentionDays", table: "TenantSettings", type: "integer", nullable: true);
            migrationBuilder.AddColumn<DateTime>(name: "RedactedAt", table: "Tickets", type: "timestamp with time zone", nullable: true);

            migrationBuilder.CreateIndex(name: "IX_Tickets_TenantId_CreatedAt", table: "Tickets", columns: new[] { "TenantId", "CreatedAt" });
            migrationBuilder.CreateIndex(name: "IX_Tickets_TenantId_Status", table: "Tickets", columns: new[] { "TenantId", "Status" });
            migrationBuilder.CreateIndex(name: "IX_Tickets_AssigneeId", table: "Tickets", column: "AssigneeId");
            migrationBuilder.CreateIndex(name: "IX_Tickets_ReporterId", table: "Tickets", column: "ReporterId");
            migrationBuilder.CreateIndex(name: "IX_WorkItems_ProjectId", table: "WorkItems", column: "ProjectId");
            migrationBuilder.CreateIndex(name: "IX_Comments_WorkItemId", table: "Comments", column: "WorkItemId");
            migrationBuilder.CreateIndex(name: "IX_Attachments_TicketId", table: "Attachments", column: "TicketId");
            migrationBuilder.CreateIndex(name: "IX_Attachments_WorkItemId", table: "Attachments", column: "WorkItemId");
            migrationBuilder.CreateIndex(name: "IX_Articles_TenantId", table: "Articles", column: "TenantId");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var (ix, table) in new[] { ("IX_Tickets_TenantId_CreatedAt", "Tickets"), ("IX_Tickets_TenantId_Status", "Tickets"), ("IX_Tickets_AssigneeId", "Tickets"),
                ("IX_Tickets_ReporterId", "Tickets"), ("IX_WorkItems_ProjectId", "WorkItems"), ("IX_Comments_WorkItemId", "Comments"),
                ("IX_Attachments_TicketId", "Attachments"), ("IX_Attachments_WorkItemId", "Attachments"), ("IX_Articles_TenantId", "Articles") })
                migrationBuilder.DropIndex(name: ix, table: table);
            migrationBuilder.DropColumn(name: "AuditRetentionDays", table: "TenantSettings");
            migrationBuilder.DropColumn(name: "TicketRetentionDays", table: "TenantSettings");
            migrationBuilder.DropColumn(name: "RedactedAt", table: "Tickets");
        }
    }
}
