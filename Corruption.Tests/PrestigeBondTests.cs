using Corruption.Core;

namespace Corruption.Tests;

public class PrestigeTests
{
    private static readonly DateTime T0 = EngineRig.T0;
    private readonly Balance b = new();

    private static CharacterSave Capped() => new()
    {
        Setup = new ProfileSetup(), Level = 100, Arousal = 55, StreakDays = 6,
        Goals = { Achievements = { "habit" } },
    };

    [Fact]
    public void RefusedBelowTheCap()
    {
        var r = new EngineRig();
        r.Save.Level = 80;
        var refusal = r.Engine.Prestige(r.Now);
        Assert.Contains("level 100", refusal);
        Assert.Equal(80, r.Save.Level);
        Assert.Equal(0, r.Save.Prestige);
    }

    [Fact]
    public void ResetsLevelXpAndArousalAndKeepsTheRest()
    {
        var save = Capped();
        save.SeenPartners.Add("x@y");
        save.BondWith = "x@y";
        save.BondFormed = true;
        Assert.True(PrestigeRules.Apply(save, T0, b));
        Assert.Equal((1, 0.0, 0.0, 1), (save.Level, save.Xp, save.Arousal, save.Prestige));
        Assert.Equal(6, save.StreakDays);
        Assert.Contains("habit", save.Goals.Achievements);
        Assert.Single(save.SeenPartners);
        Assert.NotNull(save.Setup);
        Assert.True(save.BondFormed);
    }

    [Fact]
    public void EngineTellsThePlayer()
    {
        var r = new EngineRig();
        r.Save.Level = 100;
        Assert.Null(r.Engine.Prestige(r.Now));
        Assert.Equal(1, r.Save.Level);
        Assert.Contains(r.Host.Notes, n => n.Contains("prestiged"));
    }

    [Theory]
    [InlineData(0, 1.0)]
    [InlineData(3, 1.15)]
    [InlineData(10, 1.5)]
    [InlineData(12, 1.5)]
    public void Factor(int stars, double expected) => Assert.Equal(expected, PrestigeRules.Factor(stars, b), 6);

    [Theory]
    [InlineData(0, "")]
    [InlineData(3, "★3")]
    [InlineData(10, "★10")]
    [InlineData(12, "★ Eternal 2")]
    public void Label(int stars, string expected) => Assert.Equal(expected, PrestigeRules.Label(stars));

    [Fact]
    public void FadingKeepsStars()
    {
        var save = new CharacterSave
        {
            Setup = new ProfileSetup { Decay = DecayMode.Harsh }, Level = 30, Prestige = 4,
            LastVerifiedUtc = T0, FadedThroughUtc = T0,
        };
        Progression.ApplyFading(save, T0.AddDays(30), b);
        Assert.Equal(4, save.Prestige);
    }

    [Fact]
    public void ReachingTheCapSaysPrestigeIsAvailable()
    {
        var r = new EngineRig();
        r.Save.Level = 99;
        r.Save.Xp = Progression.XpToNext(99, r.Balance) - 1;
        r.Run(11);
        Assert.Equal(100, r.Save.Level);
        Assert.Single(r.Host.Notes, n => n.Contains("prestige"));
        r.Run(20);
        Assert.Single(r.Host.Notes, n => n.Contains("prestige"));
    }
}

public class BonusFactorTests
{
    private readonly Balance b = new();

    private static EngineRig Plain()
    {
        var r = new EngineRig();
        r.Save.Goals.Achievements.Add("first_taste");
        r.Save.SeenActs.Add(r.Act.Key);
        r.Save.SeenPartners.Add(r.Bob.Key);
        return r;
    }

    [Fact]
    public void BondedPartnerPays125()
    {
        var r = Plain();
        r.Save.BondWith = r.Bob.Key;
        r.Save.BondFormed = true;
        r.BobExtra = new ExtraTag(0, BondHashes.Of(r.SelfKey!));
        r.Run(11);
        Assert.Equal(1.25, r.Engine.Status.Factors.Bonded, 6);
        Assert.Equal(7.5, r.Save.Xp, 6);
    }

    [Fact]
    public void SomeoneElseIsNotBonded()
    {
        var r = Plain();
        r.Save.BondWith = "Carol C@W";
        r.Save.BondFormed = true;
        r.BobExtra = new ExtraTag(0, BondHashes.Of(r.SelfKey!));
        r.Run(11);
        Assert.Equal(1.0, r.Engine.Status.Factors.Bonded, 6);
    }

