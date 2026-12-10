using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CoupleLoveSystem.Core.Options;
using CoupleLoveSystem.Domain.Entities;
using CoupleLoveSystem.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CoupleLoveSystem.Application.Notifications.Channels;

/// <summary>
/// FCM 推送渠道（阶段一 2.1，Android / Capacitor Android），走 HTTP v1 API。
///
/// 认证：Service Account JSON → 自签 RS256 JWT → 换取 OAuth2 Access Token（缓存至过期前 5 分钟）。
/// 与 APNs 同构地用 BCL RSA 自行签发，不引入 Google.Apis.Auth 等重型依赖。
///
/// 平台回执处理：
///   · 200 且无 error → Sent
///   · UNREGISTERED / INVALID_ARGUMENT(token) → Invalid，停用令牌
///   · 429 / 5xx / UNAVAILABLE → Failed（可重试）
/// </summary>
public class FcmPushChannel : INotificationChannel
{
    private readonly HttpClient _http;
    private readonly PushOptions _opt;
    private readonly CoupleDbContext _db;
    private readonly ILogger<FcmPushChannel> _logger;

    private static readonly SemaphoreSlim TokenLock = new(1, 1);
    private static string? _cachedAccessToken;
    private static DateTime _tokenExpiresAt = DateTime.MinValue;

    private const string Scope = "https://www.googleapis.com/auth/firebase.messaging";
    private const string TokenUri = "https://oauth2.googleapis.com/token";

    public FcmPushChannel(
        HttpClient http,
        IOptions<PushOptions> opt,
        CoupleDbContext db,
        ILogger<FcmPushChannel> logger)
    {
        _http = http;
        _opt = opt.Value;
        _db = db;
        _logger = logger;
    }

    public string Name => "fcm";

    public bool Enabled =>
        _opt.Enabled && _opt.Fcm.Enabled &&
        !string.IsNullOrWhiteSpace(_opt.Fcm.ProjectId) &&
        !string.IsNullOrWhiteSpace(_opt.Fcm.ServiceAccountJson);

