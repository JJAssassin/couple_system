using CoupleLoveSystem.Core.Enums;

namespace CoupleLoveSystem.Application.Notifications;

/// <summary>
/// 通知负载：一条与渠道无关的通知意图。各渠道（站内/邮件/推送/本地）据此自行渲染，
/// 因此新增渠道无需修改业务侧调用代码。
/// </summary>
public sealed record NotificationPayload
{
    /// <summary>接收人用户 Id（必须 &gt; 0）。</summary>
    public required long ReceiverUserId { get; init; }

    /// <summary>通知标题（邮件主题 / 推送标题）。</summary>
    public required string Title { get; init; }

    /// <summary>通知正文。</summary>
    public string? Content { get; init; }

    /// <summary>业务类型：用于按类型过滤用户偏好（免打扰/关闭某类通知）。</summary>
    public MessageType Type { get; init; } = MessageType.Other;

    /// <summary>
    /// 深链路径（站内相对路径，如 "/diary?open=12"）。点击推送/邮件链接后直达对应内容。
    /// 必须以 "/" 开头且不含协议与主机，防止开放重定向。
    /// </summary>
    public string? DeepLink { get; init; }

    /// <summary>
    /// 幂等键：同一条业务通知在重试/多实例并发下只应送达一次。
    /// 建议格式 "{业务模块}:{实体Id}:{动作}"，如 "diary:12:created"。
    /// 为空则不做去重（每次调用都投递）。
    /// </summary>
    public string? DedupeKey { get; init; }

    /// <summary>可选：已落库的站内消息 Id（供渠道回执关联）。</summary>
    public long? SystemMessageId { get; init; }
}

/// <summary>单渠道投递结果。</summary>
public enum DeliveryStatus
{
    /// <summary>已成功送达（或已交由平台，平台回执成功）。</summary>
    Sent = 1,

    /// <summary>已跳过：用户关闭该渠道、免打扰时段、或无有效目标（无邮箱/无设备令牌）。</summary>
    Skipped = 2,

    /// <summary>投递失败但可重试（网络抖动、平台 5xx）。</summary>
    Failed = 3,

    /// <summary>投递失败且不可重试（令牌失效、邮箱非法）。目标应被清理。</summary>
    Invalid = 4
}

/// <summary>单渠道的单次投递结果。</summary>
public sealed record DeliveryResult(
    DeliveryStatus Status,
    string Channel,
    string? Detail = null,
    bool ShouldRemoveTarget = false);

/// <summary>
/// 通知渠道抽象（阶段一 2.1）。
/// 每个实现只负责「把一条通知送出去」，不关心何时该发、用户是否想收 —— 那是编排器的职责。
/// 实现必须是**幂等且无副作用**的：除投递外不得修改业务数据。
/// </summary>
public interface INotificationChannel
{
    /// <summary>渠道名（用于日志、偏好配置、回执记录）。全小写，如 "inapp" / "email" / "apns" / "fcm"。</summary>
    string Name { get; }

    /// <summary>
    /// 该渠道当前是否可用（配置齐全）。不可用的渠道会被编排器直接跳过，
    /// 因此「未配置推送」不应导致通知体系整体失败。
    /// </summary>
    bool Enabled { get; }

    /// <summary>
    /// 投递一条通知。实现内部必须自行捕获异常并转化为 <see cref="DeliveryResult"/>，
    /// 绝不允许抛出 —— 通知失败永远不能连累业务主流程。
    /// </summary>
    Task<DeliveryResult> SendAsync(NotificationPayload payload, CancellationToken ct = default);
}
