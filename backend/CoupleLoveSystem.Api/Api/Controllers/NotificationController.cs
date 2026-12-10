using CoupleLoveSystem.Application.Notifications;
using CoupleLoveSystem.Core.Result;
using CoupleLoveSystem.Domain.Entities;
using CoupleLoveSystem.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CoupleLoveSystem.Api.Controllers;

/// <summary>设备推送令牌注册请求。</summary>
public sealed class RegisterDeviceReq
{
    /// <summary>平台：1=APNs(iOS) / 2=FCM(Android)。</summary>
    public PushPlatform Platform { get; set; }

    /// <summary>平台颁发的设备令牌。</summary>
    public string Token { get; set; } = string.Empty;

    /// <summary>设备稳定标识（前端生成的 UUID）。同设备重复注册会覆盖而非新增。</summary>
    public string DeviceId { get; set; } = string.Empty;

    /// <summary>设备名（仅用于设置页展示）。</summary>
    public string? DeviceName { get; set; }

    /// <summary>App 版本号。</summary>
    public string? AppVersion { get; set; }
}

/// <summary>通知偏好更新请求（所有字段可选，仅传需要修改的项）。</summary>
public sealed class UpdateNotificationPrefReq
{
    public bool? PushEnabled { get; set; }
    public bool? EmailEnabled { get; set; }
    /// <summary>免打扰开始（本地分钟数 0-1439）。传 -1 表示清除免打扰。</summary>
    public int? QuietStartMinute { get; set; }
    /// <summary>免打扰结束（本地分钟数 0-1439）。</summary>
    public int? QuietEndMinute { get; set; }
    /// <summary>时区偏移（分钟，东八区=480）。</summary>
    public int? TimezoneOffsetMinutes { get; set; }
    /// <summary>关闭的通知类型列表（MessageType 数值）。</summary>
    public List<int>? DisabledTypes { get; set; }
}

/// <summary>通知偏好响应。</summary>
public sealed class NotificationPrefDto
{
    public bool PushEnabled { get; set; }
    public bool EmailEnabled { get; set; }
    public int? QuietStartMinute { get; set; }
    public int? QuietEndMinute { get; set; }
    public int TimezoneOffsetMinutes { get; set; }
    public List<int> DisabledTypes { get; set; } = new();
}

/// <summary>设备项（设置页「哪些设备在接收通知」）。</summary>
public sealed class DeviceDto
{
    public long Id { get; set; }
    public PushPlatform Platform { get; set; }
    public string? DeviceName { get; set; }
    public string? AppVersion { get; set; }
    public DateTime LastActiveTime { get; set; }
    public bool IsActive { get; set; }
}

/// <summary>
/// 通知设备与偏好接口（阶段一 2.1）。
/// 全部端点均从 JWT 取当前用户（<see cref="BaseController.CurrentUserId"/>），
/// 绝不接受前端传入的用户 Id —— 杜绝代他人注册令牌或篡改他人偏好。
/// </summary>
[Route("api/notification")]
[Authorize]
public class NotificationController : BaseController
{
    private readonly CoupleDbContext _db;
    private readonly NotificationPreferenceService _prefs;
    private readonly ILogger<NotificationController> _logger;

    public NotificationController(
        CoupleDbContext db,
        NotificationPreferenceService prefs,
        ILogger<NotificationController> logger)
    {
        _db = db;
        _prefs = prefs;
        _logger = logger;
    }

    /// <summary>
    /// 注册（或更新）当前设备的推送令牌。App 每次启动都应调用：
    /// 令牌可能因系统升级/重装而轮换，DeviceId 唯一索引保证覆盖而非堆积。
    /// </summary>
    [HttpPost("device")]
    public async Task<ActionResult<ApiResult<bool>>> RegisterDevice([FromBody] RegisterDeviceReq req, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(req.Token) || string.IsNullOrWhiteSpace(req.DeviceId))
            throw new ArgumentException("Token 与 DeviceId 不能为空");
        if (req.Token.Length > 512 || req.DeviceId.Length > 128)
            throw new ArgumentException("Token 或 DeviceId 超长");

        var userId = CurrentUserId;

