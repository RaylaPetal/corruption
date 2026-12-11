using Corruption.Core;

namespace Corruption.Tests;

public class SignalTagTests
{
    private const string Hash = "0123abcd";

    [Theory]
    [InlineData(true, SignalState.None, 0, 0)]
    [InlineData(false, SignalState.Ask, 12, 20)]
    [InlineData(true, SignalState.Run, 9999, 30)]
    [InlineData(false, SignalState.No, 1, 10)]
    [InlineData(false, SignalState.Off, 1, 10)]
    public void RoundTrips(bool close, SignalState state, int ask, int seconds)
    {
        var tag = new SignalTag(Hash, close, state, ask, seconds);
        Assert.Equal(tag, SignalTag.Parse(tag.Format()));
        Assert.True(tag.Format().Length < 40);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("F2|0123abcd|0|a|1|20")]
    [InlineData("F1|0123abcd|0|a|1")]
    [InlineData("F1|0123abcd|0|a|1|20|x")]
    [InlineData("F1|nothash!|0|a|1|20")]
    [InlineData("F1|0123abcd|2|a|1|20")]
    [InlineData("F1|0123abcd|0|z|1|20")]
    [InlineData("F1|0123abcd|0|a|-1|20")]
    [InlineData("F1|0123abcd|0|a|10000|20")]
    [InlineData("F1|0123abcd|0|a|1|15")]
    public void AnythingElseIsNotATag(string? text) => Assert.Null(SignalTag.Parse(text));
}

/// Two players' plans talking through their tags, with a delay between them.
public class FinishPlanTests
{
    private static readonly DateTime T0 = EngineRig.T0;
    private const string A = "Alice A@W";
    private const string B = "Bob B@W";

    private sealed class Pair(int delay = 0, int seedA = 1, int seedB = 2)
    {
        public readonly FinishPlan Alice = new(new Random(seedA)), Bob = new(new Random(seedB));
        public readonly List<(int At, FinishEvent Event)> AliceNews = [], BobNews = [];
        public bool Together = true, BobAllows = true, BobPaused;
        public int Second;
        private readonly List<SignalTag?> fromAlice = [], fromBob = [];
        public DateTime Now => T0.AddSeconds(Second);

        public void Run(int seconds)
        {
            for (var i = 0; i < seconds; i++)
            {
                fromAlice.Add(Alice.Tag(Now));
                fromBob.Add(Bob.Tag(Now));
                var (toBob, toAlice) = (Late(fromAlice), Late(fromBob));
                AliceNews.AddRange(Alice.Update(Now, Together && !BobPaused ? B : null, toAlice, BobPaused).Select(e => (Second, e)));
                BobNews.AddRange(Bob.Update(Now, Together ? A : null, toBob, allowAsks: BobAllows).Select(e => (Second, e)));
                Second++;
            }
        }

        private SignalTag? Late(List<SignalTag?> sent) => sent.Count > delay ? sent[^(delay + 1)] : null;
        public int When(List<(int At, FinishEvent Event)> news, FinishEvent e) => news.Single(n => n.Event == e).At;
    }

    private static Pair Asked(int delay = 0, int seconds = 20)
    {
        var p = new Pair(delay);
        p.Run(1);
        Assert.Null(p.Alice.Ask(p.Now, seconds));
        p.Run(delay + 2);
        Assert.Equal(FinishPhase.Asked, p.Bob.Phase);
        return p;
    }

    [Fact]
    public void AcceptedCountsDownOnBoth()
    {
        var p = Asked();
        Assert.True(p.Bob.Accept(p.Now));
        p.Run(2);
        Assert.Equal((FinishPhase.Counting, FinishPhase.Counting), (p.Alice.Phase, p.Bob.Phase));
        Assert.Equal((20, 20), (p.Alice.Seconds, p.Bob.Seconds));
        p.Run(25);
        Assert.Equal((FinishPhase.Idle, FinishPhase.Idle), (p.Alice.Phase, p.Bob.Phase));
        Assert.Null(p.Alice.Tag(p.Now));
        Assert.Null(p.Bob.Tag(p.Now));
    }

    [Theory]
    [InlineData(10)]
    [InlineData(30)]
    public void AFiveSecondDelayEndsWithinSix(int seconds)
    {
        var p = Asked(5, seconds);
        p.Bob.Accept(p.Now);
        p.Run(60);
        Assert.InRange(p.When(p.AliceNews, FinishEvent.Zero) - p.When(p.BobNews, FinishEvent.Zero), 0, 6);
    }

    [Fact]
    public void RefusedCantAskAgainForHalfAMinute()
    {
        var p = Asked();
        p.Bob.Refuse(p.Now);
        p.Run(2);
        Assert.Contains(p.AliceNews, n => n.Event == FinishEvent.Refused);
        Assert.Contains("said no", p.Alice.Ask(p.Now, 20));
        p.Run(30);
        Assert.Null(p.Alice.Ask(p.Now, 20));
        p.Run(2);
        Assert.Equal(FinishPhase.Asked, p.Bob.Phase);
    }