    [Theory]
    [InlineData(0, 1.0)]
    [InlineData(5, 1.15)]
    [InlineData(10, 1.3)]
    [InlineData(40, 1.3)]
    public void Marked(int layers, double expected) => Assert.Equal(expected, Progression.MarkedFactor(layers, b), 6);

    [Fact]
    public void EngineUsesTheLayerCount()
    {
        var r = Plain();
        r.LayersWorn = 5;
        r.Run(11);
        Assert.Equal(1.15, r.Engine.Status.Factors.Marked, 6);
        r.LayersWorn = 0;
        r.Run(10);
        Assert.Equal(1.0, r.Engine.Status.Factors.Marked, 6);
    }

    [Fact]
    public void AllFactorsMultiply()
    {
        var f = Progression.Factors(1, null, 0, 1, 1, b, bondLevel: 1, layersWorn: 5, stars: 3);
        Assert.Equal(1.25 * 1.15 * 1.15, f.Total, 6);
    }
}

public class ExtraTagTests
{
    [Theory]
    [InlineData(0, null)]
    [InlineData(12, "a1b2c3d4")]
    public void RoundTrips(int stars, string? hash)
    {
        var tag = new ExtraTag(stars, hash);
        Assert.Equal(tag, ExtraTag.Parse(tag.Format()));
    }

    [Fact] public void Format() => Assert.Equal("E1|3|-", new ExtraTag(3, null).Format());

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("E1|3")]
    [InlineData("E2|3|-")]
    [InlineData("E1|-1|-")]
    [InlineData("E1|3|ABCDEF12")]
    [InlineData("E1|3|abc")]
    [InlineData("E1|3|-|x")]
    [InlineData("C1|-|1|0|0|0")]
    public void Malformed(string? text) => Assert.Null(ExtraTag.Parse(text));

    [Fact]
    public void FirstTagUnchanged()
    {
        var r = new EngineRig { Playing = false };
        r.Save.Prestige = 3;
        r.Run(1);
        Assert.Equal("C1|-|1|0|0|0", r.Host.Tags[^1]);
        Assert.Equal("E1|3|-", r.Host.ExtraTags[^1]);
    }

    [Fact]
    public void WrittenOnlyOnChange()
    {
        var r = new EngineRig { Playing = false };
        r.Run(30);
        Assert.Single(r.Host.ExtraTags);
        r.Save.Prestige = 1;
        r.Run(1);
        Assert.Equal(2, r.Host.ExtraTags.Count);
    }

    [Fact]
    public void BothRemovedWhenHidden()
    {
        var r = new EngineRig { Playing = false };
        r.Run(1);
        r.Engine.SetHidden(true);
        r.Run(1);
        Assert.Null(r.Host.Tags[^1]);
        Assert.Null(r.Host.ExtraTags[^1]);
    }

    [Fact]
    public void NeitherBeforeSetup()
    {
        var r = new EngineRig { Playing = false };
        r.Save.Setup = null;
        r.Run(5);
        Assert.Empty(r.Host.Tags);
        Assert.Empty(r.Host.ExtraTags);
    }

    [Fact]
    public void StarsReachThePlate()
    {
        var r = new EngineRig { BobExtra = new ExtraTag(3, null) };
        r.Run(1);
        Assert.Equal(3, r.Engine.PlateOf(r.Bob)!.Value.Prestige);
    }

    [Fact]
    public void HashIsShortStableAndCaseBlind()
    {
        var hash = BondHashes.Of("Bob B@W");
        Assert.True(BondHashes.IsHash(hash));
        Assert.Equal(hash, BondHashes.Of("bob b@w"));
        Assert.NotEqual(hash, BondHashes.Of("Carol C@W"));
    }
}

public class BondTests
{
    private const string Me = "Alice A@W";
    private static readonly PeerRecord Bob = new() { Name = "Bob B", World = "W" };
    private static readonly PeerRecord Carol = new() { Name = "Carol C", World = "W" };
    private static readonly PeerRecord Dan = new() { Name = "Dan D", World = "W" };
    private static readonly PeerRecord Eve = new() { Name = "Eve E", World = "W" };

    /// A client from before several bonds: only the extra tag's one hash.
    private static (PeerRecord, ExtraTag?, BondsTag?) Naming(PeerRecord who, string? target)
        => (who, new ExtraTag(0, target is null ? null : BondHashes.Of(target)), null);

