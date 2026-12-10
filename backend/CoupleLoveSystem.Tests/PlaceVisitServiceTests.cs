using CoupleLoveSystem.Application.Services;
using CoupleLoveSystem.Core.Dtos;
using CoupleLoveSystem.Domain.Entities;
using CoupleLoveSystem.Infrastructure.Persistence;
using CoupleLoveSystem.Infrastructure.Repositories;
using CoupleLoveSystem.Tests.Infrastructure;
using Xunit;

namespace CoupleLoveSystem.Tests;

/// <summary>2.3 地点足迹：精度粗化、保留期遮蔽、一键清除、里程统计的证据型回归。</summary>
public class PlaceVisitServiceTests
{
    private static PlaceVisitService Build(out CoupleDbContext db)
    {
        db = TestDb.CreateInMemoryContext();
        return new PlaceVisitService(new EfRepository<CouplePlaceVisit>(db), db);
    }

    [Theory]
    [InlineData(LocationPrecision.Exact, 30.256789, 120.153456)]
    [InlineData(LocationPrecision.City, 30.25, 120.15)]
    [InlineData(LocationPrecision.Coarse, 30.5, 120.5)]
    public void Obscure_按精度分级吸附网格(LocationPrecision precision, double expectedLat, double expectedLon)
    {
        var (lat, lon) = LocationPrivacy.Obscure(30.256789, 120.153456, precision);
        Assert.Equal(expectedLat, lat);
        Assert.Equal(expectedLon, lon);
    }

    [Fact]
    public void Obscure_越界坐标被夹取且经度环绕()
    {
        var (lat, lon) = LocationPrivacy.Obscure(120, 200, LocationPrecision.Exact);
        Assert.Equal(90, lat);
        Assert.Equal(-160, lon);
    }

    [Fact]
    public async Task CreateAsync_服务端强制粗化_前端传精确也降为城市级()
    {
        var svc = Build(out _);
        var dto = await svc.CreateAsync(new PlaceVisitReq
        {
            Title = "西湖边",
            Latitude = 30.256789,
            Longitude = 120.153456,
            Precision = LocationPrecision.City
        }, currentUserId: 1);

        Assert.Equal(30.25, dto.Latitude);
        Assert.Equal(120.15, dto.Longitude);
    }

    [Fact]
    public async Task ListAsync_保留期外坐标不下发()
    {
        var svc = Build(out _);
        await svc.CreateAsync(new PlaceVisitReq
        {
            Title = "旧地重游",
            Latitude = 30.25,
            Longitude = 120.15,
            Precision = LocationPrecision.City,
            VisitedAt = DateTime.UtcNow.AddDays(-400)
        }, currentUserId: 1);

        var retained = await svc.ListAsync(365);
        Assert.Single(retained);
        Assert.Null(retained[0].Latitude);
        Assert.Null(retained[0].Longitude);
        Assert.Equal("旧地重游", retained[0].Title); // 回忆保留

        var forever = await svc.ListAsync(0);
        Assert.NotNull(forever[0].Latitude); // 用户显式选择永久保留时可解遮蔽
    }

    [Fact]
    public async Task PurgeLocationsAsync_只清位置保留标题备注()
    {
        var svc = Build(out _);
        await svc.CreateAsync(new PlaceVisitReq
        {
            Title = "第一次看海", Note = "那天风很大", City = "厦门",
            Latitude = 24.48, Longitude = 118.08, Precision = LocationPrecision.City
        }, currentUserId: 1);

        var cleared = await svc.PurgeLocationsAsync(1);
        Assert.Equal(1, cleared);
        var visit = Assert.Single(await svc.ListAsync(0));
        Assert.Equal("第一次看海", visit.Title);
        Assert.Equal("那天风很大", visit.Note);
        Assert.Null(visit.Latitude);
        Assert.Null(visit.City);
    }

    [Fact]
    public async Task StatsAsync_城市数与里程可复算()
    {
        var svc = Build(out _);
        await svc.CreateAsync(new PlaceVisitReq
        {
            Title = "A", City = "杭州", Latitude = 30.25, Longitude = 120.15,
            Precision = LocationPrecision.City, VisitedAt = DateTime.UtcNow.AddDays(-3)
        }, currentUserId: 1);
        await svc.CreateAsync(new PlaceVisitReq
        {
            Title = "B", City = "上海", Latitude = 31.25, Longitude = 121.45,
            Precision = LocationPrecision.City, VisitedAt = DateTime.UtcNow.AddDays(-2)
        }, currentUserId: 1);

        var stats = await svc.StatsAsync();
        Assert.Equal(2, stats.Total);
        Assert.Equal(2, stats.Cities);
        Assert.Equal(2, stats.WithCoordinates);
        Assert.True(stats.DistanceKm > 100 && stats.DistanceKm < 200);
        Assert.NotNull(stats.FirstVisitedAt);
    }

    [Fact]
    public void HaversineKm_同城两点距离合理()
    {
        var km = LocationPrivacy.HaversineKm(30.25, 120.15, 30.26, 120.16);
        Assert.True(km > 1 && km < 2);
    }
}
