using CoupleLoveSystem.Core;
using CoupleLoveSystem.Core.Dtos;
using CoupleLoveSystem.Domain.Entities;
using CoupleLoveSystem.Infrastructure.Cache;
using CoupleLoveSystem.Infrastructure.Persistence;
using CoupleLoveSystem.Domain.Interfaces;
using Microsoft.EntityFrameworkCore;
using System.Globalization;

namespace CoupleLoveSystem.Application.Services;

public class HomeService
{
    private readonly CoupleDbContext _db;
    private readonly IAnniversaryRepository _annRepo;
    private readonly ICacheService _cache;

    public HomeService(CoupleDbContext db, IAnniversaryRepository annRepo, ICacheService cache)
    {
        _db = db; _annRepo = annRepo; _cache = cache;
    }

    public async Task<LoveInfoDto> GetLoveInfoAsync(long currentUserId, CancellationToken ct = default)
    {
        var cid = CoupleContext.Current ?? "anon";
        return await _cache.GetOrCreateAsync("home:loveinfo:" + cid, TimeSpan.FromMinutes(5),
            _ => ComputeLoveInfoAsync(currentUserId, ct), ct);
    }

    public async Task<DashboardDataDto> GetDashboardAsync(long currentUserId, CancellationToken ct = default)
    {
        var cid = CoupleContext.Current ?? "anon";
        return await _cache.GetOrCreateAsync("home:dashboard:" + cid, TimeSpan.FromSeconds(90),
            _ => ComputeDashboardAsync(currentUserId, ct), ct);
    }

    public async Task<List<AnniversaryDto>> GetNearestAsync(int take, CancellationToken ct = default)
    {
        var cid = CoupleContext.Current ?? "anon";
        return await _cache.GetOrCreateAsync("home:nearest:" + cid + ":" + take, TimeSpan.FromMinutes(1),
            _ => ComputeNearestAsync(take), ct);
    }

    /// <summary>连续互动天数（缓存到业务日午夜，跨天自动失效重算）。</summary>
    public async Task<int> GetActiveStreakAsync(long currentUserId, CancellationToken ct = default)
    {
        var cid = CoupleContext.Current ?? "anon";
        var todayKey = AppClock.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var box = await _cache.GetOrCreateAsync("home:streak:" + cid + ":" + todayKey, AppClock.UntilEndOfBusinessDay(),
            async _ => new StreakBox(await ComputeStreakAsync(ct)), ct);
        return box.Days;
    }

    // ---------------- 缓存工厂（真正的计算） ----------------

    private async Task<LoveInfoDto> ComputeLoveInfoAsync(long currentUserId, CancellationToken ct)
    {
        // 相恋日期是情侣级共享设置，任一方设置双方生效；未设置时不显示虚假天数
        // 统一用 AppClock：与 streak / 纪念日共用同一「今天」口径（东八区跨日不再差 1 天）
        var setting = await _db.Settings.FirstOrDefaultAsync(s => s.Key == "global", ct);
        return LoveInfoCalculator.Compute(setting?.LoveStartTime, AppClock.TodayDate, AppClock.Now);
    }

    private async Task<DashboardDataDto> ComputeDashboardAsync(long currentUserId, CancellationToken ct)
    {
        var now = DateTime.UtcNow;

        // 心情趋势：近 30 天按天聚合（SQL 端），避免全表加载日记
        var sinceMood = now.AddDays(-30);
        var moodRows = await _db.Diaries.AsNoTracking()
            .Where(d => d.DiaryDate != null && d.DiaryDate.Value >= sinceMood)
            .GroupBy(d => d.DiaryDate!.Value.Date)
            .Select(g => new { Day = g.Key, Avg = g.Average(x => x.MoodScore) })
            .ToListAsync(ct);
        var mood = moodRows
            .OrderBy(r => r.Day)
            .Select(r => new ChartPointDto { Label = r.Day.ToString("MM-dd"), Value = r.Avg })
            .ToList();

        // 矛盾趋势：近 6 月每月数量（SQL 端按 年/月 聚合）
        var sinceConflict = now.AddMonths(-6);
        var conflictRows = await _db.Conflicts.AsNoTracking()
            .Where(c => c.OccurTime >= sinceConflict)
            .GroupBy(c => new { c.OccurTime.Year, c.OccurTime.Month })
            .Select(g => new { g.Key.Year, g.Key.Month, Cnt = g.Count() })
            .ToListAsync(ct);
        var conflict = conflictRows
            .OrderBy(r => r.Year).ThenBy(r => r.Month)
            .Select(r => new ChartPointDto { Label = $"{r.Year:D4}-{r.Month:D2}", Value = r.Cnt })
            .ToList();

        // 愿望完成率：两次 COUNT（共享清单，数据量情侣级很小）
        var wishTotal = await _db.Wishes.AsNoTracking().CountAsync(ct);
        var wishDone = await _db.Wishes.AsNoTracking()
            .CountAsync(w => w.Status == WishStatus.Completed, ct);
        var rate = wishTotal == 0 ? 0 : (double)wishDone / wishTotal;

        // 共同余额：共享账本，SQL 端 SUM
        var acctAgg = await _db.AccountRecords.AsNoTracking()
            .GroupBy(_ => 0)
            .Select(g => new
            {
                Income = g.Sum(a => a.RecordType == AccountRecordType.Income ? a.Amount : 0m),
                Expend = g.Sum(a => a.RecordType == AccountRecordType.Expend ? a.Amount : 0m),
            })
            .FirstOrDefaultAsync(ct);
        var summary = new AccountSummaryDto
        {
            Income = acctAgg?.Income ?? 0m,
            Expend = acctAgg?.Expend ?? 0m
        };

        // 连续互动天数（独立缓存，按日刷新）
        var streak = await GetActiveStreakAsync(currentUserId, ct);

        return new DashboardDataDto
        {
            MoodTrend = mood, ConflictTrend = conflict,
            WishCompleteRate = Math.Round(rate * 100, 1), AccountSummary = summary,
            ActiveStreakDays = streak
        };
    }