    /// A client with several bonds: the extra tag names the first, the bonds tag all of them.
    private static (PeerRecord, ExtraTag?, BondsTag?) NamingAll(PeerRecord who, params string[] targets)
        => (who, new ExtraTag(0, targets.Length == 0 ? null : BondHashes.Of(targets[0])), new BondsTag(targets.Select(BondHashes.Of).ToList()));

    private static (CharacterSave, BondBook) Book()
    {
        var save = new CharacterSave { Level = 40 };
        return (save, new BondBook(save));
    }

    private static void Bond(BondBook book, PeerRecord who)
    {
        book.Request(who.Key);
        book.Observe(Me, [NamingAll(who, Me)]);
    }

    [Fact]
    public void RequestingNamesThem()
    {
        var (_, book) = Book();
        Assert.Null(book.Request(Bob.Key));
        Assert.True(book.IsRequesting(Bob.Key));
        Assert.Equal(BondHashes.Of(Bob.Key), book.OwnTagHash);
        Assert.Equal([BondHashes.Of(Bob.Key)], book.OwnBondsTag.Hashes);
    }

    [Fact]
    public void FormsWhenTheyNameMe()
    {
        var (_, book) = Book();
        book.Request(Bob.Key);
        var news = book.Observe(Me, [Naming(Bob, Me)]);
        Assert.True(book.IsBondedWith(Bob.Key));
        Assert.Contains("bonded", Assert.Single(news));
        Assert.True(book.PaysWith(Bob.Key));
    }

    [Fact]
    public void TheirRequestShowsAsWantsToBond()
    {
        var (save, book) = Book();
        Assert.Empty(book.Observe(Me, [Naming(Bob, Me)]));
        Assert.Contains(Bob.Key, book.WantsToBond);
        Assert.Empty(save.Bonds);
    }

    [Fact]
    public void EndsWhenTheyNameNobody()
    {
        var (save, book) = Book();
        Bond(book, Bob);
        Assert.Contains("ended", Assert.Single(book.Observe(Me, [Naming(Bob, null)])));
        Assert.Empty(save.Bonds);
    }

    [Fact]
    public void EndsWhenTheyNameSomeoneElse()
    {
        var (save, book) = Book();
        Bond(book, Bob);
        book.Observe(Me, [Naming(Bob, Carol.Key)]);
        Assert.Empty(save.Bonds);
    }

    [Fact]
    public void WaitingRequestSurvivesThemNamingSomeoneElse()
    {
        var (_, book) = Book();
        book.Request(Bob.Key);
        Assert.Empty(book.Observe(Me, [Naming(Bob, Carol.Key)]));
        Assert.True(book.IsRequesting(Bob.Key));
    }

    [Fact]
    public void OldClientsWithoutExtraTagChangeNothing()
    {
        var (_, book) = Book();
        Bond(book, Bob);
        book.Observe(Me, [(Bob, null, null)]);
        Assert.True(book.IsBondedWith(Bob.Key));
        Assert.False(book.PaysWith(Bob.Key));
    }

    [Fact]
    public void UpToFiveBondsAndRequests()
    {
        var (save, book) = Book();
        var fay = new PeerRecord { Name = "Fay F", World = "W" };
        var gus = new PeerRecord { Name = "Gus G", World = "W" };
        Bond(book, Bob);
        Bond(book, Carol);
        Assert.Null(book.Request(Dan.Key));
        Assert.Null(book.Request(Eve.Key));
        Assert.False(book.IsFull);
        Assert.Null(book.Request(fay.Key));
        Assert.True(book.IsFull);
        Assert.Contains("up to 5", book.Request(gus.Key));
        Assert.Equal([Bob.Key, Carol.Key, Dan.Key, Eve.Key, fay.Key], save.Bonds.Select(b => b.Key));
        book.Unbond(Dan.Key);
        Assert.Null(book.Request(gus.Key));
    }

    [Fact]
    public void ASecondBondKeepsTheFirst()
    {
        var (_, book) = Book();
        Bond(book, Bob);
        Bond(book, Carol);
        Assert.Empty(book.Observe(Me, [NamingAll(Bob, Me, "Zed Z@W"), NamingAll(Carol, "Zed Z@W", Me)]));
        Assert.True(book.PaysWith(Bob.Key));
        Assert.True(book.PaysWith(Carol.Key));
    }

