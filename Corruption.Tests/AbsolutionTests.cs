using Corruption.Core;

namespace Corruption.Tests;

/// Absolution: holding fading off, stacking to its cap, and the grace counting from its end.
public class AbsolutionTests
{
    private static readonly DateTime T0 = EngineRig.T0;
    private static readonly Balance B = new();

    /// A level 30 Normal-decay character whose last scene was at <see cref="T0"/>.
    private static CharacterSave Normal(long sins = 1000)
        => new() { Level = 30, Xp = 1000, Setup = new ProfileSetup { Decay = DecayMode.Normal }, LastVerifiedUtc = T0, Wallet = { Sins = sins } };

    private static double OneDay => 0.05 * Progression.XpToNext(30, B);

    [Fact]
    public void BuyingAbsolvesForThreeDays()
    {
        var save = Normal(300);
        Assert.Null(Absolution.Buy(save, T0));
        Assert.Equal(100, save.Wallet.Sins);
        Assert.Equal(200, save.Wallet.SpentTotal);
        Assert.Equal(T0.AddDays(3), save.AbsolvedUntilUtc);
        Assert.True(Absolution.IsActive(save, T0.AddDays(2)));
    }

    [Fact]
    public void AwayFiveDaysNothingFades()
    {
        var save = Normal();
        Absolution.Buy(save, T0);
        Assert.False(Progression.IsFading(save, T0.AddDays(5)));
        Assert.False(Progression.ApplyFading(save, T0.AddDays(5), B));
        Assert.Equal(1000, save.Xp);
    }

    [Fact]
    public void AwayEightDaysTwoDaysFade()
    {
        var save = Normal();
        Absolution.Buy(save, T0);
        Progression.ApplyFading(save, T0.AddDays(8), B);
        Assert.Equal(1000 - 2 * OneDay, save.Xp, 6);
    }

    [Fact]
    public void StackingAddsThreeDaysToWhatsLeft()
    {
        var save = Normal();
        Absolution.Buy(save, T0);
        Assert.Null(Absolution.Buy(save, T0.AddDays(1)));
        Assert.Equal(T0.AddDays(6), save.AbsolvedUntilUtc);
    }

    [Fact]
    public void ItCantReachPastFourteenDays()
    {
        var save = Normal();
        for (var i = 0; i < 4; i++) Assert.Null(Absolution.Buy(save, T0));
        Assert.Equal(T0.AddDays(12), save.AbsolvedUntilUtc);
        var sins = save.Wallet.Sins;
        Assert.Equal("Absolution can't reach past 14 days.", Absolution.Buy(save, T0));
        Assert.Equal((T0.AddDays(12), sins), (save.AbsolvedUntilUtc, save.Wallet.Sins));
    }

    [Fact]
    public void NotEnoughSins()
    {
        var save = Normal(150);
        Assert.Equal("You need 50 more Sins for Absolution.", Absolution.Buy(save, T0));
        Assert.Equal(default, save.AbsolvedUntilUtc);
    }

    [Fact]
    public void NotOfferedWithDecayOff()
    {
        var save = Normal();
        save.Setup!.Decay = DecayMode.Off;
        Assert.False(Absolution.Offered(save));
        Assert.NotNull(Absolution.Buy(save, T0));
        Assert.Equal(1000, save.Wallet.Sins);
    }

    [Fact]
    public void BoughtWhileFadingAppliesWhatsOwedThenHoldsIt()
    {
        var r = new EngineRig();
        var save = r.Save;
        save.Setup!.Decay = DecayMode.Normal;
        (save.Level, save.Xp, save.LastVerifiedUtc, save.Wallet.Sins) = (30, 1000, T0, 200);

        Assert.Null(r.Engine.BuyAbsolution(T0.AddDays(5)));
        Assert.Equal(1000 - 2 * OneDay, save.Xp, 6);
        Assert.Equal(T0.AddDays(8), save.AbsolvedUntilUtc);

        // The grace starts over when it ends, on day 8, so nothing fades until day 11.
        Assert.False(Progression.ApplyFading(save, T0.AddDays(10.9), B));
        Assert.Equal(1000 - 2 * OneDay, save.Xp, 6);
        Progression.ApplyFading(save, T0.AddDays(12), B);
        Assert.Equal(1000 - 3 * OneDay, save.Xp, 6);
    }

    [Fact]
    public void TheProfileCountsIt()
    {
        var save = Normal();
        save.Goals.Stats[nameof(GoalKind.SceneSeconds)] = 60;
        var now = T0.AddHours(1);
        save.AbsolvedUntilUtc = now.AddDays(2);
        var times = ProfileTimers.Compute(save, now);
        Assert.Equal(TimeSpan.FromDays(2), times.AbsolvedFor);
        Assert.Equal(TimeSpan.FromDays(5), times.UntilDecay);
    }

    [Fact]
    public void AResetEndsIt()
    {
        var save = Normal();
        Absolution.Buy(save, T0);
        save.ResetProgress(T0);
        Assert.False(Absolution.IsActive(save, T0));
    }

    [Fact]
    public void PrestigeKeepsIt()
    {
        var save = Normal();
        Absolution.Buy(save, T0);
        save.Level = 100;
        Assert.True(PrestigeRules.Apply(save, T0, B));
        Assert.True(Absolution.IsActive(save, T0));
    }
}
