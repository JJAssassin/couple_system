using System;
using System.Diagnostics;
using System.Threading.Tasks;
using CoupleLoveSystem.Core.Options;
using CoupleLoveSystem.Infrastructure.Cache;
using Microsoft.Extensions.Options;
using Xunit;

namespace CoupleLoveSystem.Tests;

/// <summary>
/// Redis 不可达时的降级健壮性测试（修复历史缺陷：Redis 不可达时，因
/// AbortOnConnectFail=false 仍持有连接对象，每个命令等待连接超时才降级，
/// 累积导致登录接口阻塞 20s+）。
/// 使用一个必定无 Redis 监听的地址（127.0.0.1:1）构造不可达场景；不依赖真实 Redis。
/// </summary>
public class RedisCacheDegradeTests
{
    private sealed class Payload
    {
        public string Text { get; set; } = string.Empty;
    }

    private static RedisCacheService BuildUnreachable()
        => new(Options.Create(new TokenStoreOptions
        {
            Configuration = "127.0.0.1:1", // 端口 1 无 Redis 监听，必定不可达
        }));

    [Fact]
    public void 构造_Redis不可达_快速降级而非长时间阻塞()
    {
        var sw = Stopwatch.StartNew();
        using var cache = BuildUnreachable();
        sw.Stop();

        // 超时上限 1.5s + 探测开销；原实现无上限时可能阻塞数秒以上
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(5),
            $"构造应在超时上限内返回，实际 {sw.Elapsed.TotalSeconds:F2}s");
    }

    [Fact]
    public async Task Redis不可达_GetSet走内存_数据正确()
    {
        using var cache = BuildUnreachable();
        var key = "test:degrade:" + Guid.NewGuid();

        await cache.SetAsync(key, new Payload { Text = "hello" }, TimeSpan.FromMinutes(1));
        var got = await cache.GetAsync<Payload>(key);

        Assert.NotNull(got);
        Assert.Equal("hello", got!.Text);
    }

    [Fact]
    public async Task 熔断后_连续读取走内存_不等待连接超时()
    {
        using var cache = BuildUnreachable();
        var key = "test:degrade-fast:" + Guid.NewGuid();
        await cache.SetAsync(key, new Payload { Text = "v" }, TimeSpan.FromMinutes(1));

        // 关键断言：原缺陷下每次 GetAsync 都要等连接超时（~5s），50 次会非常慢；
        // 熔断后应全走内存，总耗时应远低于单次连接超时。
        var sw = Stopwatch.StartNew();
        for (var i = 0; i < 50; i++)
        {
            var v = await cache.GetAsync<Payload>(key);
            Assert.NotNull(v);
        }
        sw.Stop();

        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(2),
            $"熔断后 50 次读取应走内存、不等待连接超时，实际 {sw.Elapsed.TotalSeconds:F2}s");
    }

    [Fact]
    public async Task Redis不可达_GetOrCreate语义仍成立()
    {
        using var cache = BuildUnreachable();
        var key = "test:degrade-goc:" + Guid.NewGuid();
        var calls = 0;
        Func<System.Threading.CancellationToken, Task<Payload>> factory = _ =>
        {
            calls++;
            return Task.FromResult(new Payload { Text = "v" + calls });
        };

        var a = await cache.GetOrCreateAsync(key, TimeSpan.FromMinutes(1), factory);
        var b = await cache.GetOrCreateAsync(key, TimeSpan.FromMinutes(1), factory);

        Assert.Equal("v1", a.Text);
        Assert.Equal("v1", b.Text);
        Assert.Equal(1, calls); // 未命中才回源，第二次命中内存缓存
    }
}