    public async Task<DeliveryResult> SendAsync(NotificationPayload payload, CancellationToken ct = default)
    {
        if (!Enabled)
            return new DeliveryResult(DeliveryStatus.Skipped, Name, "FCM 未配置或未启用");

        try
        {
            var tokens = await _db.DeviceTokens.IgnoreQueryFilters()
                .Where(t => t.UserId == payload.ReceiverUserId
                         && t.Platform == PushPlatform.Fcm
                         && t.IsActive && !t.IsDeleted)
                .Select(t => new { t.Id, t.Token })
                .ToListAsync(ct);

            if (tokens.Count == 0)
                return new DeliveryResult(DeliveryStatus.Skipped, Name, "该用户无有效 Android 设备令牌");

            var accessToken = await GetAccessTokenAsync(ct);
            if (accessToken is null)
                return new DeliveryResult(DeliveryStatus.Failed, Name, "FCM Access Token 获取失败");

            var url = $"https://fcm.googleapis.com/v1/projects/{_opt.Fcm.ProjectId}/messages:send";
            var anySent = false;
            string? lastError = null;

            foreach (var t in tokens)
            {
                using var req = new HttpRequestMessage(HttpMethod.Post, url)
                {
                    Content = new StringContent(BuildBody(payload, t.Token), Encoding.UTF8, "application/json")
                };
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

                using var resp = await _http.SendAsync(req, ct);
                var reason = await ReadErrorAsync(resp, ct);

                if (resp.IsSuccessStatusCode)
                {
                    anySent = true;
                    continue;
                }

                lastError = reason;

                // 令牌失效判定：FCM v1 用 error.details[].errorCode 表达
                if (reason is not null && (reason.Contains("UNREGISTERED") || reason.Contains("INVALID_ARGUMENT")))
                {
                    await DeactivateTokenAsync(t.Id, reason, ct);
                    _logger.LogInformation("FCM 令牌已停用（user={UserId}, tokenId={TokenId}, reason={Reason}）",
                        payload.ReceiverUserId, t.Id, reason);
                    continue;
                }

                _logger.LogWarning("FCM 投递失败（user={UserId}, status={Status}, reason={Reason}）",
                    payload.ReceiverUserId, (int)resp.StatusCode, reason);
            }

            return anySent
                ? new DeliveryResult(DeliveryStatus.Sent, Name)
                : new DeliveryResult(DeliveryStatus.Failed, Name, lastError ?? "全部设备投递失败");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "FCM 推送异常（user={UserId}）", payload.ReceiverUserId);
            return new DeliveryResult(DeliveryStatus.Failed, Name, ex.Message);
        }
    }

    private string BuildBody(NotificationPayload payload, string token)
    {
        var message = new Dictionary<string, object>
        {
            ["token"] = token,
            ["notification"] = new Dictionary<string, string>
            {
                ["title"] = payload.Title,
                ["body"] = payload.Content ?? string.Empty
            },
            // data 必须全为字符串（FCM 限制）
            ["data"] = new Dictionary<string, string>
            {
                ["deepLink"] = payload.DeepLink ?? "/message",
                ["type"] = ((int)payload.Type).ToString(),
                ["dedupeKey"] = payload.DedupeKey ?? string.Empty
            },
            ["android"] = new Dictionary<string, object>
            {
                ["priority"] = "high",
                ["notification"] = new Dictionary<string, string>
                {
                    ["channel_id"] = "couple_default",
                    ["click_action"] = "OPEN_DEEP_LINK"
                }
            }
        };

        return JsonSerializer.Serialize(new Dictionary<string, object> { ["message"] = message });
    }

    private static async Task<string?> ReadErrorAsync(HttpResponseMessage resp, CancellationToken ct)
    {
        try
        {
            var json = await resp.Content.ReadAsStringAsync(ct);
            if (string.IsNullOrWhiteSpace(json)) return null;
            // FCM v1 错误体形如 {"error":{"code":404,"status":"NOT_FOUND","details":[{"@type":"...","errorCode":"UNREGISTERED"}]}}
            return json;
        }
        catch { return null; }
    }

    private async Task DeactivateTokenAsync(long tokenId, string reason, CancellationToken ct)
    {
        try
        {
            var entity = await _db.DeviceTokens.IgnoreQueryFilters().FirstOrDefaultAsync(t => t.Id == tokenId, ct);
            if (entity is null) return;
            entity.IsActive = false;
            entity.UpdateTime = DateTime.UtcNow;
            await _db.SaveChangesAsync(ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "停用失效 FCM 令牌失败（tokenId={TokenId}, reason={Reason}）", tokenId, reason);
        }
    }

    /// <summary>
    /// 用 Service Account 换取 OAuth2 Access Token（缓存至过期前 5 分钟）。
    /// 走 Google 的 JWT Bearer Flow：自签 RS256 断言 → POST /token 换 access_token。
    /// </summary>
    private async Task<string?> GetAccessTokenAsync(CancellationToken ct)
    {
        await TokenLock.WaitAsync(ct);
        try
        {
            if (_cachedAccessToken is not null && DateTime.UtcNow < _tokenExpiresAt)
                return _cachedAccessToken;

            using var doc = JsonDocument.Parse(_opt.Fcm.ServiceAccountJson!);
            var root = doc.RootElement;
            var clientEmail = root.GetProperty("client_email").GetString();
            var privateKeyPem = root.GetProperty("private_key").GetString();
            var tokenUri = root.TryGetProperty("token_uri", out var tu) ? tu.GetString() : TokenUri;
            if (clientEmail is null || privateKeyPem is null) return null;

            var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var header = Base64UrlEncode(JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, string> { ["alg"] = "RS256", ["typ"] = "JWT" }));
            var claims = Base64UrlEncode(JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, object>
            {
                ["iss"] = clientEmail,
                ["scope"] = Scope,
                ["aud"] = tokenUri!,
                ["iat"] = now,
                ["exp"] = now + 3600
            }));

            var signingInput = $"{header}.{claims}";
            using var rsa = RSA.Create();
            rsa.ImportFromPem(privateKeyPem);
            var sig = rsa.SignData(Encoding.UTF8.GetBytes(signingInput), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            var assertion = $"{signingInput}.{Base64UrlEncode(sig)}";

            using var req = new HttpRequestMessage(HttpMethod.Post, tokenUri)
            {
                Content = new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["grant_type"] = "urn:ietf:params:oauth:grant-type:jwt-bearer",
                    ["assertion"] = assertion
                })
            };

            using var resp = await _http.SendAsync(req, ct);
            if (!resp.IsSuccessStatusCode) return null;

            var body = await resp.Content.ReadAsStringAsync(ct);
            using var tokenDoc = JsonDocument.Parse(body);
            if (!tokenDoc.RootElement.TryGetProperty("access_token", out var at)) return null;

            var expiresIn = tokenDoc.RootElement.TryGetProperty("expires_in", out var ei) && ei.TryGetInt32(out var sec) ? sec : 3600;
            _cachedAccessToken = at.GetString();
            // 提前 5 分钟失效，避免边界期用到过期 token
            _tokenExpiresAt = DateTime.UtcNow.AddSeconds(Math.Max(60, expiresIn - 300));
            return _cachedAccessToken;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "获取 FCM Access Token 失败");
            return null;
        }
        finally
        {
            TokenLock.Release();
        }
    }

    private static string Base64UrlEncode(byte[] bytes)
        => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
