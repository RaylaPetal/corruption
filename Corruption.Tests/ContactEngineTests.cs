using Corruption.Core;

namespace Corruption.Tests;

public class RhythmTests
{
    [Theory]
    [InlineData(10, 1)]
    [InlineData(20, 1)]
    [InlineData(40, 1.15)]
    [InlineData(60, 1.3)]
    [InlineData(120, 1.3)]
    public void Factor(double strokes, double expected)
        => Assert.Equal(expected, Rhythm.ArousalFactor(new ContactTick(true, "pussy", strokes, 0.5), new Balance()), 6);

    [Fact] public void NoContactIsOne() => Assert.Equal(1, Rhythm.ArousalFactor(default, new Balance()));
    [Fact] public void ACapOfOneTurnsItOff() => Assert.Equal(1, Rhythm.ArousalFactor(new ContactTick(true, "pussy", 90, 0.5), new Balance { RhythmArousalFactor = 1 }));

    [Fact]
    public void AnOlderFileUsesTheDefaults()
    {
        var path = Path.GetTempFileName();
        File.WriteAllText(path, """{ "TickXp": 6 }""");
        var balance = Balance.Load(path, out var warning);
        File.Delete(path);
        Assert.Null(warning);
        Assert.Equal((20, 60, 1.3), (balance.RhythmFrom, balance.RhythmFull, balance.RhythmArousalFactor));
    }

    [Fact]
    public void TheShippedFileMatches()
    {
        var root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "Corruption.slnx"))) root = Path.GetDirectoryName(root)!;
        var balance = Balance.Load(Path.Combine(root, "Corruption", "balance.json"), out var warning);
        Assert.Null(warning);
        Assert.Equal((20, 60, 1.3), (balance.RhythmFrom, balance.RhythmFull, balance.RhythmArousalFactor));
    }

    /// Arousal after one plain tick, with <paramref name="contactSeconds"/> of contact at the end of it.
    private static double OneTick(ContactState contact, int contactSeconds = 11, Action<EngineRig>? setup = null)
    {
        var r = new EngineRig(balance: new Balance().WithoutMoon());
        r.Save.Goals.Achievements.Add("first_taste");
        setup?.Invoke(r);
        r.Run(11 - contactSeconds);
        r.Contact = contact;
        r.Run(contactSeconds);
        return r.Save.Arousal;
    }

    [Fact] public void PlainTick() => Assert.Equal(1.5, OneTick(ContactState.None), 6);
    [Fact] public void FastTick() => Assert.Equal(1.95, OneTick(EngineRig.In(strokes: 60)), 6);
    [Fact] public void BriefContactDoesNothing() => Assert.Equal(1.5, OneTick(EngineRig.In(strokes: 60), contactSeconds: 3), 6);

    [Fact]
    public void AloneDoesNothing() => Assert.Equal(1.5, OneTick(EngineRig.In(strokes: 60), setup: r =>
    {
        r.BobVisible = false;
        r.Act = new ActEntry { ModDirectory = "m", Option = "o", EmoteMode = 50, Solo = true };
    }), 6);
}

public class ContactGoalTests
{
    private static long Stat(EngineRig r, GoalKind kind) => r.Save.Goals.Stats.GetValueOrDefault(kind.ToString());

    private static EngineRig Ran(params (ContactState Contact, int Seconds)[] parts)
    {
        var r = new EngineRig();
        foreach (var (contact, seconds) in parts)
        {
            r.Contact = contact;
            r.Run(seconds);
        }
        return r;
    }

    [Fact]
    public void AMouthTickCountsForBoth()
    {
        var r = Ran((EngineRig.In("mouth"), 8), (ContactState.None, 3));
        Assert.Equal((10, 10, 0, 0), (Stat(r, GoalKind.ContactSeconds), Stat(r, GoalKind.MouthSeconds), Stat(r, GoalKind.FastSeconds), Stat(r, GoalKind.DeepSeconds)));
    }

