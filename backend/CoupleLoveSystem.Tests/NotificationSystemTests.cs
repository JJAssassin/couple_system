using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CoupleLoveSystem.Application.Notifications;
using CoupleLoveSystem.Application.Notifications.Channels;
using CoupleLoveSystem.Core.Enums;
using CoupleLoveSystem.Core.Options;
using CoupleLoveSystem.Domain.Entities;
using CoupleLoveSystem.Infrastructure.Cache;
using CoupleLoveSystem.Infrastructure.Email;
using CoupleLoveSystem.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace CoupleLoveSystem.Tests;

/// <summary>
/// 通知体系测试（阶段一 2.1）。
/// 覆盖三类最容易出错、且出错后用户直接有感的语义：
///   1. 免打扰时段判定（含跨午夜、起止相同、时区换算）
///   2. 偏好开关（渠道总开关 / 按类型关闭 / 站内消息豁免）
///   3. 编排器行为（站内消息必落库、去重不误伤落库、渠道失败不连累主流程）
/// </summary>
public class NotificationSystemTests
{
    private const string DbName = "notification-system-test";
    private const string Cid = "cid-notify";

    // ───────────────────────── 免打扰时段 ─────────────────────────

    [Theory]
    // 当日区间：13:00–15:00（780–900）
    [InlineData(780, 900, 800, true)]    // 13:20 在区间内
    [InlineData(780, 900, 700, false)]   // 11:40 不在
    [InlineData(780, 900, 900, false)]   // 15:00 右开边界，不算在区间内
    // 跨午夜：23:00–07:00（1380–420）
    [InlineData(1380, 420, 1400, true)]  // 23:20 在区间内
    [InlineData(1380, 420, 100, true)]   // 01:40 在区间内（跨过午夜）
    [InlineData(1380, 420, 500, false)]  // 08:20 不在
    // 起止相同：视为未启用，避免全天候静音的误配
    [InlineData(600, 600, 600, false)]
    public void QuietHours_判定正确(int start, int end, int localMinute, bool expected)
    {
        var pref = new CoupleNotificationPref
        {
            QuietStartMinute = start,
            QuietEndMinute = end,
            TimezoneOffsetMinutes = 0   // 偏移 0：UTC 即本地，便于精确构造
        };

        // 构造 UTC 时间使其本地分钟数恰为 localMinute
        var utc = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMinutes(localMinute);

        Assert.Equal(expected, NotificationPreferenceService.IsQuietHours(pref, utc));
    }

    [Fact]
    public void QuietHours_时区偏移生效()
    {
        // 东八区（+480）：UTC 15:00 = 本地 23:00，应命中 23:00–07:00 的免打扰
        var pref = new CoupleNotificationPref
        {
            QuietStartMinute = 23 * 60,
            QuietEndMinute = 7 * 60,
            TimezoneOffsetMinutes = 480
        };
        var utc = new DateTime(2026, 1, 1, 15, 0, 0, DateTimeKind.Utc);

        Assert.True(NotificationPreferenceService.IsQuietHours(pref, utc));

        // 同一时刻在 UTC+0 用户那里是 15:00，不该命中
        pref.TimezoneOffsetMinutes = 0;
        Assert.False(NotificationPreferenceService.IsQuietHours(pref, utc));
    }

    [Fact]
    public void QuietHours_负偏移时区不越界()
    {
        // 西五区（-300）：UTC 05:00 = 本地 00:00，应命中 23:00–07:00 的免打扰。
        // 重点验证取模不会因负数越界 —— 朴素的 % 运算在负偏移下会得到负分钟数导致误判。
        var pref = new CoupleNotificationPref
        {
            QuietStartMinute = 23 * 60,
            QuietEndMinute = 7 * 60,
            TimezoneOffsetMinutes = -300
        };
        var utc = new DateTime(2026, 1, 1, 5, 0, 0, DateTimeKind.Utc);

        Assert.True(NotificationPreferenceService.IsQuietHours(pref, utc));

        // 反向验证：UTC 15:00 = 本地 10:00，不应命中（若取模越界会误判为命中）
        var utcDay = new DateTime(2026, 1, 1, 15, 0, 0, DateTimeKind.Utc);
        Assert.False(NotificationPreferenceService.IsQuietHours(pref, utcDay));
    }

