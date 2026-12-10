using CoupleLoveSystem.Application.Services;
using CoupleLoveSystem.Core.Enums;
using CoupleLoveSystem.Domain.Entities;
using CoupleLoveSystem.Infrastructure.Persistence;
using CoupleLoveSystem.Tests.Infrastructure;
using Xunit;

namespace CoupleLoveSystem.Tests;

/// <summary>阶段三 4.4：向量检索必须显式继承 CoupleId 与仅自己可见权限。</summary>
public class SemanticSearchServiceTests
{
    [Fact]
    public async Task SearchAsync_能按自然语言找到已有日记()
    {
        var cid = "cid-search-" + Guid.NewGuid().ToString("N");
        CoupleContext.Current = cid;
        using var db = TestDb.CreateInMemoryContext();
        db.Diaries.Add(new CoupleDiary
        {
            Title = "第一次看海", Content = "<p>那天我们一起第一次看海，风很大</p>",
            PermissionType = PermissionType.Public, CreateUserId = 1, CoupleId = cid
        });
        await db.SaveChangesAsync();

        var svc = new SemanticSearchService(db);
        var hits = await svc.SearchAsync("我们第一次看海是什么时候", 1, cid);
        Assert.NotEmpty(hits);
        Assert.Contains(hits, h => h.Module == "diary" && h.Title == "第一次看海");
    }

    [Fact]
    public async Task SearchAsync_私密日记不会泄露给对方()
    {
        var cid = "cid-private-" + Guid.NewGuid().ToString("N");
        CoupleContext.Current = cid;
        using var db = TestDb.CreateInMemoryContext();
        db.Diaries.Add(new CoupleDiary
        {
            Title = "只有我知道的秘密", Content = "隐秘内容", PermissionType = PermissionType.PrivateSelf,
            CreateUserId = 2, CoupleId = cid
        });
        await db.SaveChangesAsync();

        var hits = await new SemanticSearchService(db).SearchAsync("秘密", currentUserId: 1, cid);
        Assert.DoesNotContain(hits, h => h.Title == "只有我知道的秘密");
    }

    [Fact]
    public async Task SearchAsync_跨情侣空间不可见()
    {
        var cidA = "cid-a-" + Guid.NewGuid().ToString("N");
        var cidB = "cid-b-" + Guid.NewGuid().ToString("N");
        CoupleContext.Current = cidA;
        using var db = TestDb.CreateInMemoryContext();
        db.Diaries.Add(new CoupleDiary
        {
            Title = "A情侣的日记", Content = "看海", PermissionType = PermissionType.Public,
            CreateUserId = 1, CoupleId = cidA
        });
        await db.SaveChangesAsync();

        var hits = await new SemanticSearchService(db).SearchAsync("看海", 1, cidB);
        Assert.Empty(hits);
    }
}
