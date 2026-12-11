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
/// APNs 推送渠道（阶段一 2.1，iOS / Capacitor iOS）。
///
/// 认证采用 Token 方式（P8 + JWT/ES256）：比 P12 证书更易轮换、无过期风险。
/// 刻意用 BCL 的 ECDsa 自行签发 JWT，不引入 jose-jwt / Apple 官方 SDK 等新依赖
/// —— 与项目「零额外依赖」的既有取向一致（SMTP 也用 BCL SmtpClient）。
///
/// 平台回执处理（决定令牌去留）：
///   · 200 → Sent
///   · 410 Unregistered / 400 BadDeviceToken → Invalid，编排器据此停用令牌
///   · 429 / 5xx → Failed（可重试）
///   · 其余 4xx → Failed（配置问题，由日志暴露）
/// </summary>
public class ApnsPushChannel : INotificationChannel
{
    private readonly HttpClient _http;
    private readonly PushOptions _opt;
    private readonly CoupleDbContext _db;
    private readonly ILogger<ApnsPushChannel> _logger;

    // JWT 缓存：APNs 要求 token 有效期 ≤ 1 小时，且建议复用（频繁签发会被限流）
    private static readonly SemaphoreSlim TokenLock = new(1, 1);
    private static string? _cachedJwt;
    private static DateTime _jwtExpiresAt = DateTime.MinValue;

    public ApnsPushChannel(
        HttpClient http,
        IOptions<PushOptions> opt,
        CoupleDbContext db,
        ILogger<ApnsPushChannel> logger)
    {
        _http = http;
        _opt = opt.Value;
        _db = db;
        _logger = logger;
    }

    public string Name => "apns";

    public bool Enabled =>
        _opt.Enabled && _opt.Apns.Enabled &&
        !string.IsNullOrWhiteSpace(_opt.Apns.BundleId) &&
        !string.IsNullOrWhiteSpace(_opt.Apns.TeamId) &&
        !string.IsNullOrWhiteSpace(_opt.Apns.KeyId) &&
        !string.IsNullOrWhiteSpace(_opt.Apns.P8PrivateKey);

    public async Task<DeliveryResult> SendAsync(NotificationPayload payload, CancellationToken ct = default)
    {
        if (!Enabled)
            return new DeliveryResult(DeliveryStatus.Skipped, Name, "APNs 未配置或未启用");

        try
        {
            // 取该用户全部有效 iOS 设备；一个都不存在时返回 Skipped 而非失败
            var tokens = await _db.DeviceTokens.IgnoreQueryFilters()
                .Where(t => t.UserId == payload.ReceiverUserId
                         && t.Platform == PushPlatform.Apns
                         && t.IsActive && !t.IsDeleted)
                .Select(t => new { t.Id, t.Token })
                .ToListAsync(ct);

            if (tokens.Count == 0)
                return new DeliveryResult(DeliveryStatus.Skipped, Name, "该用户无有效 iOS 设备令牌");

            var jwt = await GetJwtAsync(_opt.Apns, ct);
            if (jwt is null)
                return new DeliveryResult(DeliveryStatus.Failed, Name, "APNs JWT 签发失败");

            var host = _opt.Apns.UseSandbox ? _opt.Apns.SandboxHost : _opt.Apns.ProductionHost;
            var body = BuildBody(payload);

            // 多设备逐个投递：任一成功即视为 Sent（幂等键保证重试时已成功的设备不会被重复打扰）
            var anySent = false;
            string? lastError = null;

            foreach (var t in tokens)
            {
                var url = $"{host}/3/device/{t.Token}";
                using var req = new HttpRequestMessage(HttpMethod.Post, url)
                {
                    Content = new StringContent(body, Encoding.UTF8, "application/json")
                };
                req.Headers.Authorization = new AuthenticationHeaderValue("bearer", jwt);
                req.Headers.TryAddWithoutValidation("apns-topic", _opt.Apns.BundleId);
                req.Headers.TryAddWithoutValidation("apns-push-type", "alert");
                // 过期时间：APNs 会在此之后丢弃投递；取 1 小时，兼顾时效与离线送达
                req.Headers.TryAddWithoutValidation("apns-expiration", DateTimeOffset.UtcNow.AddHours(1).ToUnixTimeSeconds().ToString());
                // 折叠标识：同一条业务通知的重复投递在设备上折叠，避免刷屏
                req.Headers.TryAddWithoutValidation("apns-collapse-id", payload.DedupeKey ?? $"msg-{payload.SystemMessageId ?? 0}");
                req.Headers.TryAddWithoutValidation("apns-priority", "10");

                using var resp = await _http.SendAsync(req, ct);
                if (resp.IsSuccessStatusCode)
                {
                    anySent = true;
                    continue;
                }

                var reason = await ReadReasonAsync(resp, ct);
                lastError = reason;

                // 令牌失效：停用（而非物理删除），保留审计线索
                if (resp.StatusCode == HttpStatusCode.Gone ||
                    (resp.StatusCode == HttpStatusCode.BadRequest &&
                     reason is not null && (reason.Contains("BadDeviceToken") || reason.Contains("Unregistered"))))
                {
                    await DeactivateTokenAsync(t.Id, reason ?? "APNs 报告令牌失效", ct);
                    _logger.LogInformation("APNs 令牌已停用（user={UserId}, tokenId={TokenId}, reason={Reason}）",
                        payload.ReceiverUserId, t.Id, reason);
                    continue;
                }

                _logger.LogWarning("APNs 投递失败（user={UserId}, status={Status}, reason={Reason}）",
                    payload.ReceiverUserId, (int)resp.StatusCode, reason);
            }

            return anySent
                ? new DeliveryResult(DeliveryStatus.Sent, Name)
                : new DeliveryResult(DeliveryStatus.Failed, Name, lastError ?? "全部设备投递失败");
        }
        catch (Exception ex)
        {
            // 通知失败绝不能连累业务主流程
            _logger.LogError(ex, "APNs 推送异常（user={UserId}）", payload.ReceiverUserId);
            return new DeliveryResult(DeliveryStatus.Failed, Name, ex.Message);
        }
    }

