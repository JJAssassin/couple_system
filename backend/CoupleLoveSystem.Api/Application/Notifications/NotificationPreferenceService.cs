using System.Text.Json;
using CoupleLoveSystem.Core.Enums;
using CoupleLoveSystem.Domain.Entities;
using CoupleLoveSystem.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CoupleLoveSystem.Application.Notifications;

/// <summary>
/// 通知偏好判定（阶段一 2.1）。回答一个问题：「现在这一刻，该不该给这个用户发这条通知？」
///
/// 判定顺序（短路）：
///   1. 渠道总开关（PushEnabled / EmailEnabled）
///   2. 按类型开关（DisabledTypes JSON）
///   3. 免打扰时段（支持跨午夜）
///
/// 设计取向：情侣产品对「过度打扰」极敏感 —— 宁可少发不可滥发。
/// 因此所有判定失败（无偏好行 / 解析异常）都默认**允许**投递，避免因数据缺失导致通知体系整体静默；
/// 但「用户明确关闭」的语义必须严格生效。
/// </summary>
public class NotificationPreferenceService
{
    private readonly CoupleDbContext _db;

    public NotificationPreferenceService(CoupleDbContext db) => _db = db;

    /// <summary>读取用户偏好；无行时返回全默认（全部开启、无免打扰）。</summary>
    public async Task<CoupleNotificationPref> GetAsync(long userId, CancellationToken ct = default)
    {
        // 刻意 IgnoreQueryFilters：偏好归属用户而非情侣，且后台推送作业无 HTTP 上下文
        // （CoupleContext.Current 为 null）—— 挂情侣过滤器会导致后台作业查不到任何偏好行。
        var pref = await _db.NotificationPrefs.IgnoreQueryFilters()
            .FirstOrDefaultAsync(p => p.UserId == userId && !p.IsDeleted, ct);
        return pref ?? new CoupleNotificationPref { UserId = userId };
    }

    /// <summary>该渠道（push/email）此刻是否允许投递。</summary>
    public static bool IsChannelAllowed(CoupleNotificationPref pref, string channel)
        => channel switch
        {
            "email" => pref.EmailEnabled,
            "apns" or "fcm" => pref.PushEnabled,
            // 站内消息（inapp）不受渠道开关约束：它是应用内收件箱的事实来源，
            // 关闭推送不代表用户希望丢失消息记录。
            _ => true
        };

    /// <summary>该类型的通知是否未被用户关闭。</summary>
    public static bool IsTypeAllowed(CoupleNotificationPref pref, MessageType type)
    {
        if (string.IsNullOrWhiteSpace(pref.DisabledTypes)) return true;
        try
        {
            using var doc = JsonDocument.Parse(pref.DisabledTypes);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return true;
            // 约定格式：{ "1": true } 表示类型 1 被关闭
            if (!doc.RootElement.TryGetProperty(((int)type).ToString(), out var v)) return true;
            return v.ValueKind != JsonValueKind.True;
        }
        catch
        {
            // JSON 损坏不应让通知体系整体停摆；按「未关闭」处理并由数据修复任务兜底。
            return true;
        }
    }

    /// <summary>
    /// 当前是否处于该用户的免打扰时段。
    /// 支持跨午夜（如 23:00–07:00）：当 Start &gt; End 时，命中区间为 [Start, 1440) ∪ [0, End)。
    /// </summary>
    public static bool IsQuietHours(CoupleNotificationPref pref, DateTime utcNow)
    {
        if (pref.QuietStartMinute is not int start || pref.QuietEndMinute is not int end) return false;
        if (start == end) return false; // 起止相同视为未启用，避免全天候静音的误配

        // 换算到用户本地分钟数：UTC + 偏移，取模保证落在 0-1439
        var localMinutes = (int)(((utcNow.AddMinutes(pref.TimezoneOffsetMinutes).TimeOfDay.TotalMinutes) % 1440 + 1440) % 1440);

        return start < end
            ? localMinutes >= start && localMinutes < end          // 当日区间，如 13:00–15:00
            : localMinutes >= start || localMinutes < end;          // 跨午夜，如 23:00–07:00
    }

    /// <summary>
    /// 综合判定：现在是否应向该用户投递此通知。
    /// inapp 渠道始终放行（它是消息记录本身），其余渠道受开关/类型/免打扰约束。
    /// </summary>
    public static bool ShouldDeliver(CoupleNotificationPref pref, string channel, MessageType type, DateTime utcNow)
    {
        if (!IsChannelAllowed(pref, channel)) return false;
        if (!IsTypeAllowed(pref, type)) return false;
        // 免打扰只压制「主动打扰用户」的渠道（推送/邮件），不压制应用内收件箱
        if (channel is "apns" or "fcm" or "email" && IsQuietHours(pref, utcNow)) return false;
        return true;
    }
}
