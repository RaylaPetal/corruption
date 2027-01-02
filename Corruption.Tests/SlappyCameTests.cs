using Corruption.Core;

namespace Corruption.Tests;

/// Slappy & Grabby 0.2.83 reports each time somebody comes inside: who, in whom and where.
public class SlappyCameTests
{
    private static readonly PeerRecord Me = new() { Name = "Alice A", World = "W" };
    private static readonly PeerRecord Carol = new() { Name = "Carol C", World = "W" };
    private static readonly PeerRecord Dan = new() { Name = "Dan D", World = "W" };

    /// A link scene with Carol, who has no Corruption, with Slappy reporting climaxes. Every achievement but the ones
    /// named is already earned, so none pays XP in the middle of a test.
    private static EngineRig Scene(SlappyLink link, params string[] notEarned)
    {
        var r = new EngineRig(balance: new Balance().WithoutMoon()) { Playing = false, BobVisible = false, SlappyHeart = 0, CameEvents = true };
        r.Save.Goals.Achievements.UnionWith(GoalCatalog.Achievements.Select(a => a.Id).Except(notEarned));
        r.Links = [link];
        r.Run(15);
        return r;
    }

    /// Carol inside this character.
    private static EngineRig Taking(string hole = CreampieAim.Pussy) => Scene(EngineRig.Into(Carol, hole));

    /// This character inside Carol.
    private static EngineRig Giving(params string[] notEarned) => Scene(new SlappyLink(Carol, false, SlappyRules.SpotPussy), notEarned);

    /// An animation scene with Bob, who has Corruption and a link into this character.
    private static EngineRig WithBob()
    {
        var r = new EngineRig(balance: new Balance().WithoutMoon()) { SlappyHeart = 0, CameEvents = true };
        r.Save.Goals.Achievements.UnionWith(GoalCatalog.Achievements.Select(a => a.Id));
        r.Links = [EngineRig.Into(r.Bob)];
        r.Run(15);
        return r;
    }

    private static void Came(EngineRig r, PeerRecord giver, PeerRecord receiver, int spot = SlappyRules.SpotPussy)
    {
        r.Cames.Add(new SlappyCame(giver, receiver, spot));
        r.Run(1);
    }

    private static int Credits(EngineRig r, PeerRecord who) => r.Host.Notes.Count(n => n == $"{who.Name} climaxed.");
    private static long Creampies(EngineRig r) => r.Save.Goals.Stats.GetValueOrDefault("Creampies");
    private static long Given(EngineRig r) => r.Save.Goals.Stats.GetValueOrDefault("CreampiesGiven");

    // ── A partner comes inside this character ───────────────────────────────

    [Fact]
    public void APartnerWithoutCorruptionComingInsideIsTheirClimaxAndACreampie()
    {
        var r = Taking();
        Came(r, Carol, Me);
        Assert.Equal((1, 1L), (Credits(r, Carol), Creampies(r)));
        Assert.Contains("Carol C came inside your pussy.", r.Host.Notes);
    }

    [Fact]
    public void AgainWhileStillFilledCountsAfterAMinute()
    {
        var r = Taking();
        Came(r, Carol, Me);
        r.SlappyHeart = SlappyRules.Filled;
        r.Run((int)r.Balance.PartnerClimaxLimitSeconds);
        Came(r, Carol, Me);
        Assert.Equal((2, 2L), (Credits(r, Carol), Creampies(r)));
        Assert.True(r.Save.CreampieRefreshes > 0);
    }

    [Fact]
    public void BeingFilledAloneIsNoClimaxAnyMore()
    {
        var r = Taking();
        r.SlappyHeart = SlappyRules.Filled;
        r.Run(30);
        Assert.Equal((0, 0L), (Credits(r, Carol), Creampies(r)));
    }

    [Fact]
    public void WithoutReportsAnEventIsIgnoredAndBeingFilledStillCounts()
    {
        var r = Taking();
        r.CameEvents = false;
        Came(r, Carol, Me);
        Assert.Equal(0, Credits(r, Carol));
        // The older reading wants a few seconds of not being filled first.
        r.Run(SlappyRules.EmptySamplesBeforeClimax);
        r.SlappyHeart = SlappyRules.Filled;
        r.Run(1);
        Assert.Equal(1, Credits(r, Carol));
    }

