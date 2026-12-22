using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Platform.Infrastructure.Migrations
{
    // Talep türleri (form + onay adımları) ve taleplerin onay kayıtları
    [DbContext(typeof(AppDbContext))]
    [Migration("20261222090000_TalepTurleriOnay")]
    public partial class TalepTurleriOnay : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(name: "RequestTypeId", table: "Tickets", type: "uuid", nullable: true);
            migrationBuilder.AddColumn<string>(name: "FormData", table: "Tickets", type: "text", nullable: true);
            migrationBuilder.AddColumn<string>(name: "ApprovalStatus", table: "Tickets", type: "text", nullable: true);

            migrationBuilder.CreateTable(
                name: "RequestTypes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    Description = table.Column<string>(type: "text", nullable: true),
                    Icon = table.Column<string>(type: "text", nullable: false),
                    Category = table.Column<string>(type: "text", nullable: false),
                    Priority = table.Column<string>(type: "text", nullable: false),
                    FormSchema = table.Column<string>(type: "text", nullable: false),
                    ApprovalSteps = table.Column<string>(type: "text", nullable: false),
                    Active = table.Column<bool>(type: "boolean", nullable: false),
                    SortOrder = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table => table.PrimaryKey("PK_RequestTypes", x => x.Id));

            migrationBuilder.CreateTable(
                name: "TicketApprovals",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    TicketId = table.Column<Guid>(type: "uuid", nullable: false),
                    Step = table.Column<int>(type: "integer", nullable: false),
                    Label = table.Column<string>(type: "text", nullable: false),
                    ApproverId = table.Column<Guid>(type: "uuid", nullable: true),
                    ApproverRole = table.Column<string>(type: "text", nullable: true),
                    Status = table.Column<string>(type: "text", nullable: false),
                    DecidedById = table.Column<Guid>(type: "uuid", nullable: true),
                    Note = table.Column<string>(type: "text", nullable: true),
                    DecidedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    TokenHash = table.Column<string>(type: "text", nullable: true),
                    TokenExpiresAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table => table.PrimaryKey("PK_TicketApprovals", x => x.Id));

            migrationBuilder.CreateIndex(name: "IX_TicketApprovals_TicketId", table: "TicketApprovals", column: "TicketId");
            migrationBuilder.CreateIndex(name: "IX_TicketApprovals_TokenHash", table: "TicketApprovals", column: "TokenHash");
            migrationBuilder.CreateIndex(name: "IX_TicketApprovals_ApproverId_Status", table: "TicketApprovals", columns: new[] { "ApproverId", "Status" });
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "TicketApprovals");
            migrationBuilder.DropTable(name: "RequestTypes");
            migrationBuilder.DropColumn(name: "RequestTypeId", table: "Tickets");
            migrationBuilder.DropColumn(name: "FormData", table: "Tickets");
            migrationBuilder.DropColumn(name: "ApprovalStatus", table: "Tickets");
        }
    }
}
