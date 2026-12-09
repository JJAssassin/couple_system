using System;
using CoupleLoveSystem.Core;
using Xunit;

namespace CoupleLoveSystem.Tests;

/// <summary>
/// 审计 P1-1 回归：全应用「今天」统一到 AppClock（业务时区，默认 UTC+8）。
/// 旧代码混用 DateTime.UtcNow.Date / DateTime.Today，导致东八区 0–8 点少算一天。
/// 这里用纯函数锁定跨日边界，不依赖运行时时区。
/// </summary>
public class AppClockTests
{
    [Fact]
    public void ToBusinessDate_东八区零点跨日归属业务当天()
    {
        // utc 16:00 = 业务日次日 00:00（offset=480 时）；用 Offset 动态构造，避免环境覆盖影响
        var utc = new DateTime(2026, 12, 8, 16, 0, 0, DateTimeKind.Utc);
        var expected = utc.AddMinutes(AppClock.Offset).Date;

        Assert.Equal(DateOnly.FromDateTime(expected), AppClock.ToBusinessDate(utc));
    }

    [Fact]
    public void ToBusinessDate_业务当天8点前仍归属当天_不落到UTC前一天()
    {
        // 东八区 07:00（= UTC 前一天 23:00）：业务日必须是当天，而非 UTC 日
        var utcLocalMorning = new DateTime(2026, 12, 8, 23, 0, 0, DateTimeKind.Utc);
        var businessDate = AppClock.ToBusinessDate(utcLocalMorning);

        // 用 UTC 日会得 12-08，业务日应得 12-09（offset=480）
        Assert.Equal(DateOnly.FromDateTime(utcLocalMorning.AddMinutes(AppClock.Offset).Date), businessDate);
        if (AppClock.Offset == AppClock.DefaultOffsetMinutes)
            Assert.Equal(new DateOnly(2026, 12, 9), businessDate);
    }

    [Fact]
    public void UntilEndOfBusinessDay_业务日23点只剩1小时()
    {
        var utc = new DateTime(2026, 12, 8, 15, 0, 0, DateTimeKind.Utc); // 业务日 23:00（offset=480）
        var remain = AppClock.UntilEndOfBusinessDay(utc);
        if (AppClock.Offset == AppClock.DefaultOffsetMinutes)
            Assert.Equal(TimeSpan.FromHours(1), remain);
        else
            Assert.True(remain > TimeSpan.Zero && remain <= TimeSpan.FromHours(24));
    }

    [Fact]
    public void BusinessNow_返回业务墙钟且未丢失时分()
    {
        var utc = new DateTime(2026, 6, 1, 3, 30, 0, DateTimeKind.Utc);
        var local = AppClock.BusinessNow(utc);
        Assert.Equal(utc.AddMinutes(AppClock.Offset), local);
        Assert.Equal(3 * 60 + 30 + AppClock.Offset, local.Hour * 60 + local.Minute);
    }
}