    [Fact]
    public void TheReportSaysWhichHoleWithoutTheBones()
    {
        var r = Taking();
        r.Links.Add(EngineRig.Into(Carol, CreampieAim.Ass));
        r.Run(2);
        Came(r, Carol, Me, SlappyRules.SpotAnus);
        Assert.Contains("Carol C came inside your ass.", r.Host.Notes);
    }

    [Fact]
    public void InTheMouthIsTheirClimaxAndNoCreampie()
    {
        var r = Taking();
        Came(r, Carol, Me, SlappyRules.SpotOral);
        Assert.Equal((1, 0L), (Credits(r, Carol), Creampies(r)));
        r.Run(30);
        Came(r, Carol, Me, SlappyRules.SpotOral);
        Assert.Equal((1, 0L), (Credits(r, Carol), Creampies(r)));
    }

    [Fact]
    public void TwoOtherPlayersAreNobodysBusiness()
    {
        var r = Taking();
        Came(r, Carol, Dan);
        Came(r, Dan, Carol);
        Assert.Equal((0, 0L, 0L), (Credits(r, Carol), Creampies(r), Given(r)));
    }

    [Fact]
    public void SomeoneWhoIsntTheScenePartnerIsntCounted()
    {
        var r = Taking();
        Came(r, Dan, Me);
        Assert.Equal((0, 0L), (Credits(r, Dan), Creampies(r)));
    }

    [Fact]
    public void AgainWithinTheMinuteIsACreampieAndNoSecondClimax()
    {
        var r = Taking();
        Came(r, Carol, Me);
        r.Run(39);
        Came(r, Carol, Me);
        Assert.Equal((1, 2L), (Credits(r, Carol), Creampies(r)));
    }

    [Fact]
    public void ReportedTwiceAtOnceIsOne()
    {
        var r = Taking();
        Came(r, Carol, Me);
        r.Run(5);
        Came(r, Carol, Me);
        Assert.Equal((1, 1L), (Credits(r, Carol), Creampies(r)));
    }

    [Fact]
    public void TagFirstThenTheReportIsOneClimax()
    {
        var r = WithBob();
        r.BobClimaxes();
        r.Run(4);
        Came(r, r.Bob, Me);
        Assert.Equal((1, 1L), (Credits(r, r.Bob), Creampies(r)));
    }

    /// Bob's own Corruption says his character has no penis, which by itself rules out a creampie from him.
    private static EngineRig WithBobSetToVagina()
    {
        var r = WithBob();
        r.BobBody = new BodyTag(BodyFlags.CanBreed | BodyFlags.Vagina, PregnancyStage.None, null);
        r.Run(2);
        return r;
    }

    [Fact]
    public void SlappysReportCountsWhateverTheGiversAnatomySays()
    {
        var r = WithBobSetToVagina();
        Came(r, r.Bob, Me);
        Assert.Equal((1, 1L), (Credits(r, r.Bob), Creampies(r)));
    }

    [Fact]
    public void ATagClimaxThatCouldntLandInsideLandsFromTheReport()
    {
        var r = WithBobSetToVagina();
        r.BobClimaxes();
        r.Run(4);
        Assert.Equal((1, 0L), (Credits(r, r.Bob), Creampies(r)));
        Came(r, r.Bob, Me);
        r.Run(30);
        Assert.Equal((1, 1L), (Credits(r, r.Bob), Creampies(r)));
    }

    [Fact]
    public void TheReportFirstThenTheTagIsOneClimax()
    {
        var r = WithBob();
        Came(r, r.Bob, Me);
        r.Run(3);
        r.BobClimaxes();
        r.Run(30);
        Assert.Equal((1, 1L), (Credits(r, r.Bob), Creampies(r)));
    }

    [Fact]
    public void PausedCountsNothing()
    {
        var r = Taking();
        r.Engine.Pause();
        Came(r, Carol, Me);
        Assert.Equal((0, 0L), (Credits(r, Carol), Creampies(r)));
    }

