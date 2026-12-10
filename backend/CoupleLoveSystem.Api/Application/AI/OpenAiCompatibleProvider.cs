using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using CoupleLoveSystem.Core.Options;
using Microsoft.Extensions.Options;

namespace CoupleLoveSystem.Application.AI;

/// <summary>
/// OpenAI 兼容 Chat Completions Provider。默认关闭；无 Endpoint / Model / ApiKey 时 Enabled=false。
/// 使用独立 HttpClient（DI 注册），超时由配置控制；任何异常都转成 null，由上层降级。
/// </summary>
public sealed class OpenAiCompatibleProvider : ILLMProvider
{
    private readonly HttpClient _http;
    private readonly AiOptions _options;

    public OpenAiCompatibleProvider(HttpClient http, IOptions<AiOptions> options)
    {
        _http = http;
        _options = options.Value;
        if (!string.IsNullOrWhiteSpace(_options.ApiKey))
            _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _options.ApiKey);
    }

    public bool Enabled => _options.Enabled
        && !string.IsNullOrWhiteSpace(_options.Endpoint)
        && !string.IsNullOrWhiteSpace(_options.Model)
        && !string.IsNullOrWhiteSpace(_options.ApiKey);

    public async Task<string?> CompleteAsync(string systemPrompt, string userPrompt, CancellationToken ct = default)
    {
        if (!Enabled) return null;
        try
        {
            var payload = new
            {
                model = _options.Model,
                max_tokens = Math.Clamp(_options.MaxTokens, 64, 2000),
                temperature = 0.4,
                messages = new[]
                {
                    new { role = "system", content = systemPrompt },
                    new { role = "user", content = userPrompt }
                }
            };
            var res = await _http.PostAsJsonAsync(_options.Endpoint, payload, ct);
            if (!res.IsSuccessStatusCode) return null;
            var body = await res.Content.ReadFromJsonAsync<ChatResponse>(cancellationToken: ct);
            var text = body?.Choices?.FirstOrDefault()?.Message?.Content;
            return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
        }
        catch
        {
            return null; // 外部 AI 失败绝不连累主流程
        }
    }

    private sealed class ChatResponse
    {
        [JsonPropertyName("choices")]
        public List<Choice>? Choices { get; set; }
    }

    private sealed class Choice
    {
        [JsonPropertyName("message")]
        public Message? Message { get; set; }
    }

    private sealed class Message
    {
        [JsonPropertyName("content")]
        public string? Content { get; set; }
    }
}
