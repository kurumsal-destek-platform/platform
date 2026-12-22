using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Platform.Infrastructure.Migrations
{
    // SLA ihlali tahmini: firma başına model kayıtları + talepte risk puanı
    [DbContext(typeof(AppDbContext))]
    [Migration("20261223110000_SlaTahmini")]
    public partial class SlaTahmini : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<double>(name: "SlaRisk", table: "Tickets", type: "double precision", nullable: true);
            migrationBuilder.CreateTable(
                name: "SlaModels",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    TrainedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Source = table.Column<string>(type: "text", nullable: false),
                    SampleCount = table.Column<int>(type: "integer", nullable: false),
                    ModelJson = table.Column<string>(type: "text", nullable: false),
                    MetricsJson = table.Column<string>(type: "text", nullable: false),
                },
                constraints: table => table.PrimaryKey("PK_SlaModels", x => x.Id));
            migrationBuilder.CreateIndex(name: "IX_SlaModels_TenantId_TrainedAt", table: "SlaModels", columns: new[] { "TenantId", "TrainedAt" });
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "SlaModels");
            migrationBuilder.DropColumn(name: "SlaRisk", table: "Tickets");
        }
    }
}
