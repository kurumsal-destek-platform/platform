using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Platform.Infrastructure.Migrations
{
    // Yük testinde bulunan: satır düzeyi güvenlik açılınca PostgreSQL dizi (GIN) indeksini kullanamıyor ve
    // "takip ettiklerim" tüm tabloyu tarıyordu → yalnızca takipçisi olan talepleri tutan kısmi indeks
    [DbContext(typeof(AppDbContext))]
    [Migration("20261225090000_TakipciIndeksi")]
    public partial class TakipciIndeksi : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(name: "IX_Tickets_Watchers", table: "Tickets");
            migrationBuilder.CreateIndex(name: "IX_Tickets_TenantId_Takipcili", table: "Tickets", column: "TenantId",
                filter: "cardinality(\"Watchers\") > 0");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(name: "IX_Tickets_TenantId_Takipcili", table: "Tickets");
            migrationBuilder.CreateIndex(name: "IX_Tickets_Watchers", table: "Tickets", column: "Watchers").Annotation("Npgsql:IndexMethod", "gin");
        }
    }
}
