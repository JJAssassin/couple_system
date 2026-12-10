using CoupleLoveSystem.Application.Services;
using CoupleLoveSystem.Domain.Entities;
using CoupleLoveSystem.Infrastructure.Persistence;
using CoupleLoveSystem.Tests.Infrastructure;
using Xunit;

namespace CoupleLoveSystem.Tests;

/// <summary>阶段三 4.3：反设计原则验证 —— 只有趋势字段，没有分数/排名/比较。</summary>
public class RelationshipHealthServiceTests : IDisposable
{
    private readonly CoupleDbContext _db;
    private readonly RelationshipHealthService _svc;

    public RelationshipHealthServiceTests()
    {
        CoupleContext.Current = "cid-A";
        _db = TestDb.CreateInMemoryContext();
        _svc = new RelationshipHealthService(_db);
        _db.Diaries.Add(new CoupleDiary
        {
            Title = "今天", Content = "很开心", MoodScore = 8,
            CreateUserId = 1, CreateTime = DateTime.UtcNow, CoupleId = "cid-A"
        });
        _db.BoardMessages.Add(new CoupleBoardMessage
        {
            Content = "留言", CreateUserId = 2, CreateTime = DateTime.UtcNow, CoupleId = "cid-A"
        });
        _db.SaveChanges();
    }

    public void Dispose()
    {
        CoupleContext.Current = null;
        _db.Dispose();
    }

    [Fact]
    public async Task GetAsync_返回月度趋势且无分数字段()
    {
        var dto = await _svc.GetAsync(3);
        Assert.Equal(3, dto.Months.Count);
        Assert.True(dto.TotalInteractions >= 2);
        Assert.Equal(1, dto.TwoWayMonths);
        Assert.Contains("互动记录", dto.TrendText);
        var json = System.Text.Json.JsonSerializer.Serialize(dto).ToLowerInvariant();
        Assert.DoesNotContain("\"score\"", json);
        Assert.DoesNotContain("\"rank\"", json);
    }

    [Fact]
    public async Task WeeklyAsync_空数据给出温和文案而非空白()
    {
        var empty = TestDb.CreateInMemoryContext();
        try
        {
            var report = await new RelationshipHealthService(empty).WeeklyAsync();
            Assert.Contains("还没有留下互动记录", report.Summary);
        }
        finally { empty.Dispose(); }
    }
}
