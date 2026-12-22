using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Platform.Infrastructure;

// Satır düzeyi güvenlik (PostgreSQL RLS) — derinlemesine savunma, ikinci kat.
//
// Birinci kat EF Core sorgu filtresidir (HasQueryFilter: TenantId == oturumdaki firma). Kodda bir hata olursa
// (filtre unutulursa, IgnoreQueryFilters yanlış yerde kullanılırsa, elle SQL yazılırsa) o kat aşılır.
// İkinci kat veritabanının kendisidir: oturum açmış her istek bağlantıyı kısıtlı "esenn_app" rolüne geçirir ve
// app.tenant_id ayarını yazar; tablolardaki politika yalnızca o firmanın satırlarını gösterir/yazdırır.
//
// Sistem işleri (giriş, kayıt, arka plan görevleri, migration) firma bilmeden çalışır ve kendi rolüyle bağlanır.
// Oturum açmış bir istek içinde firmalar arası bakması gereken nadir yer (e-posta benzersizliği gibi) bunu
// AsSystemAsync ile AÇIKÇA ister; kodda aranabilir ve denetlenebilir (docs/RLS.md).
public sealed class TenantRlsInterceptor : DbConnectionInterceptor
{
    public const string AppRole = "esenn_app";

    // TenantId sütunu olan her tabloya firma politikası (idempotent). Migration'da ve her açılışta çalışır:
    // sonradan eklenen tablolar da kendiliğinden korunur.
    public const string PolicySql = """
        DO $$
        DECLARE t text;
        BEGIN
          FOR t IN SELECT c.table_name FROM information_schema.columns c
                   JOIN information_schema.tables tb ON tb.table_schema = c.table_schema AND tb.table_name = c.table_name
                   WHERE c.table_schema = 'public' AND c.column_name = 'TenantId' AND tb.table_type = 'BASE TABLE'
          LOOP
            EXECUTE format('ALTER TABLE %I ENABLE ROW LEVEL SECURITY', t);
            EXECUTE format('DROP POLICY IF EXISTS esenn_firma ON %I', t);
            EXECUTE format('CREATE POLICY esenn_firma ON %I USING ("TenantId" = NULLIF(current_setting(''app.tenant_id'', true), '''')::uuid) '
                           'WITH CHECK ("TenantId" = NULLIF(current_setting(''app.tenant_id'', true), '''')::uuid)', t);
          END LOOP;
          -- Firmalar tablosu: kullanıcı yalnızca kendi firmasını görür
          ALTER TABLE "Tenants" ENABLE ROW LEVEL SECURITY;
          DROP POLICY IF EXISTS esenn_firma ON "Tenants";
          CREATE POLICY esenn_firma ON "Tenants" USING ("Id" = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
        END $$;
        """;

    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
    {
        if (eventData.Context is AppDbContext db && db.Database.IsRelational())
            Apply(connection, db).GetAwaiter().GetResult();
    }

    public override async Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData, CancellationToken ct = default)
    {
        if (eventData.Context is AppDbContext db && db.Database.IsRelational())
            await Apply(connection, db, ct);
    }

    internal static async Task Apply(DbConnection connection, AppDbContext db, CancellationToken ct = default)
    {
        await using var cmd = connection.CreateCommand();
        var tenant = db.RlsTenant;
        if (tenant is Guid t)
        {
            cmd.CommandText = $"SET ROLE {AppRole}; SELECT set_config('app.tenant_id', @t, false);";
            var p = cmd.CreateParameter();
            p.ParameterName = "t";
            p.Value = t.ToString();
            cmd.Parameters.Add(p);
        }
        else
        {
            cmd.CommandText = "RESET ROLE; SELECT set_config('app.tenant_id', '', false);";
        }
        await cmd.ExecuteNonQueryAsync(ct);
    }
}

public partial class AppDbContext
{
    private int _systemDepth;

    // Veritabanı düzeyinde uygulanan firma: sistem kapsamında ya da oturum yoksa null (kısıtsız bağlantı)
    public Guid? RlsTenant => _systemDepth > 0 ? null : CurrentTenantId;

    public bool InSystemScope => _systemDepth > 0;

    // Oturum açmış bir istek içinde firmalar arası bakmak gerektiğinde (ör. e-posta tüm sistemde benzersiz mi?).
    // Kullanıldığı her yer bilinçli bir karardır; sonuç firmaya özel veri döndürmemeli (evet/hayır gibi).
    public async Task<T> AsSystemAsync<T>(Func<Task<T>> work, CancellationToken ct = default)
    {
        _systemDepth++;
        try
        {
            await ReapplyIfOpenAsync(ct);
            return await work();
        }
        finally
        {
            _systemDepth--;
            await ReapplyIfOpenAsync(ct);
        }
    }

    private async Task ReapplyIfOpenAsync(CancellationToken ct)
    {
        if (!Database.IsRelational()) return;
        var conn = Database.GetDbConnection();
        if (conn.State == System.Data.ConnectionState.Open) await TenantRlsInterceptor.Apply(conn, this, ct);
    }
}
