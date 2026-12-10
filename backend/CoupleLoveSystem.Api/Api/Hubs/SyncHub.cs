using CoupleLoveSystem.Application.Realtime;
using CoupleLoveSystem.Infrastructure.Realtime;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace CoupleLoveSystem.Api.Hubs;

/// <summary>实时同步中枢（握手认证方案，不再使用 ?access_token=）。
/// 前端匿名建立 WebSocket → 调 /api/sync/authenticate 上报 connectionId → 后端登记并加入对应情侣组 couple-{cid}。
/// 仅情侣组内互发 Presence / PresenceUpdate / Typing / Viewing / ReadReceipt / Sync，杜绝跨情侣串台，
/// 也避免 JWT 经 URL 泄露到浏览器历史 / 服务端日志 / 代理日志。</summary>
[AllowAnonymous]
public class SyncHub : Hub
{
    private static readonly HashSet<string> AllowedStates = new(StringComparer.OrdinalIgnoreCase)
    {
        "online", "away", "busy"
    };

    private readonly IConnectionIdentityStore _identities;
    private readonly IPresenceRegistry _presence;

    public SyncHub(IConnectionIdentityStore identities, IPresenceRegistry presence)
    {
        _identities = identities;
        _presence = presence;
    }

    /// <summary>情侣组名；null/空也归一化，避免组名冲突。</summary>
    public static string GroupForCouple(string? coupleId) => $"couple-{coupleId ?? "anon"}";

    public override async Task OnConnectedAsync()
    {
        // 匿名连入，身份由 HTTP 握手接口建立；此处先发一次 Presence（此时尚无情侣归属）。
        await BroadcastPresence();
        await base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? ex)
    {
        var bound = _identities.TryGet(Context.ConnectionId);
        _identities.Unbind(Context.ConnectionId);
        if (bound is not null)
        {
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, GroupForCouple(bound.Value.coupleId));
            // 只有该用户在本情侣组再无其他连接时才移除瞬时状态，避免多端登录互相顶掉。
            if (!_identities.OnlineSnapshotForUser(bound.Value.coupleId, bound.Value.userId))
                _presence.Remove(bound.Value.coupleId, bound.Value.userId);
        }
        await BroadcastPresence();
        await BroadcastPresenceUpdate(bound?.coupleId);
        await base.OnDisconnectedAsync(ex);
    }

    /// <summary>心跳：客户端定时调用，刷新在线状态与最后活跃时间。</summary>
    public async Task Ping()
    {
        TouchCurrent();
        await BroadcastPresence();
        await BroadcastPresenceUpdate(CurrentCoupleId());
    }

    /// <summary>阶段二 3.1：在线 / 离开 / 忙碌，仅影响本情侣组。</summary>
    public async Task UpdateState(string state)
    {
        var requested = state ?? string.Empty;
        if (!AllowedStates.Contains(requested)) return;
        var bound = TouchCurrent();
        if (bound is null) return;
        var parsed = requested.Trim().ToLowerInvariant() switch
        {
            "away" => PresenceState.Away,
            "busy" => PresenceState.Busy,
            _ => PresenceState.Online
        };
        _presence.SetState(bound.Value.userId, bound.Value.coupleId, parsed);
        await BroadcastPresenceUpdate(bound.Value.coupleId);
    }

    /// <summary>阶段二 3.1：正在输入（留言板 / 日记评论等），传 null 表示停止输入。</summary>
    public async Task SetTyping(string? context)
    {
        var bound = TouchCurrent();
        if (bound is null) return;
        _presence.SetTyping(bound.Value.userId, bound.Value.coupleId, context);
        var payload = new
        {
            userId = bound.Value.userId,
            context = NormalizeText(context, 40),
            at = DateTime.UtcNow
        };
        await Clients.Group(GroupForCouple(bound.Value.coupleId)).SendAsync("Typing", payload);
        await BroadcastPresenceUpdate(bound.Value.coupleId);
    }

    /// <summary>阶段二 3.1：对方正在看同一页面（同页共处提示）。</summary>
    public async Task SetViewing(string? page)
    {
        var bound = TouchCurrent();
        if (bound is null) return;
        _presence.SetViewing(bound.Value.userId, bound.Value.coupleId, page);
        var payload = new
        {
            userId = bound.Value.userId,
            page = NormalizeText(page, 60),
            at = DateTime.UtcNow
        };
        await Clients.Group(GroupForCouple(bound.Value.coupleId)).SendAsync("Viewing", payload);
        await BroadcastPresenceUpdate(bound.Value.coupleId);
    }

    /// <summary>阶段二 3.1：消息 / 留言板已读回执。只广播模块与实体 id，不携带正文。</summary>
    public async Task MarkRead(string module, long id)
    {
        var bound = TouchCurrent();
        if (bound is null || string.IsNullOrWhiteSpace(module)) return;
        var payload = new
        {
            userId = bound.Value.userId,
            module = NormalizeText(module, 40),
            id,
            at = DateTime.UtcNow
        };
        await Clients.Group(GroupForCouple(bound.Value.coupleId)).SendAsync("ReadReceipt", payload);
    }

    private (long userId, string? coupleId)? TouchCurrent()
    {
        var bound = _identities.TryGet(Context.ConnectionId);
        if (bound is not null) _presence.Touch(bound.Value.userId, bound.Value.coupleId);
        return bound;
    }

    private string? CurrentCoupleId() => _identities.TryGet(Context.ConnectionId)?.coupleId;

    private static string? NormalizeText(string? value, int max)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var v = value.Trim();
        return v.Length <= max ? v : v[..max];
    }

    private async Task BroadcastPresence()
    {
        // 每个情侣分别统计在线连接数（>1 视为对方也在线），仅向其情侣组内推送。
        foreach (var (cid, count) in _identities.OnlineSnapshot())
        {
            var online = count > 1;
            await Clients.Group(GroupForCouple(cid)).SendAsync("Presence", new { online });
        }
    }

    private async Task BroadcastPresenceUpdate(string? coupleId)
    {
        if (string.IsNullOrWhiteSpace(coupleId)) return;
        var snapshot = _presence.Snapshot(coupleId);
        await Clients.Group(GroupForCouple(coupleId)).SendAsync("PresenceUpdate", new
        {
            users = snapshot.Select(p => new
            {
                userId = p.UserId,
                state = p.State.ToString().ToLowerInvariant(),
                lastActiveAt = p.LastActiveAt,
                typingIn = p.TypingIn,
                viewing = p.Viewing
            }).ToArray()
        });
    }
}