    [Fact]
    public void NoAnswerEndsAfterThirtySeconds()
    {
        var p = Asked();
        p.Run(35);
        Assert.Equal((FinishPhase.Idle, FinishPhase.Idle), (p.Alice.Phase, p.Bob.Phase));
        Assert.InRange(p.When(p.AliceNews, FinishEvent.NoAnswer), 30, 32);
        Assert.False(p.Bob.Accept(p.Now));
    }

    [Fact]
    public void AnAnswerThatCameTooLateIsCalledOff()
    {
        var p = Asked(12);
        p.Run(17);
        // Alice has given up by the time this reaches her.
        Assert.True(p.Bob.Accept(p.Now));
        p.Run(11);
        Assert.Equal(FinishPhase.Idle, p.Alice.Phase);
        p.Run(40);
        Assert.DoesNotContain(p.AliceNews, n => n.Event == FinishEvent.Started);
    }

    [Fact]
    public void TurnedOffMeansNeverAsked()
    {
        var p = new Pair { BobAllows = false };
        p.Run(1);
        p.Alice.Ask(p.Now, 20);
        p.Run(35);
        Assert.Empty(p.BobNews);
        Assert.Contains(p.AliceNews, n => n.Event == FinishEvent.NoAnswer);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void EitherCanCallItOff(bool alice)
    {
        var p = Asked();
        p.Bob.Accept(p.Now);
        p.Run(8);
        Assert.True((alice ? p.Alice : p.Bob).CallOff(p.Now));
        p.Run(2);
        Assert.Equal((FinishPhase.Idle, FinishPhase.Idle), (p.Alice.Phase, p.Bob.Phase));
        Assert.Contains(alice ? p.BobNews : p.AliceNews, n => n.Event == FinishEvent.CalledOff);
        p.Run(40);
        Assert.DoesNotContain(p.AliceNews.Concat(p.BobNews), n => n.Event == FinishEvent.Zero);
    }

    [Fact]
    public void TakingAnAskBack()
    {
        var p = Asked();
        p.Alice.CallOff(p.Now);
        p.Run(2);
        Assert.Equal(FinishPhase.Idle, p.Bob.Phase);
    }

    [Fact]
    public void AnOldAskSeenAgainIsIgnored()
    {
        var plan = new FinishPlan(new Random(1));
        var ask = new SignalTag("0123abcd", false, SignalState.Ask, 5, 20);
        plan.Update(T0, A, ask);
        plan.Refuse(T0);
        plan.Update(T0.AddSeconds(1), A, null);
        Assert.Empty(plan.Update(T0.AddSeconds(2), A, ask));
        Assert.Equal(FinishPhase.Idle, plan.Phase);
        Assert.NotEmpty(plan.Update(T0.AddSeconds(3), A, ask with { Ask = 6 }));
    }

    [Theory]
    [InlineData(1, 2)]
    [InlineData(2, 1)]
    public void BothAskingAtOnceAgreesOnOne(int seedA, int seedB)
    {
        var p = new Pair(2, seedA, seedB);
        p.Run(1);
        p.Alice.Ask(p.Now, 10);
        p.Bob.Ask(p.Now, 30);
        p.Run(8);
        Assert.Equal((FinishPhase.Counting, FinishPhase.Counting), (p.Alice.Phase, p.Bob.Phase));
        Assert.Equal(p.Alice.Seconds, p.Bob.Seconds);
    }

    [Fact]
    public void ABlinkIsForgivenButALostPartnerEndsIt()
    {
        var p = Asked();
        p.Bob.Accept(p.Now);
        p.Run(3);
        p.Together = false;
        p.Run(2);
        p.Together = true;
        p.Run(1);
        Assert.Equal(FinishPhase.Counting, p.Alice.Phase);
        p.Together = false;
        p.Run(5);
        Assert.Equal(FinishPhase.Idle, p.Alice.Phase);
        Assert.Contains(p.AliceNews, n => n.Event == FinishEvent.Lost);
    }

    [Fact]
    public void APausedPartnerEndsItAtOnce()
    {
        var p = Asked();
        p.Bob.Accept(p.Now);
        p.Run(3);
        p.BobPaused = true;
        p.Run(1);
        Assert.Equal(FinishPhase.Idle, p.Alice.Phase);
    }

    [Fact]
    public void CloseFadesAfterAMinute()
    {
        var p = new Pair(2);
        Assert.False(p.Alice.SetClose(p.Now, true));
        p.Run(1);
        Assert.True(p.Alice.SetClose(p.Now, true));
        p.Run(4);
        Assert.True(p.Bob.PartnerIsClose);
        Assert.Single(p.BobNews, n => n.Event == FinishEvent.PartnerClose);
        p.Run(60);
        Assert.False(p.Bob.PartnerIsClose);
        Assert.Null(p.Alice.Tag(p.Now));
    }
}

public class FinishEngineTests
{
    private static readonly string AliceHash = BondHashes.Of("Alice A@W");

    private static SignalTag FromBob(SignalState state, int ask, bool close = false) => new(AliceHash, close, state, ask, 10);

