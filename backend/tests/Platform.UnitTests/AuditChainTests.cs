using Platform.Domain;
using Platform.Infrastructure;
using Xunit;

namespace Platform.UnitTests;

public class AuditChainTests
{
    private static readonly Guid Tenant = Guid.Parse("11111111-2222-3333-4444-555555555555");

    private static List<AuditLog> Chain(int n, long startSeq = 0, string? startHash = null)
    {
        var list = new List<AuditLog>();
        var (seq, hash) = (startSeq, startHash ?? AuditChain.Genesis);
        for (var i = 0; i < n; i++)
        {
            var a = new AuditLog
            {
                TenantId = Tenant, UserId = Guid.NewGuid(), UserName = $"Kişi {i}", Action = $"İşlem {i}", Method = "POST",
                Path = $"/api/tickets/{i}", StatusCode = 200, Ip = "10.0.0.1", At = new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc).AddSeconds(i).AddTicks(7),
            };
            AuditChain.Seal(a, seq, hash);
            (seq, hash) = (a.Seq, a.Hash!);
            list.Add(a);
        }
        return list;
    }

    private static AuditChain.Report Verify(IEnumerable<AuditLog> rows, long pruned = 0, string? prunedHash = null)
    {
        var v = new AuditChain.Verifier(pruned, prunedHash);
        foreach (var a in rows.OrderBy(x => x.Seq)) v.Add(a);
        return v.Result();
    }

    [Fact]
    public void Sound_chain_verifies()
    {
        var rows = Chain(25);
        var r = Verify(rows);
        Assert.True(r.Ok);
        Assert.Equal(25L, r.Checked);
        Assert.Equal(1L, r.FirstSeq);
        Assert.Equal(25L, r.LastSeq);
        Assert.Equal(rows[^1].Hash, r.HeadHash);
    }

    [Fact]
    public void Seal_assigns_sequence_and_links_previous_hash()
    {
        var rows = Chain(3);
        Assert.Equal(AuditChain.Genesis, rows[0].PrevHash);
        Assert.Equal(rows[0].Hash, rows[1].PrevHash);
        Assert.Equal(rows[1].Hash, rows[2].PrevHash);
        Assert.Equal(64, rows[0].Hash!.Length);
        Assert.Equal(0L, rows[0].At.Ticks % 10);   // Postgres mikro saniyesine kırpıldı
    }

    [Fact]
    public void Edited_action_is_detected_at_that_row()
    {
        var rows = Chain(10);
        rows[4].Action = "Hiçbir şey yapmadı";
        var r = Verify(rows);
        Assert.False(r.Ok);
        Assert.Equal(5L, r.Problems[0].Seq);
        Assert.Equal("değiştirilmiş", r.Problems[0].Kind);
    }

    [Fact]
    public void Edited_time_status_or_user_is_detected()
    {
        foreach (Action<AuditLog> edit in new Action<AuditLog>[]
                 { a => a.At = a.At.AddMinutes(-30), a => a.StatusCode = 403, a => a.UserId = Guid.NewGuid(), a => a.Path = "/api/x" })
        {
            var rows = Chain(6);
            edit(rows[2]);
            Assert.False(Verify(rows).Ok);
        }
    }

    [Fact]
    public void Recomputing_hash_without_the_key_still_breaks_the_next_link()
    {
        // Saldırgan satırı değiştirip kendi özetini yazsa bile bir sonraki kaydın PrevHash'i eşleşmez
        var rows = Chain(6);
        rows[2].Action = "Sahte";
        rows[2].Hash = new string('a', 64);
        var r = Verify(rows);
        Assert.False(r.Ok);
        Assert.Contains(r.Problems, p => p.Seq == 3 && p.Kind == "değiştirilmiş");
        Assert.Contains(r.Problems, p => p.Seq == 4 && p.Kind == "bağ koptu");
    }

    [Fact]
    public void Deleted_row_is_reported_as_missing()
    {
        var rows = Chain(8);
        rows.RemoveAt(3);   // #4 silindi
        var r = Verify(rows);
        Assert.False(r.Ok);
        Assert.Contains(r.Problems, p => p.Kind == "eksik" && p.Detail.Contains("#4"));
    }

    [Fact]
    public void Deleted_tail_cannot_be_detected_by_chain_alone_but_head_moves()
    {
        // Sondan silme zincirin içinde iz bırakmaz; bu yüzden doğrulama son özeti (headHash) verir, dışarıda saklanır
        var rows = Chain(8);
        var head = Verify(rows).HeadHash;
        rows.RemoveAt(7);
        var r = Verify(rows);
        Assert.True(r.Ok);
        Assert.NotEqual(head, r.HeadHash);
    }

    [Fact]
    public void Inserted_row_breaks_the_chain()
    {
        var rows = Chain(5);
        var fake = new AuditLog { TenantId = Tenant, Action = "Araya eklendi", Method = "POST", Path = "/api/x", StatusCode = 200, Seq = 3, PrevHash = rows[1].Hash, Hash = new string('b', 64) };
        rows.Insert(2, fake);
        foreach (var a in rows.Skip(3)) a.Seq++;
        Assert.False(Verify(rows).Ok);
    }

    [Fact]
    public void Personal_fields_can_be_anonymized_without_breaking_the_chain()
    {
        // KVKK silme hakkı: ad ve IP özete girmez
        var rows = Chain(5);
        foreach (var a in rows) { a.UserName = "Silinmiş kullanıcı"; a.Ip = null; }
        Assert.True(Verify(rows).Ok);
    }

    [Fact]
    public void Chain_continues_after_retention_prunes_old_rows()
    {
        var rows = Chain(10);
        var anchor = rows[3];
        var kept = rows.Skip(4).ToList();
        Assert.True(Verify(kept, anchor.Seq, anchor.Hash).Ok);
        Assert.False(Verify(kept).Ok);                                   // başlangıç bilinmezse eksik sayılır
        Assert.False(Verify(rows.Skip(5), anchor.Seq, anchor.Hash).Ok);  // başlangıçtan sonra silinen yakalanır
    }

    [Fact]
    public void Different_key_produces_different_hashes()
    {
        var a = Chain(1)[0];
        var h1 = AuditChain.Compute(a, AuditChain.Genesis);
        AuditChain.Configure("baska-bir-anahtar-en-az-otuz-iki-karakter-uzun");
        try { Assert.NotEqual(h1, AuditChain.Compute(a, AuditChain.Genesis)); }
        finally { AuditChain.Configure("gelistirme"); }
    }

    [Fact]
    public void Lock_key_is_stable_per_tenant()
    {
        Assert.Equal(AuditChain.LockKey(Tenant), AuditChain.LockKey(Tenant));
        Assert.NotEqual(AuditChain.LockKey(Tenant), AuditChain.LockKey(Guid.NewGuid()));
    }
}