    [Fact]
    public void AnExcludedGiverCountsNothing()
    {
        var r = Taking();
        r.Host.ExcludedPlayers.Add(Carol.Key);
        Came(r, Carol, Me);
        Assert.Equal((0, 0L), (Credits(r, Carol), Creampies(r)));
    }

    [Fact]
    public void WithCummyAloneAReportIsntUsed()
    {
        var r = Taking();
        r.Effect = ClimaxEffect.Cummy;
        Came(r, Carol, Me);
        Assert.Equal((0, 0L), (Credits(r, Carol), Creampies(r)));
    }

    // ── This character comes inside a partner ───────────────────────────────

    [Fact]
    public void ComingInsideAPartnerWithoutCorruptionIsACreampieGiven()
    {
        var r = Giving();
        Came(r, Me, Carol);
        Assert.Equal(1, Given(r));
        Assert.Equal(0, Creampies(r));
    }

    /// XP earned in all, whatever the level it was earned at.
    private static double GivenXp(EngineRig r)
    {
        var total = r.Save.Xp;
        for (var level = 1; level < r.Save.Level; level++) total += Progression.XpToNext(level, r.Balance);
        return total;
    }

    [Fact]
    public void ACreampieGivenPaysHalfACreampieAndNoClimax()
    {
        var r = Giving();
        var quiet = Giving();
        Came(r, Me, Carol);
        quiet.Run(1);
        Assert.Equal(CreampieRules.Xp * CreampieRules.GivenShare, GivenXp(r) - GivenXp(quiet), 3);
        Assert.Equal(quiet.Save.Arousal, r.Save.Arousal);
        Assert.Contains("You came inside Carol C's pussy.", r.Host.Notes);
    }

    [Fact]
    public void StudsDraughtDoublesIt()
    {
        var r = Giving();
        var quiet = Giving();
        r.Save.Effects[ItemIds.StudsDraught] = new ActiveEffect { UntilUtc = r.Now.AddHours(1) };
        Came(r, Me, Carol);
        quiet.Run(1);
        Assert.Equal(CreampieRules.Xp * CreampieRules.GivenShare * 2, GivenXp(r) - GivenXp(quiet), 3);
    }

    [Fact]
    public void DoubleDoseCountsAndPaysTwiceAndIsSpent()
    {
        var r = Giving();
        var quiet = Giving();
        r.Save.Effects[ItemIds.DoubleDose] = new ActiveEffect { UsesLeft = 2 };
        Came(r, Me, Carol);
        quiet.Run(1);
        Assert.Equal(2, Given(r));
        Assert.Equal(CreampieRules.Xp * CreampieRules.GivenShare * 2, GivenXp(r) - GivenXp(quiet), 3);
        Assert.Equal(1, r.Save.Effects[ItemIds.DoubleDose].UsesLeft);
    }

    [Fact]
    public void RutTonicGivesArousal()
    {
        var r = Giving();
        var quiet = Giving();
        r.Save.Effects[ItemIds.RutTonic] = new ActiveEffect { UntilUtc = r.Now.AddMinutes(30) };
        Came(r, Me, Carol);
        quiet.Run(1);
        Assert.Equal(quiet.Save.Arousal + CreampieRules.RutArousal, r.Save.Arousal, 3);
    }

    [Fact]
    public void TheDeepDepositTitlePaysMore()
    {
        Assert.Equal(1.25, TitleCatalog.Find("deep_deposit")!.Bonus.CreampieGivenXp);
        Assert.Equal(1.75, TitleCatalog.Find("deep_deposit_3")!.Bonus.CreampieGivenXp);
    }

    [Fact]
    public void SecondWindEndsTheRefractoryPeriodAndIsSpent()
    {
        var r = Giving();
        r.Save.Effects[ItemIds.SecondWind] = new ActiveEffect { UsesLeft = 2 };
        Came(r, Me, Carol);
        Assert.Equal(2, r.Save.Effects[ItemIds.SecondWind].UsesLeft);
        r.Save.RefractoryUntilUtc = r.Now.AddMinutes(5);
        r.Run((int)r.Balance.SlappyCameRepeatSeconds);
        Came(r, Me, Carol);
        Assert.False(Arousal.InRefractory(r.Save, r.Now));
        Assert.Equal(1, r.Save.Effects[ItemIds.SecondWind].UsesLeft);
    }