    private async Task<List<AnniversaryDto>> ComputeNearestAsync(int take)
        => (await _annRepo.NearestAsync(take, default)).Select(Map).ToList();

    /// <summary>
    /// 连续互动天数：取近 400 天内各内容模块的产出日（日记用 DiaryDate，其余用 CreateTime/OccurTime），
    /// 合并为「活跃日」集合，从今天（若今天无记录则从昨天）起往前连续计数。
    ///
    /// 2026-12 性能优化：原来是 6 次往返、每次把该表 400 天内的**全部日期行**拉回内存再 HashSet 去重
    /// —— 一对情侣一年写 300 篇日记就是 300 行 × 6 张表，而去重完全可以在 SQL 侧做。
    /// 现在每张表都加 `.Select(日期).Distinct()`（翻译为 SELECT DISTINCT DATE(...)）并 AsNoTracking，
    /// 传输量从「行数」降到「不同日期数」（上限 400）。
    /// </summary>
    private async Task<int> ComputeStreakAsync(CancellationToken ct)
    {
        var since = DateTime.UtcNow.AddDays(-400);
        var days = new HashSet<DateOnly>();
        // CreateTime / OccurTime 以 UTC 存储，前端 DiaryDate 以业务本地日存储；
        // 统一换算到业务日再归并，否则东八区 0–8 点会把当天记录算到前一天。
        // 在 SQL 端 AddMinutes 仍可翻译为 DISTINCT DATE(...)，保留原有传输量优化。
        var tz = AppClock.Offset;
        AddDates(await _db.Set<CoupleDiary>().AsNoTracking()
            .Where(x => x.DiaryDate != null && x.DiaryDate >= since)
            .Select(x => x.DiaryDate!.Value.Date).Distinct().ToListAsync(ct), days);
        AddDates(await _db.Set<CoupleWish>().AsNoTracking().Where(x => x.CreateTime >= since)
            .Select(x => x.CreateTime.AddMinutes(tz).Date).Distinct().ToListAsync(ct), days);
        AddDates(await _db.Set<CoupleConflict>().AsNoTracking().Where(x => x.OccurTime >= since)
            .Select(x => x.OccurTime.AddMinutes(tz).Date).Distinct().ToListAsync(ct), days);
        AddDates(await _db.Set<CoupleFootprint>().AsNoTracking().Where(x => x.CreateTime >= since)
            .Select(x => x.CreateTime.AddMinutes(tz).Date).Distinct().ToListAsync(ct), days);
        AddDates(await _db.Set<CoupleAlbum>().AsNoTracking().Where(x => x.CreateTime >= since)
            .Select(x => x.CreateTime.AddMinutes(tz).Date).Distinct().ToListAsync(ct), days);
        AddDates(await _db.Set<CoupleImage>().AsNoTracking().Where(x => x.CreateTime >= since)
            .Select(x => x.CreateTime.AddMinutes(tz).Date).Distinct().ToListAsync(ct), days);

        var today = AppClock.Today;
        var d = days.Contains(today) ? today : today.AddDays(-1); // 今天还没记录不算断签
        var streak = 0;
        while (days.Contains(d))
        {
            streak++;
            d = d.AddDays(-1);
        }
        return streak;
    }

    private static void AddDates(IEnumerable<DateTime> source, HashSet<DateOnly> target)
    {
        foreach (var dt in source) target.Add(DateOnly.FromDateTime(dt));
    }

    public static AnniversaryDto Map(CoupleAnniversary a)
    {
        var next = a.ComputeNextOccurrence();
        int days = next == null ? 0 : (int)(next.Value.Date - AppClock.TodayDate).TotalDays;
        if (days < 0) days = 0;
        return new AnniversaryDto
        {
            Id = a.Id, Name = a.Name, AnniversaryType = a.AnniversaryType,
            TargetDate = a.TargetDate, CoverImage = a.CoverImage, RemindDays = a.RemindDays,
            IsYearly = a.IsYearly, NextOccurrence = next,
            DaysLeft = days, CreateUserId = a.CreateUserId, CreateTime = a.CreateTime,
            LunarDate = LunarHelper.ToLunarString(a.TargetDate)
        };
    }

    /// <summary>缓存 API 要求引用类型，故将 int 天数装箱为类。</summary>
    private sealed record StreakBox(int Days);
}
