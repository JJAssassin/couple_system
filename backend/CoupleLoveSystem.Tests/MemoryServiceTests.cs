using CoupleLoveSystem.Application.AI;
using CoupleLoveSystem.Application.Services;
using CoupleLoveSystem.Domain.Entities;
using CoupleLoveSystem.Infrastructure.Persistence;
using CoupleLoveSystem.Tests.Infrastructure;
using Xunit;

namespace CoupleLoveSystem.Tests;

/// <summary>阶段三 4.1：回忆必须来源于真实记录；LLM 幻觉与红线内容一律降级。</summary>
public class MemoryServiceTests : IDisposable
{
    private readonly CoupleDbContext _db;

    public MemoryServiceTests()
    {
        CoupleContext.Current = "cid-A";
        _db = TestDb.CreateInMemoryContext();
        _db.Diaries.Add(new CoupleDiary
        {
            Title = "第一次看海", Content = "风很大", CreateUserId = 1,
            DiaryDate = new DateTime(DateTime.UtcNow.Year - 1, DateTime.UtcNow.Month, DateTime.UtcNow.Day),
            CoupleId = "cid-A"
        });
        _db.SaveChanges();
    }

    public void Dispose()
    {
        CoupleContext.Current = null;
        _db.Dispose();
    }

    private sealed class FakeLlm : ILLMProvider
    {
        private readonly string? _reply;
        public FakeLlm(string? reply) => _reply = reply;
        public bool Enabled => true;
        public Task<string?> CompleteAsync(string systemPrompt, string userPrompt, CancellationToken ct = default)
            => Task.FromResult(_reply);
    }

    [Fact]
    public async Task 无记录无AI时返回确定性提示而非空白()
    {
        var emptyDb = TestDb.CreateInMemoryContext();
        try
        {
            var svc = new MemoryService(emptyDb, new FakeLlm(null));
            var story = await svc.OnThisDayAsync(DateTime.UtcNow);
            Assert.False(story.UsedAi);
            Assert.Contains("还没有留下记录", story.Narrative);
        }
        finally { emptyDb.Dispose(); }
    }

    [Fact]
    public async Task LLM编造内容被事实校验拦截()
    {
        var svc = new MemoryService(_db, new FakeLlm("你们去年在火星一起看了三场流星雨，还领养了一只霸王龙。"));
        var story = await svc.OnThisDayAsync(DateTime.UtcNow);
        Assert.False(story.UsedAi);
        Assert.Contains("第一次看海", story.Sources);
    }

    [Fact]
    public async Task LLM输出红线内容被拦截()
    {
        var svc = new MemoryService(_db, new FakeLlm("你们谁对谁错其实很明显，应该分手。第一次看海。"));
        var story = await svc.OnThisDayAsync(DateTime.UtcNow);
        Assert.False(story.UsedAi);
    }

    [Fact]
    public async Task 基于事实且安全的内容可以使用()
    {
        var svc = new MemoryService(_db, new FakeLlm("那年的今天，你们一起记住了第一次看海，风很大，也很温柔。"));
        var story = await svc.OnThisDayAsync(DateTime.UtcNow);
        Assert.True(story.UsedAi);
        Assert.Contains("第一次看海", story.Narrative);
    }

    [Fact]
    public void AiContentSafety_空白视为不安全()
        => Assert.False(AiContentSafety.IsSafe("   "));
}