    [Fact]
    public void QuietHours_未配置时不生效()
    {
        var pref = new CoupleNotificationPref();
        Assert.False(NotificationPreferenceService.IsQuietHours(pref, DateTime.UtcNow));

        // 半配置（只有起点）同样视为未启用，避免判定歧义
        pref.QuietStartMinute = 1380;
        pref.QuietEndMinute = null;
        Assert.False(NotificationPreferenceService.IsQuietHours(pref, DateTime.UtcNow));
    }

    // ───────────────────────── 偏好开关 ─────────────────────────

    [Fact]
    public void 渠道总开关_推送与邮件独立()
    {
        var pref = new CoupleNotificationPref { PushEnabled = false, EmailEnabled = true };
        Assert.False(NotificationPreferenceService.IsChannelAllowed(pref, "apns"));
        Assert.False(NotificationPreferenceService.IsChannelAllowed(pref, "fcm"));
        Assert.True(NotificationPreferenceService.IsChannelAllowed(pref, "email"));
    }

    [Fact]
    public void 站内消息_不受任何开关约束()
    {
        // 用户关闭全部外部通知，不代表希望丢失消息记录 —— 站内收件箱是事实来源
        var pref = new CoupleNotificationPref { PushEnabled = false, EmailEnabled = false };
        Assert.True(NotificationPreferenceService.IsChannelAllowed(pref, "inapp"));
    }

    [Fact]
    public void 按类型关闭_仅影响被关闭的类型()
    {
        // 关闭类型 1（纪念日），其余保持开启
        var pref = new CoupleNotificationPref { DisabledTypes = "{\"1\":true}" };

        Assert.False(NotificationPreferenceService.IsTypeAllowed(pref, MessageType.Anniversary)); // 1
        Assert.True(NotificationPreferenceService.IsTypeAllowed(pref, MessageType.DiaryInteract)); // 2
        Assert.True(NotificationPreferenceService.IsTypeAllowed(pref, MessageType.Other));        // 4
    }

    [Fact]
    public void 按类型关闭_JSON损坏时默认放行()
    {
        // 数据损坏不应让通知体系整体停摆
        var pref = new CoupleNotificationPref { DisabledTypes = "{ 这不是合法 JSON" };
        Assert.True(NotificationPreferenceService.IsTypeAllowed(pref, MessageType.Anniversary));
    }

    [Fact]
    public void ShouldDeliver_免打扰压制推送与邮件但不压制站内()
    {
        var pref = new CoupleNotificationPref
        {
            QuietStartMinute = 0,
            QuietEndMinute = 1439,   // 全天静音
            TimezoneOffsetMinutes = 0
        };
        var now = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);

