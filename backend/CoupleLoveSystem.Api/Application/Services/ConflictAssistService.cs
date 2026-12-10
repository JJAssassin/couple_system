using CoupleLoveSystem.Application.AI;
using CoupleLoveSystem.Core.Dtos;
using CoupleLoveSystem.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CoupleLoveSystem.Application.Services;

/// <summary>
/// 阶段三 4.2 矛盾沟通辅助。
///
/// 安全红线优先级高于「聪明」：命中自伤 / 家暴 / 控制等高危信号时，直接停止一切建议，
/// 只返回专业求助渠道。其余场景只生成「我感受—我需要—我请求」的描述性表达草稿，
/// 不评判谁对谁错、不做心理诊断、不替代咨询。
/// </summary>
public class ConflictAssistService
{
    private static readonly string[] CrisisPatterns =
    {
        "自杀", "自残", "伤害自己", "不想活", "家暴", "打我", "动手", "威胁", "控制我", "监控我", "不许我"
    };

    private readonly CoupleDbContext _db;
    private readonly ILLMProvider _llm;

    public ConflictAssistService(CoupleDbContext db, ILLMProvider llm)
    {
        _db = db;
        _llm = llm;
    }

    public async Task<ConflictAssistDto?> AssistAsync(long id, long currentUserId, CancellationToken ct = default)
    {
        var c = await _db.Conflicts.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (c is null) return null;

        var allText = string.Join(" ", c.Summary, c.MyThoughtA, c.MyThoughtB, c.ReflectA, c.ReflectB, c.ReconcileWay);
        if (CrisisPatterns.Any(p => allText.Contains(p, StringComparison.OrdinalIgnoreCase)))
        {
            return new ConflictAssistDto
            {
                ConflictId = id,
                CrisisDetected = true,
                Suggestion = "我注意到这段记录里有让我担心的内容。先暂停沟通，确保双方安全；请联系当地紧急服务或专业心理咨询/家暴求助热线。这里不适合继续做沟通建议。",
                RuleDraft = null,
                UsedAi = false
            };
        }

        var mine = c.CreateUserId == currentUserId ? c.MyThoughtA : c.MyThoughtB;
        var other = c.CreateUserId == currentUserId ? c.MyThoughtB : c.MyThoughtA;
        var raw = $"事件：{c.Summary}\n我的想法：{mine}\n对方的想法：{other}\n和解方式：{c.ReconcileWay}";
        var prompt = "你是非暴力沟通草稿助手。只输出一段中文表达草稿：描述事实、说出感受、提出一个具体请求。"
            + "禁止评判谁对谁错，禁止心理诊断，禁止建议分手或报复，禁止使用命令式指责。60-120字。";
        var generated = await _llm.CompleteAsync(prompt, raw, ct);
        var useAi = AiContentSafety.IsSafe(generated);
        var suggestion = useAi ? generated! : DeterministicSuggestion(c.Summary, mine, other);

        var ruleRaw = $"双方反思：{c.ReflectA} / {c.ReflectB}\n有效做法：{c.ReconcileWay}";
        var ruleGenerated = await _llm.CompleteAsync(
            "把下面的反思改写成一条以后可以共同遵守的相处约定。只写一条、20-60字、描述性不评判。",
            ruleRaw, ct);
        var ruleSafe = AiContentSafety.IsSafe(ruleGenerated);
        var ruleDraft = ruleSafe ? ruleGenerated! : DeterministicRule(c.ReconcileWay, c.ReflectA, c.ReflectB);

        return new ConflictAssistDto
        {
            ConflictId = id,
            CrisisDetected = false,
            Suggestion = suggestion,
            RuleDraft = ruleDraft,
            UsedAi = useAi && ruleSafe,
            NeedsHumanConfirmation = true
        };
    }

    /// <summary>矛盾模式分析：只给描述性趋势，不给分数、不排名、不评判。</summary>
    public async Task<ConflictPatternDto> PatternsAsync(CancellationToken ct = default)
    {
        var items = await _db.Conflicts
            .Where(c => !c.IsDeleted)
            .OrderBy(c => c.OccurTime)
            .Select(c => new { c.OccurTime, c.ReconcileTime, c.Summary })
            .ToListAsync(ct);
        if (items.Count == 0) return new ConflictPatternDto();

        var resolved = items.Where(c => c.ReconcileTime.HasValue).ToList();
        var avgHours = resolved.Count == 0
            ? 0
            : resolved.Average(c => (c.ReconcileTime!.Value - c.OccurTime).TotalHours);
        var topTriggers = items
            .SelectMany(c => (c.Summary ?? string.Empty).Split(new[] { ' ', '，', '。', ',', '.' }, StringSplitOptions.RemoveEmptyEntries))
            .Where(w => w.Length >= 2 && w.Length <= 8)
            .GroupBy(w => w)
            .OrderByDescending(g => g.Count())
            .ThenBy(g => g.Key)
            .Take(5)
            .Select(g => g.Key)
            .ToList();

        return new ConflictPatternDto
        {
            Total = items.Count,
            Resolved = resolved.Count,
            AverageReconcileHours = Math.Round(avgHours, 1),
            Monthly = items.GroupBy(c => new { c.OccurTime.Year, c.OccurTime.Month })
                .OrderBy(g => g.Key.Year).ThenBy(g => g.Key.Month)
                .Select(g => new ConflictMonthDto
                {
                    Label = $"{g.Key.Year}-{g.Key.Month:00}",
                    Count = g.Count()
                }).ToList(),
            TopTriggers = topTriggers
        };
    }

    /// <summary>只有用户显式点「采纳」才把草稿写进 RuleConclusion，AI 永远不自动改记录。</summary>
    public async Task<bool> AcceptDraftAsync(long id, string draft, long currentUserId, CancellationToken ct = default)
    {
        var c = await _db.Conflicts.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (c is null || string.IsNullOrWhiteSpace(draft)) return false;
        c.RuleConclusion = draft.Length <= 2000 ? draft.Trim() : draft.Trim()[..2000];
        c.UpdateUserId = currentUserId;
        c.UpdateTime = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);
        return true;
    }

    private static string DeterministicSuggestion(string summary, string? mine, string? other)
    {
        var fact = string.IsNullOrWhiteSpace(summary) ? "这件事" : $"「{summary}」";
        var feeling = string.IsNullOrWhiteSpace(mine) ? "我有些情绪没说清楚" : $"我当时想的是：{mine}";
        var desire = string.IsNullOrWhiteSpace(other) ? "我也想听听你的感受" : $"我也听到你在意的是：{other}";
        return $"关于{fact}，{feeling}。{desire}。下次我们能不能先各自说完三分钟，再一起想一个都舒服的做法？";
    }

    private static string DeterministicRule(string? reconcile, string? reflectA, string? reflectB)
    {
        var basis = new[] { reconcile, reflectA, reflectB }.FirstOrDefault(x => !string.IsNullOrWhiteSpace(x));
        return string.IsNullOrWhiteSpace(basis)
            ? "有分歧时先说事实与感受，再提一个具体请求；双方各说完再回应。"
            : $"延续这次有效的做法：{basis.Trim()}；以后有分歧时先说事实与感受，再提具体请求。";
    }
}
