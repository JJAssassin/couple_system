namespace CoupleLoveSystem.Core.Options;

/// <summary>
/// 阶段三 4.1 LLM 配置。默认 Enabled=false，且密钥只从环境变量 AI__ApiKey 注入，
/// 绝不写入 appsettings / 源码 / 前端。未配置时 Provider 返回 null，服务走确定性兜底。
/// </summary>
public class AiOptions
{
    public bool Enabled { get; set; } = false;

    /// <summary>OpenAI 兼容的 chat completions 端点，例如 https://api.example.com/v1/chat/completions。</summary>
    public string Endpoint { get; set; } = string.Empty;

    public string Model { get; set; } = string.Empty;

    public string? ApiKey { get; set; }

    /// <summary>单次生成最大 token，控制成本。</summary>
    public int MaxTokens { get; set; } = 600;

    /// <summary>请求超时秒数。</summary>
    public int TimeoutSeconds { get; set; } = 20;
}
