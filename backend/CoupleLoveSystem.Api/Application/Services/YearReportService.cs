using CoupleLoveSystem.Core.Dtos;
using CoupleLoveSystem.Domain.Entities;
using CoupleLoveSystem.Core.Enums;
using CoupleLoveSystem.Core.Result;
using CoupleLoveSystem.Infrastructure.Cache;
using CoupleLoveSystem.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CoupleLoveSystem.Application.Services;

/// <summary>
/// 年度恋爱报告：把这一年两个人共同留下的痕迹聚合成结构化数据，供前端渲染「我们这一年」。
/// 所有计数均走全局 CoupleId 过滤器自动按当前情侣隔离，且只统计未软删除记录。
/// </summary>
public class YearReportService
{
    private readonly CoupleDbContext _db;
    private readonly ICacheService _cache;

    public YearReportService(CoupleDbContext db, ICacheService cache)
    {
        _db = db;
        _cache = cache;
    }

    /// <summary>取指定年度报告（缓存 10 分钟，报告为只读聚合、低频访问）。</summary>
    public async Task<YearReportDto> GetYearReportAsync(int year, CancellationToken ct = default)
    {
        var cid = CoupleContext.Current ?? "anon";
        return await _cache.GetOrCreateAsync($"stats:yearreport:{cid}:{year}", TimeSpan.FromMinutes(10),
            _ => ComputeAsync(year, ct), ct);
    }

    /// <summary>取指定年度心情日历（缓存 10 分钟）。</summary>
    public async Task<MoodCalendarDto> GetMoodCalendarAsync(int year, CancellationToken ct = default)
    {
        var cid = CoupleContext.Current ?? "anon";
        return await _cache.GetOrCreateAsync($"stats:moodcalendar:{cid}:{year}", TimeSpan.FromMinutes(10),
            _ => ComputeMoodCalendarAsync(year, ct), ct);
    }