    [Fact]
    public void FastAndDeep()
    {
        var r = Ran((EngineRig.In(strokes: 60, depth: 0.8), 11));
        Assert.Equal((10, 0, 10, 10), (Stat(r, GoalKind.ContactSeconds), Stat(r, GoalKind.MouthSeconds), Stat(r, GoalKind.FastSeconds), Stat(r, GoalKind.DeepSeconds)));
    }

    [Fact] public void BriefContactDoesntCount() => Assert.Equal(0, Stat(Ran((EngineRig.In(), 3), (ContactState.None, 8)), GoalKind.ContactSeconds));

    [Fact]
    public void AVoidTickTakesItsContactWithIt()
    {
        var r = Ran((EngineRig.In(), 8));
        r.Distance = 9;
        r.Run(1);
        r.Distance = 1;
        r.Contact = ContactState.None;
        r.Run(11);
        Assert.Equal(0, Stat(r, GoalKind.ContactSeconds));
    }

    [Fact]
    public void FullServiceNeedsAllThreeInOneScene()
    {
        Assert.Equal(1, Ran((EngineRig.In("mouth"), 11), (EngineRig.In("pussy"), 10), (EngineRig.In("ass"), 10)).Save.FullService);
        Assert.Equal(0, Ran((EngineRig.In("mouth"), 11), (EngineRig.In("ass"), 20)).Save.FullService);

        var r = Ran((EngineRig.In("mouth"), 11), (EngineRig.In("pussy"), 10));
        r.Distance = 9;
        r.Run(60);
        r.Distance = 1;
        r.Contact = EngineRig.In("ass");
        r.Run(11);
        Assert.Equal(0, r.Save.FullService);
    }

    private static readonly string[] Ids = ["d_contact10", "d_mouth5", "w_contact60", "w_fast20"];

    [Fact]
    public void GoalsNeedContactBefore()
    {
        var save = new CharacterSave { Setup = new ProfileSetup() };
        Assert.All(Ids, id => Assert.False(GoalCatalog.Find(id)!.Eligible!(save)));
        save.Goals.Stats[nameof(GoalKind.ContactSeconds)] = 10;
        Assert.All(Ids, id => Assert.True(GoalCatalog.Find(id)!.Eligible!(save)));
    }

    [Fact]
    public void ADailyGoalCompletes()
    {
        var r = new EngineRig { Contact = EngineRig.In("mouth") };
        r.Save.Goals.Daily.Add(new GoalState { Id = "d_mouth5" });
        r.Run(301);
        Assert.True(r.Save.Goals.Daily[0].Done);
        Assert.Contains(r.Host.Celebrated, c => c.Kind == RewardKind.Daily && c.Xp == 75);
    }

    [Theory]
    [InlineData("mouthful", GoalKind.MouthSeconds, 1800)]
    [InlineData("balls_deep", GoalKind.DeepSeconds, 1800)]
    [InlineData("jackhammer", GoalKind.FastSeconds, 3600)]
    [InlineData("inseparable", GoalKind.ContactSeconds, 36000)]
    public void Achievements(string id, GoalKind kind, long target)
    {
        var def = GoalCatalog.FindAchievement(id)!;
        var save = new CharacterSave();
        save.Goals.Stats[kind.ToString()] = target;
        Assert.Equal((target, target), (def.Target, def.Progress(save)));
    }

    [Fact] public void FullServiceIsHidden() => Assert.True(GoalCatalog.FindAchievement("full_service")!.Hidden);

    [Fact]
    public void AnUnknownGoalInASaveIsHarmless()
    {
        var r = new EngineRig { Contact = EngineRig.In() };
        r.Save.Goals.Daily.Add(new GoalState { Id = "d_from_the_future", Progress = 5 });
        r.Run(30);
        Assert.Equal(5, r.Save.Goals.Daily[0].Progress);
    }
}
