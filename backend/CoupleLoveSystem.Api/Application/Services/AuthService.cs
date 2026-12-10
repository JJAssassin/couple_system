using CoupleLoveSystem.Core.Dtos;
using CoupleLoveSystem.Core.Options;
using CoupleLoveSystem.Infrastructure.Persistence;
using BCrypt.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;

namespace CoupleLoveSystem.Application.Services;

public class AuthService
{
    private readonly CoupleDbContext _db;
    private readonly ITokenStore _tokens;
    private readonly JwtOptions _jwt;
    private readonly LoginRateLimiter _rateLimiter;
    private readonly IHttpContextAccessor? _http;

    private readonly JwtKeyResolver? _keyResolver;
    private readonly CoupleLoveSystem.Api.Observability.AppMetrics? _metrics;

    /// <summary>
    /// 用户不存在时用于「恒定时间比对」的占位哈希。
    ///
    /// 2026-12 安全加固：原实现在用户不存在时直接抛异常返回，而存在时才走 BCrypt.Verify
    /// （约 100ms 量级）。响应时间差可被用来探测「哪些用户名真实存在」（用户枚举）——
    /// 情侣应用的用户名空间极小（往往是昵称/纪念日），枚举成本很低。
    /// 现在：查不到用户时也跑一次等价的 BCrypt 校验，让两条路径耗时接近。
    /// 哈希在静态初始化时按应用当前的 BCrypt 工作因子生成，保证成本因子与真实密码一致。
    /// </summary>
    private static readonly string DummyPasswordHash = BCrypt.Net.BCrypt.HashPassword(Guid.NewGuid().ToString("N"));

    public AuthService(CoupleDbContext db, ITokenStore tokens, IOptions<JwtOptions> jwt, LoginRateLimiter rateLimiter, IHttpContextAccessor? http = null, JwtKeyResolver? keyResolver = null, CoupleLoveSystem.Api.Observability.AppMetrics? metrics = null)
    {
        _db = db; _tokens = tokens; _jwt = jwt.Value; _rateLimiter = rateLimiter; _http = http; _keyResolver = keyResolver;
        _metrics = metrics; // 可选依赖：测试里直接 new 时不注册 meter factory
    }

    public async Task<LoginResp> LoginAsync(LoginReq req, string? clientIp, CancellationToken ct = default, string? deviceId = null)
    {
        // 防爆破：IP + 账号双维度固定窗口限速（超限 429）
        await _rateLimiter.CheckAsync(clientIp ?? string.Empty, req.UserName, ct);

        var user = await _db.Users.FirstOrDefaultAsync(u => u.UserName == req.UserName && !u.IsDeleted, ct);

        // 两条分支统一走「校验 + 记录失败 + 抛同一个错」，对外不暴露账号是否存在
        var passwordOk = user != null
            && BCrypt.Net.BCrypt.Verify(req.Password, user.PasswordHash);

        if (user == null || !passwordOk)
        {
            if (user == null)
            {
                // 恒定时间：跑一次等价成本的校验，抹平与「用户存在」分支的耗时差
                BCrypt.Net.BCrypt.Verify(req.Password, DummyPasswordHash);
            }
            // 注意：用户不存在也必须记失败。否则攻击者可以用不存在的用户名无限次撞库，
            // 既不触发限速、又能借「是否被限速」反向判断账号是否存在。
            await _rateLimiter.RecordFailAsync(clientIp ?? string.Empty, req.UserName, ct);
            // 业务指标：只记「有一次失败」，不记用户名/IP（高基数 + 隐私）。
            // 失败原因也不做标签区分 —— 「用户不存在」与「密码错误」对外行为一致，
            // 若指标能区分，运维面板就会变成账号枚举侧信道。
            _metrics?.LoginTotal.Add(1);
            _metrics?.LoginFailures.Add(1);
            throw new UnauthorizedException("用户名或密码错误");
        }

        // 登录成功：清空该账号的失败计数
        await _rateLimiter.ResetAsync(req.UserName, ct);
        _metrics?.LoginTotal.Add(1);

        return await IssueTokensAsync(user, ct, deviceId);
    }

