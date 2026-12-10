using CoupleLoveSystem.Application.Filters;
using CoupleLoveSystem.Core.Dtos;
using CoupleLoveSystem.Core.Enums;
using CoupleLoveSystem.Domain.Entities;
using CoupleLoveSystem.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CoupleLoveSystem.Application.Services;

public class TimelineService
{
    private readonly CoupleDbContext _db;

    /// <summary>摘要截断长度（与前端展示宽度匹配）。</summary>
    private const int SummaryMax = 50;

    /// <summary>
    /// SQL 侧预取窗口：先在数据库里截到这个长度再回内存做「换行转空格 + 精确截断」。
    /// 取 4 倍余量是因为清理是 1:1 字符映射（\r\n → 空格），
    /// 200 字符的窗口足以保证最终 50 字摘要与「全量加载后清理再截断」逐字节一致，
    /// 同时避免把整篇富文本 HTML（单篇可达数 KB ~ 数十 KB）拉进内存。
    /// </summary>
    private const int SummaryFetchWindow = SummaryMax * 4;

    public TimelineService(CoupleDbContext db) => _db = db;

    /// <summary>
    /// 聚合四类内容为统一时间轴条目。
    ///
    /// 2026-12 性能优化：原实现把四张表**全量 ToListAsync 拉进内存**再按年/月过滤，
    /// 且为了生成 50 字摘要加载了每篇日记的完整富文本 Content。问题有三：
    ///   ① 过滤发生在内存 —— 数据随情侣使用年限线性增长，年度报告页与时间轴页都受影响；
    ///   ② 日记 Content 是富文本 HTML，全量加载的传输/内存开销远大于摘要所需；
    ///   ③ 未加 AsNoTracking，EF 还要为每个实体建变更跟踪快照（纯读场景纯浪费）。
    /// 现在：年/月过滤下推到 SQL、只投影所需列（含 SQL 侧截断的摘要窗口）、全程 AsNoTracking。
    /// 输出的条目集合与顺序和优化前完全一致。
    /// </summary>
    public async Task<List<TimelineItemDto>> ListAsync(int? year, int? month, long currentUserId, CancellationToken ct = default)
    {
        // 年 / 月过滤下推：把 [from, to) 区间算出来交给 SQL。
        // 只给 month 不给 year 时无法用单一区间表达（跨所有年份的某月），退化为按 Month() 比较。
        DateTime? from = null, to = null;
        if (year.HasValue)
        {
            from = new DateTime(year.Value, month ?? 1, 1, 0, 0, 0, DateTimeKind.Utc);
            to = month.HasValue ? from.Value.AddMonths(1) : from.Value.AddYears(1);
        }

        var items = new List<TimelineItemDto>();

        // ---- 纪念日：需要 ComputeNextOccurrence()（C# 侧计算，无法翻译），故仍物化实体，
        //      但过滤已下推到 SQL，且标记 AsNoTracking 免去跟踪快照。
        var annQuery = _db.Anniversaries.AsNoTracking();
        if (from.HasValue) annQuery = annQuery.Where(a => a.TargetDate >= from.Value && a.TargetDate < to!.Value);
        else if (month.HasValue) annQuery = annQuery.Where(a => a.TargetDate.Month == month.Value);
        var anniversaries = await annQuery.ToListAsync(ct);

        items.AddRange(anniversaries.Select(a => new TimelineItemDto
        {
            Id = a.Id,
            Type = "anniversary",
            Title = a.Name,
            Date = a.TargetDate,
            Summary = null,
            RelatedId = a.Id,
            IsYearly = a.IsYearly,
            NextOccurrence = a.ComputeNextOccurrence()
        }));

        // ---- 日记：Date = DiaryDate ?? CreateTime（计算列，故区间过滤要写成 OR）。
        //      权限过滤（排除对方 PrivateSelf）必须在投影前应用，否则会被投影掉。
        var diaryQuery = PermissionFilter.WhereVisible(_db.Diaries.AsNoTracking(), currentUserId);
        if (from.HasValue)
            diaryQuery = diaryQuery.Where(d =>
                (d.DiaryDate != null && d.DiaryDate >= from.Value && d.DiaryDate < to!.Value) ||
                (d.DiaryDate == null && d.CreateTime >= from.Value && d.CreateTime < to!.Value));
        else if (month.HasValue)
            diaryQuery = diaryQuery.Where(d =>
                (d.DiaryDate != null && d.DiaryDate.Value.Month == month.Value) ||
                (d.DiaryDate == null && d.CreateTime.Month == month.Value));

        var diaries = await diaryQuery
            .Select(d => new
            {
                d.Id,
                d.Title,
                d.DiaryDate,
                d.CreateTime,
                // SQL 侧先截到窗口长度，避免整篇富文本过网
                ContentHead = d.Content.Length > SummaryFetchWindow
                    ? d.Content.Substring(0, SummaryFetchWindow)
                    : d.Content
            })
            .ToListAsync(ct);

        items.AddRange(diaries.Select(d => new TimelineItemDto
        {
            Id = d.Id,
            Type = "diary",
            Title = d.Title,
            Date = d.DiaryDate ?? d.CreateTime,
            Summary = TrimSummary(d.ContentHead, SummaryMax),
            RelatedId = d.Id
        }));

        // ---- 愿望：仅已完成；Date = CompleteTime ?? CreateTime
        var wishQuery = _db.Wishes.AsNoTracking().Where(w => w.Status == WishStatus.Completed);
        if (from.HasValue)
            wishQuery = wishQuery.Where(w =>
                (w.CompleteTime != null && w.CompleteTime >= from.Value && w.CompleteTime < to!.Value) ||
                (w.CompleteTime == null && w.CreateTime >= from.Value && w.CreateTime < to!.Value));
        else if (month.HasValue)
            wishQuery = wishQuery.Where(w =>
                (w.CompleteTime != null && w.CompleteTime.Value.Month == month.Value) ||
                (w.CompleteTime == null && w.CreateTime.Month == month.Value));

        var wishes = await wishQuery
            .Select(w => new { w.Id, w.Title, w.Description, w.CompleteTime, w.CreateTime })
            .ToListAsync(ct);

        items.AddRange(wishes.Select(w => new TimelineItemDto
        {
            Id = w.Id,
            Type = "wish",
            Title = w.Title,
            Date = w.CompleteTime ?? w.CreateTime,
            Summary = w.Description,
            RelatedId = w.Id
        }));

        // ---- 矛盾：Date = OccurTime
        var conflictQuery = _db.Conflicts.AsNoTracking();
        if (from.HasValue) conflictQuery = conflictQuery.Where(c => c.OccurTime >= from.Value && c.OccurTime < to!.Value);
        else if (month.HasValue) conflictQuery = conflictQuery.Where(c => c.OccurTime.Month == month.Value);

        var conflicts = await conflictQuery
            .Select(c => new { c.Id, c.Summary, c.OccurTime, c.RuleConclusion })
            .ToListAsync(ct);

        items.AddRange(conflicts.Select(c => new TimelineItemDto
        {
            Id = c.Id,
            Type = "conflict",
            Title = c.Summary,
            Date = c.OccurTime,
            Summary = c.RuleConclusion,
            RelatedId = c.Id
        }));

        items.Sort((a, b) => b.Date.CompareTo(a.Date));
        return items;
    }

    private static string? TrimSummary(string? text, int max)
    {
        if (string.IsNullOrEmpty(text)) return null;
        var clean = text.Replace("\r", " ").Replace("\n", " ").Trim();
        return clean.Length <= max ? clean : clean[..max] + "…";
    }
}
