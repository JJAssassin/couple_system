using CoupleLoveSystem.Core.Options;
using CoupleLoveSystem.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace CoupleLoveSystem.Api.Health;

/// <summary>
/// MySQL 连通性探测：执行一次极轻量的 `SELECT 1`，超时由 HealthCheckOptions 统一控制。
/// 用 IgnoreQueryFilters 无关 —— 原始 SQL 不经过全局过滤器。
/// </summary>
public sealed class DatabaseHealthCheck : IHealthCheck
{
    private readonly IServiceScopeFactory _scopes;

    public DatabaseHealthCheck(IServiceScopeFactory scopes) => _scopes = scopes;

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            // 项目注册的是 AddDbContext（带多租户缓存键工厂），不是 AddDbContextFactory ——
            // 这里用 scope 解析，避免改动既有 DbContext 注册方式引入跨情侣隔离风险。
            using var scope = _scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<CoupleDbContext>();
            await db.Database.ExecuteSqlRawAsync("SELECT 1", cancellationToken);
            return HealthCheckResult.Healthy("MySQL 可连接");
        }
        catch (Exception ex)
        {
            // 健康检查端点通常供内部监控使用，但返回文案仍不暴露连接串/主机等细节
            return HealthCheckResult.Unhealthy("MySQL 不可连接", ex);
        }
    }
}

/// <summary>Redis 连通性探测：Ping 即可，不读写任何业务键。</summary>
public sealed class RedisHealthCheck : IHealthCheck
{
    private readonly TokenStoreOptions _opt;

    public RedisHealthCheck(Microsoft.Extensions.Options.IOptions<TokenStoreOptions> opt) => _opt = opt.Value;

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        if (!_opt.Provider.Equals("Redis", StringComparison.OrdinalIgnoreCase))
            return HealthCheckResult.Healthy("当前使用内存模式，无需 Redis");

        try
        {
            var mux = await StackExchange.Redis.ConnectionMultiplexer.ConnectAsync(_opt.Configuration);
            var latency = await mux.GetDatabase().PingAsync();
            return HealthCheckResult.Healthy($"Redis 可连接，延迟 {latency.TotalMilliseconds:F1}ms");
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy("Redis 不可连接", ex);
        }
    }
}

/// <summary>
/// 磁盘空间探测：上传目录所在磁盘剩余空间低于阈值时报告 Degraded。
/// 情侣应用以照片为主，磁盘写满会导致上传静默失败 —— 属于必须提前告警的故障。
/// </summary>
public sealed class DiskSpaceHealthCheck : IHealthCheck
{
    private readonly IWebHostEnvironment _env;
    private const long MinFreeBytes = 512L * 1024 * 1024; // 512MB

    public DiskSpaceHealthCheck(IWebHostEnvironment env) => _env = env;

    public Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            var root = Path.GetPathRoot(_env.ContentRootPath) ?? Path.GetTempPath();
            var drive = new DriveInfo(root);
            var freeMb = drive.AvailableFreeSpace / 1024 / 1024;

            if (drive.AvailableFreeSpace < MinFreeBytes)
                return Task.FromResult(HealthCheckResult.Degraded($"磁盘剩余空间不足：{freeMb}MB"));

            return Task.FromResult(HealthCheckResult.Healthy($"磁盘剩余 {freeMb}MB"));
        }
        catch (Exception ex)
        {
            return Task.FromResult(HealthCheckResult.Unhealthy("磁盘状态探测失败", ex));
        }
    }
}

/// <summary>
/// 推送通道配置探测：报告哪些渠道已配置，而不是判定「不健康」——
/// 项目支持无凭据降级运行（未配置推送时站内消息与邮件仍可用），
/// 因此缺凭据属于「降级」而非「故障」，监控应据此决定是否提醒运维补配置。
/// </summary>
public sealed class PushConfigHealthCheck : IHealthCheck
{
    private readonly PushOptions _opt;
    private readonly EmailOptions _email;

    public PushConfigHealthCheck(
        Microsoft.Extensions.Options.IOptions<PushOptions> push,
        Microsoft.Extensions.Options.IOptions<EmailOptions> email)
    {
        _opt = push.Value;
        _email = email.Value;
    }

    public Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var channels = new List<string>();
        if (_email.Enabled && !string.IsNullOrWhiteSpace(_email.SmtpHost)) channels.Add("email");
        if (_opt.Enabled && _opt.Apns.Enabled) channels.Add("apns");
        if (_opt.Enabled && _opt.Fcm.Enabled) channels.Add("fcm");

        if (channels.Count == 0)
            return Task.FromResult(HealthCheckResult.Degraded(
                "所有外部通知渠道均未配置；站内消息仍可用"));

        return Task.FromResult(HealthCheckResult.Healthy($"已启用渠道：{string.Join(", ", channels)}"));
    }
}
