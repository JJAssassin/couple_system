using CoupleLoveSystem.Application.Realtime;
using CoupleLoveSystem.Application.Services;
using CoupleLoveSystem.Core.Dtos;
using CoupleLoveSystem.Domain.Entities;
using CoupleLoveSystem.Infrastructure.Persistence;
using CoupleLoveSystem.Tests.Infrastructure;
using Xunit;

namespace CoupleLoveSystem.Tests;

/// <summary>阶段二 3.3：默认不共享、显式开启、TTL 到期、服务端粗化、随时可停。</summary>
public class LocationShareServiceTests : IDisposable
{
    private readonly CoupleDbContext _db;
    private readonly LocationShareRegistry _registry = new();
    private readonly LocationShareService _svc;

    public LocationShareServiceTests()
    {
        CoupleContext.Current = "cid-A";
        _db = TestDb.CreateInMemoryContext();
        _svc = new LocationShareService(
            _registry,
            new NoopHubContext(),
            _db,
            TestDb.NoopOrchestrator(_db));
    }

    public void Dispose()
    {
        CoupleContext.Current = null;
        _db.Dispose();
    }

    [Fact]
    public void Get_未显式开启时为空()
        => Assert.Null(_svc.Get("cid-A"));

    [Fact]
    public async Task StartAsync_服务端强制城市级粗化且有时长上限()
    {
        var dto = await _svc.StartAsync(new LocationShareReq
        {
            Minutes = 999,
            Latitude = 30.256789,
            Longitude = 120.153456,
            Precision = LocationPrecision.City
        }, 1, "cid-A");

        Assert.NotNull(dto);
        Assert.Equal(30.25, dto!.Latitude);
        Assert.Equal(120.15, dto.Longitude);
        Assert.Equal(120, (dto.ExpiresAt - dto.StartedAt).TotalMinutes);
    }

    [Fact]
    public async Task Registry_Get_过期后自动结束会话()
    {
        var now = DateTime.UtcNow;
        _registry.Start(new LocationShareSession(
            "cid-A", 1, 30.25, 120.15, LocationPrecision.City,
            now.AddMinutes(-5), now.AddSeconds(-1), null, false));

        Assert.Null(_registry.Get("cid-A", now));
    }

    [Fact]
    public async Task StopAsync_伴侣不再读到位置()
    {
        await _svc.StartAsync(new LocationShareReq { Minutes = 15, Latitude = 30.25, Longitude = 120.15 }, 1, "cid-A");
        Assert.NotNull(_svc.Get("cid-A"));

        await _svc.StopAsync(1, "cid-A");
        Assert.Null(_svc.Get("cid-A"));
    }

    [Fact]
    public async Task StartAsync_没有情侣空间时拒绝开启()
        => Assert.Null(await _svc.StartAsync(new LocationShareReq { Minutes = 15 }, 1, null));
}
