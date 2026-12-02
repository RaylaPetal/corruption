using Corruption.Core;

namespace Corruption.Tests;

/// Indulgence ranks: their climbing cost, their XP, and starting over at prestige.
public class IndulgenceTests
{
    private static CharacterSave Ready(long sins) => new() { Setup = new ProfileSetup(), Wallet = { Sins = sins } };

    private static void Wear(CharacterSave save, string title)
    {
        save.Titles.Unlocked.Add(title);
        save.Titles.Equipped = title;
    }

    [Theory]
    [InlineData(0, 300)]
    [InlineData(1, 405)]
    [InlineData(2, 545)]
    [InlineData(5, 1345)]
    public void CostsClimbByAThirdAndABitEachRank(int rank, long cost) => Assert.Equal(cost, Indulgences.Cost(rank));

    [Fact]
    public void BuyingTheFirstRank()
    {
        var save = Ready(500);
        Assert.Null(Indulgences.Buy(save));
        Assert.Equal(1, save.IndulgenceRank);
        Assert.Equal(200, save.Wallet.Sins);
        Assert.Equal(300, save.Wallet.SpentTotal);
        Assert.Equal(405, Indulgences.PriceFor(save));
    }

    [Fact]
    public void NotEnoughSins()
    {
        var save = Ready(200);
        Assert.Equal("You need 100 more Sins for the next Indulgence.", Indulgences.Buy(save));
        Assert.Equal((0, 200L), (save.IndulgenceRank, save.Wallet.Sins));
    }

    [Fact]
    public void NeedsSetup()
    {
        var save = new CharacterSave { Wallet = { Sins = 1000 } };
        Assert.NotNull(Indulgences.Buy(save));
        Assert.Equal(0, save.IndulgenceRank);
    }

    [Fact]
    public void EachRankAddsTwoPercent() => Assert.Equal(1.10, Indulgences.Factor(5), 6);

    [Fact]
    public void TicksCarryTheRank()
    {
        var r = new EngineRig();
        r.Save.IndulgenceRank = 5;
        var plain = new EngineRig();
        r.Run(11);
        plain.Run(11);
        Assert.Equal(1.10, r.Engine.Status.Factors.Indulgence, 6);
        Assert.Equal(plain.Engine.Status.Factors.Total * 1.10, r.Engine.Status.Factors.Total, 6);
    }

    [Fact]
    public void PrestigeStartsThemOver()
    {
        var save = Ready(0);
        save.Level = 100;
        save.IndulgenceRank = 4;
        Assert.True(PrestigeRules.Apply(save, EngineRig.T0, new Balance()));
        Assert.Equal(0, save.IndulgenceRank);
        Assert.Equal(300, Indulgences.PriceFor(save));
    }

    [Fact]
    public void AResetStartsThemOver()
    {
        var save = Ready(0);
        save.IndulgenceRank = 3;
        save.ResetProgress(EngineRig.T0);
        Assert.Equal(0, save.IndulgenceRank);
    }

    [Fact]
    public void FallenAngelTakesAFifthOff()
    {
        var save = Ready(0);
        Wear(save, "shop_fallen_angel");
        Assert.Equal(240, Indulgences.PriceFor(save));
    }

    [Fact]
    public void BigSpenderDoesNotApply()
    {
        var save = Ready(0);
        Wear(save, "big_spender");
        Assert.Equal(300, Indulgences.PriceFor(save));
    }

    [Fact]
    public void TheEngineSaysWhatWasBought()
    {
        var r = new EngineRig();
        r.Save.Wallet.Sins = 300;
        Assert.Null(r.Engine.BuyIndulgence());
        Assert.Contains("Indulgence rank 1 for 300 Sins: scene XP ×1.02 until you prestige.", r.Host.Notes);
    }
}
