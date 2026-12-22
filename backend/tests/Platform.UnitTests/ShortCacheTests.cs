using Platform.Api;
using Xunit;

namespace Platform.UnitTests;

public class ShortCacheTests
{
    [Fact]
    public async Task Value_is_computed_once_within_ttl()
    {
        var calls = 0;
        var key = "test:" + Guid.NewGuid();
        Task<string> F() { Interlocked.Increment(ref calls); return Task.FromResult("x"); }
        await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => ShortCache.GetOrAddAsync(key, TimeSpan.FromMinutes(1), F)));
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task Expired_value_is_recomputed()
    {
        var n = 0;
        var key = "test:" + Guid.NewGuid();
        await ShortCache.GetOrAddAsync(key, TimeSpan.FromMilliseconds(1), () => Task.FromResult((++n).ToString()));
        await Task.Delay(20);
        Assert.Equal("2", await ShortCache.GetOrAddAsync(key, TimeSpan.FromMinutes(1), () => Task.FromResult((++n).ToString())));
    }

    [Fact]
    public async Task Invalidate_drops_keys_by_prefix()
    {
        var t = Guid.NewGuid();
        await ShortCache.GetOrAddAsync($"names:{t}", TimeSpan.FromMinutes(1), () => Task.FromResult("eski"));
        ShortCache.Invalidate($"names:{t}");
        Assert.Equal("yeni", await ShortCache.GetOrAddAsync($"names:{t}", TimeSpan.FromMinutes(1), () => Task.FromResult("yeni")));
    }
}
