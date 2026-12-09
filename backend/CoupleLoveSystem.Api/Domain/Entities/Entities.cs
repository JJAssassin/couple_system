using CoupleLoveSystem.Core;
using CoupleLoveSystem.Core.Enums;

namespace CoupleLoveSystem.Domain.Entities;

/// <summary>所有业务表统一基础字段（逻辑删除，不物理删除情感数据）。</summary>
public abstract class BaseEntity
{
    public long Id { get; set; }
    public long CreateUserId { get; set; }
    public DateTime CreateTime { get; set; } = DateTime.UtcNow;
    public long? UpdateUserId { get; set; }
    public DateTime? UpdateTime { get; set; }
    public bool IsDeleted { get; set; }
    /// <summary>情侣空间标识：内容数据归属哪个情侣。由全局查询过滤器 + SaveChanges 拦截器自动按当前登录用户所属情侣隔离。</summary>
    public string? CoupleId { get; set; }
}

/// <summary>标记「受情侣空间隔离的内容实体」。DbContext 会为其自动追加 CoupleId 全局查询过滤器，
/// 并在插入时由 SaveChanges 拦截器盖章当前情侣空间，从而实现「同库多对情侣互不串数据」。
/// 属性 <see cref="CoupleId"/> 由 <see cref="BaseEntity"/> 统一实现，接口仅用于约束与识别。</summary>
public interface ICoupleScoped
{
    /// <summary>情侣空间标识（实际存储于 BaseEntity.CoupleId）。</summary>
    string? CoupleId { get; set; }
}

[Broadcast("partner")]
public class CoupleUser : BaseEntity
{
    public string UserName { get; set; } = string.Empty;
    public string NickName { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public string? Avatar { get; set; }
    public DateTime LoveStartTime { get; set; }
    public RoleType RoleType { get; set; }

    /// <summary>绑定关系：PartnerId 指向另一半的用户 Id；CoupleId（继承自 BaseEntity）为双方共享的情侣空间标识（同空间即一对）。</summary>
    public long? PartnerId { get; set; }
    /// <summary>邀请码（生成方持有，10 分钟有效），用于对方输入后加入情侣空间。</summary>
    public string? BindCode { get; set; }
    public DateTime? BindCodeExpire { get; set; }

    /// <summary>接收站内消息邮件通知的邮箱；为空则不发邮件。由未来「设置」页维护（演示/种子数据未填，需配置 SMTP 且填邮箱后才会真正发信）。</summary>
    public string? Email { get; set; }
}

[Broadcast("anniversary")]
public class CoupleAnniversary : BaseEntity, ICoupleScoped
{
    public string Name { get; set; } = string.Empty;
    public AnniversaryType AnniversaryType { get; set; }
    public DateTime TargetDate { get; set; }
    public string? CoverImage { get; set; }
    public int RemindDays { get; set; }   // 0/1/3/7/15
    public DateTime? NextRemindTime { get; set; }
    public bool IsYearly { get; set; }    // 是否每年重复：true=每年同一天再来一次；false=一次性

    /// <summary>计算下一次实际发生的日期（单一事实来源，HomeService / 仓库 / 定时任务共用）。
    /// 每年重复：滚动到当前/下一个相同月日；一次性：若尚未过期返回 TargetDate，否则返回 null。</summary>
    public DateTime? ComputeNextOccurrence()
    {
        // 统一业务日口径（默认 UTC+8）：与首页连续天数 / 相恋天数共用同一「今天」，
        // 避免东八区 0–8 点 UTC 仍是前一天导致纪念日提前/延后一天跳变。
        var now = AppClock.TodayDate;
        if (!IsYearly) return TargetDate.Date >= now ? TargetDate.Date : (DateTime?)null;
        // 处理闰年 2/29：非闰年没有 2/29，回退到 2/28，保证每年都有“下一次发生日期”而不会抛异常
        var occ = MakeOccurrenceDate(now.Year);
        if (occ < now) occ = occ.AddYears(1);
        return occ;
    }

