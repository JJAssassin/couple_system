using System.Diagnostics;
using CoupleLoveSystem.Api.Observability;
using CoupleLoveSystem.Application.Notifications.Channels;
using CoupleLoveSystem.Core.Enums;
using CoupleLoveSystem.Domain.Entities;
using CoupleLoveSystem.Infrastructure.Cache;
using CoupleLoveSystem.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace CoupleLoveSystem.Application.Notifications;

/// <summary>
/// 通知编排器（阶段一 2.1）—— 通知体系的唯一入口。
///
/// 职责：
///   1. **落库站内消息**（事实来源）：无论外部渠道是否成功，站内消息必落库，
///      保证用户打开 App 一定看得到 —— 这是「通知不丢」的底线。
///   2. **幂等去重**：同一 DedupeKey 在去重窗口内只投递一次，防止多实例/重试造成重复打扰。
///   3. **偏好判定**：逐渠道检查总开关、类型开关、免打扰时段。
///   4. **多渠道并发投递**：各渠道互相隔离，任一渠道失败不影响其他渠道与主流程。
///
/// 关键设计原则：
///   · **通知失败绝不连累业务主流程** —— 全程吞异常，调用方 fire-and-forget 即可。
///   · **渠道不可用不是错误** —— 未配置推送时该渠道返回 Skipped，整体仍算成功。
///   · **站内消息不受推送开关约束** —— 用户关闭推送不代表希望丢失消息记录。
/// </summary>
public class NotificationOrchestrator
{
    private readonly CoupleDbContext _db;
    private readonly NotificationPreferenceService _prefs;
    private readonly IEnumerable<INotificationChannel> _channels;
    private readonly ICacheService _cache;
    private readonly ILogger<NotificationOrchestrator> _logger;
    private readonly AppMetrics? _metrics;

    /// <summary>幂等去重窗口：同一 DedupeKey 在此时间内不重复投递。</summary>
    private static readonly TimeSpan DedupeWindow = TimeSpan.FromMinutes(10);

    public NotificationOrchestrator(
        CoupleDbContext db,
        NotificationPreferenceService prefs,
        IEnumerable<INotificationChannel> channels,
        ICacheService cache,
        ILogger<NotificationOrchestrator> logger,
        AppMetrics? metrics = null)
    {
        _db = db;
        _prefs = prefs;
        _channels = channels;
        _cache = cache;
        _logger = logger;
        // 可选依赖：测试里直接 new 编排器时不注册 IMeterFactory，此时不埋点但不影响功能
        _metrics = metrics;
    }