    public async Task<LoginResp> RefreshAsync(string refreshToken, CancellationToken ct = default, string? deviceId = null)
    {
        var owner = await FindRefreshOwnerAsync(refreshToken, ct)
            ?? throw new UnauthorizedException("RefreshToken 失效，请重新登录");

        // 设备绑定（审计 7.2 / B-6）：refresh 与签发时的设备绑定，手机刷新不能顶掉电脑的会话。
        // 无 deviceId 的旧客户端以令牌自身记录的设备为准（兼容旧 Cookie / 直接调用 service 的测试）。
        var device = string.IsNullOrWhiteSpace(deviceId) ? owner.DeviceId : NormalizeDeviceId(deviceId);
        if (!string.Equals(device, owner.DeviceId, StringComparison.Ordinal))
            throw new UnauthorizedException("RefreshToken 不属于当前设备，请重新登录");

        // 严格轮换（P1-1）：呈交的 refresh 必须是该设备「当前有效」的 refresh。
        // 旧令牌重放直接拒绝，避免攻击者用旧令牌把合法用户踢下线并劫持会话。
        var key = RefreshKey(owner.UserId, owner.DeviceId);
        var current = await _tokens.GetAsync(key, ct);
        if (current != refreshToken && owner.DeviceId == "default")
        {
            // 升级兼容：存量 refresh 写在旧键 rt:{userId} 上，首次刷新时迁移到设备键。
            var legacy = await _tokens.GetAsync($"rt:{owner.UserId}", ct);
            if (legacy == refreshToken)
            {
                current = legacy;
                await _tokens.SetAsync(key, refreshToken, TimeSpan.FromDays(_jwt.RefreshExpireDays), ct);
                await _tokens.RemoveAsync($"rt:{owner.UserId}", ct);
            }
        }
        if (current != refreshToken)
            throw new UnauthorizedException("RefreshToken 已失效，请重新登录");

        // 软删用户禁止刷新（P1-2）：注销后 refresh 应立即失效
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == owner.UserId && !u.IsDeleted, ct)
            ?? throw new UnauthorizedException("RefreshToken 已失效，请重新登录");

