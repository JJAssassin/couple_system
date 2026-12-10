namespace CoupleLoveSystem.Application.AI;

/// <summary>
/// LLM Provider 抽象（阶段三 4.1）。返回值 null 表示「未配置 / 不可用 / 被安全策略拦截」，
/// 调用方必须走确定性兜底，绝不能让 AI 不可用变成空白页或 500。
/// </summary>
public interface ILLMProvider
{
    bool Enabled { get; }
    Task<string?> CompleteAsync(string systemPrompt, string userPrompt, CancellationToken ct = default);
}
