using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Platform.Infrastructure.Migrations
{
    // Okul/kişisel Microsoft hesabıyla grup çalışma alanı: firma türü + katılma kodu
    [DbContext(typeof(AppDbContext))]
    [Migration("20261229100000_CalismaAlani")]
    public partial class CalismaAlani : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(name: "Kind", table: "Tenants", type: "text", nullable: false, defaultValue: "company");
            migrationBuilder.AddColumn<string>(name: "JoinCodeHash", table: "Tenants", type: "text", nullable: true);
            migrationBuilder.AddColumn<DateTime>(name: "JoinCodeCreatedAt", table: "Tenants", type: "timestamp with time zone", nullable: true);
            migrationBuilder.CreateIndex(name: "IX_Tenants_JoinCodeHash", table: "Tenants", column: "JoinCodeHash", unique: true, filter: "\"JoinCodeHash\" IS NOT NULL");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(name: "IX_Tenants_JoinCodeHash", table: "Tenants");
            migrationBuilder.DropColumn(name: "Kind", table: "Tenants");
            migrationBuilder.DropColumn(name: "JoinCodeHash", table: "Tenants");
            migrationBuilder.DropColumn(name: "JoinCodeCreatedAt", table: "Tenants");
        }
    }
}