        // IgnoreQueryFilters：令牌表刻意不实现 ICoupleScoped（见实体注释），
        // 但仍需绕过软删除过滤器以便「重新注册已停用/已删除的设备」时能复用同一行。
        var existing = await _db.DeviceTokens.IgnoreQueryFilters()
            .FirstOrDefaultAsync(t => t.UserId == userId && t.DeviceId == req.DeviceId, ct);

        if (existing is null)
        {
            _db.DeviceTokens.Add(new CoupleDeviceToken
            {
                UserId = userId,
                Platform = req.Platform,
                Token = req.Token,
                DeviceId = req.DeviceId,
                DeviceName = req.DeviceName,
                AppVersion = req.AppVersion,
                LastActiveTime = DateTime.UtcNow,
                IsActive = true,
                CreateUserId = userId,
                CreateTime = DateTime.UtcNow
            });
        }
        else
        {
            // 覆盖更新：令牌轮换后旧值必须被替换，否则会推给已失效的令牌
            existing.Platform = req.Platform;
            existing.Token = req.Token;
            existing.DeviceName = req.DeviceName ?? existing.DeviceName;
            existing.AppVersion = req.AppVersion ?? existing.AppVersion;
            existing.LastActiveTime = DateTime.UtcNow;
            existing.IsActive = true;       // 重新注册即恢复有效（此前可能因平台回执被停用）
            existing.IsDeleted = false;
            existing.UpdateUserId = userId;
            existing.UpdateTime = DateTime.UtcNow;
        }

        await _db.SaveChangesAsync(ct);
        _logger.LogInformation("设备令牌已注册（user={UserId}, platform={Platform}, device={DeviceId}）",
            userId, req.Platform, req.DeviceId);

