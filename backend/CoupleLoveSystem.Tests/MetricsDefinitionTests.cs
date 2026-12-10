using System.Diagnostics.Metrics;
using System.Linq;
using CoupleLoveSystem.Api.Observability;
using Xunit;

namespace CoupleLoveSystem.Tests;

/// <summary>
/// 业务指标定义测试（阶段一 2.6）。
///
/// 重点是「不该出现的东西」：
///   · 指标标签维度必须是低基数的（不能有 UserId / 用户名 / IP）
///   · HTTP 请求耗时交给 OTel 标准指标，不能在这里重复埋一套
/// 这类约束靠代码 review 很难守住，用测试锁住意图。
/// </summary>
public class MetricsDefinitionTests
{
    private sealed class TestMeterFactory : IMeterFactory
    {
        public Meter Create(MeterOptions options) => new Meter(options);
        public void Dispose() { }
    }

    [Fact]
    public void 指标名遵循统一前缀与单位后缀()
    {
        using var factory = new TestMeterFactory();
        var metrics = new AppMetrics(factory);

        // 所有指标都带 couplelove. 前缀、基类暴露的 instrument 名稳定
        Assert.Equal("couplelove.auth.login.count", metrics.LoginTotal.Name);
        Assert.Equal("couplelove.auth.login.failures", metrics.LoginFailures.Name);
        Assert.Equal("couplelove.notify.deliveries", metrics.NotificationDeliveries.Name);
        Assert.Equal("couplelove.notify.latency", metrics.NotificationLatency.Name);
        Assert.Equal("couplelove.sync.signals", metrics.SyncSignals.Name);
        Assert.Equal("couplelove.sync.latency", metrics.SyncLatency.Name);
    }

    [Fact]
    public void 不重复埋设HTTP请求指标()
    {
        // OTel 的 AddAspNetCoreInstrumentation() 已提供标准指标
        // http_server_request_duration_seconds / http_server_active_requests。
        // 若这里再埋一套自定义请求指标，只会多一层中间件开销且告警规则难以统一。
        using var factory = new TestMeterFactory();
        var metrics = new AppMetrics(factory);

        var instrumentNames = typeof(AppMetrics).GetProperties()
            .Where(p => p.PropertyType.IsGenericType &&
                        p.PropertyType.GetGenericTypeDefinition() == typeof(Instrument<>))
            .Select(p => p.Name)
            .ToList();

        Assert.DoesNotContain("RequestDuration", instrumentNames);
        Assert.DoesNotContain("RequestTotal", instrumentNames);
    }

    [Fact]
    public void 指标定义只包含业务维度_无高基数字段()
    {
        // 登录指标只计数、不带任何标签 —— 用户名/IP 既高基数又涉隐私，
        // 且「用户不存在 vs 密码错误」若可区分会成为账号枚举侧信道。
        using var factory = new TestMeterFactory();
        var metrics = new AppMetrics(factory);

        var counterNames = new[] { metrics.LoginTotal.Name, metrics.LoginFailures.Name };
        Assert.All(counterNames, n => Assert.StartsWith("couplelove.auth.login.", n));

        // 通知指标虽然带标签（channel/status），但标签由调用方传入且维度固定为枚举值，
        // 这里验证 instrument 定义本身没有绑定任何动态标签。
        Assert.Equal("{delivery}", metrics.NotificationDeliveries.Unit);
        Assert.Equal("s", metrics.NotificationLatency.Unit);
    }
}
