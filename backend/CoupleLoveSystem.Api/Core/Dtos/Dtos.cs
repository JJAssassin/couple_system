using System.ComponentModel.DataAnnotations;
using CoupleLoveSystem.Domain.Entities;
using CoupleLoveSystem.Core.Enums;

namespace CoupleLoveSystem.Core.Dtos;

/// <summary>集中存放字段长度上限，与下方请求 DTO 的 [StringLength] 对齐，便于统一调整。</summary>
internal static class FieldLimits
{
    public const int ShortName = 100;     // 昵称 / 纪念日名 / 足迹标题 / 相册名 / 愿望标题 / 日记标题
    public const int ShortText = 200;     // 备注 / 地点 / 分类 等中等长度
    public const int LongText = 2000;     // 描述 / 留言 / 记账备注
    public const int RichText = 50000;    // 日记正文（富文本）
    public const int BoardText = 10000;   // 留言板内容
    public const int ConflictText = 10000;// 矛盾梳理各字段
    public const int Url = 500;           // 头像 / 封面 / 配图 等路径或 URL
    public const int Token = 512;         // 刷新令牌等
    public const int Color = 32;          // 装饰色 / 标签
    public const int Emoji = 16;          // 单 emoji
}

public class PagedResult<T>
{
    public List<T> Items { get; set; } = new();
    public int Total { get; set; }
    public int Page { get; set; }
    public int PageSize { get; set; }
}

// ---------- 认证 ----------
public class LoginReq
{
    [Required(ErrorMessage = "用户名不能为空")]
    [StringLength(FieldLimits.ShortName, ErrorMessage = "用户名过长")]
    public string UserName { get; set; } = string.Empty;

    [Required(ErrorMessage = "密码不能为空")]
    [StringLength(FieldLimits.ShortText, ErrorMessage = "密码过长")]
    public string Password { get; set; } = string.Empty;
}
public class RefreshReq
{
    [Required(ErrorMessage = "刷新令牌不能为空")]
    [StringLength(FieldLimits.Token, ErrorMessage = "刷新令牌过长")]
    public string RefreshToken { get; set; } = string.Empty;
}
public class LoginResp
{
    public string AccessToken { get; set; } = string.Empty;
    public string RefreshToken { get; set; } = string.Empty;
    public int ExpiresIn { get; set; }
    public UserProfileDto UserProfile { get; set; } = new();
}
public class UserProfileDto
{
    public long Id { get; set; }
    public string NickName { get; set; } = string.Empty;
    public string? Avatar { get; set; }
    public RoleType RoleType { get; set; }
    public DateTime LoveStartTime { get; set; }
}

// ---------- 首页 ----------
public class LoveInfoDto
{
    public bool HasLoveStart { get; set; }
    public int TotalDays { get; set; }
    public int TotalHours { get; set; }
    public int TotalMinutes { get; set; }
    public DateTime? LoveStartTime { get; set; }
}
public class ChartPointDto
{
    public string Label { get; set; } = string.Empty;
    public double Value { get; set; }
}
public class DashboardDataDto
{
    public List<ChartPointDto> MoodTrend { get; set; } = new();
    public List<ChartPointDto> ConflictTrend { get; set; } = new();
    public double WishCompleteRate { get; set; }
    public AccountSummaryDto AccountSummary { get; set; } = new();
    /// <summary>连续互动天数：以「任一方当日有内容产出（日记/愿望/矛盾/留言/足迹/相册/照片）」为活跃日，
    /// 从今天（或昨天若今天尚未记录）往前连续计数的天数。由 HomeService 实时派生并缓存到当日。</summary>
    public int ActiveStreakDays { get; set; }
}
public class AccountSummaryDto
{
    public decimal Income { get; set; }
    public decimal Expend { get; set; }
    public decimal Balance => Income - Expend;
}

// ---------- 纪念日 ----------
public class AnniversaryDto
{
    public long Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public AnniversaryType AnniversaryType { get; set; }
    public DateTime TargetDate { get; set; }
    public string? CoverImage { get; set; }
    public int RemindDays { get; set; }
    public int DaysLeft { get; set; } // 前端展示用，后端按下一次发生日期推算
    public bool IsYearly { get; set; } // 是否每年重复
    public DateTime? NextOccurrence { get; set; } // 下一次实际发生日期（每年重复则滚动到下一年）
    public string? LunarDate { get; set; } // 目标日的农历表示（农历X年X月X），前端展示用（审计 #14）
    public long CreateUserId { get; set; }
    public DateTime CreateTime { get; set; }
}
public class AnniversaryReq
{
    [Required(ErrorMessage = "纪念日的名称不能为空")]
    [StringLength(FieldLimits.ShortName, ErrorMessage = "名称过长")]
    public string Name { get; set; } = string.Empty;

    public AnniversaryType AnniversaryType { get; set; }
    public DateTime TargetDate { get; set; }

    [StringLength(FieldLimits.Url, ErrorMessage = "封面图路径过长")]
    public string? CoverImage { get; set; }