    [Fact]
    public void EachBondLevelsOnItsOwn()
    {
        var (_, book) = Book();
        Bond(book, Bob);
        Bond(book, Carol);
        book.Observe(Me, [NamingAll(Bob, Me), NamingAll(Carol, Me)]);
        Assert.Equal((1, 3), book.AddSeconds(Bob.Key, 3 * 3600));
        Assert.Equal(3, book.LevelWith(Bob.Key));
        Assert.Equal(1, book.LevelWith(Carol.Key));
        Assert.Equal(3, book.Level);
        Assert.Null(book.AddSeconds(Dan.Key, 60));
    }

    [Fact]
    public void UnbondingOneLeavesTheOthers()
    {
        var (_, book) = Book();
        Bond(book, Bob);
        Bond(book, Carol);
        Assert.True(book.Unbond(Bob.Key));
        Assert.False(book.IsBondedWith(Bob.Key));
        Assert.True(book.IsBondedWith(Carol.Key));
        Assert.Equal(BondHashes.Of(Carol.Key), book.OwnTagHash);
    }

    [Fact]
    public void AnOldSavesBondBecomesTheFirst()
    {
        var save = new CharacterSave { BondWith = Bob.Key, BondFormed = true, BondSeconds = 7200 };
        var book = new BondBook(save);
        var bond = Assert.Single(book.Entries);
        Assert.Equal((Bob.Key, true, 2), (bond.Key, bond.Formed, bond.Level));
        Assert.Null(save.BondWith);
        Assert.DoesNotContain("BondWith", JsonStore.Serialize(save));
    }

    [Theory]
    [InlineData("B1|-")]
    [InlineData("B1|0123abcd")]
    [InlineData("B1|0123abcd,89abcdef,00000000")]
    [InlineData("B1|0123abcd,89abcdef,00000000,11111111,22222222")]
    public void TheBondsTagRoundTrips(string text) => Assert.Equal(text, BondsTag.Parse(text)!.Value.Format());

    [Theory]
    [InlineData(null)]
    [InlineData("B2|0123abcd")]
    [InlineData("B1|nothash!")]
    [InlineData("B1|0123abcd,89abcdef,00000000,11111111,22222222,33333333")]
    [InlineData("B1|0123abcd|x")]
    public void AnythingElseIsNotABondsTag(string? text) => Assert.Null(BondsTag.Parse(text));

    [Fact]
    public void ScenesGrowOnlyThatPartnersBond()
    {
        var r = new EngineRig();
        r.Save.Bonds.Add(new BondEntry { Key = "Carol C@W", Formed = true });
        r.Save.Bonds.Add(new BondEntry { Key = r.Bob.Key, Formed = true });
        r.BobBonds = new BondsTag([BondHashes.Of("Dan D@W"), BondHashes.Of(r.SelfKey!)]);
        r.BobExtra = new ExtraTag(0, BondHashes.Of("Dan D@W"));
        r.Run(21);
        Assert.True(r.Engine.Bonds.PaysWith(r.Bob.Key));
        Assert.True(r.Engine.Bonds.EntryFor(r.Bob.Key)!.Seconds > 0);
        Assert.Equal(0, r.Engine.Bonds.EntryFor("Carol C@W")!.Seconds);
        Assert.Equal(2, r.Save.Bonds.Count);
    }

    [Fact]
    public void BondFormsBetweenTwoEngines()
    {
        var r = new EngineRig { Playing = false };
        r.Save.Level = 40;
        r.BobTag = r.BobTag with { Level = 40 };
        r.Run(1);
        Assert.Null(r.Engine.RequestBond(r.Bob));
        r.Run(1);
        Assert.Equal($"E1|0|{BondHashes.Of(r.Bob.Key)}", r.Host.ExtraTags[^1]);
        Assert.Equal($"B1|{BondHashes.Of(r.Bob.Key)}", r.Host.BondTags[^1]);
        r.BobExtra = new ExtraTag(0, BondHashes.Of(r.SelfKey!));
        r.Run(1);
        Assert.True(r.Engine.Bonds.IsBondedWith(r.Bob.Key));
        r.Engine.Unbond(r.Bob.Key);
        r.Run(1);
        Assert.Equal("E1|0|-", r.Host.ExtraTags[^1]);
        Assert.Equal("B1|-", r.Host.BondTags[^1]);
    }
}