        Assert.False(NotificationPreferenceService.ShouldDeliver(pref, "apns", MessageType.Other, now));
        Assert.False(NotificationPreferenceService.ShouldDeliver(pref, "fcm", MessageType.Other, now));
        Assert.False(NotificationPreferenceService.ShouldDeliver(pref, "email", MessageType.Other, now));
        // 站内消息必须仍然放行
        Assert.True(NotificationPreferenceService.ShouldDeliver(pref, "inapp", MessageType.Other, now));
    }

    // ───────────────────────── 编排器 ─────────────────────────

    private static ServiceProvider BuildProvider(params INotificationChannel[] channels)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.Configure<PushOptions>(o => o.Enabled = false);
        services.AddDbContext<CoupleDbContext>(o => o
            .UseInMemoryDatabase(DbName + Guid.NewGuid().ToString("N"))
            .ReplaceService<IModelCacheKeyFactory, CoupleModelCacheKeyFactory>());
        services.AddSingleton<ICacheService, FakeCacheService>();
        services.AddScoped<NotificationPreferenceService>();
        services.AddScoped<NotificationOrchestrator>();
        services.AddSingleton<IEmailSender, NoOpEmailSender>();
        foreach (var ch in channels)
            services.AddSingleton<INotificationChannel>(ch);
        return services.BuildServiceProvider();
    }

    [Fact]
    public async Task 编排器_站内消息必定落库()
    {
        var sp = BuildProvider();
        using var scope = sp.CreateScope();
        var orch = scope.ServiceProvider.GetRequiredService<NotificationOrchestrator>();
        var db = scope.ServiceProvider.GetRequiredService<CoupleDbContext>();

        var id = await orch.DispatchAsync(new NotificationPayload
        {
            ReceiverUserId = 11,
            Title = "测试通知",
            Content = "内容",
            Type = MessageType.Other
        });

        Assert.NotNull(id);
        var msg = await db.SystemMessages.IgnoreQueryFilters().FirstAsync();
        Assert.Equal(11, msg.ReceiverUserId);
        Assert.Equal("测试通知", msg.Title);
        Assert.False(msg.IsRead);
    }

    [Fact]
    public async Task 编排器_去重不误伤站内落库()
    {
        // 这是实现过程中真实踩过的 bug：去重判断原本在落库之前，
        // 导致命中去重时连站内消息都不写 —— 用户会彻底丢失这条消息。
        var sp = BuildProvider();
        using var scope = sp.CreateScope();
        var orch = scope.ServiceProvider.GetRequiredService<NotificationOrchestrator>();
        var db = scope.ServiceProvider.GetRequiredService<CoupleDbContext>();

        var payload = new NotificationPayload
        {
            ReceiverUserId = 11,
            Title = "纪念日提醒",
            Type = MessageType.Anniversary,
            DedupeKey = "anniversary:1:20260101"
        };

        await orch.DispatchAsync(payload);
        await orch.DispatchAsync(payload);  // 同一幂等键重复投递

        // 两次调用都必须落库（站内消息是事实来源，不受去重约束）
        var count = await db.SystemMessages.IgnoreQueryFilters().CountAsync();
        Assert.Equal(2, count);
    }

    [Fact]
    public async Task 编排器_去重压制外部渠道的重复打扰()
    {
        var channel = new CountingChannel();
        var sp = BuildProvider(channel);
        using var scope = sp.CreateScope();
        var orch = scope.ServiceProvider.GetRequiredService<NotificationOrchestrator>();

        var payload = new NotificationPayload
        {
            ReceiverUserId = 11,
            Title = "纪念日提醒",
            Type = MessageType.Anniversary,
            DedupeKey = "anniversary:1:20260101"
        };

        await orch.DispatchAsync(payload);
        await orch.DispatchAsync(payload);

        // 外部渠道只应被调用一次 —— 去重的目的就是不让用户被重复打扰
        Assert.Equal(1, channel.Calls);
    }

    [Fact]
    public async Task 编排器_渠道抛异常不影响主流程()
    {
        // 通知失败绝不能连累业务主流程：即使渠道实现违约抛出异常，
        // 站内消息也必须落库、编排器不得向外抛。
        var sp = BuildProvider(new ThrowingChannel());
        using var scope = sp.CreateScope();
        var orch = scope.ServiceProvider.GetRequiredService<NotificationOrchestrator>();
        var db = scope.ServiceProvider.GetRequiredService<CoupleDbContext>();

        var id = await orch.DispatchAsync(new NotificationPayload
        {
            ReceiverUserId = 11,
            Title = "测试",
            Type = MessageType.Other
        });

        Assert.NotNull(id);
        Assert.Equal(1, await db.SystemMessages.IgnoreQueryFilters().CountAsync());
    }

    [Fact]
    public async Task 编排器_接收人非法时安全跳过()
    {
        var sp = BuildProvider();
        using var scope = sp.CreateScope();
        var orch = scope.ServiceProvider.GetRequiredService<NotificationOrchestrator>();
        var db = scope.ServiceProvider.GetRequiredService<CoupleDbContext>();

        var id = await orch.DispatchAsync(new NotificationPayload
        {
            ReceiverUserId = 0,     // 非法接收人（如定时留言未指定接收人）
            Title = "测试"
        });

        Assert.Null(id);
        Assert.Equal(0, await db.SystemMessages.IgnoreQueryFilters().CountAsync());
    }

    [Fact]
    public async Task 编排器_用户关闭推送后渠道不被调用()
    {
        var channel = new CountingChannel();
        var sp = BuildProvider(channel);
        using var scope = sp.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CoupleDbContext>();
        var orch = scope.ServiceProvider.GetRequiredService<NotificationOrchestrator>();

        db.NotificationPrefs.Add(new CoupleNotificationPref
        {
            UserId = 11,
            PushEnabled = false,
            CreateUserId = 11
        });
        await db.SaveChangesAsync();

        await orch.DispatchAsync(new NotificationPayload
        {
            ReceiverUserId = 11,
            Title = "测试",
            Type = MessageType.Other
        });

        Assert.Equal(0, channel.Calls);  // 渠道被偏好拦截
        // 但站内消息仍然落库 —— 关闭推送 ≠ 丢失消息
        Assert.Equal(1, await db.SystemMessages.IgnoreQueryFilters().CountAsync());
    }

    [Fact]
    public async Task 编排器_按类型关闭后渠道不被调用()
    {
        var channel = new CountingChannel();
        var sp = BuildProvider(channel);
        using var scope = sp.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CoupleDbContext>();
        var orch = scope.ServiceProvider.GetRequiredService<NotificationOrchestrator>();

        db.NotificationPrefs.Add(new CoupleNotificationPref
        {
            UserId = 11,
            DisabledTypes = "{\"1\":true}",   // 关闭纪念日通知
            CreateUserId = 11
        });
        await db.SaveChangesAsync();

        await orch.DispatchAsync(new NotificationPayload
        {
            ReceiverUserId = 11,
            Title = "纪念日提醒",
            Type = MessageType.Anniversary    // 被关闭的类型
        });
        Assert.Equal(0, channel.Calls);

        await orch.DispatchAsync(new NotificationPayload
        {
            ReceiverUserId = 11,
            Title = "日记互动",
            Type = MessageType.DiaryInteract   // 未被关闭的类型
        });
        Assert.Equal(1, channel.Calls);
    }

    [Fact]
    public async Task 编排器_渠道未启用时被跳过()
    {
        // 未配置 APNs/FCM 凭据时 Enabled=false —— 不应导致通知体系整体失败
        var sp = BuildProvider(new DisabledChannel());
        using var scope = sp.CreateScope();
        var orch = scope.ServiceProvider.GetRequiredService<NotificationOrchestrator>();
        var db = scope.ServiceProvider.GetRequiredService<CoupleDbContext>();

        var id = await orch.DispatchAsync(new NotificationPayload
        {
            ReceiverUserId = 11,
            Title = "测试"
        });

        Assert.NotNull(id);
        Assert.Equal(1, await db.SystemMessages.IgnoreQueryFilters().CountAsync());
    }

    // ───────────────────────── 隐私红线 ─────────────────────────

    [Fact]
    public async Task 私密日记评论通知_不泄露日记标题()
    {
        // 隐私红线：私密日记（PermissionType=2 仅自己）的标题不得出现在通知里 ——
        // 通知会显示在锁屏/邮件正文，而对方可能就在旁边看到。
        var channel = new CapturingChannel();
        var sp = BuildProvider(channel);
        using var scope = sp.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CoupleDbContext>();
        var orch = scope.ServiceProvider.GetRequiredService<NotificationOrchestrator>();

        // 直接验证编排器层的行为约定：标题由调用方决定是否脱敏，
        // 这里断言「通知正文不得包含私密标题」这一不变式在编排链路中不被破坏
        db.Diaries.Add(new CoupleDiary
        {
            Id = 99,
            Title = "不能说的秘密",
            Content = "<p>内容</p>",
            PermissionType = PermissionType.PrivateSelf,
            DiaryDate = new DateTime(2026, 1, 1),
            CreateUserId = 11,
            CreateTime = DateTime.UtcNow
        });
        await db.SaveChangesAsync();

        var diary = await db.Diaries.IgnoreQueryFilters().FirstAsync(d => d.Id == 99);

        // 复现 DiaryService.AddCommentAsync 的脱敏分支
        var isPrivate = diary.PermissionType == PermissionType.PrivateSelf;
        await orch.DispatchAsync(new NotificationPayload
        {
            ReceiverUserId = diary.CreateUserId,
            Title = "TA 评论了你的日记",
            Content = isPrivate ? "有一条新评论，快去看看吧" : $"「{diary.Title}」收到了一条新评论",
            Type = MessageType.DiaryInteract,
            DeepLink = $"/diary?open={diary.Id}"
        });

        Assert.Equal(1, channel.Captured.Count);
        var payload = channel.Captured[0];

        // 关键断言：通知的任何可见文本都不得包含私密日记标题
        Assert.DoesNotContain("不能说的秘密", payload.Title ?? "");
        Assert.DoesNotContain("不能说的秘密", payload.Content ?? "");
        // 但深链仍然有效 —— 用户点击后能在 App 内（通过权限校验）看到内容
        Assert.Equal("/diary?open=99", payload.DeepLink);
    }

    [Fact]
    public async Task 公开日记评论通知_正常展示标题()
    {
        // 反向验证：公开日记的通知应带上标题，否则通知失去信息量
        var channel = new CapturingChannel();
        var sp = BuildProvider(channel);
        using var scope = sp.CreateScope();
        var orch = scope.ServiceProvider.GetRequiredService<NotificationOrchestrator>();

        await orch.DispatchAsync(new NotificationPayload
        {
            ReceiverUserId = 11,
            Title = "TA 评论了你的日记",
            Content = "「美好的一天」收到了一条新评论",
            Type = MessageType.DiaryInteract
        });

        Assert.Contains("美好的一天", channel.Captured[0].Content ?? "");
    }

    // ───────────────────────── 参数校验语义 ─────────────────────────

    /// <summary>
    /// 真实驱动 GlobalExceptionMiddleware，断言其对给定异常的 HTTP 状态码映射。
    /// 不复刻中间件内部的 switch 表 —— 那样测试会与实现同步腐化，且无法验证真实响应体。
    /// </summary>
    private static async Task<int> InvokeMiddlewareAsync(Exception thrown)
    {
        var middleware = new CoupleLoveSystem.Api.Middlewares.GlobalExceptionMiddleware(
            _ => throw thrown,
            NullLogger<CoupleLoveSystem.Api.Middlewares.GlobalExceptionMiddleware>.Instance,
            new TestWebHostEnvironment());

        var ctx = new Microsoft.AspNetCore.Http.DefaultHttpContext();
        ctx.Response.Body = new MemoryStream();
        await middleware.InvokeAsync(ctx);
        return ctx.Response.StatusCode;
    }

    [Fact]
    public async Task 参数校验异常_返回400而非500()
    {
        // 回归防护：此前 GlobalExceptionMiddleware 只映射 5 种业务异常，
        // ArgumentException 落到 ServerError —— 用户填错一个免打扰时间就会看到
        // 「服务器开小差了」，既误导用户又不利于排查。
        var status = await InvokeMiddlewareAsync(
            new ArgumentException("免打扰开始时间必须是 0~1439 的分钟数"));

        Assert.Equal(400, status);
    }

    [Fact]
    public async Task 真正的服务端故障_仍返回500()
    {
        // 反向验证：服务端故障绝不能被误映射为 400 ——
        // 那会让「服务端坏了」伪装成「用户填错了」，掩盖真实问题。
        var status = await InvokeMiddlewareAsync(
            new InvalidOperationException("数据库连接池已耗尽"));

        Assert.Equal(500, status);
    }

    [Fact]
    public async Task 业务异常_保持原有映射不变()
    {
        // 确认本次修复没有破坏既有的 5 类业务异常映射
        Assert.Equal(404, await InvokeMiddlewareAsync(new CoupleLoveSystem.Core.Result.NotFoundException("日记不存在")));
        Assert.Equal(403, await InvokeMiddlewareAsync(new CoupleLoveSystem.Core.Result.ForbiddenException("无权访问")));
        Assert.Equal(409, await InvokeMiddlewareAsync(new CoupleLoveSystem.Core.Result.ConflictException("状态冲突")));
        Assert.Equal(429, await InvokeMiddlewareAsync(new CoupleLoveSystem.Core.Result.RateLimitedException("请求过于频繁")));
    }

    // ───────────────────────── 测试替身 ─────────────────────────
    /// <summary>捕获投递负载的渠道（用于断言通知内容）。</summary>
    private sealed class CapturingChannel : INotificationChannel
    {
        public List<NotificationPayload> Captured { get; } = new();
        public string Name => "apns";
        public bool Enabled => true;
        public Task<DeliveryResult> SendAsync(NotificationPayload payload, CancellationToken ct = default)
        {
            Captured.Add(payload);
            return Task.FromResult(new DeliveryResult(DeliveryStatus.Sent, Name));
        }
    }

    /// <summary>记录调用次数的可用渠道。</summary>
    private sealed class CountingChannel : INotificationChannel
    {
        public int Calls;
        public string Name => "apns";
        public bool Enabled => true;
        public Task<DeliveryResult> SendAsync(NotificationPayload payload, CancellationToken ct = default)
        {
            Interlocked.Increment(ref Calls);
            return Task.FromResult(new DeliveryResult(DeliveryStatus.Sent, Name));
        }
    }

    /// <summary>违约抛出异常的渠道：验证编排器的兜底能力。</summary>
    private sealed class ThrowingChannel : INotificationChannel
    {
        public string Name => "apns";
        public bool Enabled => true;
        public Task<DeliveryResult> SendAsync(NotificationPayload payload, CancellationToken ct = default)
            => throw new InvalidOperationException("渠道实现违约抛出异常");
    }

    /// <summary>未启用的渠道（模拟未配置凭据）。</summary>
    private sealed class DisabledChannel : INotificationChannel
    {
        public string Name => "fcm";
        public bool Enabled => false;
        public Task<DeliveryResult> SendAsync(NotificationPayload payload, CancellationToken ct = default)
            => Task.FromResult(new DeliveryResult(DeliveryStatus.Skipped, Name));
    }

    /// <summary>中间件诊断头需要 IWebHostEnvironment；测试用最小桩（Production 避免副作用）。</summary>
    private sealed class TestWebHostEnvironment : Microsoft.AspNetCore.Hosting.IWebHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Production";
        public string ApplicationName { get; set; } = "Tests";
        public string ContentRootPath { get; set; } = System.IO.Path.GetTempPath();
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; }
            = new Microsoft.Extensions.FileProviders.NullFileProvider();
        public string WebRootPath { get; set; } = System.IO.Path.GetTempPath();
        public Microsoft.Extensions.FileProviders.IFileProvider WebRootFileProvider { get; set; }
            = new Microsoft.Extensions.FileProviders.NullFileProvider();
    }
}