    private DateTime MakeOccurrenceDate(int year)
    {
        var month = TargetDate.Month;
        var day = TargetDate.Day;
        if (month == 2 && day == 29 && !DateTime.IsLeapYear(year)) day = 28;
        return new DateTime(year, month, day);
    }
}

[Broadcast("diary")]
public class CoupleDiary : BaseEntity, IProtectable, ICoupleScoped
{
    public string Title { get; set; } = string.Empty;
    public string Content { get; set; } = string.Empty; // 富文本，入库前 HtmlSanitizer 净化
    public string? MoodTag { get; set; }
    public int MoodScore { get; set; } = 5; // 1-10
    public PermissionType PermissionType { get; set; } = PermissionType.Public;
    public string? Weather { get; set; }
    public DateTime? DiaryDate { get; set; }
}

[Broadcast("diary")]
public class CoupleDiaryComment : BaseEntity, ICoupleScoped
{
    public long DiaryId { get; set; }
    public string Content { get; set; } = string.Empty;
}

[Broadcast("wish")]
public class CoupleWish : BaseEntity, ICoupleScoped
{
    public WishType WishType { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public DateTime? ExpectTime { get; set; }
    public int Priority { get; set; } = 2;
    public WishStatus Status { get; set; } = WishStatus.NotStart;
    public long? ClaimUserId { get; set; }
    public DateTime? CompleteTime { get; set; }
    public string? CompleteRemark { get; set; }
    public string? CompleteImage { get; set; }
    public int SortOrder { get; set; } = 0;
}

/// <summary>情侣共享待办清单：双方可添加、勾选完成、指派给对方，实时同步。整库即一对情侣，数据双方互通。</summary>
[Broadcast("todo")]
public class CoupleTodo : BaseEntity, ICoupleScoped
{
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public bool IsDone { get; set; }
    public DateTime? DoneTime { get; set; }
    public long? DoneUserId { get; set; }
    public string? DoneUserName { get; set; }
    public int Priority { get; set; } = 2; // 1-3，越大越优先
    public DateTime? DueTime { get; set; }
    public string? Category { get; set; } // 分类标签（购物/家务/出行…），可选
    public long? AssigneeUserId { get; set; } // 责任人；null=双方共同
    public string? AssigneeName { get; set; }
    public int SortOrder { get; set; } = 0;
}

/// <summary>私密留言板：仅两人可见的情话 / 留言墙，可置顶。实时同步，数据双方互通。
/// 已合并书信能力：支持图片、私密消息、定时发布、解锁机制。</summary>
[Broadcast("board")]
public class CoupleBoardMessage : BaseEntity, ICoupleScoped
{
    public string Content { get; set; } = string.Empty;
    public string? AuthorName { get; set; } // 留言人昵称（创建时解析，便于展示）
    public string? Color { get; set; } // 装饰色（如 #ff6f7d）或 emoji 前缀，可选
    public bool Pinned { get; set; } // 是否置顶
    public string? ImageUrl { get; set; } // 配图（合并自书信 CoverImage）
    public long? ReceiverUserId { get; set; } // 私密消息接收人；null=公开墙，双方可见
    public bool IsPrivate { get; set; } // 是否私密消息
    public DateTime? ScheduledAt { get; set; } // 定时发布时间（UTC）；null=立即发布
    public bool IsUnlocked { get; set; } // 定时消息是否已解锁（到点后 true）
    public string? Reactions { get; set; } // 反应表情 JSON：Dictionary<emojiKey, List<userId>>；空=无反应
}

/// <summary>默契问答题库：选择题，双方基于它发起「默契挑战」。内置题由种子写入（IsBuiltin，不可删），也可自定义添加。</summary>
[Broadcast("quiz")]
public class CoupleQuizQuestion : BaseEntity, ICoupleScoped
{
    public string Text { get; set; } = string.Empty;
    public string OptionsJson { get; set; } = "[]"; // JSON 字符串数组，如 ["火锅","烧烤"]
    public string? Category { get; set; }           // 分类（口味/习惯/回忆…），可选
    public int SortOrder { get; set; }
    public bool IsBuiltin { get; set; }             // 内置题（种子写入），不允许删除
}

/// <summary>默契挑战一局：基于某道题，双方各选一个选项；两人都答完后揭晓，选项一致即「默契」。
/// 题面与选项做快照，避免题库后续改动影响历史战绩。</summary>
[Broadcast("quiz")]
public class CoupleQuizRound : BaseEntity, ICoupleScoped
{
    public long QuestionId { get; set; }
    public string QuestionText { get; set; } = string.Empty; // 题面快照
    public string OptionsJson { get; set; } = "[]";          // 选项快照
    public string? Category { get; set; }

    public long? FirstUserId { get; set; }          // 先作答的人
    public int? FirstAnswer { get; set; }           // 选项索引
    public DateTime? FirstAnsweredTime { get; set; }

    public long? SecondUserId { get; set; }         // 后作答的人
    public int? SecondAnswer { get; set; }
    public DateTime? SecondAnsweredTime { get; set; }