        // 轮换：作废当前设备 token，其他设备继续有效——防止 RefreshToken 被盗后长期可用
        await _tokens.RemoveAsync(key, ct);
        await _tokens.RemoveAsync($"rti:{refreshToken}", ct);
        return await IssueTokensAsync(user, ct, owner.DeviceId);
    }

    /// <summary>
    /// 为指定用户签发全新 access + refresh（refresh 写入 ITokenStore 并建立反向索引）。
    /// 复用于登录、刷新、以及绑定/解绑后的令牌重签——保证 cid 声明与库中当前 CoupleId 一致，
    /// 避免「绑定成功却空库」（旧 token 的 cid 仍为旧值，被全局过滤器挡掉真实数据）。
    /// </summary>
    public async Task<LoginResp> IssueTokensForUserAsync(long userId, CancellationToken ct = default, string? deviceId = null)
    {
        var user = await _db.Users.FirstAsync(u => u.Id == userId && !u.IsDeleted, ct);
        return await IssueTokensAsync(user, ct, deviceId);
    }

    private async Task<LoginResp> IssueTokensAsync(CoupleUser user, CancellationToken ct, string? deviceId = null)
    {
        var device = NormalizeDeviceId(deviceId);
        // 只吊销**本设备**此前的 refresh（含反向索引）：重新登录/重签后旧令牌立即失效，
        // 但不会把用户在其他设备上的会话踢下线（审计 7.2 / B-6）。
        var key = RefreshKey(user.Id, device);
        var priorRefresh = await _tokens.GetAsync(key, ct);
        if (priorRefresh != null)
        {
            await _tokens.RemoveAsync($"rti:{priorRefresh}", ct);
            await _tokens.RemoveAsync(key, ct);
        }

        var access = IssueAccessToken(user.Id, user.RoleType, user.CoupleId);
        var refresh = Guid.NewGuid().ToString("N");
        var ttl = TimeSpan.FromDays(_jwt.RefreshExpireDays);
        await _tokens.SetAsync(key, refresh, ttl, ct);
        // 反向索引 token→(userId, deviceId)，O(1) 反查；旧格式纯 userId 仍可解析以兼容存量 Cookie。
        await _tokens.SetAsync($"rti:{refresh}", $"{user.Id}|{device}", ttl, ct);

        // 媒体访问 Cookie（HttpOnly）：供 /uploads 静态资源鉴权网关读取（P2-4）。
        // <img src> 无法在请求头带 Bearer，故用 HttpOnly Cookie 在同源下自动携带；仅当处于真实 HTTP 请求上下文时写入。
        // 刷新令牌 Cookie（HttpOnly，禁止 JS 读取）：前端不再持久化 refreshToken，杜绝 XSS 窃取长生命周期凭据（评审 #2）。
        // 浏览器在 /auth/refresh、/auth/logout 同源请求时自动携带。Secure=false 兼容本机 http 与 https 隧道两种访问；
        // 若全站统一 https，可改为 Secure = app.Environment.IsProduction()。
        var httpCtx = _http?.HttpContext;
        if (httpCtx?.Response.HasStarted == false)
        {
            // 跨域场景(Capacitor APK 的 WebView 源 https://localhost 访问域名/后端)：
            // 浏览器仅在 Secure + SameSite=None 时才会在跨站请求中携带 Cookie。
            // 故请求本身为 HTTPS 时升级为 None+Secure；纯 HTTP(本机局域网同站) 维持原 Lax 行为，避免破坏既有 Web。
            var cookieSecure = httpCtx.Request.IsHttps;
            var cookieSameSite = cookieSecure ? SameSiteMode.None : SameSiteMode.Lax;
            httpCtx.Response.Cookies.Append("cl_at", access, new CookieOptions
            {
                HttpOnly = true,
                SameSite = cookieSameSite,
                Secure = cookieSecure,
                MaxAge = TimeSpan.FromMinutes(_jwt.AccessExpireMinutes),
                Path = "/"
            });
            httpCtx.Response.Cookies.Append("cl_rt", refresh, new CookieOptions
            {
                HttpOnly = true,
                SameSite = cookieSameSite,
                Secure = cookieSecure,
                MaxAge = ttl,
                Path = "/"
            });
            // 设备标识随 Cookie 下发，刷新时由后端读回，前端无需改调用方式。
            // 它不是凭据（不含签名 secrets）：伪造只能让自己的 refresh 对不上设备而被拒，拿不到他人会话。
            httpCtx.Response.Cookies.Append("cl_did", device, new CookieOptions
            {
                HttpOnly = false,
                SameSite = cookieSameSite,
                Secure = cookieSecure,
                MaxAge = ttl,
                Path = "/"
            });
        }

        return new LoginResp
        {
            AccessToken = access,
            RefreshToken = string.Empty, // 不再经 JSON 返回；refresh 仅存于 HttpOnly Cookie cl_rt
            ExpiresIn = _jwt.AccessExpireMinutes * 60,
            UserProfile = ToProfile(user)
        };
    }

    public async Task LogoutAsync(string refreshToken, CancellationToken ct = default, string? deviceId = null)
    {
        var owner = await FindRefreshOwnerAsync(refreshToken, ct);
        if (owner == null) return;
        // 只注销当前设备；其他设备继续持有有效 refresh（多端会话）。
        var device = string.IsNullOrWhiteSpace(deviceId) ? owner.Value.DeviceId : NormalizeDeviceId(deviceId);
        await _tokens.RemoveAsync(RefreshKey(owner.Value.UserId, device), ct);
        if (device == "default") await _tokens.RemoveAsync($"rt:{owner.Value.UserId}", ct);
        await _tokens.RemoveAsync($"rti:{refreshToken}", ct);
        // 注销时清除媒体访问 Cookie 与刷新 Cookie，避免令牌失效后 Cookie 仍可用（P2-4 / 评审 #2）
        var httpCtx = _http?.HttpContext;
        if (httpCtx?.Response.HasStarted == false)
        {
            httpCtx.Response.Cookies.Delete("cl_at");
            httpCtx.Response.Cookies.Delete("cl_rt");
            httpCtx.Response.Cookies.Delete("cl_did");
        }
    }

    /// <summary>设备标识规范化：只允许安全字符与有限长度，防止构造任意 Redis key；缺省视为默认设备。</summary>
    private static string NormalizeDeviceId(string? deviceId)
    {
        if (string.IsNullOrWhiteSpace(deviceId)) return "default";
        var value = deviceId.Trim();
        if (value.Length > 64 || value.Any(c => !(char.IsLetterOrDigit(c) || c == '-' || c == '_')))
            return "default";
        return value;
    }

    private static string RefreshKey(long userId, string deviceId) => $"rt:{userId}:{deviceId}";

    // 反向索引 rti:{token}→"userId|deviceId"，O(1) 反查，消除原全表扫描。
    // 兼容旧格式（纯 userId）：升级后旧 Cookie 仍可刷新一次，随后自动轮换为新格式。
    private async Task<(long UserId, string DeviceId)?> FindRefreshOwnerAsync(string refresh, CancellationToken ct)
    {
        var raw = await _tokens.GetAsync($"rti:{refresh}", ct);
        if (string.IsNullOrEmpty(raw)) return null;
        var parts = raw.Split('|', 2);
        if (parts.Length == 2 && long.TryParse(parts[0], out var id) && !string.IsNullOrWhiteSpace(parts[1]))
            return (id, parts[1]);
        return long.TryParse(raw, out var legacy) ? (legacy, "default") : null;
    }

    private string IssueAccessToken(long userId, RoleType role, string? coupleId)
    {
        // 优先使用 RSA 非对称签名；仅在无密钥解析器（如单测直接构造）时回退 HMAC
        var creds = _keyResolver != null
            ? _keyResolver.SigningCredentials
            : new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_jwt.Secret)), SecurityAlgorithms.HmacSha256);
        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, userId.ToString()),
            new Claim("sub", userId.ToString()),
            new Claim(ClaimTypes.Role, role.ToString()),
            new Claim("cid", coupleId ?? string.Empty) // 当前情侣空间标识，供全局隔离过滤使用
        };
        var token = new JwtSecurityToken(
            issuer: _jwt.Issuer, audience: _jwt.Audience, claims: claims,
            expires: DateTime.UtcNow.AddMinutes(_jwt.AccessExpireMinutes), signingCredentials: creds);
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private static UserProfileDto ToProfile(Domain.Entities.CoupleUser u) => new()
    {
        Id = u.Id, NickName = u.NickName, Avatar = u.Avatar, RoleType = u.RoleType, LoveStartTime = u.LoveStartTime
    };

    /// <summary>密码哈希（复用 BCrypt）。新密码落库统一走这里。</summary>
    public static string HashPassword(string plain) => BCrypt.Net.BCrypt.HashPassword(plain);

    /// <summary>密码校验（复用 BCrypt）。登录与改密共用。</summary>
    public static bool VerifyPassword(string plain, string hash) => BCrypt.Net.BCrypt.Verify(plain, hash);
}

public class UnauthorizedException : Exception
{
    public UnauthorizedException(string msg) : base(msg) { }
}
