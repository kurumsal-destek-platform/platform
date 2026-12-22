using System.Collections.Concurrent;

namespace Platform.Api;

// Kısa ömürlü bellek önbelleği (yük testinde bulundu, docs/YUK-TESTI.md): sık okunan ama nadiren değişen veriler
// (firmadaki kişi adları, raporlar) her istekte veritabanından baştan okunmasın. Anahtarlar firma kimliğini içerir;
// süre kısa tutulur, bu yüzden değişiklikler en geç birkaç saniye içinde görünür.
public static class ShortCache
{
    private sealed record Entry(object Value, DateTime ExpiresAt);
    private static readonly ConcurrentDictionary<string, Entry> Items = new();
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> Locks = new();

    public static async Task<T> GetOrAddAsync<T>(string key, TimeSpan ttl, Func<Task<T>> factory) where T : class
    {
        if (Items.TryGetValue(key, out var e) && e.ExpiresAt > DateTime.UtcNow) return (T)e.Value;
        // Aynı anahtar için aynı anda tek hesaplama: yük altında 100 istek aynı raporu 100 kez üretmesin
        var gate = Locks.GetOrAdd(key, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync();
        try
        {
            if (Items.TryGetValue(key, out e) && e.ExpiresAt > DateTime.UtcNow) return (T)e.Value;
            var v = await factory();
            Items[key] = new Entry(v, DateTime.UtcNow + ttl);
            if (Items.Count > 2000) Sweep();
            return v;
        }
        finally { gate.Release(); }
    }

    public static void Invalidate(string prefix)
    {
        foreach (var k in Items.Keys) if (k.StartsWith(prefix, StringComparison.Ordinal)) Items.TryRemove(k, out _);
    }

    private static void Sweep()
    {
        var now = DateTime.UtcNow;
        foreach (var (k, v) in Items) if (v.ExpiresAt <= now) { Items.TryRemove(k, out _); Locks.TryRemove(k, out _); }
    }
}
