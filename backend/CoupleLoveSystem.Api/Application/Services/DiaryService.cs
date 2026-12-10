using CoupleLoveSystem.Api;
using CoupleLoveSystem.Application.Filters;
using CoupleLoveSystem.Application.Notifications;
using CoupleLoveSystem.Core.Dtos;
using CoupleLoveSystem.Core.Enums;
using CoupleLoveSystem.Domain.Entities;
using CoupleLoveSystem.Core.Result;
using CoupleLoveSystem.Domain.Interfaces;
using Microsoft.EntityFrameworkCore;
using System.Linq;

namespace CoupleLoveSystem.Application.Services;

/// <summary>
/// 日记服务：含私密日记可见性控制，越权访问抛出 ForbiddenException；评论接口见 ListCommentsAsync / AddCommentAsync。
/// </summary>
public class DiaryService
{
    private readonly IRepository<CoupleDiary> _diaryRepo;
    private readonly IRepository<CoupleDiaryComment> _commentRepo;
    private readonly CoupleDbContext _db;
    private readonly HtmlSanitizerService _html;
    private readonly NotificationOrchestrator _notify;

    public DiaryService(IRepository<CoupleDiary> diaryRepo, IRepository<CoupleDiaryComment> commentRepo, CoupleDbContext db, HtmlSanitizerService html, NotificationOrchestrator notify)
    {
        _diaryRepo = diaryRepo; _commentRepo = commentRepo; _db = db; _html = html; _notify = notify;
    }

    public async Task<PagedResult<DiaryDto>> ListAsync(int page, int pageSize, long currentUserId, string? author = null, CancellationToken ct = default)
    {
        var q = PermissionFilter.WhereVisible(_diaryRepo.Query(), currentUserId);
        // 按作者筛选（全部 / 我写的 / 对方写的）；WhereVisible 已排除对方"仅自己"可见的私密日记，不会泄漏
        if (!string.IsNullOrEmpty(author))
        {
            if (author == "mine") q = q.Where(d => d.CreateUserId == currentUserId);
            else if (author == "partner") q = q.Where(d => d.CreateUserId != currentUserId);
        }
        var total = await q.CountAsync(ct);
        var items = await q.OrderByDescending(d => d.DiaryDate)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        return new PagedResult<DiaryDto>
        {
            Items = items.Select(Map).ToList(),
            Total = total, Page = page, PageSize = pageSize
        };
    }

    public async Task<DiaryDto> GetAsync(long id, long currentUserId, CancellationToken ct = default)
    {
        var e = await _diaryRepo.GetByIdAsync(id, ct) ?? throw new NotFoundException("日记不存在");
        PermissionFilter.EnsureVisible(currentUserId, e);
        return Map(e);
    }

    public async Task<DiaryDto> CreateAsync(DiaryReq req, long currentUserId, CancellationToken ct = default)
    {
        var e = new CoupleDiary
        {
            Title = req.Title,
            Content = _html.Sanitize(req.Content),
            MoodTag = req.MoodTag,
            MoodScore = req.MoodScore,
            PermissionType = req.PermissionType,
            Weather = req.Weather,
            DiaryDate = req.DiaryDate,
            CreateUserId = currentUserId,
            CreateTime = DateTime.UtcNow
        };
        await _diaryRepo.AddAsync(e, ct);
        await _diaryRepo.SaveChangesAsync(ct);
        return Map(e);
    }

    public async Task<DiaryDto> UpdateAsync(long id, DiaryReq req, long currentUserId, CancellationToken ct = default)
    {
        var e = await _diaryRepo.GetByIdAsync(id, ct) ?? throw new NotFoundException("日记不存在");
        PermissionFilter.EnsureVisible(currentUserId, e);
        e.Title = req.Title;
        e.Content = _html.Sanitize(req.Content);
        e.MoodTag = req.MoodTag;
        e.MoodScore = req.MoodScore;
        e.PermissionType = req.PermissionType;
        e.Weather = req.Weather;
        e.DiaryDate = req.DiaryDate;
        e.UpdateUserId = currentUserId;
        _diaryRepo.Update(e);
        await _diaryRepo.SaveChangesAsync(ct);
        return Map(e);
    }

