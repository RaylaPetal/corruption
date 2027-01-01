using Corruption.Core;

namespace Corruption.Tests;

/// A Slappy link as a scene, and a partner's climax read from Slappy filling this character.
public class SlappySceneTests
{
    private static readonly PeerRecord Carol = new() { Name = "Carol C", World = "W" };
    private static readonly PeerRecord Dan = new() { Name = "Dan D", World = "W" };

    /// A link from this character into that player.
    private static SlappyLink Onto(PeerRecord to, int spot = SlappyRules.SpotPussy) => new(to, false, spot);

    /// An ordinary emote, nobody tagged nearby, Slappy available, and these links.
    private static EngineRig Linked(params SlappyLink[] links)
    {
        var r = new EngineRig(balance: new Balance().WithoutMoon()) { Playing = false, BobVisible = false, SlappyHeart = 0 };
        r.Save.Goals.Achievements.UnionWith(GoalCatalog.Achievements.Select(a => a.Id));
        r.Links = [.. links];
        return r;
    }

    private static bool Earning(EngineRig r) => r.Engine.Status.State == SceneState.Earning;

    // ── A link is a scene ───────────────────────────────────────────────────

    [Fact]
    public void ALinkWithAnOrdinaryEmoteEarns()
    {
        var r = Linked(Onto(Carol));
        r.Run(11);
        Assert.True(Earning(r));
        Assert.Equal(Carol.Key, r.Engine.Status.Partner!.Key);
        Assert.Equal("Slappy & Grabby link", r.Engine.Status.Act!.DisplayName);
        Assert.False(r.Engine.Status.Solo);
        Assert.True(r.Save.Xp > 0);
        Assert.True(r.Save.Arousal > 0);
    }

    [Fact]
    public void ALinkedPartnerWithoutCorruptionCanBeClimaxedWith()
    {
        var r = Linked(Onto(Carol));
        r.Save.Setup!.AutoClimax = false;
        r.Run(11);
        r.Save.Arousal = 100;
        Assert.Null(r.Engine.TryManualClimax(r.Now));
        Assert.True(r.Save.Arousal < 100);
    }

    [Fact]
    public void EitherDirectionAndAnySpotCounts()
    {
        var r = Linked(new SlappyLink(Carol, true, 2));
        r.Run(11);
        Assert.True(Earning(r));
    }

    [Fact]
    public void WithTheSettingOffALinkVerifiesNothing()
    {
        var r = Linked(Onto(Carol));
        r.Engine.CountSlappyLinks = false;
        r.Run(11);
        Assert.False(Earning(r));
        Assert.Equal(0, r.Save.Xp);
    }

    [Fact]
    public void WithoutSlappyThereAreNoLinkScenes()
    {
        var r = Linked(Onto(Carol));
        r.SlappyHeart = null;
        r.Run(11);
        Assert.False(Earning(r));
    }

    [Fact]
    public void YourOwnHandOnYourselfIsNoScene()
    {
        var r = Linked(new SlappyLink(new PeerRecord { Name = "Alice A", World = "W" }, true, 5));
        r.Run(11);
        Assert.False(Earning(r));
    }

    [Fact]
    public void NoLinkNoScene()
    {
        var r = Linked();
        r.Run(11);
        Assert.Equal(SceneFailure.NoKnownAct, r.Engine.Status.Failure);
    }

    [Fact]
    public void AnExcludedPartnerIsNoScene()
    {
        var r = Linked(Onto(Carol));
        r.Host.ExcludedPlayers.Add(Carol.Key);
        r.Run(11);
        Assert.False(Earning(r));
    }

    [Fact]
    public void TheSafewordStopsIt()
    {
        var r = Linked(Onto(Carol));
        r.Run(11);
        r.Engine.Pause();
        var xp = r.Save.Xp;
        r.Run(30);
        Assert.Equal(SceneFailure.Paused, r.Engine.Status.Failure);
        Assert.Equal(xp, r.Save.Xp);
    }

    [Fact]
    public void HiddenStopsIt()
    {
        var r = Linked(Onto(Carol));
        r.Engine.SetHidden(true);
        r.Run(11);
        Assert.Equal(SceneFailure.Hidden, r.Engine.Status.Failure);
    }

    [Fact]
    public void UnfinishedSetupStopsIt()
    {
        var r = Linked(Onto(Carol));
        r.Save.Setup = null;
        r.Run(11);
        Assert.Equal(SceneFailure.NeedsSetup, r.Engine.Status.Failure);
    }

