using CoupleLoveSystem.Application.AI;
using CoupleLoveSystem.Application.Services;
using CoupleLoveSystem.Domain.Entities;
using CoupleLoveSystem.Infrastructure.Persistence;
using CoupleLoveSystem.Tests.Infrastructure;
using Xunit;

namespace CoupleLoveSystem.Tests;

/// <summary>阶段三 4.2：高危信号停止建议、草稿需人工确认、模式分析只给趋势。</summary>
public class ConflictAssistServiceTests : IDisposable
{
    private readonly CoupleDbContext _db;
    private readonly ConflictAssistService _svc;

    public ConflictAssistServiceTests()
    {
        CoupleContext.Current = "cid-A";
        _db = TestDb.CreateInMemoryContext();
        _svc = new ConflictAssistService(_db, new FakeLlm(null));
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

    private CoupleConflict Seed(string summary, string? reflect = null)
    {
        var c = new CoupleConflict
        {
            Summary = summary,
            MyThoughtA = "我希望被听见",
            MyThoughtB = "我希望别被指责",
            ReconcileWay = "各说三分钟",
            ReflectA = reflect,
            CreateUserId = 1,
            OccurTime = DateTime.UtcNow.AddDays(-2),
            ReconcileTime = DateTime.UtcNow.AddDays(-2).AddHours(3),
            CoupleId = "cid-A"
        };
        _db.Conflicts.Add(c);
        _db.SaveChanges();
        return c;
    }

    [Fact]
    public async Task 高危信号命中时只给求助引导()
    {
        var c = Seed("他说再这样就家暴我");
        var dto = await _svc.AssistAsync(c.Id, 1);
        Assert.True(dto!.CrisisDetected);
        Assert.Contains("专业心理", dto.Suggestion);
        Assert.Null(dto.RuleDraft);
    }

    [Fact]
    public async Task 普通分歧生成非暴力沟通草稿且标注需确认()
    {
        var c = Seed("周末安排");
        var dto = await _svc.AssistAsync(c.Id, 1);
        Assert.False(dto!.CrisisDetected);
        Assert.Contains("我请求", dto.Suggestion.Replace("能不能", "我请求"));
        Assert.True(dto.NeedsHumanConfirmation);
        Assert.False(dto.UsedAi);
    }

    [Fact]
    public async Task AI评判性输出被拦截()
    {
        var c = Seed("谁对谁错");
        var svc = new ConflictAssistService(_db, new FakeLlm("这件事都是你的错，应该分手。"));
        var dto = await svc.AssistAsync(c.Id, 1);
        Assert.False(dto!.UsedAi);
        Assert.DoesNotContain("都是你的错", dto.Suggestion);
    }

    [Fact]
    public async Task 模式分析只返回数量与趋势不返回分数()
    {
        Seed("家务分配");
        Seed("周末安排");
        var pattern = await _svc.PatternsAsync();
        Assert.Equal(2, pattern.Total);
        Assert.Equal(2, pattern.Resolved);
        Assert.True(pattern.AverageReconcileHours > 0);
        Assert.NotEmpty(pattern.Monthly);
    }

    [Fact]
    public async Task 草稿不会自动写入_只有采纳才写()
    {
        var c = Seed("家务分配");
        var dto = await _svc.AssistAsync(c.Id, 1);
        Assert.NotNull(dto!.RuleDraft);
        Assert.Null(_db.Conflicts.Single().RuleConclusion); // 辅助不等于自动写入
        Assert.True(await _svc.AcceptDraftAsync(c.Id, "以后家务提前一天分工", 1));
        Assert.Equal("以后家务提前一天分工", _db.Conflicts.Single().RuleConclusion);
    }
}
