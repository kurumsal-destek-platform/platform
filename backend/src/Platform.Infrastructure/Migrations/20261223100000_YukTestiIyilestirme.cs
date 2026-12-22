using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Platform.Infrastructure.Migrations
{
    // Yük testinde bulunan: "takip ettiğim talepler" sorgusu tüm tabloyu tarıyordu → dizi (GIN) indeksi
    [DbContext(typeof(AppDbContext))]
    [Migration("20261223100000_YukTestiIyilestirme")]
    public partial class YukTestiIyilestirme : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(name: "IX_Tickets_Watchers", table: "Tickets", column: "Watchers").Annotation("Npgsql:IndexMethod", "gin");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(name: "IX_Tickets_Watchers", table: "Tickets");
        }
    }
}