    [Fact]
    public void AnAnimationSceneComesFirst()
    {
        var r = new EngineRig { SlappyHeart = 0, Links = [Onto(Carol)] };
        r.Run(11);
        Assert.Equal(r.Bob.Key, r.Engine.Status.Partner!.Key);
        Assert.Equal(r.Act.Key, r.Engine.Status.Act!.Key);
    }

    [Fact]
    public void ALinkComesBeforeASoloSceneAndUsesNoSoloTime()
    {
        var r = Linked(Onto(Carol));
        r.Playing = true;
        r.Act.Solo = true;
        var left = r.Engine.SoloSecondsLeft(r.Now);
        r.Run(11);
        Assert.False(r.Engine.Status.Solo);
        Assert.Equal(Carol.Key, r.Engine.Status.Partner!.Key);
        Assert.Equal(left, r.Engine.SoloSecondsLeft(r.Now));
    }

    [Fact]
    public void WhoeverIsInsideYouIsThePartner()
    {
        var r = Linked(Onto(Dan), EngineRig.Into(Carol));
        r.Run(11);
        Assert.Equal(Carol.Key, r.Engine.Status.Partner!.Key);
    }

    [Fact]
    public void AnUntaggedPartnerGivesNoPartnerBonus()
    {
        var r = Linked(Onto(Carol));
        r.Run(11);
        Assert.Equal(1, r.Engine.Status.Factors.Partner);
    }

    [Fact]
    public void ATaggedLinkedPartnerStillGivesTheirBonus()
    {
        var r = Linked();
        r.BobVisible = true;
        r.BobTag = r.BobTag with { Pose = null, Level = 90 };
        r.BobSeenPose = null;
        r.Links = [Onto(r.Bob)];
        r.Run(11);
        Assert.True(Earning(r));
        Assert.True(r.Engine.Status.Factors.Partner > 1);
    }

    // ── The link act ────────────────────────────────────────────────────────

    [Fact]
    public void TheLinkActPaysNoFirstActBonusAndIsNoNewAnimation()
    {
        var r = Linked(Onto(Carol));
        r.Run(31);
        Assert.DoesNotContain(SlappyRules.LinkAct.Key, r.Save.SeenActs);
        Assert.Equal(0, r.Save.Goals.Stats.GetValueOrDefault(GoalKind.DistinctAnimations.ToString()));
    }

    [Fact]
    public void TheLinkActHasItsOwnFatigue()
    {
        var r = Linked(Onto(Carol));
        r.Run((int)(r.Balance.FatigueGraceMinutes * 60) + 600);
        Assert.True(r.Engine.Status.Fatigue < 1);
    }

    // ── A climax read from Slappy ───────────────────────────────────────────

    /// A link scene with Carol inside this character, run long enough for a tick and for the empty baseline.
    private static EngineRig Inside(string hole = CreampieAim.Pussy, Random? random = null)
    {
        var r = new EngineRig(random, new Balance().WithoutMoon()) { Playing = false, BobVisible = false, SlappyHeart = 0 };
        r.Save.Goals.Achievements.UnionWith(GoalCatalog.Achievements.Select(a => a.Id));
        r.Links = [EngineRig.Into(Carol, hole)];
        r.Run(15);
        return r;
    }

    private static void Fill(EngineRig r)
    {
        r.SlappyHeart = SlappyRules.Filled;
        r.Run(1);
    }

    private static int Credits(EngineRig r, PeerRecord who) => r.Host.Notes.Count(n => n == $"{who.Name} climaxed.");

    private static long Creampies(EngineRig r) => r.Save.Goals.Stats.GetValueOrDefault("Creampies");

    [Fact]
    public void BeingFilledByALinkedPartnerIsTheirClimaxInside()
    {
        var r = Inside();
        Fill(r);
        Assert.Equal(1, Credits(r, Carol));
        Assert.Equal(1, Creampies(r));
        Assert.Contains("Carol C came inside your pussy.", r.Host.Notes);
        Assert.Equal(1, r.Save.Goals.Stats[GoalKind.PartnerClimaxes.ToString()]);
    }

    [Fact]
    public void TheLinkSaysWhichHole()
    {
        var r = Inside(CreampieAim.Ass);
        Fill(r);
        Assert.Contains("Carol C came inside your ass.", r.Host.Notes);
    }

