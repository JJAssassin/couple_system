using CoupleLoveSystem.Core.Dtos;
using CoupleLoveSystem.Domain.Entities;
using CoupleLoveSystem.Core.Result;
using CoupleLoveSystem.Infrastructure.Persistence;
using CoupleLoveSystem.Domain.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace CoupleLoveSystem.Application.Services;

/// <summary>
/// 地点足迹（2.3）：记录「去过哪」。
/// 隐私优先：坐标在写入时按精度分级强制粗化，读取时按保留期遮蔽，一键清除只清位置不清回忆。
/// </summary>
public class PlaceVisitService
{
    public const int DefaultRetentionDays = 365;

    private readonly IRepository<CouplePlaceVisit> _repo;
    private readonly CoupleDbContext _db;
    public PlaceVisitService(IRepository<CouplePlaceVisit> repo, CoupleDbContext db)
    {
        _repo = repo;
        _db = db;
    }

    private bool IsRelational => _db.Database.ProviderName != "Microsoft.EntityFrameworkCore.InMemory";

    public async Task<List<PlaceVisitDto>> ListAsync(int retentionDays = DefaultRetentionDays, CancellationToken ct = default)
    {
        var list = await _repo.Query().OrderByDescending(v => v.VisitedAt).ToListAsync(ct);
        return list.Select(v => Map(v, retentionDays)).ToList();
    }

    public async Task<PlaceVisitDto> CreateAsync(PlaceVisitReq req, long currentUserId, CancellationToken ct = default)
    {
        var title = (req.Title ?? string.Empty).Trim();
        if (title.Length == 0) throw new ConflictException("请填写足迹名称");

        var (lat, lon) = LocationPrivacy.Obscure(req.Latitude, req.Longitude, req.Precision);
        var visitedAt = req.VisitedAt ?? DateTime.UtcNow;
        // 拒绝未来时间超过 1 天的记录（客户端时钟错误会产生永远不过期的坐标）
        if (visitedAt > DateTime.UtcNow.AddDays(1)) visitedAt = DateTime.UtcNow;

        var v = new CouplePlaceVisit
        {
            Title = title[..Math.Min(title.Length, 100)],
            Emoji = string.IsNullOrWhiteSpace(req.Emoji) ? "📍" : req.Emoji.Trim()[..Math.Min(req.Emoji.Trim().Length, 8)],
            PlaceName = Nullify(req.PlaceName, 200),
            City = Nullify(req.City, 100),
            Latitude = lat,
            Longitude = lon,
            AccuracyM = req.AccuracyM,
            Precision = req.Latitude.HasValue ? req.Precision : LocationPrecision.Coarse,
            VisitedAt = visitedAt,
            Note = Nullify(req.Note, 2000),
            CreateUserId = currentUserId,
            CreateTime = DateTime.UtcNow
        };
        await _repo.AddAsync(v, ct);
        await _repo.SaveChangesAsync(ct);
        return Map(v, DefaultRetentionDays);
    }

    public async Task<PlaceVisitDto> UpdateAsync(long id, PlaceVisitReq req, long currentUserId, CancellationToken ct = default)
    {
        var v = await _repo.GetByIdAsync(id, ct) ?? throw new NotFoundException("地点足迹不存在");
        var title = (req.Title ?? string.Empty).Trim();
        if (title.Length == 0) throw new ConflictException("请填写足迹名称");

        v.Title = title[..Math.Min(title.Length, 100)];
        v.Emoji = string.IsNullOrWhiteSpace(req.Emoji) ? "📍" : req.Emoji.Trim()[..Math.Min(req.Emoji.Trim().Length, 8)];
        v.PlaceName = Nullify(req.PlaceName, 200);
        v.City = Nullify(req.City, 100);
        var (lat, lon) = LocationPrivacy.Obscure(req.Latitude, req.Longitude, req.Precision);
        v.Latitude = lat;
        v.Longitude = lon;
        v.AccuracyM = req.AccuracyM;
        v.Precision = req.Latitude.HasValue ? req.Precision : LocationPrecision.Coarse;
        v.VisitedAt = req.VisitedAt ?? v.VisitedAt;
        v.Note = Nullify(req.Note, 2000);
        v.UpdateUserId = currentUserId;
        v.UpdateTime = DateTime.UtcNow;
        _repo.Update(v);
        await _repo.SaveChangesAsync(ct);
        return Map(v, DefaultRetentionDays);
    }

    public async Task DeleteAsync(long id, long currentUserId, CancellationToken ct = default)
    {
        var v = await _repo.GetByIdAsync(id, ct) ?? throw new NotFoundException("地点足迹不存在");
        _repo.SoftDelete(v);
        await _repo.SaveChangesAsync(ct);
    }

