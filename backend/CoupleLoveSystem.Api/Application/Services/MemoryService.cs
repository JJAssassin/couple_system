using CoupleLoveSystem.Application.AI;
using CoupleLoveSystem.Core.Dtos;
using CoupleLoveSystem.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CoupleLoveSystem.Application.Services;

/// <summary>
/// 阶段三 4.1 回忆自动生成。
///
/// 证据优先：所有事实都从本情侣库里查出来；LLM 只负责把事实串成一段话。
/// 生成的文本必须同时通过内容安全红线与「至少包含一个记录事实」校验，否则回退到确定性叙事。
/// 无 API Key / 无网络 / Provider 异常都不影响功能。
/// </summary>
public class MemoryService
{
    private readonly CoupleDbContext _db;
    private readonly ILLMProvider _llm;
    private static readonly string[] SafeSystemPrompt =
    {
        "你是情侣回忆文案助手。只能使用用户提供的事实，禁止编造日期、地点、人物或事件。",
        "语气温暖克制，不评判、不给关系建议、不出现心理咨询或医学判断。",
        "输出一段 80-160 字的中文叙事，不要标题，不要列表。"
    };

    public MemoryService(CoupleDbContext db, ILLMProvider llm)
    {
        _db = db;
        _llm = llm;
    }

    public async Task<MemoryStoryDto> OnThisDayAsync(DateTime nowUtc, CancellationToken ct = default)
    {
        var month = nowUtc.Month;
        var day = nowUtc.Day;
        var thisYear = nowUtc.Year;

        var diaries = await _db.Diaries
            .Where(d => d.DiaryDate != null && d.DiaryDate.Value.Month == month && d.DiaryDate.Value.Day == day
                        && d.DiaryDate.Value.Year < thisYear)
            .OrderByDescending(d => d.DiaryDate)
            .Take(5)
            .Select(d => new { d.Title, d.Content, d.DiaryDate })
            .ToListAsync(ct);

        var photos = await _db.Images
            .Where(i => i.ShootTime != null && i.ShootTime.Value.Month == month && i.ShootTime.Value.Day == day
                        && i.ShootTime.Value.Year < thisYear)
            .OrderByDescending(i => i.ShootTime)
            .Take(5)
            .Select(i => new { i.Remark, i.ShootTime })
            .ToListAsync(ct);

        var places = await _db.PlaceVisits
            .Where(p => p.VisitedAt.Month == month && p.VisitedAt.Day == day && p.VisitedAt.Year < thisYear)
            .OrderByDescending(p => p.VisitedAt)
            .Take(5)
            .Select(p => new { p.Title, p.City, p.VisitedAt })
            .ToListAsync(ct);

        var facts = diaries.Select(d => d.Title)
            .Concat(photos.Where(p => !string.IsNullOrWhiteSpace(p.Remark)).Select(p => p.Remark!))
            .Concat(places.Select(p => p.City is null ? p.Title : $"{p.City}的{p.Title}"))
            .Where(f => !string.IsNullOrWhiteSpace(f))
            .Distinct()
            .ToList();

        var raw = $"历史上的今天（{month}月{day}日）：\n"
            + string.Join("\n", diaries.Select(d => $"- 日记《{d.Title}》{d.DiaryDate:yyyy-MM-dd}"))
            + string.Join("\n", photos.Select(p => $"- 照片 {p.Remark ?? "未命名"} {p.ShootTime:yyyy-MM-dd}"))
            + string.Join("\n", places.Select(p => $"- 足迹 {p.Title}（{p.City ?? "地点未填"}）{p.VisitedAt:yyyy-MM-dd}"));

        var generated = await _llm.CompleteAsync(string.Join("\n", SafeSystemPrompt), raw, ct);
        var safe = AiContentSafety.IsSafe(generated) && AiContentSafety.GroundedIn(generated, facts);
        var narrative = safe ? generated! : Deterministic(raw, diaries.Count, photos.Count, places.Count);

        return new MemoryStoryDto
        {
            Title = $"{month}月{day}日 · 一年前的今天",
            Narrative = narrative,
            UsedAi = safe,
            SourceCount = facts.Count,
            Sources = facts.Take(10).ToList(),
            SuggestedSendHour = SuggestedSendHour()
        };
    }

    public async Task<MemoryStoryDto> MonthlyStoryAsync(int year, int month, CancellationToken ct = default)
    {
        var diaries = await _db.Diaries
            .Where(d => d.DiaryDate != null && d.DiaryDate.Value.Year == year && d.DiaryDate.Value.Month == month)
            .OrderBy(d => d.DiaryDate)
            .Take(12)
            .Select(d => new { d.Title, d.DiaryDate })
            .ToListAsync(ct);
        var places = await _db.PlaceVisits
            .Where(p => p.VisitedAt.Year == year && p.VisitedAt.Month == month)
            .OrderBy(p => p.VisitedAt)
            .Take(12)
            .Select(p => new { p.Title, p.City, p.VisitedAt })
            .ToListAsync(ct);

        var facts = diaries.Select(d => d.Title)
            .Concat(places.Select(p => p.City is null ? p.Title : $"{p.City}的{p.Title}"))
            .Where(f => !string.IsNullOrWhiteSpace(f)).ToList();
        var raw = $"{year}年{month}月的记录：\n"
            + string.Join("\n", diaries.Select(d => $"- {d.DiaryDate:MM-dd}《{d.Title}》"))
            + string.Join("\n", places.Select(p => $"- {p.VisitedAt:MM-dd} {p.Title}"));
        var generated = await _llm.CompleteAsync(string.Join("\n", SafeSystemPrompt), raw, ct);
        var safe = AiContentSafety.IsSafe(generated) && AiContentSafety.GroundedIn(generated, facts);
        return new MemoryStoryDto
        {
            Title = $"{year}年{month}月 · 我们的故事",
            Narrative = safe ? generated! : Deterministic(raw, diaries.Count, 0, places.Count),
            UsedAi = safe,
            SourceCount = facts.Count,
            Sources = facts.Take(10).ToList(),
            SuggestedSendHour = SuggestedSendHour()
        };
    }

    /// <summary>推送时机优化：取双方日记创建时间的众数小时；样本不足时回退 20 点。</summary>
    private int SuggestedSendHour()
    {
        var hours = _db.Diaries.AsNoTracking().Select(d => d.CreateTime.Hour).ToList();
        return hours.Count < 3 ? 20 : hours.GroupBy(h => h).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).First().Key;
    }

    private static string Deterministic(string raw, int diaryCount, int photoCount, int placeCount)
    {
        if (diaryCount + photoCount + placeCount == 0)
            return "那天还没有留下记录。等你们写下第一篇日记或拍下第一张照片，这里会长出属于你们的故事。";
        var parts = new List<string>();
        if (diaryCount > 0) parts.Add($"{diaryCount} 篇日记");
        if (photoCount > 0) parts.Add($"{photoCount} 张照片");
        if (placeCount > 0) parts.Add($"{placeCount} 处足迹");
        return $"翻到这一天，你们留下了{string.Join("、", parts)}。记录未必完整，但那天确实发生过——这就是最值得我们记住的部分。";
    }
}