    [Range(0, 365, ErrorMessage = "提醒天数须在 0-365 之间")]
    public int RemindDays { get; set; }

    public bool IsYearly { get; set; } // 是否每年重复
}

// ---------- 情侣共享设置 ----------
public class CoupleSettingDto
{
    public DateTime? LoveStartTime { get; set; }
    public string? CoupleName { get; set; }
    public string? CoupleAvatar { get; set; }
    public string? LunarLoveStart { get; set; } // 相恋日的农历表示，前端展示用（审计 #14）
}
public class SetLoveStartReq
{
    public DateTime LoveStartTime { get; set; }
}
public class UpdateCoupleSettingReq
{
    // 相恋纪念日可由任一方设置 / 修改（修改后会同步双方首页的恋爱时长计算）。
    public DateTime? LoveStartTime { get; set; }

    [StringLength(FieldLimits.ShortName, ErrorMessage = "情侣名过长")]
    public string? CoupleName { get; set; }

    [StringLength(FieldLimits.Url, ErrorMessage = "情侣头像路径过长")]
    public string? CoupleAvatar { get; set; }
}

// ---------- 绑定对方 ----------
public class PartnerInfoDto
{
    public long Id { get; set; }
    public string NickName { get; set; } = string.Empty;
    public string? Avatar { get; set; }
    public RoleType RoleType { get; set; }
}
public class BindStatusDto
{
    public bool IsBound { get; set; }
    public PartnerInfoDto? Partner { get; set; }
    public string? CoupleId { get; set; }
    public bool CanInvite { get; set; }
}
public class InviteDto
{
    public string Code { get; set; } = string.Empty;
    public DateTime ExpiresAt { get; set; }
}

/// <summary>加入结果：返回对方资料 + 为加入方重签的全新令牌（cid 已是最新 CoupleId）。</summary>
public class JoinResultDto
{
    public PartnerInfoDto Partner { get; set; } = new();
    public LoginResp Tokens { get; set; } = new();
}

// ---------- 足迹 / 自定义计数卡 ----------
public class FootprintDto
{
    public long Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Emoji { get; set; } = "✨";
    public int Count { get; set; }
    public DateTime? LastIncrementTime { get; set; }
    public int? TargetCount { get; set; }
    public string? Description { get; set; }
    public long CreateUserId { get; set; }
    public DateTime CreateTime { get; set; }
}
public class FootprintReq
{
    [Required(ErrorMessage = "足迹标题不能为空")]
    [StringLength(FieldLimits.ShortName, ErrorMessage = "标题过长")]
    public string Title { get; set; } = string.Empty;

    [Required(ErrorMessage = "足迹图标不能为空")]
    [StringLength(FieldLimits.Emoji, ErrorMessage = "图标过长")]
    public string Emoji { get; set; } = "✨";

    [Range(1, 1_000_000, ErrorMessage = "目标次数不合法")]
    public int? TargetCount { get; set; }

    [StringLength(FieldLimits.LongText, ErrorMessage = "说明过长")]
    public string? Description { get; set; }
}

// ---------- 地点足迹（2.3） ----------
public class PlaceVisitDto
{
    public long Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? Emoji { get; set; }
    public string? PlaceName { get; set; }
    public string? City { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public double? AccuracyM { get; set; }
    public LocationPrecision Precision { get; set; }
    public DateTime VisitedAt { get; set; }
    public string? Note { get; set; }
    public long CreateUserId { get; set; }
    public DateTime CreateTime { get; set; }
}

public class PlaceVisitReq
{
    [Required(ErrorMessage = "足迹标题不能为空")]
    [StringLength(FieldLimits.ShortName, ErrorMessage = "标题过长")]
    public string Title { get; set; } = string.Empty;

    [StringLength(8, ErrorMessage = "图标过长")]
    public string? Emoji { get; set; }

    [StringLength(FieldLimits.ShortText, ErrorMessage = "地点名过长")]
    public string? PlaceName { get; set; }

    [StringLength(FieldLimits.ShortName, ErrorMessage = "城市名过长")]
    public string? City { get; set; }

    [Range(-90, 90, ErrorMessage = "纬度不合法")]
    public double? Latitude { get; set; }

    [Range(-180, 180, ErrorMessage = "经度不合法")]
    public double? Longitude { get; set; }

    [Range(0, 100000, ErrorMessage = "定位精度不合法")]
    public double? AccuracyM { get; set; }

    public LocationPrecision Precision { get; set; } = LocationPrecision.City;

    public DateTime? VisitedAt { get; set; }