    /// <summary>构造 APNs 负载。深链放在自定义 data 里，由 App 侧点击后路由。</summary>
    private string BuildBody(NotificationPayload payload)
    {
        var aps = new Dictionary<string, object>
        {
            ["alert"] = new Dictionary<string, string>
            {
                ["title"] = payload.Title,
                ["body"] = payload.Content ?? string.Empty
            },
            ["sound"] = "default",
            // 角标由 App 侧按未读数维护，这里给 1 促使其刷新
            ["badge"] = 1,
            ["mutable-content"] = 1
        };

        var root = new Dictionary<string, object>
        {
            ["aps"] = aps,
            ["deepLink"] = payload.DeepLink ?? "/message",
            ["type"] = ((int)payload.Type).ToString()
        };

        return JsonSerializer.Serialize(root);
    }

    private static async Task<string?> ReadReasonAsync(HttpResponseMessage resp, CancellationToken ct)
    {
        try
        {
            var json = await resp.Content.ReadAsStringAsync(ct);
            if (string.IsNullOrWhiteSpace(json)) return null;
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.TryGetProperty("reason", out var r) ? r.GetString() : json;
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
            _logger.LogWarning(ex, "停用失效 APNs 令牌失败（tokenId={TokenId}, reason={Reason}）", tokenId, reason);
        }
    }

    /// <summary>
    /// 签发（或复用缓存的）APNs Provider JWT（ES256）。
    /// 缓存 50 分钟（APNs 规定 token 有效期 60 分钟，留 10 分钟余量避免边界失效）。
    /// </summary>
    private static async Task<string?> GetJwtAsync(ApnsOptions apns, CancellationToken ct)
    {
        await TokenLock.WaitAsync(ct);
        try
        {
            if (_cachedJwt is not null && DateTime.UtcNow < _jwtExpiresAt)
                return _cachedJwt;

            var header = Base64UrlEncode(JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, string>
            {
                ["alg"] = "ES256",
                ["kid"] = apns.KeyId!
            }));
            // APNs 规范：iss 是 Team ID「字符串」（多为字母数字混合，如 9L5Q4H7ABC），
            // 绝不可按 long 解析——纯字母 Team ID 会抛 FormatException 被吞成静默跳过，
            // 纯数字 Team ID 虽能解析却会序列化成数字，同样不符合 APNs 的 iss 类型要求。
            // 因此用 object 字典混合承载：iss=string，iat=number。
            var claims = Base64UrlEncode(JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, object>
            {
                ["iss"] = apns.TeamId!,
                ["iat"] = DateTimeOffset.UtcNow.ToUnixTimeSeconds()
            }));

