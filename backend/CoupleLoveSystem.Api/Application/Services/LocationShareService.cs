using CoupleLoveSystem.Api.Hubs;
using CoupleLoveSystem.Application.Notifications;
using CoupleLoveSystem.Application.Realtime;
using CoupleLoveSystem.Core.Dtos;
using CoupleLoveSystem.Core.Enums;
using CoupleLoveSystem.Domain.Entities;
using CoupleLoveSystem.Infrastructure.Persistence;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace CoupleLoveSystem.Application.Services;

/// <summary>
/// 阶段二 3.3 位置共享业务入口。
///
/// 三条硬约束：
/// 1. 只有显式 Start 才产生会话，且时长上限 120 分钟；
/// 2. 坐标一律经 LocationPrivacy.Obscure 粗化，Exact 也只在服务端留存最短 TTL，不下发街道级精度；
/// 3. 到达/离开提醒走既有通知编排器（先落库站内消息，再尝试外部渠道），失败不影响主流程。
/// </summary>
public class LocationShareService
{
    private readonly ILocationShareRegistry _registry;
    private readonly IHubContext<SyncHub> _hub;
    private readonly CoupleDbContext _db;
    private readonly NotificationOrchestrator _notifier;

    public LocationShareService(
        ILocationShareRegistry registry,
        IHubContext<SyncHub> hub,
        CoupleDbContext db,
        NotificationOrchestrator notifier)
    {
        _registry = registry;
        _hub = hub;
        _db = db;
        _notifier = notifier;
    }

    public async Task<LocationShareDto?> StartAsync(LocationShareReq req, long userId, string? coupleId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(coupleId)) return null;
        var minutes = Math.Clamp(req.Minutes, 1, 120);
        var precision = NormalizePrecision(req.Precision);
        var (lat, lon) = LocationPrivacy.Obscure(req.Latitude, req.Longitude, precision);
        var now = DateTime.UtcNow;
        var session = new LocationShareSession(
            coupleId, userId, lat, lon, precision, now, now.AddMinutes(minutes),
            Trim(req.Label, 40), req.IsHeadingHome);
        _registry.Start(session);
        await BroadcastAsync(coupleId, "started", session, ct);
        return Map(session);
    }

    public async Task<LocationShareDto?> UpdateAsync(LocationShareReq req, long userId, string? coupleId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(coupleId)) return null;
        var current = _registry.Get(coupleId, DateTime.UtcNow);
        if (current is null || current.OwnerUserId != userId) return null;
        var precision = NormalizePrecision(req.Precision);
        var (lat, lon) = LocationPrivacy.Obscure(req.Latitude, req.Longitude, precision);
        var session = current with
        {
            Latitude = lat,
            Longitude = lon,
            Precision = precision,
            Label = Trim(req.Label, 40),
            IsHeadingHome = req.IsHeadingHome
        };
        _registry.Update(session);
        await BroadcastAsync(coupleId, "updated", session, ct);
        return Map(session);
    }

    public async Task StopAsync(long userId, string? coupleId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(coupleId)) return;
        _registry.Stop(coupleId, userId);
        await _hub.Clients.Group(SyncHub.GroupForCouple(coupleId))
            .SendAsync("LocationShare", new { status = "stopped", at = DateTime.UtcNow }, ct);
    }

    public LocationShareDto? Get(string? coupleId)
    {
        var session = _registry.Get(coupleId, DateTime.UtcNow);
        return session is null ? null : Map(session);
    }

    /// <summary>到达/离开：只发地点名与类型，不携带任何坐标，深链回足迹页。</summary>
    public async Task RaiseGeofenceEventAsync(
        string kind,
        string? placeName,
        long userId,
        string? coupleId,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(coupleId)) return;
        var partner = await _db.Users
            .AsNoTracking()
            .Where(u => u.CoupleId == coupleId && u.Id != userId && !u.IsDeleted)
            .Select(u => u.Id)
            .FirstOrDefaultAsync(ct);
        if (partner <= 0) return;

        var eventType = kind.Equals("leave", StringComparison.OrdinalIgnoreCase) ? "离开" : "到达";
        var safeName = Trim(placeName, 40) ?? "那个地方";
        await _notifier.DispatchAsync(new NotificationPayload
        {
            ReceiverUserId = partner,
            Title = $"TA {eventType}了{safeName}",
            Content = "来自位置共享的到达 / 离开提醒；共享已到期后不会再上报位置。",
            Type = MessageType.Other,
            DeepLink = "/footprint",
            DedupeKey = $"geofence:{coupleId}:{userId}:{safeName}:{kind}:{DateTime.UtcNow:yyyyMMddHH}"
        }, persistInApp: true, ct);
    }

    private async Task BroadcastAsync(string coupleId, string status, LocationShareSession session, CancellationToken ct)
        => await _hub.Clients.Group(SyncHub.GroupForCouple(coupleId)).SendAsync("LocationShare", new
        {
            status,
            dto = Map(session)
        }, ct);

    private static LocationPrecision NormalizePrecision(LocationPrecision precision)
        => precision is LocationPrecision.Exact or LocationPrecision.City or LocationPrecision.Coarse
            ? precision
            : LocationPrecision.City;

    private static string? Trim(string? value, int max)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var v = value.Trim();
        return v.Length <= max ? v : v[..max];
    }

    private static LocationShareDto Map(LocationShareSession s) => new()
    {
        OwnerUserId = s.OwnerUserId,
        Latitude = s.Latitude,
        Longitude = s.Longitude,
        Precision = s.Precision,
        StartedAt = s.StartedAt,
        ExpiresAt = s.ExpiresAt,
        Label = s.Label,
        IsHeadingHome = s.IsHeadingHome
    };
}
