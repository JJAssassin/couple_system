using System;
using System.Threading;
using System.Threading.Tasks;
using CoupleLoveSystem.Api.Health;
using CoupleLoveSystem.Core.Options;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Xunit;

namespace CoupleLoveSystem.Tests;

/// <summary>
/// 健康检查测试（阶段一 2.6）。
///
/// 重点验证两个「配错会出事」的语义：
///   1. 未配置任何通知渠道应报 Degraded 而不是 Unhealthy —— 项目支持无凭据降级运行，
///      若判成 Unhealthy，容器编排会一直判定服务未就绪。
///   2. 内存 TokenStore 模式下 Redis 检查应报 Healthy（无需 Redis），
///      否则本地/测试环境永远 503。
/// </summary>
public class HealthCheckTests
{
    [Fact]
    public async Task 通知渠道全未配置_报Degraded而非Unhealthy()
    {
        // 当前默认配置就是全关（appsettings.json 各 Enabled=false）。
        // 这属于「功能降级」不是「服务故障」—— 判成 Unhealthy 会让 readiness 永远 503。
        var push = Options.Create(new PushOptions { Enabled = false });
        var email = Options.Create(new EmailOptions { Enabled = false });
        var check = new PushConfigHealthCheck(push, email);

        var result = await check.CheckHealthAsync(
            new HealthCheckContext(), CancellationToken.None);

        Assert.Equal(HealthStatus.Degraded, result.Status);
        Assert.Contains("站内消息仍可用", result.Description);
    }

    [Fact]
    public async Task 配置了邮件渠道_报Healthy并列出渠道()
    {
        var push = Options.Create(new PushOptions { Enabled = false });
        var email = Options.Create(new EmailOptions { Enabled = true, SmtpHost = "smtp.example.com" });
        var check = new PushConfigHealthCheck(push, email);

        var result = await check.CheckHealthAsync(
            new HealthCheckContext(), CancellationToken.None);

        Assert.Equal(HealthStatus.Healthy, result.Status);
        Assert.Contains("email", result.Description);
    }

    [Fact]
    public async Task 配置了APNs与FCM_两个渠道都列出()
    {
        var push = Options.Create(new PushOptions
        {
            Enabled = true,
            Apns = new ApnsOptions { Enabled = true },
            Fcm = new FcmOptions { Enabled = true }
        });
        var email = Options.Create(new EmailOptions());
        var check = new PushConfigHealthCheck(push, email);

        var result = await check.CheckHealthAsync(
            new HealthCheckContext(), CancellationToken.None);

        Assert.Equal(HealthStatus.Healthy, result.Status);
        Assert.Contains("apns", result.Description!);
        Assert.Contains("fcm", result.Description!);
    }

    [Fact]
    public async Task 邮件开关打开但主机为空_不算已配置()
    {
        // Enabled=true 却没填 SmtpHost 是常见误配：
        // 不能算「渠道可用」，否则监控会误报健康而用户实际收不到邮件。
        var push = Options.Create(new PushOptions { Enabled = false });
        var email = Options.Create(new EmailOptions { Enabled = true, SmtpHost = "" });
        var check = new PushConfigHealthCheck(push, email);

        var result = await check.CheckHealthAsync(
            new HealthCheckContext(), CancellationToken.None);

        Assert.Equal(HealthStatus.Degraded, result.Status);
    }

    [Fact]
    public async Task 内存TokenStore模式_Redis检查报Healthy()
    {
        // 本地/测试环境用 InMemory TokenStore，根本没有 Redis 依赖。
        // 若报 Unhealthy，这些环境的 readiness 永远失败。
        var opt = Options.Create(new TokenStoreOptions { Provider = "InMemory" });
        var check = new RedisHealthCheck(opt);

        var result = await check.CheckHealthAsync(
            new HealthCheckContext(), CancellationToken.None);

        Assert.Equal(HealthStatus.Healthy, result.Status);
        Assert.Contains("无需 Redis", result.Description);
    }

    [Fact]
    public async Task 磁盘探测_正常环境报Healthy()
    {
        var check = new DiskSpaceHealthCheck(new TestWebHostEnvironment());

        var result = await check.CheckHealthAsync(
            new HealthCheckContext(), CancellationToken.None);

        // 测试机磁盘通常远超 512MB 阈值；若真的快满了，Degraded 也是合法结果
        Assert.True(result.Status is HealthStatus.Healthy or HealthStatus.Degraded);
    }

    /// <summary>最小 IWebHostEnvironment 实现，仅 ContentRootPath 被使用。</summary>
    private sealed class TestWebHostEnvironment : Microsoft.AspNetCore.Hosting.IWebHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Development";
        public string ApplicationName { get; set; } = "Tests";
        public string ContentRootPath { get; set; } = Path.GetTempPath();
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; }
            = new Microsoft.Extensions.FileProviders.NullFileProvider();
        public string WebRootPath { get; set; } = Path.GetTempPath();
        public Microsoft.Extensions.FileProviders.IFileProvider WebRootFileProvider { get; set; }
            = new Microsoft.Extensions.FileProviders.NullFileProvider();
    }
}