            var signingInput = $"{header}.{claims}";
            using var ecdsa = ECDsa.Create();
            // 环境变量 / .env 注入 PEM 时通常把换行写成字面 "\n"（单行存储），
            // ImportFromPem 只认真实换行，故先归一化；真实换行场景不受影响。
            var p8 = NormalizePem(apns.P8PrivateKey!);
            ecdsa.ImportFromPem(p8);

            // ES256 签名输出必须是 r||s 拼接的 64 字节裸格式（JWS 要求），而 DER 需转换。
            // 关键：必须显式指定 Rfc3279DerSequence —— .NET 8 上 ECDsa.SignData 默认返回
            // 的已是 P1363 raw（64 字节），再喂给 ConvertDerToRaw 会因缺 0x30 头而返回 null，
            // 导致 JWT 静默签发失败（APNs 推送永远跳过）。显式 DER 保证跨平台行为一致。
            var der = ecdsa.SignData(
                Encoding.UTF8.GetBytes(signingInput),
                HashAlgorithmName.SHA256,
                DSASignatureFormat.Rfc3279DerSequence);
            var raw = ConvertDerToRaw(der);
            if (raw is null) return null;

            _cachedJwt = $"{signingInput}.{Base64UrlEncode(raw)}";
            _jwtExpiresAt = DateTime.UtcNow.AddMinutes(50);
            return _cachedJwt;
        }
        catch
        {
            return null;
        }
        finally
        {
            TokenLock.Release();
        }
    }

    /// <summary>
    /// 将 ECDSA 的 DER 编码签名（SEQUENCE{INTEGER r, INTEGER s}）转为 JWS 要求的 r||s 裸格式（各 32 字节）。
    /// DER 中 INTEGER 可能带前导 0 或被截断高位零，必须逐字段规范化长度。
    /// </summary>
    private static byte[]? ConvertDerToRaw(byte[] der)
    {
        try
        {
            int offset = 0;
            if (der[offset++] != 0x30) return null;          // SEQUENCE
            int seqLen = der[offset++];
            if (seqLen > 0x80) offset++;                     // 长长度形式（本场景不会命中，保留防御）

            static byte[]? ReadInt(byte[] buf, ref int pos)
            {
                if (buf[pos++] != 0x02) return null;          // INTEGER
                int len = buf[pos++];
                var val = new byte[len];
                Buffer.BlockCopy(buf, pos, val, 0, len);
                pos += len;
                return val;
            }

            var r = ReadInt(der, ref offset);
            var s = ReadInt(der, ref offset);
            if (r is null || s is null) return null;

            var raw = new byte[64];
            CopyFixed(r, raw, 0);
            CopyFixed(s, raw, 32);
            return raw;
        }
        catch { return null; }
    }

    /// <summary>把变长 INTEGER 规范写入固定 32 字节槽位：去掉前导 0，右侧对齐。</summary>
    private static void CopyFixed(byte[] src, byte[] dst, int dstOffset)
    {
        var v = src;
        // 去掉 DER 为保证正数而加的前导 0
        while (v.Length > 32 && v[0] == 0x00) v = v[1..];
        if (v.Length > 32)
        {
            // 仍超长说明实现异常，截取低 32 字节（保持与多数 JWT 库一致的降级行为）
            v = v[^32..];
        }
        Buffer.BlockCopy(v, 0, dst, dstOffset + (32 - v.Length), v.Length);
    }

    /// <summary>
    /// 把字面转义的换行（\n / \r\n）还原为真实换行，兼容 .env 单行注入 PEM 的场景。
    /// 已是真实换行的 PEM 不受影响。
    /// </summary>
    private static string NormalizePem(string pem)
        => pem.Replace("\\r\\n", "\r\n").Replace("\\n", "\n");

    private static string Base64UrlEncode(byte[] bytes)
        => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
