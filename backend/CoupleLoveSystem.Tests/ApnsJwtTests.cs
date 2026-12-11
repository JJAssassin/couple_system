using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CoupleLoveSystem.Application.Notifications.Channels;
using CoupleLoveSystem.Core.Options;
using Xunit;

namespace CoupleLoveSystem.Tests;

/// <summary>
/// APNs Provider JWT 签发回归测试。
///
/// 背景：原实现把 Team ID 当 long.Parse，字母数字混合的 Team ID（如 9L5Q4H7ABC）
/// 会解析失败被 catch 吞掉，导致推送静默跳过；纯数字 Team ID 虽能解析却会把 iss
/// 序列化成数字，不符合 APNs 规范。本测试通过反射直接调用私有签发方法，
/// 解码 JWT payload 断言 iss 为字符串、iat 为数字，并验证 P8 私钥字面 \n 归一化。
/// </summary>
public class ApnsJwtTests
{
    private static readonly MethodInfo GetJwtMethod =
        typeof(ApnsPushChannel).GetMethod("GetJwtAsync", BindingFlags.NonPublic | BindingFlags.Static)!;

    private static readonly FieldInfo CachedJwtField =
        typeof(ApnsPushChannel).GetField("_cachedJwt", BindingFlags.NonPublic | BindingFlags.Static)!;

    private static readonly FieldInfo ExpiresField =
        typeof(ApnsPushChannel).GetField("_jwtExpiresAt", BindingFlags.NonPublic | BindingFlags.Static)!;

    /// <summary>每次调用前清空静态 JWT 缓存，保证各用例独立。</summary>
    private static void ResetCache()
    {
        CachedJwtField.SetValue(null, null);
        ExpiresField.SetValue(null, DateTime.MinValue);
    }

    /// <summary>生成一枚真实 P-256 PKCS#8 私钥（P8 内容）。</summary>
    private static string NewP8() => ECDsa.Create(ECCurve.NamedCurves.nistP256).ExportPkcs8PrivateKeyPem();

    private static async Task<string?> SignAsync(string teamId, string p8)
    {
        ResetCache();
        var opt = new ApnsOptions
        {
            Enabled = true,
            TeamId = teamId,
            KeyId = "TESTKEY123",
            BundleId = "com.couple.world",
            P8PrivateKey = p8
        };
        var task = (Task<string?>)GetJwtMethod.Invoke(null, new object[] { opt, CancellationToken.None })!;
        return await task;
    }

    /// <summary>解码 JWT 的 payload 段为 JsonDocument。</summary>
    private static JsonDocument DecodePayload(string jwt)
    {
        var payload = jwt.Split('.')[1];
        payload = payload.Replace('-', '+').Replace('_', '/');
        payload += (payload.Length % 4) switch { 2 => "==", 3 => "=", _ => "" };
        return JsonDocument.Parse(Convert.FromBase64String(payload));
    }

    [Fact]
    public async Task Sign_AlphanumericTeamId_IssIsStringAndIatIsNumber()
    {
        const string teamId = "9L5Q4H7ABC"; // 字母数字混合：旧 long.Parse 必失败
        var jwt = await SignAsync(teamId, NewP8());

        Assert.False(string.IsNullOrEmpty(jwt));
        Assert.Equal(3, jwt!.Split('.').Length); // header.payload.signature

        using var payload = DecodePayload(jwt);
        var root = payload.RootElement;
        Assert.Equal(JsonValueKind.String, root.GetProperty("iss").ValueKind);
        Assert.Equal(teamId, root.GetProperty("iss").GetString());
        Assert.Equal(JsonValueKind.Number, root.GetProperty("iat").ValueKind);
        Assert.True(root.GetProperty("iat").GetInt64() > 0);
    }

    [Fact]
    public async Task Sign_NumericTeamId_IssStaysString()
    {
        const string teamId = "1234567890"; // 纯数字：旧实现会序列化成 number
        var jwt = await SignAsync(teamId, NewP8());

        Assert.False(string.IsNullOrEmpty(jwt));
        using var payload = DecodePayload(jwt!);
        var iss = payload.RootElement.GetProperty("iss");
        Assert.Equal(JsonValueKind.String, iss.ValueKind);
        Assert.Equal(teamId, iss.GetString());
    }

    [Fact]
    public async Task Sign_P8WithLiteralNewlines_Succeeds()
    {
        // 模拟 .env 单行注入：把 PEM 真实换行替换为字面 \n
        var p8Literal = NewP8().Replace("\r\n", "\\n").Replace("\n", "\\n");
        var jwt = await SignAsync("9L5Q4H7ABC", p8Literal);

        Assert.False(string.IsNullOrEmpty(jwt));
        Assert.Equal(3, jwt!.Split('.').Length);
    }
}