    /// <summary>
    /// 发送一条通知：落库站内消息 + 按偏好并发投递到各外部渠道。
    /// 整个方法保证不抛异常（除 ct 取消），调用方可安全 fire-and-forget。
    /// </summary>
    /// <param name="payload">通知负载；<see cref="NotificationPayload.ReceiverUserId"/> 必须 &gt; 0。</param>
    /// <param name="persistInApp">是否落库站内消息。调用方已自行落库时传 false 避免重复。</param>
    /// <returns>站内消息 Id（persistInApp=false 时为 null）。</returns>
    public async Task<long?> DispatchAsync(NotificationPayload payload, bool persistInApp = true, CancellationToken ct = default)
    {
        if (payload.ReceiverUserId <= 0)
        {
            _logger.LogWarning("通知接收人为空，已跳过（title={Title}）", payload.Title);
            return null;
        }

        long? messageId = payload.SystemMessageId;

        try
        {
            // —— 1) 落库站内消息（事实来源，必须最先完成）——
            // 关键：站内消息**不受去重影响**。去重只用于压制外部渠道的重复打扰，
            // 而站内消息是消息记录本身 —— 用户关闭推送、或外部投递重试时，
            // 都必须保证打开 App 一定看得到这条消息。把它放在去重判断之前。
            if (persistInApp)
            {
                var msg = new CoupleSystemMessage
                {
                    ReceiverUserId = payload.ReceiverUserId,
                    Title = payload.Title,
                    Content = payload.Content,
                    MessageType = payload.Type,
                    IsRead = false,
                    CreateTime = DateTime.UtcNow
                };
                _db.SystemMessages.Add(msg);
                await _db.SaveChangesAsync(ct);
                messageId = msg.Id;
            }

            // —— 2) 幂等去重：仅压制外部渠道的重复投递 ——
            if (!string.IsNullOrWhiteSpace(payload.DedupeKey))
            {
                var dedupeCacheKey = $"notify:dedupe:{payload.DedupeKey}";
                var already = await _cache.GetAsync<string>(dedupeCacheKey, ct);
                if (already is not null)
                {
                    _logger.LogDebug("通知去重命中，跳过外部投递（key={Key}）", payload.DedupeKey);
                    return messageId;
                }
                await _cache.SetAsync(dedupeCacheKey, "1", DedupeWindow, ct);
            }

            // —— 3) 偏好判定 + 多渠道并发投递 ——
            var pref = await _prefs.GetAsync(payload.ReceiverUserId, ct);
            var now = DateTime.UtcNow;

            // 站内渠道（inapp）不在此注册：站内消息已由上面落库完成
            var targets = _channels
                .Where(ch => ch.Enabled)
                .Where(ch => NotificationPreferenceService.ShouldDeliver(pref, ch.Name, payload.Type, now))
                .ToList();

            if (targets.Count == 0)
            {
                _logger.LogDebug("通知无外部渠道需投递（user={UserId}）", payload.ReceiverUserId);
                return messageId;
            }

            // 并发投递：各渠道互相隔离，任一失败不影响其余
            var sw = Stopwatch.StartNew();
            var tasks = targets.Select(async ch =>
            {
                try
                {
                    var result = await ch.SendAsync(payload, ct);
                    if (result.Status == DeliveryStatus.Failed)
                        _logger.LogWarning("通知渠道 {Channel} 投递失败（user={UserId}, detail={Detail}）",
                            ch.Name, payload.ReceiverUserId, result.Detail);

                    // 指标标签只用低基数维度：渠道名 + 结果状态。
                    // 绝不把 UserId / DedupeKey / 标题放进标签 —— 会让时间序列爆炸且泄露隐私。
                    _metrics?.NotificationDeliveries.Add(1, new TagList
                    {
                        { "channel", ch.Name },
                        { "status", result.Status.ToString() }
                    });
                    return result;
                }
                catch (Exception ex)
                {
                    // 渠道实现理应自行吞异常；这里再兜一层，绝不让单渠道异常影响其他渠道
                    _logger.LogError(ex, "通知渠道 {Channel} 抛异常（user={UserId}）", ch.Name, payload.ReceiverUserId);
                    _metrics?.NotificationDeliveries.Add(1, new TagList
                    {
                        { "channel", ch.Name },
                        { "status", DeliveryStatus.Failed.ToString() }
                    });
                    return new DeliveryResult(DeliveryStatus.Failed, ch.Name, ex.Message);
                }
            }).ToArray();

            var results = await Task.WhenAll(tasks);
            sw.Stop();
            _metrics?.NotificationLatency.Record(sw.Elapsed.TotalSeconds, new TagList
            {
                { "type", payload.Type.ToString() }
            });

            var sent = results.Count(r => r.Status == DeliveryStatus.Sent);
            var failed = results.Count(r => r.Status == DeliveryStatus.Failed);
            _logger.LogInformation("通知已编排（user={UserId}, type={Type}, 送达={Sent}, 失败={Failed}, 跳过={Skipped}）",
                payload.ReceiverUserId, payload.Type, sent, failed,
                results.Count(r => r.Status == DeliveryStatus.Skipped));

            return messageId;
        }
        catch (Exception ex)
        {
            // 通知失败绝不能连累业务主流程
            _logger.LogError(ex, "通知编排失败（user={UserId}, title={Title}）", payload.ReceiverUserId, payload.Title);
            return messageId;
        }
    }

    /// <summary>
    /// 便捷重载：仅站内落库（不投递外部渠道）。用于高频低价值事件，
    /// 避免为「对方点赞」这类事件消耗推送配额、造成打扰。
    /// </summary>
    public async Task<long?> NotifyInAppOnlyAsync(
        long receiverUserId, string title, string? content, MessageType type,
        string? deepLink = null, string? dedupeKey = null, CancellationToken ct = default)
    {
        if (receiverUserId <= 0) return null;
        try
        {
            var msg = new CoupleSystemMessage
            {
                ReceiverUserId = receiverUserId,
                Title = title,
                Content = content,
                MessageType = type,
                IsRead = false,
                CreateTime = DateTime.UtcNow
            };
            _db.SystemMessages.Add(msg);
            await _db.SaveChangesAsync(ct);
            return msg.Id;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "站内消息落库失败（user={UserId}, title={Title}）", receiverUserId, title);
            return null;
        }
    }
}
