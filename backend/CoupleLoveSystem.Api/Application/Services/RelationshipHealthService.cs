using CoupleLoveSystem.Core.Dtos;
using CoupleLoveSystem.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CoupleLoveSystem.Application.Services;

/// <summary>
/// 阶段三 4.3 关系健康度：只描述趋势，不给分数、不做排名、不与他人比较。
/// 给情侣关系打分是产品自杀 —— 这里刻意不提供任何 score 字段。
/// </summary>
public class RelationshipHealthService
{
    private readonly CoupleDbContext _db;
    public RelationshipHealthService(CoupleDbContext db) => _db = db;

    public async Task<RelationshipHealthDto> GetAsync(int months = 6, CancellationToken ct = default)
    {
        months = Math.Clamp(months, 1, 24);
        var from = DateTime.UtcNow.AddMonths(-months).Date;

        var diary = await _db.Diaries.Where(d => !d.IsDeleted && d.CreateTime >= from)
            .Select(d => new { d.CreateTime, d.MoodScore, d.CreateUserId }).ToListAsync(ct);
        var wish = await _db.Wishes.Where(w => !w.IsDeleted && w.CreateTime >= from)
            .Select(w => new { w.CreateTime, w.Status, w.CreateUserId }).ToListAsync(ct);
        var board = await _db.BoardMessages.Where(b => !b.IsDeleted && b.CreateTime >= from)
            .Select(b => new { b.CreateTime, b.CreateUserId }).ToListAsync(ct);
        var todo = await _db.Todos.Where(t => !t.IsDeleted && t.CreateTime >= from)
            .Select(t => new { t.CreateTime, t.DoneTime, t.CreateUserId }).ToListAsync(ct);
        var places = await _db.PlaceVisits.Where(p => !p.IsDeleted && p.CreateTime >= from)
            .Select(p => new { p.CreateTime, p.CreateUserId }).ToListAsync(ct);

        var monthly = new List<HealthMonthDto>();
        for (var i = months - 1; i >= 0; i--)
        {
            var start = new DateTime(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1).AddMonths(-i);
            var end = start.AddMonths(1);
            var d = diary.Where(x => x.CreateTime >= start && x.CreateTime < end).ToList();
            var b = board.Where(x => x.CreateTime >= start && x.CreateTime < end).ToList();
            var w = wish.Where(x => x.CreateTime >= start && x.CreateTime < end).ToList();
            var t = todo.Where(x => x.CreateTime >= start && x.CreateTime < end).ToList();
            var p = places.Where(x => x.CreateTime >= start && x.CreateTime < end).ToList();
            var total = d.Count + b.Count + w.Count + t.Count + p.Count;
            // 双向 = 当月五个互动模块中，留下记录的创建人覆盖两个人。
            // 仅统计创建人是否双方都出现，不读取正文，不计算任何分数或排名。
            var twoWay = d.Select(x => x.CreateUserId)
                .Concat(b.Select(x => x.CreateUserId))
                .Concat(w.Select(x => x.CreateUserId))
                .Concat(t.Select(x => x.CreateUserId))
                .Concat(p.Select(x => x.CreateUserId))
                .Distinct().Count() >= 2;
            monthly.Add(new HealthMonthDto
            {
                Label = $"{start.Year}-{start.Month:00}",
                Interactions = total,
                DiaryCount = d.Count,
                BoardCount = b.Count,
                PlaceCount = p.Count,
                AverageMood = d.Count == 0 ? 0 : Math.Round(d.Average(x => x.MoodScore), 1),
                WishCompleted = w.Count(x => x.Status == Core.Enums.WishStatus.Completed),
                TodoCompleted = t.Count(x => x.DoneTime.HasValue),
                IsTwoWay = twoWay
            });
        }

        var moodCurve = monthly.Where(m => m.DiaryCount > 0)
            .Select(m => new ChartPointDto { Label = m.Label, Value = m.AverageMood }).ToList();
        var lastTwo = monthly.TakeLast(2).ToArray();
        var trend = lastTwo.Length == 2
            ? lastTwo[1].Interactions >= lastTwo[0].Interactions ? "互动记录比上月更密集" : "互动记录比上月少了一些"
            : "记录还不多，先慢慢积累";
        var highlights = monthly.Where(m => m.Interactions > 0)
            .OrderByDescending(m => m.Interactions).Take(1)
            .Select(m => $"{m.Label} 记录了 {m.Interactions} 次互动")
            .ToList();

        return new RelationshipHealthDto
        {
            Months = monthly,
            MoodCurve = moodCurve,
            TrendText = trend,
            Highlights = highlights,
            TotalInteractions = monthly.Sum(m => m.Interactions),
            TwoWayMonths = monthly.Count(m => m.IsTwoWay)
        };
    }

    public async Task<HealthReportDto> WeeklyAsync(CancellationToken ct = default)
    {
        var data = await GetAsync(1, ct);
        return new HealthReportDto
        {
            Title = "最近一周 · 关系记录",
            Summary = data.TotalInteractions == 0
                ? "这一周还没有留下互动记录，随手记一笔就好。"
                : $"这一周共留下 {data.TotalInteractions} 条记录，{data.TrendText}。只描述事实，不代表关系好坏。",
            Highlights = data.Highlights
        };
    }
}