    private static SignalTag? Sent(EngineRig r) => r.Host.SignalTags.Count == 0 ? null : SignalTag.Parse(r.Host.SignalTags[^1]);

    /// Bob has asked for 10 seconds, with Alice at this arousal.
    private static EngineRig Counting(double arousal)
    {
        var r = new EngineRig();
        r.Run(2);
        r.Save.Arousal = arousal;
        r.BobSignal = FromBob(SignalState.Ask, 7);
        r.Run(1);
        Assert.Equal(FinishPhase.Asked, r.Engine.Finish.Phase);
        Assert.Null(r.Engine.AcceptFinish(r.Now));
        r.BobSignal = FromBob(SignalState.Run, 7);
        return r;
    }

    [Fact]
    public void BothReadyClimaxAtZero()
    {
        var r = Counting(85);
        r.Run(5);
        Assert.Null(r.Engine.LastOwnClimaxUtc);
        Assert.Equal(SignalState.Run, Sent(r)!.Value.State);
        r.Run(6);
        Assert.NotNull(r.Engine.LastOwnClimaxUtc);
        Assert.Null(r.Host.SignalTags[^1]);
    }

    [Fact]
    public void NotReadyIsToldWhy()
    {
        var r = Counting(50);
        r.Run(12);
        Assert.Null(r.Engine.LastOwnClimaxUtc);
        Assert.Contains(r.Host.Notes, n => n.Contains("at least 70"));
    }

    [Fact]
    public void AnAutomaticClimaxWaitsForTheEnd()
    {
        var r = Counting(99);
        var climaxes = 0;
        r.Engine.Climaxed += () => climaxes++;
        r.Run(9);
        Assert.Equal((100, 0), (r.Save.Arousal, climaxes));
        r.Run(3);
        Assert.Equal(1, climaxes);
    }

    [Fact]
    public void CalledOffLetsAHeldClimaxGo()
    {
        var r = Counting(99);
        r.Run(9);
        Assert.Null(r.Engine.LastOwnClimaxUtc);
        r.BobSignal = FromBob(SignalState.Off, 7);
        r.Run(1);
        Assert.NotNull(r.Engine.LastOwnClimaxUtc);
    }

    [Fact]
    public void TheSafewordEndsItWithNoClimax()
    {
        var r = Counting(99);
        r.Run(9);
        r.Engine.Pause();
        Assert.Equal(FinishPhase.Idle, r.Engine.Finish.Phase);
        r.Run(20);
        Assert.Null(r.Engine.LastOwnClimaxUtc);
        Assert.Null(r.Host.SignalTags[^1]);
    }

    [Fact]
    public void ClimaxingEarlyCallsItOff()
    {
        var r = Counting(85);
        r.Run(3);
        Assert.Null(r.Engine.TryManualClimax(r.Now));
        r.Run(1);
        Assert.Equal((SignalState.Off, 7), (Sent(r)!.Value.State, Sent(r)!.Value.Ask));
    }

    [Fact]
    public void ATagForSomeoneElseDoesNothing()
    {
        var r = new EngineRig();
        r.Run(2);
        r.BobSignal = new SignalTag("ffffffff", true, SignalState.Ask, 7, 10);
        r.Run(2);
        Assert.Equal(FinishPhase.Idle, r.Engine.Finish.Phase);
        Assert.False(r.Engine.Finish.PartnerIsClose);
    }

    [Fact]
    public void NeedsAPartner()
    {
        var r = new EngineRig { BobVisible = false };
        r.Run(2);
        Assert.NotNull(r.Engine.AskToFinish(r.Now, 20));
        Assert.NotNull(r.Engine.ToggleClose(r.Now));
        r.Run(2);
        Assert.Empty(r.Host.SignalTags);
    }

    [Fact]
    public void TheTagIsOnlyWrittenWhenItChangesAndGoesWhenHidden()
    {
        var r = new EngineRig();
        r.Run(2);
        Assert.Null(r.Engine.ToggleClose(r.Now));
        r.Run(20);
        Assert.Single(r.Host.SignalTags);
        Assert.Equal(BondHashes.Of(r.Bob.Key), Sent(r)!.Value.TargetHash);
        r.Engine.SetHidden(true);
        r.Run(1);
        Assert.Equal(2, r.Host.SignalTags.Count);
        Assert.Null(r.Host.SignalTags[^1]);
    }

    [Fact]
    public void ABondedPairIsPaidOnceAsUsual()
    {
        var r = Counting(85);
        r.Save.BondWith = r.Bob.Key;
        r.Save.BondFormed = true;
        r.BobExtra = new ExtraTag(0, BondHashes.Of(r.SelfKey!));
        r.Save.BondSeconds = BondLevels.Thresholds[BondLevels.TogetherLevel - 1];
        r.Run(8);
        r.BobClimaxes();
        r.BobSignal = null;
        r.Run(30);
        Assert.Equal(1, r.Save.Goals.Stats.GetValueOrDefault(nameof(GoalKind.ClimaxesTogether)));
    }
}
