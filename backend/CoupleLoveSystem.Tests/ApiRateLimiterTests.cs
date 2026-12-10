using System.Threading.Tasks;
using CoupleLoveSystem.Application.Services;
using Xunit;

namespace CoupleLoveSystem.Tests;

/// <summary>
/// ApiRateLimiter 固定窗口限速测试（审计 P2-1/2/3）：同窗口内超限拒绝、分区/策略互相隔离。
///
/// 2026-12 调整：配额数字不再在测试里写死，改从 <c>ApiRateLimiter.PolicyOf()</c> 读取。
/// 起因是 refresh 配额从 5 上调到 20（双人共用家庭 IP，原配额会把合法用户踢回登录页），
/// 三条断言「第 6 次拒绝」的测试立刻变红 —— 但它们要验证的是「超限拒绝 / 分区隔离」
/// 这个**行为**，而不是「配额恰好等于 5」。写死数字会让测试在每次调配额时变成噪音。
/// </summary>
public class ApiRateLimiterTests
{
    private static ApiRateLimiter Build() => new(new FakeCacheService());

    /// <summary>打满某策略在某分区下的配额（放行 limit 次）。</summary>
    private static async Task Exhaust(ApiRateLimiter lim, string policy, string partition)
    {
        var limit = ApiRateLimiter.PolicyOf(policy).Limit;
        for (var i = 0; i < limit; i++)
            Assert.True(await lim.TryAsync(policy, partition), $"第 {i + 1}/{limit} 次应放行");
    }

    [Fact]
    public async Task 刷新按IP限速_配额用尽后拒绝()
    {
        var lim = Build();
        await Exhaust(lim, "refresh", "1.2.3.4");
        Assert.False(await lim.TryAsync("refresh", "1.2.3.4"));
    }

    [Fact]
    public async Task 不同IP互不干扰()
    {
        var lim = Build();
        await Exhaust(lim, "refresh", "1.2.3.4");
        Assert.False(await lim.TryAsync("refresh", "1.2.3.4"));
        Assert.True(await lim.TryAsync("refresh", "9.9.9.9")); // 另一 IP 仍放行
    }

    [Fact]
    public async Task 导出按用户限速_配额用尽后拒绝()
    {
        var lim = Build();
        await Exhaust(lim, "export", "user-1");
        Assert.False(await lim.TryAsync("export", "user-1"));
    }

    [Fact]
    public async Task 不同策略独立计数()
    {
        var lim = Build();
        // refresh 耗尽
        await Exhaust(lim, "refresh", "same");
        Assert.False(await lim.TryAsync("refresh", "same"));
        // 同一分区下 export 不受 refresh 影响
        await Exhaust(lim, "export", "same");
        Assert.False(await lim.TryAsync("export", "same"));
    }

    /// <summary>
    /// 回归：refresh 配额必须**足够两个用户共用一个 IP**。
    /// 这是 2026-12 上调配额的直接动因 —— 若有人把配额调回 5（或更低），
    /// 情侣双方在同一个家庭 IP 下会互相把对方踢回登录页。此测试锁住这个下限。
    /// </summary>
    [Fact]
    public void 刷新配额_足以容纳同一IP下的两个用户()
    {
        var limit = ApiRateLimiter.PolicyOf("refresh").Limit;
        // 两个用户各自冷启动 + 若干次重试/标签页恢复，留足余量
        Assert.True(limit >= 20, $"refresh 配额 {limit} 过低：双人共用 IP 时会互相踢下线");
    }
}
