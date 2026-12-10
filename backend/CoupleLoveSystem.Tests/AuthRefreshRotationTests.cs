using CoupleLoveSystem.Application.Services;
using CoupleLoveSystem.Core.Dtos;
using CoupleLoveSystem.Domain.Entities;
using CoupleLoveSystem.Core.Options;
using CoupleLoveSystem.Infrastructure.Persistence;
using CoupleLoveSystem.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Xunit;

namespace CoupleLoveSystem.Tests;

/// <summary>
/// 验证 RefreshToken 轮换：刷新后旧 token 失效、新 token 可用。
/// 用 EF InMemory 提供 CoupleDbContext 夹具，ITokenStore 用 InMemory 实现。
/// </summary>
public class AuthRefreshRotationTests
{
    private static CoupleDbContext NewDb()
    {
        // 每个用例独立的内存库，避免固定库名导致跨用例数据污染/主键冲突
        var opt = new DbContextOptionsBuilder<CoupleDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        var db = new CoupleDbContext(opt);
        db.Users.Add(new CoupleUser
        {
            Id = 1,
            UserName = "partner_a",
            NickName = "A",
            PasswordHash = AuthService.HashPassword("123456"),
            RoleType = RoleType.PartnerA,
            IsDeleted = false
        });
        db.SaveChanges();
        return db;
    }

    private static AuthService NewSvc(CoupleDbContext db, ITokenStore store)
        => new(db, store, Options.Create(new JwtOptions
        {
            Secret = "test-secret-test-secret-test-secret-123456",
            AccessExpireMinutes = 120,
            RefreshExpireDays = 7,
            Issuer = "CoupleLove",
            Audience = "CoupleLoveClient"
        }), new LoginRateLimiter(new FakeCacheService()));

    [Fact]
    public async Task Refresh_Rotates_And_Invalidates_Old()
    {
        var db = NewDb();
        var store = new InMemoryTokenStore();
        var svc = NewSvc(db, store);

        // refresh 现仅存于 ITokenStore（HttpOnly Cookie），不从响应体取
        await svc.LoginAsync(new LoginReq { UserName = "partner_a", Password = "123456" }, "127.0.0.1");
        var oldRt = (await store.GetAsync("rt:1:default"))!;

        await svc.RefreshAsync(oldRt);
        var newRt = (await store.GetAsync("rt:1:default"))!;
        Assert.NotEqual(oldRt, newRt); // 已轮换

        // 旧 token 应失效
        await Assert.ThrowsAsync<UnauthorizedException>(() => svc.RefreshAsync(oldRt));
        // 新 token 仍可用
        await svc.RefreshAsync(newRt);
        var againRt = (await store.GetAsync("rt:1:default"))!;
        Assert.NotEqual(newRt, againRt);
    }

    [Fact]
    public async Task ReLogin_Revokes_Previous_Refresh()
    {
        var db = NewDb();
        var store = new InMemoryTokenStore();
        var svc = NewSvc(db, store);

        await svc.LoginAsync(new LoginReq { UserName = "partner_a", Password = "123456" }, "127.0.0.1");
        var firstRt = (await store.GetAsync("rt:1:default"))!;
        // 同账号再次登录：应吊销第一次签发的 refresh（P1-1）
        await svc.LoginAsync(new LoginReq { UserName = "partner_a", Password = "123456" }, "127.0.0.1");
        var secondRt = (await store.GetAsync("rt:1:default"))!;
        Assert.NotEqual(firstRt, secondRt);

        // 旧 refresh 现在应失效（否则攻击者可凭旧令牌长期刷新/劫持）
        await Assert.ThrowsAsync<UnauthorizedException>(() => svc.RefreshAsync(firstRt));
        // 新 refresh 仍可用
        await svc.RefreshAsync(secondRt);
        var againRt = (await store.GetAsync("rt:1:default"))!;
        Assert.NotEqual(secondRt, againRt);
    }

    [Fact]
    public async Task MultiDevice_Login_Does_Not_Revoke_Other_Device()
    {
        var db = NewDb();
        var store = new InMemoryTokenStore();
        var svc = NewSvc(db, store);

        await svc.LoginAsync(new LoginReq { UserName = "partner_a", Password = "123456" }, "127.0.0.1", deviceId: "phone");
        await svc.LoginAsync(new LoginReq { UserName = "partner_a", Password = "123456" }, "127.0.0.1", deviceId: "laptop");
        var phoneRt = (await store.GetAsync("rt:1:phone"))!;
        var laptopRt = (await store.GetAsync("rt:1:laptop"))!;
        Assert.NotNull(phoneRt);
        Assert.NotNull(laptopRt);

        // 手机刷新后，电脑的 refresh 仍然有效；跨设备呈交会被拒绝。
        await svc.RefreshAsync(phoneRt, deviceId: "phone");
        await Assert.ThrowsAsync<UnauthorizedException>(() => svc.RefreshAsync(laptopRt, deviceId: "phone"));
        await svc.RefreshAsync(laptopRt, deviceId: "laptop");
    }

    [Fact]
    public async Task Logout_Only_Revokes_Current_Device()
    {
        var db = NewDb();
        var store = new InMemoryTokenStore();
        var svc = NewSvc(db, store);

        await svc.LoginAsync(new LoginReq { UserName = "partner_a", Password = "123456" }, "127.0.0.1", deviceId: "phone");
        await svc.LoginAsync(new LoginReq { UserName = "partner_a", Password = "123456" }, "127.0.0.1", deviceId: "laptop");
        var phoneRt = (await store.GetAsync("rt:1:phone"))!;
        var laptopRt = (await store.GetAsync("rt:1:laptop"))!;

        await svc.LogoutAsync(phoneRt, deviceId: "phone");
        await Assert.ThrowsAsync<UnauthorizedException>(() => svc.RefreshAsync(phoneRt, deviceId: "phone"));
        await svc.RefreshAsync(laptopRt, deviceId: "laptop");
    }

    [Fact]
    public async Task Legacy_Refresh_Index_Still_Resolves_Once()
    {
        var db = NewDb();
        var store = new InMemoryTokenStore();
        var svc = NewSvc(db, store);

        // 模拟升级前存量数据：反向索引只有 userId，设备键也是旧格式。
        const string legacyRt = "legacy-refresh-token";
        await store.SetAsync("rti:" + legacyRt, "1", TimeSpan.FromDays(7));
        await store.SetAsync("rt:1", legacyRt, TimeSpan.FromDays(7));

        await svc.RefreshAsync(legacyRt);
        Assert.Null(await store.GetAsync("rti:" + legacyRt));
        Assert.NotNull(await store.GetAsync("rt:1:default"));
    }

    [Fact]
    public async Task SoftDeleted_User_Cannot_Refresh()
    {
        var db = NewDb();
        var store = new InMemoryTokenStore();
        var svc = NewSvc(db, store);

        await svc.LoginAsync(new LoginReq { UserName = "partner_a", Password = "123456" }, "127.0.0.1");
        var rt = (await store.GetAsync("rt:1:default"))!;
        // 软删该用户（模拟注销）
        var user = db.Users.Single(u => u.UserName == "partner_a");
        user.IsDeleted = true;
        db.SaveChanges();

        // 软删后 refresh 应失效，返回 401 而非 500（P1-2）
        await Assert.ThrowsAsync<UnauthorizedException>(() => svc.RefreshAsync(rt));
    }
}
