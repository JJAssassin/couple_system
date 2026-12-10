using CoupleLoveSystem.Domain.Entities;
using CoupleLoveSystem.Infrastructure.Email;
using CoupleLoveSystem.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using CoupleLoveSystem.Core.Options;

namespace CoupleLoveSystem.Application.Notifications.Channels;

/// <summary>
/// 邮件通知渠道（阶段一 2.1）。
/// 包装既有 <see cref="IEmailSender"/>（SMTP / NoOp 由 Program.cs 按配置决定），
/// 不重复实现发信逻辑 —— 邮件通道此前已可用，只是配置关闭。
/// </summary>
public class EmailNotificationChannel : INotificationChannel
{
    private readonly CoupleDbContext _db;
    private readonly IEmailSender _sender;
    private readonly PushOptions _pushOpt;
    private readonly ILogger<EmailNotificationChannel> _logger;

    public EmailNotificationChannel(
        CoupleDbContext db,
        IEmailSender sender,
        IOptions<PushOptions> pushOpt,
        ILogger<EmailNotificationChannel> logger)
    {
        _db = db;
        _sender = sender;
        _pushOpt = pushOpt.Value;
        _logger = logger;
    }

    public string Name => "email";

    /// <summary>沿用 IEmailSender.Enabled：未配置 SMTP 时为 false（NoOp）。</summary>
    public bool Enabled => _sender.Enabled;

    public async Task<DeliveryResult> SendAsync(NotificationPayload payload, CancellationToken ct = default)
    {
        if (!Enabled)
            return new DeliveryResult(DeliveryStatus.Skipped, Name, "邮件未配置（Email.Enabled=false 或无 SmtpHost）");

        try
        {
            var email = await _db.Users.IgnoreQueryFilters()
                .Where(u => u.Id == payload.ReceiverUserId && !u.IsDeleted)
                .Select(u => u.Email)
                .FirstOrDefaultAsync(ct);

            if (string.IsNullOrWhiteSpace(email))
                return new DeliveryResult(DeliveryStatus.Skipped, Name, "该用户未绑定邮箱");

            await _sender.SendAsync(email, payload.Title, BuildBody(payload), ct);
            // SmtpEmailSender 内部吞异常并记日志；这里无法感知失败，按已交由 SMTP 处理返回 Sent
            return new DeliveryResult(DeliveryStatus.Sent, Name);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "邮件通知异常（user={UserId}）", payload.ReceiverUserId);
            return new DeliveryResult(DeliveryStatus.Failed, Name, ex.Message);
        }
    }

    private string BuildBody(NotificationPayload payload)
    {
        var title = System.Net.WebUtility.HtmlEncode(payload.Title);
        var content = System.Net.WebUtility.HtmlEncode(payload.Content ?? "");

        // 深链转绝对地址：邮件里的链接必须可点击，故需要站点根地址
        var link = string.IsNullOrWhiteSpace(payload.DeepLink)
            ? null
            : $"{_pushOpt.SiteBaseUrl.TrimEnd('/')}{payload.DeepLink}";

        var button = link is null
            ? ""
            : $"""
               <a href="{System.Net.WebUtility.HtmlEncode(link)}" style="display:inline-block;margin-top:16px;padding:10px 20px;background:#ff6f7d;color:#fff;text-decoration:none;border-radius:999px;font-size:14px;">打开看看</a>
               """;

        return $"""
            <div style="font-family:-apple-system,'PingFang SC','Microsoft YaHei',sans-serif;max-width:480px;margin:0 auto;padding:24px;background:#fff7f9;border-radius:16px;">
              <h2 style="color:#e0738a;margin:0 0 12px;">{title}</h2>
              <p style="color:#5b4b4b;font-size:15px;line-height:1.7;">{content}</p>
              {button}
              <p style="color:#b89b9b;font-size:12px;margin-top:24px;">—— 我们的小世界 · 来自 TA 的温柔提醒</p>
              <p style="color:#d0bcbc;font-size:11px;margin-top:8px;">不想再收到邮件？可在「设置 → 通知」中关闭。</p>
            </div>
            """;
    }
}