    public bool IsRevealed { get; set; }            // 双方都已作答（可揭晓）
    public bool IsMatched { get; set; }             // 选项一致（默契达成）
}

[Broadcast("album")]
public class CoupleAlbum : BaseEntity, ICoupleScoped
{
    public string AlbumName { get; set; } = string.Empty;
    public string? Cover { get; set; }
    public string? Remark { get; set; }
}

[Broadcast("album")]
public class CoupleImage : BaseEntity, ICoupleScoped
{
    public long AlbumId { get; set; }
    public string ImagePath { get; set; } = string.Empty;
    public string? Remark { get; set; }
    public DateTime? ShootTime { get; set; }
    public string? Location { get; set; }
    public int SortOrder { get; set; } = 0;
}

[Broadcast("conflict")]
public class CoupleConflict : BaseEntity, ICoupleScoped
{
    public DateTime OccurTime { get; set; }
    public string Summary { get; set; } = string.Empty;
    public ConflictLevel ConflictLevel { get; set; } = ConflictLevel.Small;
    public string? MyThoughtA { get; set; }
    public string? MyThoughtB { get; set; }
    public DateTime? ReconcileTime { get; set; }
    public string? ReconcileWay { get; set; }
    public string? ReflectA { get; set; }
    public string? ReflectB { get; set; }
    public string? RuleConclusion { get; set; }
}

[Broadcast("account")]
public class CoupleAccountRecord : BaseEntity, ICoupleScoped
{
    public AccountRecordType RecordType { get; set; }
    public string Category { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public DateTime RecordTime { get; set; }
    public string? Remark { get; set; }
}

[Broadcast("budget")]
public class CoupleBudget : BaseEntity, ICoupleScoped
{
    public int Year { get; set; }
    public int Month { get; set; } // 1-12
    public string? Category { get; set; } // null/空 = 当月总预算；否则为分类预算
    public decimal LimitAmount { get; set; }
}

[Broadcast("date")]
public class CoupleDateRecord : BaseEntity, ICoupleScoped
{
    public bool IsCompleted { get; set; }
    public DateTime? PlanTime { get; set; }
    public DateTime? RealTime { get; set; }
    public string? Location { get; set; }
    public decimal? Budget { get; set; }
    public decimal? RealCost { get; set; }
    public int? ExperienceScore { get; set; } // 1-5
    public string? Remark { get; set; }
}

[Broadcast("message")]
public class CoupleSystemMessage : BaseEntity, ICoupleScoped
{
    public long ReceiverUserId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? Content { get; set; }
    public MessageType MessageType { get; set; }
    public bool IsRead { get; set; }
    /// <summary>反应表情：emojiKey → 点过该表情的用户 ID 列表（JSON 存储）。空=无人反应。</summary>
    public string? Reactions { get; set; }
}

/// <summary>情侣级共享设置：用固定 Key="global" 的单行承载共享态（相恋日期、情侣名等）。
/// 实现 ICoupleScoped → 自动挂全局情侣过滤器（仅本情侣可见）+ 插入时由拦截器盖章 CoupleId，
/// 从而杜绝多对情侣共享同一行导致的跨情侣串扰（此前未实现该接口，所有情侣读写同一行）。</summary>
[Broadcast("setting")]
public class CoupleSetting : BaseEntity, ICoupleScoped
{
    public string Key { get; set; } = "global";
    public DateTime? LoveStartTime { get; set; } // 相恋纪念日（共享，任一方设置双方生效）
    public string? CoupleName { get; set; }
    public string? CoupleAvatar { get; set; }
}

/// <summary>定位精度分级（2.3 足迹隐私设计）：上传前由前端粗化，后端再次强制粗化，防止绕过。</summary>
public enum LocationPrecision
{
    /// <summary>原始坐标（仅用户显式选择「精确」时保留）。</summary>
    Exact = 1,
    /// <summary>城市级：约 11km 网格，可定位城市不可定位街道。</summary>
    City = 2,
    /// <summary>粗粒度：约 111km 网格，仅用于「大致到过某区域」。</summary>
    Coarse = 3
}

/// <summary>
/// 地点足迹（2.3）：与原有「计数卡」CoupleFootprint 并存，专门记录「去过哪」。
/// 坐标属于敏感个人信息：只存粗化后的值，且受情侣空间隔离与保留期遮蔽约束。
/// </summary>
[Broadcast("placevisit")]
public class CouplePlaceVisit : BaseEntity, ICoupleScoped
{
    public string Title { get; set; } = string.Empty;
    public string? PlaceName { get; set; }
    public string? City { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public double? AccuracyM { get; set; }
    public LocationPrecision Precision { get; set; } = LocationPrecision.City;
    public DateTime VisitedAt { get; set; } = DateTime.UtcNow;
    public string? Note { get; set; }
    public string? Emoji { get; set; } = "📍";
}

/// <summary>足迹 / 自定义计数卡：情侣共享，记录「抱抱 / 亲亲 / 一起看过的电影」等可 +1 的小确幸。
/// 整库即一对情侣，数据双方实时互通，不做按用户隔离。</summary>
[Broadcast("footprint")]
public class CoupleFootprint : BaseEntity, ICoupleScoped
{
    public string Title { get; set; } = string.Empty;
    public string Emoji { get; set; } = "✨";
    public int Count { get; set; } = 0;
    public DateTime? LastIncrementTime { get; set; }
    public int? TargetCount { get; set; }   // 每日/阶段目标次数（可选）；达到后前端高亮
    public string? Description { get; set; } // 说明（可选）
}

/// <summary>每日一句温情语录：种子表，按日期确定性地选出当天展示的一句。</summary>
public class CoupleQuote : BaseEntity
{
    public string Content { get; set; } = string.Empty;
    public string? Author { get; set; }
    public int SortOrder { get; set; }
}

// ───────────────────────── 通知体系（阶段一 2.1） ─────────────────────────

/// <summary>
/// 推送平台：决定该令牌交给哪个 Provider 投递。
/// </summary>
public enum PushPlatform
{
    /// <summary>Apple Push Notification service（iOS / Capacitor iOS）。</summary>
    Apns = 1,

