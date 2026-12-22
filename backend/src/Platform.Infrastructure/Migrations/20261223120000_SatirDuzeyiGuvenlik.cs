using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Platform.Infrastructure.Migrations
{
    // Satır düzeyi güvenlik (RLS): TenantId sütunu olan her tabloda yalnızca app.tenant_id firmasının satırları.
    // Politika, oturum açmış isteklerin geçtiği kısıtlı "esenn_app" rolüne uygulanır (TenantRlsInterceptor).
    // Tablo sahibi ve sistem işleri RLS'e takılmaz (FORCE kullanılmaz): giriş, kayıt, arka plan görevleri firma bilmeden çalışır.
    [DbContext(typeof(AppDbContext))]
    [Migration("20261223120000_SatirDuzeyiGuvenlik")]
    public partial class SatirDuzeyiGuvenlik : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                  IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'esenn_app') THEN
                    CREATE ROLE esenn_app NOLOGIN NOSUPERUSER NOBYPASSRLS NOINHERIT;
                  END IF;
                END $$;
                GRANT esenn_app TO CURRENT_USER;
                GRANT USAGE ON SCHEMA public TO esenn_app;
                GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO esenn_app;
                GRANT USAGE, SELECT, UPDATE ON ALL SEQUENCES IN SCHEMA public TO esenn_app;
                ALTER DEFAULT PRIVILEGES IN SCHEMA public GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO esenn_app;
                ALTER DEFAULT PRIVILEGES IN SCHEMA public GRANT USAGE, SELECT, UPDATE ON SEQUENCES TO esenn_app;
                """);
            migrationBuilder.Sql(TenantRlsInterceptor.PolicySql);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$
                DECLARE t text;
                BEGIN
                  FOR t IN SELECT tablename FROM pg_policies WHERE policyname = 'esenn_firma' AND schemaname = 'public'
                  LOOP
                    EXECUTE format('DROP POLICY esenn_firma ON %I', t);
                    EXECUTE format('ALTER TABLE %I DISABLE ROW LEVEL SECURITY', t);
                  END LOOP;
                END $$;
                """);
        }
    }
}