public class ProfileTimerTests
{
    private static readonly DateTime T0 = EngineRig.T0;

    private static CharacterSave Played(DecayMode decay, DateTime last) => new()
    {
        Setup = new ProfileSetup { Decay = decay }, LastVerifiedUtc = last, FadedThroughUtc = last,
        Goals = { Stats = { [nameof(GoalKind.SceneSeconds)] = 600 } },
    };

    [Fact]
    public void RecentlyPlayedOnNormal()
    {
        var t = ProfileTimers.Compute(Played(DecayMode.Normal, T0), T0.AddHours(2));
        Assert.Equal(TimeSpan.FromHours(2), t.SinceLastScene);
        Assert.Equal(TimeSpan.FromHours(70), t.UntilDecay);
        Assert.False(t.Fading);
    }

    [Theory]
    [InlineData(DecayMode.Gentle, 167)]
    [InlineData(DecayMode.Normal, 71)]
    [InlineData(DecayMode.Harsh, 23)]
    public void UntilDecayPerMode(DecayMode mode, int hours)
        => Assert.Equal(TimeSpan.FromHours(hours), ProfileTimers.Compute(Played(mode, T0), T0.AddHours(1)).UntilDecay);

    [Fact]
    public void FadingShowsTheNextFade()
    {
        // Normal: fading from 72h, so 4 days and 2 hours away is 1 day and 2 hours into fading.
        var t = ProfileTimers.Compute(Played(DecayMode.Normal, T0), T0.AddDays(4).AddHours(2));
        Assert.True(t.Fading);
        Assert.Null(t.UntilDecay);
        Assert.Equal(TimeSpan.FromHours(22), t.UntilNextFade);
    }

    [Fact]
    public void FadingAfterFadeApplied()
    {
        var save = Played(DecayMode.Normal, T0);
        save.Level = 30;
        Progression.ApplyFading(save, T0.AddDays(4).AddHours(2), new Balance());
        Assert.Equal(TimeSpan.FromHours(22), ProfileTimers.Compute(save, T0.AddDays(4).AddHours(2)).UntilNextFade);
    }

    [Fact]
    public void DecayOff()
    {
        var t = ProfileTimers.Compute(Played(DecayMode.Off, T0), T0.AddDays(30));
        Assert.True(t.DecayOff);
        Assert.Null(t.UntilDecay);
        Assert.Null(t.UntilNextFade);
        Assert.Equal(TimeSpan.FromDays(30), t.SinceLastScene);
    }

    [Fact]
    public void NeverPlayed()
    {
        var save = Played(DecayMode.Normal, T0);
        save.Goals.Stats.Clear();
        var t = ProfileTimers.Compute(save, T0.AddHours(1));
        Assert.True(t.NeverPlayed);
        Assert.Null(t.SinceLastScene);
    }

    [Fact]
    public void Status()
    {
        var save = Played(DecayMode.Normal, T0);
        Assert.Equal(ProfileStatus.Earning, ProfileTimers.StatusOf(save, SceneState.Earning, T0));
        Assert.Equal(ProfileStatus.Fading, ProfileTimers.StatusOf(save, SceneState.Idle, T0.AddDays(4)));
        save.Paused = true;
        Assert.Equal(ProfileStatus.Paused, ProfileTimers.StatusOf(save, SceneState.Paused, T0));
        save.Hidden = true;
        Assert.Equal(ProfileStatus.Hidden, ProfileTimers.StatusOf(save, SceneState.Paused, T0));
    }

    [Theory]
    [InlineData(45, "45s")]
    [InlineData(125, "2m 5s")]
    [InlineData(3 * 3600 + 720, "3h 12m")]
    [InlineData(2 * 86400 + 4 * 3600, "2d 4h")]
    public void Describe(int seconds, string expected) => Assert.Equal(expected, ProfileTimers.Describe(TimeSpan.FromSeconds(seconds)));
}

public class BridgePlanTests
{
    private static MoodlesInput Input(double arousal = 0) => new(true, arousal, 0, false, 0, false, false, false);

    [Theory]
    [InlineData(1, 1)]
    [InlineData(20, 1)]
    [InlineData(30, 2)]
    [InlineData(45, 3)]
    [InlineData(100, 5)]
    public void ArousedSteps(double arousal, int step) => Assert.Equal(step, MoodlesPlan.Plan(Input(arousal))[MoodleKind.Aroused]);

