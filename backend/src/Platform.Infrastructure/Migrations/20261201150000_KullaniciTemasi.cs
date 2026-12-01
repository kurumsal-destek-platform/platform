using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Platform.Infrastructure.Migrations
{
    // Kullanıcının seçtiği arayüz teması (renk + açık/koyu). Varsayılan: herkes ESENN temasıyla başlar.
    [DbContext(typeof(AppDbContext))]
    [Migration("20261201150000_KullaniciTemasi")]
    public partial class KullaniciTemasi : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(name: "ThemeColor", table: "Users", type: "text", nullable: false, defaultValue: "esenn");
            migrationBuilder.AddColumn<string>(name: "ThemeMode", table: "Users", type: "text", nullable: false, defaultValue: "system");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "ThemeColor", table: "Users");
            migrationBuilder.DropColumn(name: "ThemeMode", table: "Users");
        }
    }
}
