using CoupleLoveSystem.Application.Realtime;
using Xunit;

namespace CoupleLoveSystem.Tests;

/// <summary>阶段二 3.1：瞬时状态必须按情侣隔离，且状态切换不能冲掉正在输入 / 正在查看。</summary>
public class PresenceRegistryTests
{
    [Fact]
    public void Snapshot_按情侣隔离_不跨组泄露()
    {
        var registry = new PresenceRegistry();
        registry.Touch(1, "cid-A");
        registry.Touch(2, "cid-B");

        var a = Assert.Single(registry.Snapshot("cid-A"));
        Assert.Equal(1, a.UserId);
        Assert.Equal(PresenceState.Online, a.State);
        Assert.Empty(registry.Snapshot("cid-C"));
    }

    [Fact]
    public void SetState_And_Typing_And_Viewing_可共存且状态可切换()
    {
        var registry = new PresenceRegistry();
        registry.SetTyping(1, "cid-A", "diary");
        registry.SetViewing(1, "cid-A", "Diary/Index");
        registry.SetState(1, "cid-A", PresenceState.Busy);

        var p = Assert.Single(registry.Snapshot("cid-A"));
        Assert.Equal(PresenceState.Busy, p.State);
        Assert.Equal("diary", p.TypingIn);
        Assert.Equal("Diary/Index", p.Viewing);
        Assert.True(p.LastActiveAt > DateTime.UtcNow.AddMinutes(-1));
    }

    [Fact]
    public void SetTyping_Null_清除输入提示_且超长上下文被截断()
    {
        var registry = new PresenceRegistry();
        registry.SetTyping(1, "cid-A", new string('x', 100));
        Assert.Equal(40, Assert.Single(registry.Snapshot("cid-A")).TypingIn!.Length);

        registry.SetTyping(1, "cid-A", null);
        Assert.Null(Assert.Single(registry.Snapshot("cid-A")).TypingIn);
    }

    [Fact]
    public void Remove_只移除指定用户_不影响伴侣()
    {
        var registry = new PresenceRegistry();
        registry.Touch(1, "cid-A");
        registry.Touch(2, "cid-A");
        registry.Remove("cid-A", 1);

        var p = Assert.Single(registry.Snapshot("cid-A"));
        Assert.Equal(2, p.UserId);
    }
}