    [StringLength(FieldLimits.LongText, ErrorMessage = "备注过长")]
    public string? Note { get; set; }
}

public class PlaceVisitStatsDto
{
    public int Total { get; set; }
    public int Cities { get; set; }
    public double DistanceKm { get; set; }
    public DateTime? FirstVisitedAt { get; set; }
    public int WithCoordinates { get; set; }
}

// ---------- 每日一句温情语录 ----------
public class DailyQuoteDto
{
    public string Content { get; set; } = string.Empty;
    public string? Author { get; set; }
}

// ---------- 阶段二 3.2 实时协作 ----------
public class CollabSnapshotDto
{
    /// <summary>乐观锁版本：取 UpdateTime（无则 CreateTime）的 ISO8601 串。</summary>
    public string Version { get; set; } = string.Empty;
    /// <summary>仅包含该模块白名单字段；私密内容在服务端即被拒绝，不会出现在快照里。</summary>
    public Dictionary<string, object?> Fields { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public class CollabUpdateReq
{
    public string Version { get; set; } = string.Empty;
    public Dictionary<string, System.Text.Json.JsonElement> Fields { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

// ---------- 阶段二 3.3 会话级位置共享 ----------
public class LocationShareDto
{
    public long OwnerUserId { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public LocationPrecision Precision { get; set; }
    public DateTime StartedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public string? Label { get; set; }
    public bool IsHeadingHome { get; set; }
}

public class LocationShareReq
{
    [Range(1, 120, ErrorMessage = "共享时长需在 1-120 分钟之间")]
    public int Minutes { get; set; } = 15;

    [Range(-90, 90, ErrorMessage = "纬度不合法")]
    public double? Latitude { get; set; }

    [Range(-180, 180, ErrorMessage = "经度不合法")]
    public double? Longitude { get; set; }

    public LocationPrecision Precision { get; set; } = LocationPrecision.City;

    [StringLength(FieldLimits.ShortText, ErrorMessage = "地点描述过长")]
    public string? Label { get; set; }

    /// <summary>「一起回家」状态：只表示方向意图，不是持续轨迹。</summary>
    public bool IsHeadingHome { get; set; }
}

public class GeofenceEventReq
{
    [Required(ErrorMessage = "事件类型不能为空")]
    [StringLength(20, ErrorMessage = "事件类型过长")]
    public string Kind { get; set; } = "arrive";

    [StringLength(FieldLimits.ShortText, ErrorMessage = "地点名过长")]
    public string? PlaceName { get; set; }
}

// ---------- 阶段三 4.1 回忆自动生成 ----------
public class MemoryStoryDto
{
    public string Title { get; set; } = string.Empty;
    public string Narrative { get; set; } = string.Empty;
    /// <summary>是否使用了 LLM；false 表示由真实记录确定性生成（无幻觉风险）。</summary>
    public bool UsedAi { get; set; }
    public int SourceCount { get; set; }
    public List<string> Sources { get; set; } = new();
    /// <summary>根据历史活跃时段给出的建议推送小时（0-23）；样本不足回退 20。</summary>
    public int SuggestedSendHour { get; set; } = 20;
}

// ---------- 阶段三 4.2 矛盾沟通辅助 ----------
public class ConflictAssistDto
{
    public long ConflictId { get; set; }
    /// <summary>命中高危信号：为真时 Suggestion 只给求助引导，不给任何沟通建议。</summary>
    public bool CrisisDetected { get; set; }
    public string Suggestion { get; set; } = string.Empty;
    public string? RuleDraft { get; set; }
    public bool UsedAi { get; set; }
    /// <summary>草稿必须人工确认；AI 永不自动写入 RuleConclusion。</summary>
    public bool NeedsHumanConfirmation { get; set; }
}

public class ConflictMonthDto
{
    public string Label { get; set; } = string.Empty;
    public int Count { get; set; }
}

public class ConflictPatternDto
{
    public int Total { get; set; }
    public int Resolved { get; set; }
    public double AverageReconcileHours { get; set; }
    public List<ConflictMonthDto> Monthly { get; set; } = new();
    public List<string> TopTriggers { get; set; } = new();
}

public class AcceptRuleDraftReq
{
    public string Draft { get; set; } = string.Empty;
}

// ---------- 阶段三 4.3 关系健康度（只给趋势，不给分数） ----------
public class HealthMonthDto
{
    public string Label { get; set; } = string.Empty;
    public int Interactions { get; set; }
    public int DiaryCount { get; set; }
    public int BoardCount { get; set; }
    public int PlaceCount { get; set; }
    public double AverageMood { get; set; }
    public int WishCompleted { get; set; }
    public int TodoCompleted { get; set; }
    public bool IsTwoWay { get; set; }
}

public class RelationshipHealthDto
{
    public List<HealthMonthDto> Months { get; set; } = new();
    public List<ChartPointDto> MoodCurve { get; set; } = new();
    public string TrendText { get; set; } = string.Empty;
    public List<string> Highlights { get; set; } = new();
    public int TotalInteractions { get; set; }
    public int TwoWayMonths { get; set; }
}

public class HealthReportDto
{
    public string Title { get; set; } = string.Empty;
    public string Summary { get; set; } = string.Empty;
    public List<string> Highlights { get; set; } = new();
}

// ---------- 阶段三 4.4 语义搜索 ----------
public class SearchHitDto
{
    public long Id { get; set; }
    public string Module { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Snippet { get; set; } = string.Empty;
    public double Score { get; set; }
    public DateTime OccurredAt { get; set; }
}
