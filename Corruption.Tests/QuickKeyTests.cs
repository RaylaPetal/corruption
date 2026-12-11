using Corruption.Core;

namespace Corruption.Tests;

public class QuickKeyTests
{
    private const int End = 35, F8 = 119;
    private static readonly KeyCombo Safeword = new() { Key = End, Ctrl = true, Shift = true };

    private static KeysDown Down(int key, bool ctrl = false, bool shift = false, bool alt = false) => new(ctrl, shift, alt, k => k == key);

    private static Dictionary<QuickAction, KeyCombo> Climax(KeyCombo combo) => new() { [QuickAction.Climax] = combo };

    [Fact]
    public void ModifiersHaveToMatch()
    {
        var keys = Climax(new KeyCombo { Key = F8, Ctrl = true });
        Assert.Empty(new KeyWatcher().Update(Down(F8), Safeword, keys, false).Actions);
        Assert.Empty(new KeyWatcher().Update(Down(F8, ctrl: true, shift: true), Safeword, keys, false).Actions);
        Assert.Equal([QuickAction.Climax], new KeyWatcher().Update(Down(F8, ctrl: true), Safeword, keys, false).Actions);
    }

    [Fact]
    public void HoldingActsOnce()
    {
        var watcher = new KeyWatcher();
        var keys = Climax(new KeyCombo { Key = F8 });
        Assert.Single(watcher.Update(Down(F8), Safeword, keys, false).Actions);
        for (var i = 0; i < 100; i++) Assert.Empty(watcher.Update(Down(F8), Safeword, keys, false).Actions);
        Assert.Empty(watcher.Update(Down(0), Safeword, keys, false).Actions);
        Assert.Single(watcher.Update(Down(F8), Safeword, keys, false).Actions);
    }

    [Fact]
    public void TypingDoesNothingEvenIfHeldPastIt()
    {
        var watcher = new KeyWatcher();
        var keys = Climax(new KeyCombo { Key = F8 });
        Assert.Empty(watcher.Update(Down(F8), Safeword, keys, true).Actions);
        Assert.Empty(watcher.Update(Down(F8), Safeword, keys, false).Actions);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheSafewordWorksWhileTypingAndWithExtraModifiers(bool alt)
    {
        var watcher = new KeyWatcher();
        Assert.False(watcher.Update(Down(End, ctrl: true), Safeword, Climax(new()), true).Safeword);
        Assert.True(watcher.Update(Down(End, true, true, alt), Safeword, Climax(new()), true).Safeword);
        Assert.False(watcher.Update(Down(End, true, true, alt), Safeword, Climax(new()), true).Safeword);
    }

    [Fact]
    public void NoKeyNeverPresses()
    {
        var all = new KeysDown(true, true, true, _ => true);
        var (safeword, actions) = new KeyWatcher().Update(all, new KeyCombo(), Climax(new KeyCombo { Ctrl = true }), false);
        Assert.False(safeword);
        Assert.Empty(actions);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheSafewordsKeyIsRefused(bool alt)
    {
        var old = new KeyCombo { Key = F8 };
        var keys = Climax(old);
        Assert.NotNull(QuickKeys.Set(keys, Safeword, QuickAction.Climax, new KeyCombo { Key = End, Ctrl = true, Shift = true, Alt = alt }));
        Assert.Equal(old, keys[QuickAction.Climax]);
        Assert.Null(QuickKeys.Set(keys, Safeword, QuickAction.Climax, new KeyCombo { Key = End }));
        Assert.Equal(End, keys[QuickAction.Climax].Key);
    }

    [Fact]
    public void ANewSafewordTakesTheKey()
    {
        var keys = Climax(new KeyCombo { Key = F8 });
        keys[QuickAction.Hud] = new KeyCombo { Key = End };
        Assert.Equal([QuickAction.Climax], QuickKeys.MakeRoom(keys, new KeyCombo { Key = F8 }));
        Assert.Equal([QuickAction.Hud], keys.Keys);
    }

    [Theory]
    [InlineData(SceneState.Earning, "♥ 62 Earning")]
    [InlineData(SceneState.Waiting, "♥ 62 Waiting")]
    [InlineData(SceneState.Paused, "♥ 62 Paused")]
    [InlineData(SceneState.Idle, "♥ 62")]
    public void TheInfoBarShowsArousalAndState(SceneState state, string text) => Assert.Equal(text, InfoBarText.Of(62.9, state));
}
