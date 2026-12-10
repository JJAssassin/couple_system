using CoupleLoveSystem.Infrastructure.Cache;
using Microsoft.Extensions.Configuration;

namespace CoupleLoveSystem.Application.Services;

/// <summary>
/// 通用 API 速率限制（审计 P2-1/2/3）。基于 ICacheService（生产 Redis / 开发内存）做固定窗口计数，
/// 不依赖 ASP.NET Core 内置 RateLimiter 中间件（本机共享框架缺 Microsoft.AspNetCore.RateLimiter 程序集）。
/// 三档策略：
///  - refresh：匿名刷新端点，按客户端 IP，1 分钟 20 次（2026-12 由 5 次上调，见下方说明）。
///  - join：绑定/加入，按客户端 IP，1 分钟 10 次（邀请码 6 位 10 分钟有效，现实爆破风险低，但 /join 无节流）。
///  - export：导出（完整 zip / CSV），资源消耗大，按用户（JWT sub），10 分钟 3 次。
/// 调用方（RateLimitMiddleware）在 TryAsync 返回 false 时返回 429。
/// </summary>
public class ApiRateLimiter
{
    private readonly ICacheService _cache;
    private readonly bool _disabled;

    /// <summary>
    /// 构造时可选注入配置：CI/E2E 用 `RateLimit__Disabled=true` 显式关闭限速。
    ///
    /// 为什么必须关：refresh 是匿名端点、按 IP 分区（20 次/分钟），而 E2E 的 9 个用例
    /// 共用 127.0.0.1 且每个用例都要整页加载多次（登录 reload + 16 页可达），
    /// 一分钟内的 refresh 远超 20 次 ⇒ 随机某个用例拿到 429 ⇒ 会话续期失败被踢回 /login，
    /// 表现为「写日记按钮找不到」这类无头案。生产环境不设该开关，防护保持不变。
    /// 可选参数保证单元测试里的直接构造无需改动。
    /// </summary>
    public ApiRateLimiter(ICacheService cache, IConfiguration? configuration = null)
    {
        _cache = cache;
        _disabled = configuration?.GetValue<bool>("RateLimit:Disabled") ?? false;
    }

    private sealed class CounterBox
    {
        public int Value { get; set; }
        public CounterBox() { }
        public CounterBox(int v) => Value = v;
    }

    /// <summary>
    /// refresh 配额：1 分钟 20 次 / IP（2026-12 由 5 次上调）。
    ///
    /// 上调理由（实测，非推测）：本项目是**双人**应用，情侣双方通常共用同一个家庭公网 IP
    /// —— 按 IP 分区意味着两人共享同一个桶。原配额 5 次/分钟下，一方连续硬刷新几次
    /// （或浏览器恢复标签页、PWA 冷启动）就会把桶打满，另一方冷启动拿 429，
    /// 而前端 `authGuard` 对「会话未就绪」一律 `return '/login'` ⇒ **合法用户被踢回登录页**。
    /// 实测复现：连续 16 次整页重载（每次冷启动都要 refresh），第 6 次起即 429 并丢失会话。
    ///
    /// 安全性未因此削弱：refresh 令牌是 128-bit GUID，爆破在计算上不可行，
    /// 该限流是「匿名端点防滥用」的纵深防御而非主要防线；20 次/分钟仍能挡住持续洪泛。
    /// </summary>
    private static readonly (int Limit, TimeSpan Window) Refresh = (20, TimeSpan.FromMinutes(1));
    private static readonly (int Limit, TimeSpan Window) Join = (10, TimeSpan.FromMinutes(1));
    private static readonly (int Limit, TimeSpan Window) Export = (3, TimeSpan.FromMinutes(10));

    /// <summary>
    /// 取某策略的 (配额, 窗口)；未知策略返回 (int.MaxValue, 1 分钟) = 不限速。
    ///
    /// 公开出来是为了让**测试与文档从代码读取配额，而不是各自写死数字** ——
    /// 2026-12 把 refresh 配额从 5 调到 20 时，三条断言「第 6 次拒绝」的测试立刻失败，
    /// 但它们想验证的是「同窗口内超限拒绝 / 分区隔离」这个**行为**，而非「配额恰好是 5」。
    /// 写死数字会让测试在配额调整时变成噪音（要么红、要么被顺手改成新数字而失去校验意义）。
    /// </summary>
    public static (int Limit, TimeSpan Window) PolicyOf(string policy) => policy switch
    {
        "refresh" => Refresh,
        "join" => Join,
        "export" => Export,
        _ => (int.MaxValue, TimeSpan.FromMinutes(1)),
    };

    /// <summary>尝试放行一次请求；超限返回 false。partition 为限速分区键（IP 或用户 Id）。</summary>
    public async Task<bool> TryAsync(string policy, string partition, CancellationToken ct = default)
    {
        if (_disabled) return true; // CI/E2E 显式关闭，避免同 IP 多用例互相挤占 refresh 配额
        var (limit, window) = PolicyOf(policy);
        if (limit == int.MaxValue) return true;

        var windowSec = (int)window.TotalSeconds;
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var bucket = now / windowSec;                       // 固定窗口桶（每 windowSec 一个）
        var key = $"rl:{policy}:{partition}:{bucket}";

        var box = await _cache.GetAsync<CounterBox>(key, ct);
        var count = box?.Value ?? 0;
        if (count >= limit) return false;

        count++;
        // 桶的 TTL 取到本窗口结束的剩余秒数，避免每次写入都重置过期导致窗口被拉长。
        var ttlSec = (int)((bucket + 1) * windowSec - now);
        if (ttlSec < 1) ttlSec = 1;
        await _cache.SetAsync(key, new CounterBox(count), TimeSpan.FromSeconds(ttlSec), ct);
        return true;
    }
}
