using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Platform.Infrastructure.Migrations
{
    // Kurumsal giriş (Microsoft Entra ID / OpenID Connect): firma ayarı + kullanıcının sağlayıcıdaki kimliği
    [DbContext(typeof(AppDbContext))]
    [Migration("20261222120000_KurumsalGiris")]
    public partial class KurumsalGiris : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(name: "SsoSubject", table: "Users", type: "text", nullable: true);
            migrationBuilder.CreateIndex(name: "IX_Users_SsoSubject", table: "Users", column: "SsoSubject");

            migrationBuilder.CreateTable(
                name: "SsoConfigs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Enabled = table.Column<bool>(type: "boolean", nullable: false),
                    Provider = table.Column<string>(type: "text", nullable: false),
                    Authority = table.Column<string>(type: "text", nullable: false),
                    ClientId = table.Column<string>(type: "text", nullable: false),
                    ClientSecret = table.Column<string>(type: "text", nullable: true),
                    AllowedDomains = table.Column<string>(type: "text", nullable: false),
                    AutoProvision = table.Column<bool>(type: "boolean", nullable: false),
                    Required = table.Column<bool>(type: "boolean", nullable: false),
                    GroupRoleMap = table.Column<string>(type: "text", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table => table.PrimaryKey("PK_SsoConfigs", x => x.Id));
            migrationBuilder.CreateIndex(name: "IX_SsoConfigs_TenantId", table: "SsoConfigs", column: "TenantId", unique: true);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "SsoConfigs");
            migrationBuilder.DropIndex(name: "IX_Users_SsoSubject", table: "Users");
            migrationBuilder.DropColumn(name: "SsoSubject", table: "Users");
        }
    }
}
