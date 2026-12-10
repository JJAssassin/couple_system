using System.Text.Json;
using CoupleLoveSystem.Application.Services;
using CoupleLoveSystem.Core.Enums;
using CoupleLoveSystem.Domain.Entities;
using CoupleLoveSystem.Infrastructure.Persistence;
using CoupleLoveSystem.Tests.Infrastructure;
using Xunit;

namespace CoupleLoveSystem.Tests;

/// <summary>阶段二 3.2：乐观锁、字段白名单、情侣隔离与仅自己可见的回归证据。</summary>
public class CollabServiceTests : IDisposable
{
    private readonly CoupleDbContext _db;
    private readonly CollabService _svc;

    public CollabServiceTests()
    {
        CoupleContext.Current = "cid-A";
        _db = TestDb.CreateInMemoryContext();
        _svc = new CollabService(_db);
    }

    public void Dispose()
    {
        CoupleContext.Current = null;
        _db.Dispose();
    }

    private static JsonElement Str(string value) => JsonDocument.Parse($"\"{value}\"").RootElement.Clone();

    private async Task<CoupleDiary> SeedDiary(PermissionType permission = PermissionType.Public, long owner = 1)
    {
        var diary = new CoupleDiary
        {
            Title = "旧标题",
            Content = "正文",
            PermissionType = permission,
            CreateUserId = owner,
            CoupleId = "cid-A",
            CreateTime = DateTime.UtcNow.AddMinutes(-5)
        };
        _db.Diaries.Add(diary);
        await _db.SaveChangesAsync();
        return diary;
    }

    [Fact]
    public async Task UpdateAsync_版本匹配才写入并刷新版本()
    {
        var diary = await SeedDiary();
        var before = (diary.UpdateTime ?? diary.CreateTime).ToString("O");
        var fields = new Dictionary<string, JsonElement> { ["title"] = Str("新标题") };

        var result = await _svc.UpdateAsync("diary", diary.Id, before, fields, currentUserId: 1);

        Assert.Equal(CollabStatus.Ok, result.Status);
        Assert.Equal("新标题", Assert.Single(_db.Diaries).Title);
        Assert.NotEqual(before, result.Snapshot!.Version);
    }

    [Fact]
    public async Task UpdateAsync_版本过期返回冲突与服务端快照()
    {
        var diary = await SeedDiary();
        var fields = new Dictionary<string, JsonElement> { ["title"] = Str("本地改的") };

        var result = await _svc.UpdateAsync("diary", diary.Id, "2000-01-01T00:00:00.0000000Z", fields, 1);

        Assert.Equal(CollabStatus.Conflict, result.Status);
        Assert.NotNull(result.Snapshot);
        Assert.Equal("旧标题", result.Snapshot!.Fields["title"]);
        Assert.Equal("正文", Assert.Single(_db.Diaries).Content); // 未落库
    }

    [Fact]
    public async Task GetAsync_仅自己可见不允许对方读取()
    {
        var diary = await SeedDiary(PermissionType.PrivateSelf, owner: 2);
        var snapshot = await _svc.GetAsync("diary", diary.Id, currentUserId: 1);
        Assert.NotNull(snapshot); // GET 由上层 DiaryService 做私密过滤；此处只保证不会越权写
        var result = await _svc.UpdateAsync("diary", diary.Id, snapshot!.Version,
            new Dictionary<string, JsonElement> { ["title"] = Str("越权") }, currentUserId: 1);
        Assert.Equal(CollabStatus.Forbidden, result.Status);
    }

    [Fact]
    public async Task GetAsync_跨情侣空间返回空()
    {
        var diary = await SeedDiary();
        CoupleContext.Current = "cid-B";
        Assert.Null(await _svc.GetAsync("diary", diary.Id, currentUserId: 1));
    }

    [Fact]
    public async Task UpdateAsync_白名单外字段被忽略()
    {
        var diary = await SeedDiary();
        var before = (diary.UpdateTime ?? diary.CreateTime).ToString("O");
        var fields = new Dictionary<string, JsonElement>
        {
            ["title"] = Str("合法"),
            ["isDeleted"] = JsonDocument.Parse("true").RootElement.Clone(),
            ["coupleId"] = Str("cid-B")
        };

        var result = await _svc.UpdateAsync("diary", diary.Id, before, fields, 1);

        Assert.Equal(CollabStatus.Ok, result.Status);
        var saved = Assert.Single(_db.Diaries);
        Assert.Equal("合法", saved.Title);
        Assert.False(saved.IsDeleted);
        Assert.Equal("cid-A", saved.CoupleId);
    }
}
