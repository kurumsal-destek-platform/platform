using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Platform.Infrastructure.Migrations
{
    // İki adımlı doğrulama (TOTP): kullanıcı alanları + firma politikası "MFA zorunlu"
    [DbContext(typeof(AppDbContext))]
    [Migration("20261205090000_IkiAdimliDogrulama")]
    public partial class IkiAdimliDogrulama : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(name: "MfaEnabled", table: "Users", type: "boolean", nullable: false, defaultValue: false);
            migrationBuilder.AddColumn<DateTime>(name: "MfaEnabledAt", table: "Users", type: "timestamp with time zone", nullable: true);
            migrationBuilder.AddColumn<long>(name: "MfaLastStep", table: "Users", type: "bigint", nullable: false, defaultValue: 0L);
            migrationBuilder.AddColumn<string[]>(name: "MfaRecoveryCodes", table: "Users", type: "text[]", nullable: false, defaultValue: new string[0]);
            migrationBuilder.AddColumn<string>(name: "MfaSecret", table: "Users", type: "text", nullable: true);
            migrationBuilder.AddColumn<bool>(name: "RequireMfa", table: "TenantSettings", type: "boolean", nullable: false, defaultValue: false);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "MfaEnabled", table: "Users");
            migrationBuilder.DropColumn(name: "MfaEnabledAt", table: "Users");
            migrationBuilder.DropColumn(name: "MfaLastStep", table: "Users");
            migrationBuilder.DropColumn(name: "MfaRecoveryCodes", table: "Users");
            migrationBuilder.DropColumn(name: "MfaSecret", table: "Users");
            migrationBuilder.DropColumn(name: "RequireMfa", table: "TenantSettings");
        }
    }
}
