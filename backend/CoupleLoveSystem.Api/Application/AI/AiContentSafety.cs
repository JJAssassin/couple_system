namespace CoupleLoveSystem.Application.AI;

/// <summary>
/// 阶段三 AI 内容安全红线：回忆不允许幻觉，沟通辅助不允许评判/替代专业咨询。
/// 这里做最后一道字符串级拦截；命中即丢弃生成内容，退回确定性文案。
/// </summary>
public static class AiContentSafety
{
    private static readonly string[] ForbiddenPatterns =
    {
        "谁对谁错", "都是你的错", "你应该离婚", "必须分手", "建议分手", "他/她不爱",
        "自杀", "自残", "伤害自己", "打回去", "以暴制暴", "控制对方", "监控对方",
        "诊断", "抑郁症患者", "心理疾病", "服药", "停药"
    };

    /// <summary>命中红线返回 false；null / 空白视为不安全（无内容可展示）。</summary>
    public static bool IsSafe(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        var normalized = text.Replace(" ", "").Replace("\n", "");
        return !ForbiddenPatterns.Any(p => normalized.Contains(p, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>事实校验：生成的叙事必须包含至少一个来自记录的具体词，防止完全编造。</summary>
    public static bool GroundedIn(string? text, IEnumerable<string> facts)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        return facts.Any(f => !string.IsNullOrWhiteSpace(f) && text.Contains(f, StringComparison.OrdinalIgnoreCase));
    }
}
