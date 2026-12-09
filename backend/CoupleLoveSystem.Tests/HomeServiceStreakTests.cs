using System;
using System.Threading.Tasks;
using CoupleLoveSystem.Application.Services;
using CoupleLoveSystem.Core;
using CoupleLoveSystem.Domain.Entities;
using CoupleLoveSystem.Infrastructure.Persistence;
using CoupleLoveSystem.Infrastructure.Repositories;
using CoupleLoveSystem.Tests.Infrastructure;
using Xunit;

namespace CoupleLoveSystem.Tests;

/// <summary>
/// 审计 P1-1 回归：连续互动天数按「业务日」归并，而非 UTC 日。
/// 东八区用户当天 0–8 点写的记录，UTC 仍是前一天；旧实现用 CreateTime.Date（UTC）
/// 会把它们算到前一天，导致连续天数少算。这里构造「业务今天凌晨」的记录验证正确计数。
/// </summary>
public class HomeServiceStreakTests
{
    private static HomeService Build(out CoupleDbContext db)
    {
        db = TestDb.CreateInMemoryContext();
        return new HomeService(db, new AnniversaryRepository(db), new FakeCacheService());
    }

    private static DateTime UtcAtBusinessDate(DateOnly bizDay, int bizHour)
    {
        // 由「业务日 + 业务小时」反推 UTC 时刻，供实体 CreateTime 赋值
        var bizWall = bizDay.ToDateTime(new TimeOnly(bizHour, 0));
        return bizWall.AddMinutes(-AppClock.Offset);
    }

    [Fact]
    public async Task 业务今天凌晨创建的记录算入当天_连续天数正确()
    {
        var svc = Build(out var db);
        var today = AppClock.Today;

        // 业务今天 01:00 创建 → 对应 UTC 前一天 17:00，旧实现会错记为「昨天」
        db.Wishes.Add(new CoupleWish
        {
            Title = "凌晨的愿望",
            CreateTime = UtcAtBusinessDate(today, 1),
        });
        await db.SaveChangesAsync();

        var streak = await svc.GetActiveStreakAsync(1);
        Assert.Equal(1, streak);
    }

    [Fact]
    public async Task 连续三个业务日各有记录_连续天数为3()
    {
        var svc = Build(out var db);
        var today = AppClock.Today;

        for (var i = 0; i < 3; i++)
        {
            db.Wishes.Add(new CoupleWish
            {
                Title = $"wish-{i}",
                CreateTime = UtcAtBusinessDate(today.AddDays(-i), 12),
            });
        }
        await db.SaveChangesAsync();

        var streak = await svc.GetActiveStreakAsync(1);
        Assert.Equal(3, streak);
    }

    [Fact]
    public async Task 断签一天后只有今天有记录_连续天数为1()
    {
        var svc = Build(out var db);
        var today = AppClock.Today;

        db.Wishes.Add(new CoupleWish { Title = "today", CreateTime = UtcAtBusinessDate(today, 9) });
        db.Wishes.Add(new CoupleWish { Title = "three days ago", CreateTime = UtcAtBusinessDate(today.AddDays(-3), 9) });
        await db.SaveChangesAsync();

        var streak = await svc.GetActiveStreakAsync(1);
        Assert.Equal(1, streak);
    }
}