    [Fact]
    public void StayingFilledCountsNothingMore()
    {
        var r = Inside();
        Fill(r);
        r.Run(120);
        Assert.Equal(1, Credits(r, Carol));
    }

    [Fact]
    public void AfterPushingOutItCountsAgain()
    {
        var r = Inside();
        Fill(r);
        r.SlappyHeart = 0;
        r.Run((int)r.Balance.PartnerClimaxLimitSeconds);
        Fill(r);
        Assert.Equal(2, Credits(r, Carol));
    }

    [Fact]
    public void AlreadyFilledWhenTheLinkStartsIsNoClimax()
    {
        var r = Linked(EngineRig.Into(Carol));
        r.SlappyHeart = SlappyRules.Filled;
        r.Run(30);
        Assert.Equal(0, Credits(r, Carol));
    }

    [Fact]
    public void SlappyLoadingWhileFilledIsNoClimax()
    {
        var r = Linked(EngineRig.Into(Carol));
        r.SlappyHeart = null;
        r.Run(15);
        Fill(r);
        r.Run(15);
        Assert.Equal(0, Credits(r, Carol));
    }

    [Fact]
    public void FilledWithNobodyLinkedInsideIsNoClimax()
    {
        var r = Linked(Onto(Carol));
        r.Run(15);
        Fill(r);
        Assert.Equal(0, Credits(r, Carol));
    }

    [Fact]
    public void WithBothHolesLinkedTheBonesDecide()
    {
        var r = Inside();
        r.Links.Add(EngineRig.Into(Carol, CreampieAim.Ass));
        r.Host.InsideHole = CreampieAim.Ass;
        r.Run(5);
        Fill(r);
        Assert.Contains("Carol C came inside your ass.", r.Host.Notes);
    }

    [Fact]
    public void WithTwoPartnersInsideTheBonesDecideWho()
    {
        var r = Inside();
        r.Links.Add(EngineRig.Into(Dan, CreampieAim.Ass));
        r.Host.InsideHoles[Carol.Key] = CreampieAim.Pussy;
        r.Host.InsideHoles[Dan.Key] = null;
        r.Run(5);
        Fill(r);
        Assert.Equal((1, 0), (Credits(r, Carol), Credits(r, Dan)));
    }

    [Fact]
    public void WhenTheBonesCantTellNothingIsCounted()
    {
        var r = Inside();
        r.Links.Add(EngineRig.Into(Dan, CreampieAim.Ass));
        r.Run(5);
        Fill(r);
        Assert.Equal((0, 0), (Credits(r, Carol), Credits(r, Dan)));
    }

    [Fact]
    public void FluidOnTheBodyIsNoClimax()
    {
        var r = Inside();
        r.SlappyHeart = SlappyRules.Dirty;
        r.Run(5);
        Assert.Equal(0, Credits(r, Carol));
    }

    [Fact]
    public void WithLinkScenesOffNothingIsRead()
    {
        var r = new EngineRig { SlappyHeart = 0 };
        r.Engine.CountSlappyLinks = false;
        r.Links = [EngineRig.Into(r.Bob)];
        r.Run(15);
        Fill(r);
        Assert.Equal(0, Credits(r, r.Bob));
    }

    // ── One climax counts once ──────────────────────────────────────────────

    /// An animation scene with Bob, who has Corruption and a link into this character.
    private static EngineRig WithBob()
    {
        var r = new EngineRig(balance: new Balance().WithoutMoon()) { SlappyHeart = 0 };
        r.Save.Goals.Achievements.UnionWith(GoalCatalog.Achievements.Select(a => a.Id));
        r.Links = [EngineRig.Into(r.Bob)];
        r.Run(15);
        return r;
    }

    [Fact]
    public void TagFirstThenFilledIsOneClimax()
    {
        var r = WithBob();
        r.BobClimaxes();
        r.Run(4);
        Fill(r);
        Assert.Equal((1, 1L), (Credits(r, r.Bob), Creampies(r)));
    }

    [Fact]
    public void FilledFirstThenTagIsOneClimax()
    {
        var r = WithBob();
        Fill(r);
        r.Run(3);
        r.BobClimaxes();
        r.Run(30);
        Assert.Equal((1, 1L), (Credits(r, r.Bob), Creampies(r)));
    }

    // ── Who judges ──────────────────────────────────────────────────────────