    /// <summary>
    /// 一键清除位置历史：只清空坐标/地名/城市，保留标题、备注与纪念日（情感数据不删），
    /// 且立即生效于所有端（SaveChanges 触发 placevisit 广播）。
    /// </summary>
    public async Task<int> PurgeLocationsAsync(long currentUserId, CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        if (IsRelational)
        {
            var affected = await _repo.Query().ExecuteUpdateAsync(s => s
                .SetProperty(v => v.Latitude, (double?)null)
                .SetProperty(v => v.Longitude, (double?)null)
                .SetProperty(v => v.AccuracyM, (double?)null)
                .SetProperty(v => v.PlaceName, (string?)null)
                .SetProperty(v => v.City, (string?)null)
                .SetProperty(v => v.Precision, LocationPrecision.Coarse)
                .SetProperty(v => v.UpdateUserId, currentUserId)
                .SetProperty(v => v.UpdateTime, now), ct);
            return affected;
        }
        var list = await _repo.Query().ToListAsync(ct);
        foreach (var v in list)
        {
            // Query() 是 AsNoTracking；本作用域内 Create/Update 可能仍追踪着同一行。
            // 必须改已追踪实例，否则 Attach 第二个同 key 实例会抛 IdentityConflict。
            var tracked = _db.ChangeTracker.Entries<CouplePlaceVisit>()
                .FirstOrDefault(e => e.Entity.Id == v.Id)?.Entity;
            var target = tracked ?? v;
            target.Latitude = null;
            target.Longitude = null;
            target.AccuracyM = null;
            target.PlaceName = null;
            target.City = null;
            target.Precision = LocationPrecision.Coarse;
            target.UpdateUserId = currentUserId;
            target.UpdateTime = now;
            if (tracked == null) _db.Attach(target);
        }
        await _repo.SaveChangesAsync(ct);
        return list.Count;
    }

    public async Task<PlaceVisitStatsDto> StatsAsync(int retentionDays = DefaultRetentionDays, CancellationToken ct = default)
    {
        var list = await _repo.Query().OrderBy(v => v.VisitedAt).ToListAsync(ct);
        var cutoff = retentionDays > 0 ? DateTime.UtcNow.AddDays(-retentionDays) : DateTime.MinValue;
        var visible = list.Where(v => v.VisitedAt >= cutoff).ToList();

        var cities = visible.Where(v => !string.IsNullOrWhiteSpace(v.City))
            .Select(v => v.City!).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        var withCoords = visible.Where(v => v.Latitude.HasValue && v.Longitude.HasValue).ToList();
        double distance = 0;
        for (var i = 1; i < withCoords.Count; i++)
        {
            distance += LocationPrivacy.HaversineKm(
                withCoords[i - 1].Latitude!.Value, withCoords[i - 1].Longitude!.Value,
                withCoords[i].Latitude!.Value, withCoords[i].Longitude!.Value);
        }
        return new PlaceVisitStatsDto
        {
            Total = list.Count,
            Cities = cities,
            DistanceKm = Math.Round(distance, 1),
            FirstVisitedAt = list.Count > 0 ? list.Min(v => v.VisitedAt) : null,
            WithCoordinates = withCoords.Count
        };
    }

    private static PlaceVisitDto Map(CouplePlaceVisit v, int retentionDays)
    {
        var expired = retentionDays > 0 && v.VisitedAt < DateTime.UtcNow.AddDays(-retentionDays);
        return new PlaceVisitDto
        {
            Id = v.Id,
            Title = v.Title,
            Emoji = v.Emoji,
            PlaceName = v.PlaceName,
            City = v.City,
            // 保留期外坐标不再下发：前端地图自然看不到，避免"删了库但旧缓存还能看到"。
            Latitude = expired ? null : v.Latitude,
            Longitude = expired ? null : v.Longitude,
            AccuracyM = expired ? null : v.AccuracyM,
            Precision = v.Precision,
            VisitedAt = v.VisitedAt,
            Note = v.Note,
            CreateUserId = v.CreateUserId,
            CreateTime = v.CreateTime
        };
    }

    private static string? Nullify(string? value, int max)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var trimmed = value.Trim();
        return trimmed[..Math.Min(trimmed.Length, max)];
    }
}

/// <summary>位置隐私工具：服务端强制粗化 + 里程计算。前端粗化只是第一道，这里才是真源。</summary>
public static class LocationPrivacy
{
    /// <summary>
    /// 按精度分级把坐标吸附到网格中心：
    /// City ≈ 0.1°（约 11km，看得到城市看不到街道），Coarse ≈ 1°（约 111km）。
    /// 反向取网格中心而非截断，避免同一城市落在边界时显示到隔壁城市。
    /// </summary>
    public static (double? Latitude, double? Longitude) Obscure(double? latitude, double? longitude, LocationPrecision precision)
    {
        if (!latitude.HasValue || !longitude.HasValue) return (null, null);
        var lat = Math.Clamp(latitude.Value, -90, 90);
        var lon = longitude.Value switch
        {
            > 180 => longitude.Value - 360,
            < -180 => longitude.Value + 360,
            _ => longitude.Value
        };
        var step = precision switch
        {
            LocationPrecision.Exact => 0,
            LocationPrecision.City => 0.1,
            LocationPrecision.Coarse => 1.0,
            _ => 0.1
        };
        if (step == 0) return (Math.Round(lat, 6), Math.Round(lon, 6));
        var snappedLat = Math.Floor(lat / step) * step + step / 2;
        var snappedLon = Math.Floor(lon / step) * step + step / 2;
        return (Math.Round(Math.Clamp(snappedLat, -90, 90), 6), Math.Round(Math.Clamp(snappedLon, -180, 180), 6));
    }

    public static double HaversineKm(double lat1, double lon1, double lat2, double lon2)
    {
        const double radius = 6371.0088;
        static double Rad(double d) => d * Math.PI / 180;
        var dLat = Rad(lat2 - lat1);
        var dLon = Rad(lon2 - lon1);
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2)
                + Math.Cos(Rad(lat1)) * Math.Cos(Rad(lat2)) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        return 2 * radius * Math.Asin(Math.Min(1, Math.Sqrt(a)));
    }
}
