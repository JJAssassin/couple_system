namespace CoupleLoveSystem.Api.Observability;

/// <summary>
/// 全站业务指标定义（阶段一 2.6）。所有业务埋点统一从这里取 instrument，
/// 避免在十几处文件里散落字符串字面量导致指标名漂移。
///
/// 命名遵循 OpenTelemetry 语义约定：前缀 `couplelove.` + 单位后缀。
/// 注意：**HTTP 请求数/耗时不在这里** —— 那由 OTel 的 AddAspNetCoreInstrumentation()
/// 以标准指标 http_server_request_duration_seconds / http_server_active_requests 提供，
/// 重复埋一套只会多一层中间件开销并让告警规则难以统一。
/// </summary>
public sealed class AppMetrics
{
    public const string MeterName = "CoupleLove.System";

    private readonly System.Diagnostics.Metrics.Meter _meter;

    // —— 认证（OTel 自动指标无法区分登录成功/失败，需业务埋点）——
    public System.Diagnostics.Metrics.Counter<long> LoginTotal { get; }
    public System.Diagnostics.Metrics.Counter<long> LoginFailures { get; }

    // —— 通知（阶段一 2.1）——
    /// <summary>按 channel + status 记录每次渠道投递。</summary>
    public System.Diagnostics.Metrics.Counter<long> NotificationDeliveries { get; }
    /// <summary>从投递开始到完成的耗时（秒）。</summary>
    public System.Diagnostics.Metrics.Histogram<double> NotificationLatency { get; }

    // —— 实时同步 ——
    public System.Diagnostics.Metrics.Counter<long> SyncSignals { get; }
    public System.Diagnostics.Metrics.Histogram<double> SyncLatency { get; }

    /// <summary>阶段一 2.6 · 告警 6.5：定时任务心跳，每分钟 +1；连续 5 分钟无增长即触发告警。</summary>
    public System.Diagnostics.Metrics.Counter<long> JobHeartbeats { get; }

    public AppMetrics(System.Diagnostics.Metrics.IMeterFactory meterFactory)
    {
        // IMeterFactory.Create 接收 MeterOptions（.NET 8），不是字符串重载
        _meter = meterFactory.Create(new System.Diagnostics.Metrics.MeterOptions(MeterName));

        LoginTotal = _meter.CreateCounter<long>(
            "couplelove.auth.login.count", "{login}", "登录尝试次数");
        LoginFailures = _meter.CreateCounter<long>(
            "couplelove.auth.login.failures", "{failure}", "登录失败次数");

        NotificationDeliveries = _meter.CreateCounter<long>(
            "couplelove.notify.deliveries", "{delivery}", "通知渠道投递次数");
        NotificationLatency = _meter.CreateHistogram<double>(
            "couplelove.notify.latency", "s", "通知投递耗时");

        SyncSignals = _meter.CreateCounter<long>(
            "couplelove.sync.signals", "{signal}", "实时同步信号数");
        SyncLatency = _meter.CreateHistogram<double>(
            "couplelove.sync.latency", "s", "实时同步耗时");
        JobHeartbeats = _meter.CreateCounter<long>(
            "couplelove.jobs.heartbeat", "{heartbeat}", "定时任务存活心跳");
    }
}