    /// <summary>Firebase Cloud Messaging（Android / Capacitor Android）。</summary>
    Fcm = 2
}

/// <summary>
/// 设备推送令牌（阶段一 2.1）。
/// 一台设备一行；同一用户可有多台设备（手机 + 平板），同一设备换用户则覆盖 UserId。
///
/// 刻意**不实现 ICoupleScoped**：令牌归属「用户」而非「情侣」，且推送编排器在后台作业
/// （无 HTTP 上下文、CoupleContext.Current 为 null）中需要跨情侣空间解析接收人的全部设备，
/// 实现该接口会被全局过滤器按情侣空间拦掉，导致后台推送找不到设备。
/// 隔离由 UserId 语义保证：编排器只按 payload.ReceiverUserId 查询，不接受外部传入的用户 Id。
/// </summary>
public class CoupleDeviceToken : BaseEntity
{
    /// <summary>令牌所属用户。</summary>
    public long UserId { get; set; }

    /// <summary>推送平台（APNs / FCM）。</summary>
    public PushPlatform Platform { get; set; }

    /// <summary>平台颁发的设备令牌（APNs 为 hex 字符串，FCM 为 registration token）。</summary>
    public string Token { get; set; } = string.Empty;

    /// <summary>设备标识（前端生成的稳定 UUID），用于同设备重复注册时覆盖而非新增。</summary>
    public string DeviceId { get; set; } = string.Empty;

    /// <summary>设备名 / 型号（仅用于设置页展示「哪些设备在接收通知」）。</summary>
    public string? DeviceName { get; set; }

    /// <summary>App 版本号（令牌失效或平台策略变更时便于定向处理）。</summary>
    public string? AppVersion { get; set; }

    /// <summary>最后活跃时间：长期不活跃的令牌由清理作业归档下线。</summary>
    public DateTime LastActiveTime { get; set; } = DateTime.UtcNow;

    /// <summary>令牌是否仍有效。平台回执 Unregistered / BadDeviceToken 时置 false 而非物理删除，保留审计线索。</summary>
    public bool IsActive { get; set; } = true;
}

/// <summary>
/// 用户通知偏好（阶段一 2.1）。每个用户一行，缺省行为「全部开启、无免打扰」。
/// 情侣产品对「过度打扰」极其敏感：宁可少发，不可滥发 —— 默认值取宽松但保留一键全关。
/// </summary>
public class CoupleNotificationPref : BaseEntity
{
    /// <summary>偏好所属用户（唯一索引）。</summary>
    public long UserId { get; set; }

    /// <summary>总开关：关闭后除安全类通知外一律不投递。</summary>
    public bool PushEnabled { get; set; } = true;

    /// <summary>邮件通知开关。</summary>
    public bool EmailEnabled { get; set; } = true;

    /// <summary>免打扰开始时刻（本地时间，分钟计 0-1439；null=不启用免打扰）。</summary>
    public int? QuietStartMinute { get; set; }

    /// <summary>免打扰结束时刻（本地时间，分钟计 0-1439）。支持跨午夜（Start &gt; End）。</summary>
    public int? QuietEndMinute { get; set; }

    /// <summary>免打扰时区偏移（分钟，相对 UTC；东八区为 480）。避免服务端时区假设。</summary>
    public int TimezoneOffsetMinutes { get; set; } = 480;

    /// <summary>
    /// 按类型关闭的开关：MessageType 数值 → 是否开启（JSON 存储）。
    /// 缺省视为开启。仅在用户显式关闭某类时写入，避免为未设置类型产生噪音。
    /// </summary>
    public string? DisabledTypes { get; set; }
}