        return Ok(ApiResult<bool>.Ok(true));
    }

    /// <summary>注销设备（退出登录 / 关闭推送时调用）。软删除 + 停用，保留审计线索。</summary>
    [HttpDelete("device/{deviceId}")]
    public async Task<ActionResult<ApiResult<bool>>> UnregisterDevice(string deviceId, CancellationToken ct = default)
    {
        var userId = CurrentUserId;
        var token = await _db.DeviceTokens.IgnoreQueryFilters()
            .FirstOrDefaultAsync(t => t.UserId == userId && t.DeviceId == deviceId && !t.IsDeleted, ct);

        if (token is null) return Ok(ApiResult<bool>.Ok(true)); // 幂等：不存在视为已注销

        token.IsActive = false;
        token.IsDeleted = true;
        token.UpdateUserId = userId;
        token.UpdateTime = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);

        return Ok(ApiResult<bool>.Ok(true));
    }

    /// <summary>当前用户的设备列表（设置页展示）。</summary>
    [HttpGet("devices")]
    public async Task<ActionResult<ApiResult<List<DeviceDto>>>> Devices(CancellationToken ct = default)
    {
        var userId = CurrentUserId;
        var list = await _db.DeviceTokens.IgnoreQueryFilters()
            .Where(t => t.UserId == userId && !t.IsDeleted)
            .OrderByDescending(t => t.LastActiveTime)
            .Select(t => new DeviceDto
            {
                Id = t.Id,
                Platform = t.Platform,
                DeviceName = t.DeviceName,
                AppVersion = t.AppVersion,
                LastActiveTime = t.LastActiveTime,
                IsActive = t.IsActive
            })
            .ToListAsync(ct);

        return Ok(ApiResult<List<DeviceDto>>.Ok(list));
    }

    /// <summary>读取当前用户的通知偏好（无记录时返回默认值）。</summary>
    [HttpGet("pref")]
    public async Task<ActionResult<ApiResult<NotificationPrefDto>>> GetPref(CancellationToken ct = default)
    {
        var pref = await _prefs.GetAsync(CurrentUserId, ct);
        return Ok(ApiResult<NotificationPrefDto>.Ok(ToDto(pref)));
    }

    /// <summary>更新当前用户的通知偏好（仅修改传入的字段）。</summary>
    [HttpPut("pref")]
    public async Task<ActionResult<ApiResult<NotificationPrefDto>>> UpdatePref(
        [FromBody] UpdateNotificationPrefReq req, CancellationToken ct = default)
    {
        var userId = CurrentUserId;

        // 校验：免打扰分钟数必须在合法区间，-1 为「清除」的哨兵值。
        // 文案面向最终用户，必须用中文语义而非内部字段名（QuietStartMinute 这类标识不应出现在界面上）。
        ValidateMinute(req.QuietStartMinute, "免打扰开始时间");
        ValidateMinute(req.QuietEndMinute, "免打扰结束时间");
        if (req.TimezoneOffsetMinutes is int tz && (tz < -720 || tz > 840))
            throw new ArgumentException("时区偏移超出合法范围（-720 ~ 840 分钟）");

        var pref = await _db.NotificationPrefs.IgnoreQueryFilters()
            .FirstOrDefaultAsync(p => p.UserId == userId && !p.IsDeleted, ct);

        if (pref is null)
        {
            pref = new CoupleNotificationPref
            {
                UserId = userId,
                CreateUserId = userId,
                CreateTime = DateTime.UtcNow
            };
            _db.NotificationPrefs.Add(pref);
        }

        if (req.PushEnabled is bool pe) pref.PushEnabled = pe;
        if (req.EmailEnabled is bool ee) pref.EmailEnabled = ee;

        // 免打扰：任一端传 -1 即整体清除（起止必须成对存在才有意义）
        if (req.QuietStartMinute == -1 || req.QuietEndMinute == -1)
        {
            pref.QuietStartMinute = null;
            pref.QuietEndMinute = null;
        }
        else
        {
            if (req.QuietStartMinute is int qs) pref.QuietStartMinute = qs;
            if (req.QuietEndMinute is int qe) pref.QuietEndMinute = qe;
            // 起止必须同时存在，避免半配置状态导致判定歧义
            if (pref.QuietStartMinute is null || pref.QuietEndMinute is null)
            {
                pref.QuietStartMinute = null;
                pref.QuietEndMinute = null;
            }
        }

        if (req.TimezoneOffsetMinutes is int tzOff) pref.TimezoneOffsetMinutes = tzOff;

        if (req.DisabledTypes is not null)
        {
            // 规范化：去重 + 仅保留合法枚举值
            var valid = req.DisabledTypes
                .Where(v => Enum.IsDefined(typeof(Core.Enums.MessageType), v))
                .Distinct()
                .ToList();
            pref.DisabledTypes = valid.Count == 0
                ? null
                : System.Text.Json.JsonSerializer.Serialize(valid.ToDictionary(v => v.ToString(), _ => true));
        }

        pref.UpdateUserId = userId;
        pref.UpdateTime = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);

        return Ok(ApiResult<NotificationPrefDto>.Ok(ToDto(pref)));
    }

    private static void ValidateMinute(int? value, string label)
    {
        if (value is null) return;
        if (value == -1) return; // 清除哨兵
        if (value < 0 || value > 1439)
            throw new ArgumentException($"{label}必须是 0~1439 的分钟数（或 -1 表示清除免打扰）");
    }

    private static NotificationPrefDto ToDto(CoupleNotificationPref pref)
    {
        var disabled = new List<int>();
        if (!string.IsNullOrWhiteSpace(pref.DisabledTypes))
        {
            try
            {
                using var doc = System.Text.Json.JsonDocument.Parse(pref.DisabledTypes);
                if (doc.RootElement.ValueKind == System.Text.Json.JsonValueKind.Object)
                {
                    foreach (var p in doc.RootElement.EnumerateObject())
                        if (p.Value.ValueKind == System.Text.Json.JsonValueKind.True && int.TryParse(p.Name, out var v))
                            disabled.Add(v);
                }
            }
            catch { /* JSON 损坏时返回空列表，由前端显示为「全部开启」 */ }
        }

        return new NotificationPrefDto
        {
            PushEnabled = pref.PushEnabled,
            EmailEnabled = pref.EmailEnabled,
            QuietStartMinute = pref.QuietStartMinute,
            QuietEndMinute = pref.QuietEndMinute,
            TimezoneOffsetMinutes = pref.TimezoneOffsetMinutes,
            DisabledTypes = disabled
        };
    }
}