    private async Task<MoodCalendarDto> ComputeMoodCalendarAsync(int year, CancellationToken ct)
    {
        var start = new DateTime(year, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var end = start.AddYears(1);

        // 只投影日历真正用到的三列（原来是整实体：Content 富文本 / Title 等全部过网）
        var diaries = await _db.Diaries.AsNoTracking()
            .Where(d => d.DiaryDate >= start && d.DiaryDate < end)
            .Select(d => new { d.Id, d.DiaryDate, d.MoodScore, d.MoodTag })
            .ToListAsync(ct);

        // 按日期去重（同一日期多条取最后一条）—— 语义保持「按 Id 升序的最后一条」，与优化前一致
        var daily = diaries
            .GroupBy(d => d.DiaryDate!.Value.Date)
            .Select(g => g.OrderBy(x => x.Id).Last())
            .OrderBy(d => d.DiaryDate)
            .ToList();

        var dto = new MoodCalendarDto { Year = year };
        dto.Days = daily.Select(d => new MoodDayDto
        {
            Date = d.DiaryDate!.Value.ToString("yyyy-MM-dd"),
            MoodScore = d.MoodScore,
            MoodTag = d.MoodTag,
        }).ToList();

        return dto;
    }

    /// <summary>
    /// 年度报告聚合。
    ///
    /// 2026-12 性能优化：原实现有 16 次串行数据库往返（每个计数一次 CountAsync），
    /// 且把整年的账目 / 日记 / 矛盾**全量拉进内存**后再用 12 次循环反复 LINQ 扫描
    /// （月度收支一轮 24 次全表扫描）。现在：
    ///   ① 同表的多个计数合并为一次「条件计数」聚合查询（Count(x => 条件) 翻译为 SUM(CASE)）；
    ///   ② 月度收支 / 心情趋势 / 矛盾趋势 / 支出分类 Top5 全部改为 SQL 侧 GroupBy 聚合；
    ///   ③ 全程 AsNoTracking（纯读场景不需要变更跟踪快照）。
    /// 输出字段与取值和优化前完全一致，仅往返次数与传输量下降。
    /// </summary>
    private async Task<YearReportDto> ComputeAsync(int year, CancellationToken ct)
    {
        // CreateTime 均以 UTC 存储；年度区间 [year-01-01, year+1-01-01)
        var start = new DateTime(year, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var end = start.AddYears(1);
        var dto = new YearReportDto { Year = year };

        // ---- 感情基调 ----
        var setting = await _db.Settings.AsNoTracking().FirstOrDefaultAsync(s => s.Key == "global", ct);
        if (setting?.LoveStartTime is { } loveStart)
            dto.LoveDays = Math.Max(1, (int)(DateTime.UtcNow.Date - loveStart.Date).TotalDays + 1);
        dto.AnniversaryTotal = await _db.Anniversaries.AsNoTracking().CountAsync(ct);
        var anns = await _db.Anniversaries.AsNoTracking()
            .Where(a => a.TargetDate >= start && a.TargetDate < end)
            .OrderBy(a => a.TargetDate)
            .Select(a => new { a.Name, a.TargetDate })
            .ToListAsync(ct);
        dto.Anniversaries = anns
            .Select(a => new AnniversaryPassedDto { Name = a.Name, TargetDate = a.TargetDate })
            .ToList();

        // ---- 内容产出（年度新增）：同表多个计数合并为一次往返 ----
        var diaryAgg = await _db.Diaries.AsNoTracking()
            .Where(d => d.CreateTime >= start && d.CreateTime < end)
            .GroupBy(_ => 0)
            .Select(g => new { Cnt = g.Count(), Avg = g.Average(d => (double?)d.MoodScore) })
            .FirstOrDefaultAsync(ct);
        dto.DiaryCount = diaryAgg?.Cnt ?? 0;
        dto.AvgMood = dto.DiaryCount == 0 ? 0 : Math.Round(diaryAgg!.Avg ?? 0, 1);

        var wishAgg = await _db.Wishes.AsNoTracking()
            .Where(w => w.CreateTime >= start && w.CreateTime < end)
            .GroupBy(_ => 0)
            .Select(g => new { Total = g.Count(), Done = g.Count(w => w.Status == WishStatus.Completed) })
            .FirstOrDefaultAsync(ct);
        dto.WishCreated = wishAgg?.Total ?? 0;
        dto.WishDone = wishAgg?.Done ?? 0;

        dto.TodoDone = await _db.Todos.AsNoTracking()
            .CountAsync(t => t.CreateTime >= start && t.CreateTime < end && t.IsDone, ct);

        var conflictAgg = await _db.Conflicts.AsNoTracking()
            .Where(c => c.OccurTime >= start && c.OccurTime < end)
            .GroupBy(_ => 0)
            .Select(g => new { Total = g.Count(), Resolved = g.Count(c => c.ReconcileTime != null) })
            .FirstOrDefaultAsync(ct);
        dto.ConflictCount = conflictAgg?.Total ?? 0;
        dto.ConflictResolved = conflictAgg?.Resolved ?? 0;

        dto.BoardCount = await _db.BoardMessages.AsNoTracking()
            .CountAsync(b => b.CreateTime >= start && b.CreateTime < end, ct);
        dto.ImageCount = await _db.Images.AsNoTracking()
            .CountAsync(i => i.CreateTime >= start && i.CreateTime < end, ct);
        dto.FootprintCount = await _db.Footprints.AsNoTracking()
            .CountAsync(f => f.CreateTime >= start && f.CreateTime < end, ct);

        var dateAgg = await _db.DateRecords.AsNoTracking()
            .Where(dr => dr.CreateTime >= start && dr.CreateTime < end)
            .GroupBy(_ => 0)
            .Select(g => new { Total = g.Count(), Completed = g.Count(dr => dr.IsCompleted) })
            .FirstOrDefaultAsync(ct);
        dto.DateCount = dateAgg?.Total ?? 0;
        dto.DateCompleted = dateAgg?.Completed ?? 0;

        // ---- 默契：三轮计数合并为一次 ----
        var quizAgg = await _db.QuizRounds.AsNoTracking()
            .Where(q => q.CreateTime >= start && q.CreateTime < end)
            .GroupBy(_ => 0)
            .Select(g => new
            {
                Total = g.Count(),
                Revealed = g.Count(q => q.IsRevealed),
                Matched = g.Count(q => q.IsMatched)
            })
            .FirstOrDefaultAsync(ct);
        dto.QuizRounds = quizAgg?.Total ?? 0;
        dto.QuizRevealed = quizAgg?.Revealed ?? 0;
        dto.QuizMatched = quizAgg?.Matched ?? 0;
        dto.MatchRate = dto.QuizRevealed == 0
            ? 0
            : Math.Round((double)dto.QuizMatched / dto.QuizRevealed * 100, 1);

        // ---- 记账（按记账日期 RecordTime 归属年度）----
        // 总额与月度分布合并为一次 SQL 聚合：原来是把整年账目拉进内存再做 24 次扫描。
        var financeByMonth = await _db.AccountRecords.AsNoTracking()
            .Where(a => a.RecordTime >= start && a.RecordTime < end)
            .GroupBy(a => a.RecordTime.Month)
            .Select(g => new
            {
                Month = g.Key,
                Income = g.Sum(a => a.RecordType == AccountRecordType.Income ? a.Amount : 0m),
                Expense = g.Sum(a => a.RecordType == AccountRecordType.Expend ? a.Amount : 0m)
            })
            .ToListAsync(ct);
        dto.Income = financeByMonth.Sum(m => m.Income);
        dto.Expense = financeByMonth.Sum(m => m.Expense);

        // 月度收支：固定 12 个月补齐（前端画图省心）
        var financeMap = financeByMonth.ToDictionary(m => m.Month);
        var monthly = new List<MonthlyFinanceDto>(12);
        for (var m = 1; m <= 12; m++)
        {
            financeMap.TryGetValue(m, out var row);
            monthly.Add(new MonthlyFinanceDto
            {
                Month = $"{year}-{m:D2}",
                Income = row?.Income ?? 0m,
                Expense = row?.Expense ?? 0m,
            });
        }
        dto.MonthlyFinance = monthly;

        // 支出分类 top5：SQL 侧 GroupBy + OrderBy + Take，不再拉全量到内存排序
        dto.TopSpend = await _db.AccountRecords.AsNoTracking()
            .Where(a => a.RecordTime >= start && a.RecordTime < end
                        && a.RecordType == AccountRecordType.Expend)
            .GroupBy(a => string.IsNullOrWhiteSpace(a.Category) ? "其他" : a.Category)
            .Select(g => new CategorySpendDto { Category = g.Key, Amount = g.Sum(a => a.Amount) })
            .OrderByDescending(x => x.Amount)
            .Take(5)
            .ToListAsync(ct);

        // ---- 月度趋势：SQL 侧按月聚合，不再拉整年日记 / 矛盾实体 ----
        var moodByMonth = await _db.Diaries.AsNoTracking()
            .Where(d => d.DiaryDate != null && d.DiaryDate >= start && d.DiaryDate < end)
            .GroupBy(d => d.DiaryDate!.Value.Month)
            .Select(g => new { Month = g.Key, Avg = g.Average(d => d.MoodScore) })
            .ToListAsync(ct);
        var moodMap = moodByMonth.ToDictionary(m => m.Month);

        var conflictByMonth = await _db.Conflicts.AsNoTracking()
            .Where(c => c.OccurTime >= start && c.OccurTime < end)
            .GroupBy(c => c.OccurTime.Month)
            .Select(g => new { Month = g.Key, Cnt = g.Count() })
            .ToListAsync(ct);
        var conflictMap = conflictByMonth.ToDictionary(m => m.Month);

        for (var m = 1; m <= 12; m++)
        {
            moodMap.TryGetValue(m, out var mood);
            conflictMap.TryGetValue(m, out var conf);
            dto.MoodTrend.Add(new ChartPointDto
            {
                Label = $"{m}月",
                Value = mood == null ? 0 : Math.Round(mood.Avg, 1),
            });
            dto.ConflictTrend.Add(new ChartPointDto
            {
                Label = $"{m}月",
                Value = conf?.Cnt ?? 0,
            });
        }

        return dto;
    }
}
