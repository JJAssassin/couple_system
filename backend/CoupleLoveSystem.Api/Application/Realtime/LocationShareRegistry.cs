using System.Collections.Concurrent;
using CoupleLoveSystem.Domain.Entities;

namespace CoupleLoveSystem.Application.Realtime;

/// <summary>
/// 阶段二 3.3 会话级位置共享：只存在内存中、有明确过期时间、随时可停止。
///
/// 红线：不做静默后台持续上报。坐标只有用户主动点「开始共享」并显式选择时长后才会进入本注册表；
/// 读取时再次校验 TTL，过期即视为停止，服务端强制粗化后只给伴侣看网格级位置。
/// 多实例部署需与 SignalR 背板一起换成 Redis；单实例内存实现与现有 PresenceRegistry 同 lifetimes。
/// </summary>
public sealed record LocationShareSession(
    string CoupleId,
    long OwnerUserId,
    double? Latitude,
    double? Longitude,
    LocationPrecision Precision,
    DateTime StartedAt,
    DateTime ExpiresAt,
    string? Label,
    bool IsHeadingHome);

public interface ILocationShareRegistry
{
    void Start(LocationShareSession session);
    void Update(LocationShareSession session);
    void Stop(string coupleId, long ownerUserId);
    LocationShareSession? Get(string? coupleId, DateTime nowUtc);
}

public sealed class LocationShareRegistry : ILocationShareRegistry
{
    private readonly ConcurrentDictionary<string, LocationShareSession> _sessions = new(StringComparer.OrdinalIgnoreCase);

    public void Start(LocationShareSession session)
    {
        var key = Key(session.CoupleId, session.OwnerUserId);
        _sessions[key] = session;
        // 同一情侣空间只允许一条共享会话：伴侣开始共享即覆盖旧会话，避免两条轨迹互相矛盾。
        foreach (var other in _sessions.Where(kv => kv.Value.CoupleId == session.CoupleId && kv.Key != key).ToList())
            _sessions.TryRemove(other.Key, out _);
    }

    public void Update(LocationShareSession session)
    {
        var key = Key(session.CoupleId, session.OwnerUserId);
        if (_sessions.ContainsKey(key)) _sessions[key] = session;
    }

    public void Stop(string coupleId, long ownerUserId) => _sessions.TryRemove(Key(coupleId, ownerUserId), out _);

    public LocationShareSession? Get(string? coupleId, DateTime nowUtc)
    {
        if (string.IsNullOrWhiteSpace(coupleId)) return null;
        var match = _sessions.Values.FirstOrDefault(s => s.CoupleId == coupleId);
        if (match is null) return null;
        if (match.ExpiresAt <= nowUtc)
        {
            _sessions.TryRemove(Key(match.CoupleId, match.OwnerUserId), out _);
            return null;
        }
        return match;
    }

    private static string Key(string coupleId, long userId)
        => $"{coupleId ?? "anon"}:{userId}";
}
