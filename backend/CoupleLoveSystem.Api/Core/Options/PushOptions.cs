namespace CoupleLoveSystem.Core.Options;

/// <summary>
/// 移动推送配置（阶段一 2.1），绑定自 appsettings 的 "Push" 段。
/// 与 <see cref="EmailOptions"/> 同构：Enabled=false（默认）时对应渠道不注册，
/// 保证「无外部凭据也能安全运行」，且 CI / 本机开发无需任何密钥。
/// </summary>
public class PushOptions
{
    /// <summary>推送总开关。false 时 APNs/FCM 渠道均不注册。</summary>
    public bool Enabled { get; set; } = false;

    /// <summary>APNs 配置（iOS）。</summary>
    public ApnsOptions Apns { get; set; } = new();

    /// <summary>FCM 配置（Android）。</summary>
    public FcmOptions Fcm { get; set; } = new();

    /// <summary>点击通知后跳转的站点根地址（用于邮件里的深链与推送 data 里的绝对 URL）。</summary>
    public string SiteBaseUrl { get; set; } = "https://our-little-world.app";
}

/// <summary>
/// Apple Push Notification service 配置。
/// 认证方式二选一（优先 Token 方式）：
///   · Token（推荐）：P8 私钥 + KeyId + TeamId，签发 JWT 走 HTTP/2
///   · Certificate：P12 证书（Base64）+ 密码
/// </summary>
public class ApnsOptions
{
    public bool Enabled { get; set; } = false;

    /// <summary>是否为沙箱环境（开发证书 / TestFlight）。生产必须为 false —— 搞错会导致全部静默失败。</summary>
    public bool UseSandbox { get; set; } = true;

    /// <summary>Bundle Id（App ID），如 com.couple.world。必须与证书/令牌匹配。</summary>
    public string BundleId { get; set; } = "com.couple.world";

    /// <summary>Team Id（10 位，Apple Developer 账号）。Token 认证必填。</summary>
    public string? TeamId { get; set; }

    /// <summary>APNs Auth Key 的 Key Id（10 位）。Token 认证必填。</summary>
    public string? KeyId { get; set; }

    /// <summary>P8 私钥内容（PEM，含 BEGIN/END 行）。Token 认证必填。</summary>
    public string? P8PrivateKey { get; set; }

    /// <summary>P12 证书 Base64（Certificate 认证用）。</summary>
    public string? P12Base64 { get; set; }

    /// <summary>P12 证书密码。</summary>
    public string? P12Password { get; set; }

    /// <summary>沙箱主机。</summary>
    public string SandboxHost { get; set; } = "https://api.sandbox.push.apple.com";

    /// <summary>生产主机。</summary>
    public string ProductionHost { get; set; } = "https://api.push.apple.com";
}

/// <summary>
/// Firebase Cloud Messaging 配置（HTTP v1 API）。
/// 使用 Service Account 凭据换取 OAuth2 Access Token 后调用。
/// </summary>
public class FcmOptions
{
    public bool Enabled { get; set; } = false;

    /// <summary>Firebase 项目 Id（如 my-project-id）。</summary>
    public string? ProjectId { get; set; }

    /// <summary>Service Account JSON（完整内容，含 private_key）。</summary>
    public string? ServiceAccountJson { get; set; }
}