    [Fact] public void NothingAtZero() => Assert.Empty(MoodlesPlan.Plan(Input()));

    [Fact]
    public void EverythingThatApplies()
    {
        var plan = MoodlesPlan.Plan(new MoodlesInput(true, 50, 4, true, 2, true, true, true));
        Assert.Equal(6, plan.Count);
        Assert.Equal(4, plan[MoodleKind.Marked]);
    }

    [Fact]
    public void WatchedAndBondedOnlyInAScene()
        => Assert.Empty(MoodlesPlan.Plan(new MoodlesInput(true, 0, 0, false, 3, true, false, false)));

    [Fact] public void HiddenShowsNothing() => Assert.Empty(MoodlesPlan.Plan(Input(80) with { Visible = false }));

    private static CharacterSave WithVisuals(int level)
    {
        var save = new CharacterSave { Setup = new ProfileSetup(), Level = level };
        save.TierVisuals["Curious"] = new TierVisual { Kind = VisualKind.Glamourer, DesignId = Guid.NewGuid(), Name = "c" };
        save.TierVisuals["Tempted"] = new TierVisual { Kind = VisualKind.Penumbra, ModDirectory = "m", Options = { ["g"] = "o" } };
        return save;
    }

    [Fact]
    public void TierChangesTheVisual()
    {
        Assert.Equal("c", TierVisualPlan.Wanted(WithVisuals(12), false)!.Name);
        Assert.Equal("m", TierVisualPlan.Wanted(WithVisuals(30), false)!.ModDirectory);
        Assert.Null(TierVisualPlan.Wanted(WithVisuals(45), false));
    }

    [Fact]
    public void PrestigeGoesBackToPure()
    {
        var save = WithVisuals(100);
        save.TierVisuals["Fallen"] = new TierVisual { Name = "f" };
        Assert.NotNull(TierVisualPlan.Wanted(save, false));
        PrestigeRules.Apply(save, EngineRig.T0, new Balance());
        Assert.Null(TierVisualPlan.Wanted(save, false));
    }

    [Fact]
    public void PausedRemovesOnlyWhenChosen()
    {
        var save = WithVisuals(12);
        save.Paused = true;
        Assert.NotNull(TierVisualPlan.Wanted(save, false));
        Assert.Null(TierVisualPlan.Wanted(save, true));
    }

    [Fact]
    public void SameAs()
    {
        var a = new TierVisual { Kind = VisualKind.Penumbra, ModDirectory = "m", Options = { ["g"] = "o" } };
        Assert.True(a.SameAs(new TierVisual { Kind = VisualKind.Penumbra, ModDirectory = "m", Options = { ["g"] = "o" } }));
        Assert.False(a.SameAs(new TierVisual { Kind = VisualKind.Penumbra, ModDirectory = "m", Options = { ["g"] = "p" } }));
    }
}

public class PrestigeExtrasTests
{
    [Fact]
    public void PrestigeToken()
    {
        Assert.Equal("Lv. 4 ★3", PlateComposer.Render("Lv. {level} {prestige}", new PlateValues(4, 0, 3)));
        Assert.Equal("Lv. 4 ", PlateComposer.Render("Lv. {level} {prestige}", new PlateValues(4, 0)));
        Assert.Empty(PlateComposer.UnknownTokens("{prestige}"));
    }

    [Fact]
    public void FallenStarAtFive()
    {
        var save = new CharacterSave { Setup = new ProfileSetup(), Prestige = 4 };
        var book = new GoalBook(save);
        Assert.DoesNotContain(book.TakeRewards(), r => r.Title == "Fallen Star");
        save.Prestige = 5;
        Assert.Contains(book.TakeRewards(), r => r.Title == "Fallen Star");
    }

    [Fact]
    public void ResetClearsStarsAndBondAndRemovesTheVisual()
    {
        var save = new CharacterSave { Setup = new ProfileSetup(), Level = 50, Prestige = 3, BondWith = "b@w", BondFormed = true };
        save.TierVisuals["Tainted"] = new TierVisual { Name = "t" };
        save.ResetProgress(EngineRig.T0);
        Assert.Equal(0, save.Prestige);
        Assert.Null(save.BondWith);
        Assert.False(save.BondFormed);
        Assert.Null(TierVisualPlan.Wanted(save, false));
    }
}