    [Fact]
    public void SowerCountsDifferentPartnersOnce()
    {
        var r = Giving();
        Came(r, Me, Carol);
        r.Run((int)r.Balance.SlappyCameRepeatSeconds);
        Came(r, Me, Carol);
        Assert.Single(r.Save.CreampieGivenPartners);
    }

    [Fact]
    public void BothHolesOfOnePartnerIsTwoForTwo()
    {
        var r = Giving();
        Came(r, Me, Carol);
        Assert.Equal(0, r.Save.GivenBothWays);
        r.Run((int)r.Balance.SlappyCameRepeatSeconds);
        Came(r, Me, Carol, SlappyRules.SpotAnus);
        Assert.Equal(1, r.Save.GivenBothWays);
        Assert.Contains("You came inside Carol C's ass.", r.Host.Notes);
    }

    [Fact]
    public void TheSameHoleAgainSoonFindsThemStillFull()
    {
        var r = Giving();
        Came(r, Me, Carol);
        Assert.Equal(0, r.Save.GivenRefreshes);
        r.Run(60);
        Came(r, Me, Carol);
        Assert.Equal(1, r.Save.GivenRefreshes);
    }

    [Fact]
    public void NotTheScenePartnerIsNoCreampieGiven()
    {
        var r = Giving();
        Came(r, Me, Dan);
        Assert.Equal(0, Given(r));
    }

    [Fact]
    public void InAPartnersMouthIsNoCreampieGiven()
    {
        var r = Giving();
        Came(r, Me, Carol, SlappyRules.SpotOral);
        Assert.Equal(0, Given(r));
    }

    [Fact]
    public void GivenCountsOnceInFifteenSeconds()
    {
        var r = Giving();
        Came(r, Me, Carol);
        r.Run(5);
        Came(r, Me, Carol);
        Assert.Equal(1, Given(r));
        r.Run((int)r.Balance.SlappyCameRepeatSeconds);
        Came(r, Me, Carol);
        Assert.Equal(2, Given(r));
    }

    [Fact]
    public void PausedGivesNothing()
    {
        var r = Giving();
        r.Engine.Pause();
        Came(r, Me, Carol);
        Assert.Equal(0, Given(r));
    }

    [Fact]
    public void TheGivingGoalsWaitForTheFirstOne()
    {
        var save = new CharacterSave { Goals = { Seed = 1 } };
        var book = new GoalBook(save);
        for (var day = 0; day < 300; day++)
        {
            book.Roll(EngineRig.T0.AddDays(day));
            Assert.DoesNotContain(save.Goals.Daily.Concat(save.Goals.Weekly), g => g.Id is "d_give_creampie" or "w_give_creampie");
        }
        save.Goals.Stats[GoalKind.CreampiesGiven.ToString()] = 1;
        var seen = new HashSet<string>();
        for (var day = 300; day < 1200; day++)
        {
            book.Roll(EngineRig.T0.AddDays(day));
            foreach (var goal in save.Goals.Daily.Concat(save.Goals.Weekly)) seen.Add(goal.Id);
        }
        Assert.Contains("d_give_creampie", seen);
        Assert.Contains("w_give_creampie", seen);
    }

    [Fact]
    public void TheDailyGoalCompletes()
    {
        var r = Giving();
        r.Save.Goals.Daily.Add(new GoalState { Id = "d_give_creampie" });
        Came(r, Me, Carol);
        Assert.True(r.Save.Goals.Daily.Single(g => g.Id == "d_give_creampie").Done);
    }

    [Fact]
    public void TheTwentyFifthUnlocksDeepDeposit()
    {
        var r = Giving("deep_deposit");
        r.Save.Goals.Stats[GoalKind.CreampiesGiven.ToString()] = 24;
        Assert.DoesNotContain("deep_deposit", r.Save.Goals.Achievements);
        Came(r, Me, Carol);
        r.Run(1);
        Assert.Contains("deep_deposit", r.Save.Goals.Achievements);
        Assert.False(TitleCatalog.Find("deep_deposit")!.IsCosmetic);
    }
}