    [Fact]
    public void WithCummyChosenALinkIsNoSceneAndNoClimax()
    {
        var r = Inside();
        r.Effect = ClimaxEffect.Cummy;
        r.Creampies = [];
        r.Run(5);
        Fill(r);
        Assert.Empty(r.Host.Creampies);
        Assert.Equal(0, Credits(r, Carol));
        Assert.NotEqual(SceneState.Earning, r.Engine.Status.State);
    }

    [Fact]
    public void AnAssCreampieDoesNotRollByDefault()
    {
        var r = Inside(CreampieAim.Ass, new FixedRandom(0.1));
        r.Save.Level = 50;
        PregnancyBook.Enable(r.Save.Pregnancy, true, false, 5, r.Now);
        r.Save.Pregnancy.AllowUntaggedBreeders = true;
        Fill(r);
        Assert.Equal(1, Creampies(r));
        Assert.False(PregnancyBook.IsPregnant(r.Save.Pregnancy));
    }

    [Fact]
    public void AnAssCreampieRollsWithTheSettingOn()
    {
        var r = Inside(CreampieAim.Ass, new FixedRandom(0.1));
        r.Save.Level = 50;
        PregnancyBook.Enable(r.Save.Pregnancy, true, false, 5, r.Now);
        r.Save.Pregnancy.AllowUntaggedBreeders = true;
        r.Save.Pregnancy.AnalCanConceive = true;
        Fill(r);
        Assert.True(PregnancyBook.IsPregnant(r.Save.Pregnancy));
    }

    [Fact]
    public void ARefusedHoleIsCreditedWithoutACreampie()
    {
        var r = Inside();
        r.Engine.TakePussyCreampies = false;
        Fill(r);
        Assert.Equal((1, 0L), (Credits(r, Carol), Creampies(r)));
    }

    [Fact]
    public void CummysLayeringSwitchDoesntStopALinkedCreampie()
    {
        var r = Inside();
        r.Engine.LayerOnPartnerClimax = false;
        Fill(r);
        Assert.Equal((1, 1L), (Credits(r, Carol), Creampies(r)));
    }

    // ── Pregnancy ───────────────────────────────────────────────────────────

    private static EngineRig Carrier(double roll, bool allow)
    {
        var r = Inside(random: new FixedRandom(roll));
        r.Save.Level = 50;
        PregnancyBook.Enable(r.Save.Pregnancy, true, false, 5, r.Now);
        r.Save.Pregnancy.AllowUntaggedBreeders = allow;
        return r;
    }

    [Fact]
    public void APartnerWithoutCorruptionCanBreedACarrierWhoAllowsIt()
    {
        var r = Carrier(0.1, allow: true);
        Fill(r);
        Assert.True(PregnancyBook.IsSecret(r.Save.Pregnancy));
        Assert.Equal(Carol.Key, r.Save.Pregnancy.FatherKey);
    }

    [Fact]
    public void NotWithTheSettingOff()
    {
        var r = Carrier(0.1, allow: false);
        Fill(r);
        Assert.Equal(1, Creampies(r));
        Assert.False(PregnancyBook.IsPregnant(r.Save.Pregnancy));
    }

    [Theory]
    [InlineData(0.39, true)]
    [InlineData(0.41, false)]
    public void TheChanceIsTheCarriersOwnWithNothingAdded(double roll, bool conceives)
    {
        var r = Carrier(roll, allow: true);
        Fill(r);
        Assert.Equal(conceives, PregnancyBook.IsPregnant(r.Save.Pregnancy));
    }

    [Fact]
    public void ATaggedPartnerWhoCantBreedStillCant()
    {
        var r = new EngineRig(new FixedRandom(0.1)) { SlappyHeart = 0 };
        r.Save.Level = 50;
        PregnancyBook.Enable(r.Save.Pregnancy, true, false, 5, r.Now);
        r.Save.Pregnancy.AllowUntaggedBreeders = true;
        r.Links = [EngineRig.Into(r.Bob)];
        r.Run(15);
        Fill(r);
        Assert.Equal(1, Creampies(r));
        Assert.False(PregnancyBook.IsPregnant(r.Save.Pregnancy));
    }

    [Fact]
    public void AnAssCreampieNeverRolls()
    {
        var r = Inside(CreampieAim.Ass, new FixedRandom(0.1));
        PregnancyBook.Enable(r.Save.Pregnancy, true, false, 5, r.Now);
        r.Save.Pregnancy.AllowUntaggedBreeders = true;
        Fill(r);
        Assert.False(PregnancyBook.IsPregnant(r.Save.Pregnancy));
    }
}