    public async Task DeleteAsync(long id, long currentUserId, CancellationToken ct = default)
    {
        var e = await _diaryRepo.GetByIdAsync(id, ct) ?? throw new NotFoundException("日记不存在");
        PermissionFilter.EnsureVisible(currentUserId, e);
        _diaryRepo.SoftDelete(e);
        await _diaryRepo.SaveChangesAsync(ct);
    }

    /// <summary>校验日记可见性（EnsureVisible）：私密日记仅作者可见</summary>
    public async Task<List<DiaryCommentDto>> ListCommentsAsync(long diaryId, long currentUserId, CancellationToken ct = default)
    {
        var diary = await _diaryRepo.GetByIdAsync(diaryId, ct) ?? throw new NotFoundException("日记不存在");
        PermissionFilter.EnsureVisible(currentUserId, diary);
        var comments = await _commentRepo.Query()
            .Where(c => c.DiaryId == diaryId)
            .OrderBy(c => c.CreateTime).ToListAsync(ct);
        return comments.Select(MapComment).ToList();
    }

    public async Task<DiaryCommentDto> AddCommentAsync(DiaryCommentReq req, long currentUserId, CancellationToken ct = default)
    {
        var diary = await _diaryRepo.GetByIdAsync(req.DiaryId, ct) ?? throw new NotFoundException("日记不存在");

        // 写路径权限校验（安全修复）：私密日记（PrivateSelf）仅作者本人可评论。
        // 此前这里只有一句「校验可见性」的注释而**没有任何校验代码** ——
        // 读路径（GetByIdAsync / ListCommentsAsync）都已正确返回 403，唯独写路径漏了，
        // 导致对方可以往你的私密日记里塞评论并触发通知骚扰你（虽然仍读不到内容）。
        if (diary.PermissionType == PermissionType.PrivateSelf && diary.CreateUserId != currentUserId)
            throw new ForbiddenException("无权评论该私密内容");

        var c = new CoupleDiaryComment
        {
            DiaryId = req.DiaryId,
            // 评论正文同样过净化，与日记正文一致，防止 XSS（P2-9）
            Content = _html.Sanitize(req.Content),
            CreateUserId = currentUserId,
            CreateTime = DateTime.UtcNow
        };
        await _commentRepo.AddAsync(c, ct);
        await _commentRepo.SaveChangesAsync(ct);

        // 通知日记作者（阶段一 2.1）：仅当评论人不是作者本人时发。
        // 隐私红线：私密日记（PermissionType=2 仅自己）不得在通知里暴露标题，
        // 因为通知会出现在锁屏/邮件里，而对方可能就在旁边。
        if (diary.CreateUserId != currentUserId && diary.CreateUserId > 0)
        {
            var isPrivate = diary.PermissionType == PermissionType.PrivateSelf;
            await _notify.DispatchAsync(new NotificationPayload
            {
                ReceiverUserId = diary.CreateUserId,
                Title = "TA 评论了你的日记",
                Content = isPrivate ? "有一条新评论，快去看看吧" : $"「{diary.Title}」收到了一条新评论",
                Type = MessageType.DiaryInteract,
                DeepLink = $"/diary?open={diary.Id}",
                // 幂等键含评论 Id：同一条评论在重试/多实例下只打扰作者一次
                DedupeKey = $"diary-comment:{c.Id}"
            }, ct: ct);
        }

        return MapComment(c);
    }

    private static DiaryDto Map(CoupleDiary d) => new()
    {
        Id = d.Id, Title = d.Title, Content = d.Content, MoodTag = d.MoodTag,
        MoodScore = d.MoodScore, PermissionType = d.PermissionType, Weather = d.Weather,
        DiaryDate = d.DiaryDate, CreateUserId = d.CreateUserId, CreateTime = d.CreateTime
    };

    private static DiaryCommentDto MapComment(CoupleDiaryComment c) => new()
    {
        Id = c.Id, DiaryId = c.DiaryId, Content = c.Content,
        CreateUserId = c.CreateUserId, CreateTime = c.CreateTime
    };

    /// <summary>创建 / 更新日记时使用 HtmlSanitizerService 净化 content 与 cover 的 HTML，防止 XSS。</summary>
}
