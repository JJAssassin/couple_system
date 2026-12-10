using System.Collections.Concurrent;

namespace CoupleLoveSystem.Application.Realtime;

/// <summary>
/// 阶段二 3.1 在线临场感：连接级瞬时状态（在线/离开/忙碌、最后活跃、正在输入、正在查看）。
///
/// 刻意不落库：状态是「此刻」的信息，重启后无意义；落库反而带来隐私残留与跨实例一致性成本。
/// 单实例内存实现与现有 ConnectionIdentityStore 同 lifetimes；多实例部署需随 SignalR 背板一起换成 Redis。
/// </summary>
public enum PresenceState
{
    Online = 1,
    Away = 2,
    Busy = 3
}

public sealed record PresenceInfo(
    long UserId,
    string? CoupleId,
    PresenceState State,
    DateTime LastActiveAt,
    string? TypingIn,
    string? Viewing);

public interface IPresenceRegistry
{
    void Touch(long userId, string? coupleId);
    void SetState(long userId, string? coupleId, PresenceState state);
    void SetTyping(long userId, string? coupleId, string? context);
    void SetViewing(long userId, string? coupleId, string? page);
    void Remove(string? coupleId, long userId);
    IReadOnlyList<PresenceInfo> Snapshot(string? coupleId);
}

public sealed class PresenceRegistry : IPresenceRegistry
{
    private readonly ConcurrentDictionary<(string coupleId, long userId), PresenceInfo> _map = new();

    public void Touch(long userId, string? coupleId)
    {
        if (userId <= 0) return;
        var key = Key(coupleId, userId);
        _map.AddOrUpdate(key,
            _ => new PresenceInfo(userId, key.coupleId, PresenceState.Online, DateTime.UtcNow, null, null),
            (_, old) => old with { LastActiveAt = DateTime.UtcNow });
    }

    public void SetState(long userId, string? coupleId, PresenceState state)
    {
        if (userId <= 0) return;
        var key = Key(coupleId, userId);
        _map.AddOrUpdate(key,
            _ => new PresenceInfo(userId, key.coupleId, state, DateTime.UtcNow, null, null),
            (_, old) => old with { State = state, LastActiveAt = DateTime.UtcNow });
    }

    public void SetTyping(long userId, string? coupleId, string? context)
    {
        if (userId <= 0) return;
        var normalized = Normalize(context, 40);
        var key = Key(coupleId, userId);
        _map.AddOrUpdate(key,
            _ => new PresenceInfo(userId, key.coupleId, PresenceState.Online, DateTime.UtcNow, normalized, null),
            (_, old) => old with { TypingIn = normalized, LastActiveAt = DateTime.UtcNow });
    }

    public void SetViewing(long userId, string? coupleId, string? page)
    {
        if (userId <= 0) return;
        var normalized = Normalize(page, 60);
        var key = Key(coupleId, userId);
        _map.AddOrUpdate(key,
            _ => new PresenceInfo(userId, key.coupleId, PresenceState.Online, DateTime.UtcNow, null, normalized),
            (_, old) => old with { Viewing = normalized, LastActiveAt = DateTime.UtcNow });
    }

    public void Remove(string? coupleId, long userId) => _map.TryRemove(Key(coupleId, userId), out _);

    public IReadOnlyList<PresenceInfo> Snapshot(string? coupleId)
    {
        var cid = NormalizeCouple(coupleId);
        return _map.Values
            .Where(v => string.Equals(v.CoupleId, cid, StringComparison.Ordinal))
            .OrderBy(v => v.UserId)
            .ToList();
    }

    private static (string coupleId, long userId) Key(string? coupleId, long userId)
        => (NormalizeCouple(coupleId), userId);

    private static string NormalizeCouple(string? coupleId)
        => string.IsNullOrWhiteSpace(coupleId) ? "anon" : coupleId;

    private static string? Normalize(string? value, int max)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var trimmed = value.Trim();
        return trimmed.Length <= max ? trimmed : trimmed[..max];
    }
}
