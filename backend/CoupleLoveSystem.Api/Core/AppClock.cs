using System.Globalization;

namespace CoupleLoveSystem.Core;

/// <summary>
/// 业务时钟 —— 全应用「今天 / 本月」的唯一口径。
///
/// 为什么需要它（2026-12 审计 P1-1）：
/// 此前同一份代码里混用了 DateTime.UtcNow.Date（UTC 日）与 DateTime.Today（进程本地日），
/// 而容器的 TZ 通常是 UTC，导致 DateTime.Today 也等于 UTC 日。本产品面向中文情侣，
/// 前端日记日期用浏览器本地日（东八区）、通知偏好默认 UTC+8。于是东八区 00:00–08:00
/// 之间 UTC 仍是前一天：连续互动天数、纪念日「还剩 N 天」会少算 / 晚跳一天，
/// 且与「相恋天数」不在同一天基准上。
///
/// 统一策略：所有「按日/按月」的业务判断一律以业务时区（默认 UTC+8）为准；
/// 纯时间戳（CreateTime / 过期 / Token）仍用 DateTime.UtcNow，不受此处影响。
/// 业务偏移可用环境变量 App__TimezoneOffsetMinutes 覆盖（范围 -720..840）。
/// </summary>
public static class AppClock
{
    public const int DefaultOffsetMinutes = 480; // UTC+8

    private static readonly int OffsetMinutes = ReadOffset();

    private static int ReadOffset()
    {
        var raw = Environment.GetEnvironmentVariable("App__TimezoneOffsetMinutes")
                  ?? Environment.GetEnvironmentVariable("APP_TIMEZONE_OFFSET_MINUTES");
        return int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v)
               && v >= -720 && v <= 840
            ? v
            : DefaultOffsetMinutes;
    }

    /// <summary>UTC 时间戳 → 业务本地墙钟时间（Kind=Unspecified，只用于取年月日/时分）。</summary>
    public static DateTime BusinessNow(DateTime utcNow) => utcNow.AddMinutes(OffsetMinutes);

    /// <summary>UTC 时间戳 → 业务本地日历日。</summary>
    public static DateOnly ToBusinessDate(DateTime utcNow) => DateOnly.FromDateTime(BusinessNow(utcNow));

    /// <summary>当前业务本地墙钟时间。</summary>
    public static DateTime Now => BusinessNow(DateTime.UtcNow);

    /// <summary>当前业务本地日历日 —— 全应用「今天」的唯一来源。</summary>
    public static DateOnly Today => ToBusinessDate(DateTime.UtcNow);

    /// <summary>当前业务本地日历日（DateTime 形式，供既有签名使用）。</summary>
    public static DateTime TodayDate => Now.Date;

    /// <summary>距业务本地日结束（次日 00:00）的时长，用于按日缓存 key 跨天自动失效。</summary>
    public static TimeSpan UntilEndOfBusinessDay() => UntilEndOfBusinessDay(DateTime.UtcNow);

    /// <summary>纯函数版本，便于测试「东八区零点跨日」边界。</summary>
    public static TimeSpan UntilEndOfBusinessDay(DateTime utcNow)
    {
        var local = BusinessNow(utcNow);
        return local.Date.AddDays(1) - local;
    }

    /// <summary>
    /// 把 UTC 时间戳列换算成业务本地日期 —— 供 EF Core 在 SQL 端完成 DISTINCT，
    /// 避免把全量行拉回内存。调用方需在 lambda 外捕获此值（EF 常量折叠）。
    /// </summary>
    public static int Offset => OffsetMinutes;
}
