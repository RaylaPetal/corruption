using Corruption.Core;

namespace Corruption.Tests;

public class BodyExclusionTests
{
    [Theory]
    [InlineData(1, 1, Exclusion.None)]
    [InlineData(4, 8, Exclusion.None)]
    [InlineData(3, 3, Exclusion.Lalafell)]
    [InlineData(3, 1, Exclusion.Lalafell)]
    [InlineData(4, 3, Exclusion.Lalafell)]
    [InlineData(null, 3, Exclusion.Lalafell)]
    [InlineData(null, 1, Exclusion.Unreadable)]
    [InlineData(0, 1, Exclusion.Unreadable)]
    [InlineData(1, 0, Exclusion.Unreadable)]
    public void EitherRaceCounts(int? drawn, int own, Exclusion expected)
        => Assert.Equal(expected, BodyExclusion.Of((byte?)drawn, (byte)own));

    /// Two minutes into a scene, then a Lalafell.
    private static EngineRig Changed(Exclusion exclusion = Exclusion.Lalafell)
    {
        var r = new EngineRig();
        r.Save.PluginConsent.Allowed = true;
        r.Run(120);
        r.Exclusion = exclusion;
        r.Run(1);
        return r;
    }

    [Fact]
    public void ASceneEndsAndTheTagsComeDown()
    {
        var r = Changed();
        Assert.False(r.Engine.IsVerified);
        Assert.Equal(SceneFailure.Lalafell, r.Engine.Status.Failure);
        Assert.Equal(SceneState.Idle, r.Engine.Status.State);
        Assert.Single(r.Host.Scenes);
        Assert.Null(r.Host.Tags[^1]);
        Assert.Null(r.Host.ExtraTags[^1]);
        Assert.Null(r.Host.BodyTags[^1]);
        Assert.Null(r.Host.TitleTags[^1]);
        Assert.Null(r.Host.PersonaTags[^1]);
        Assert.Null(r.Engine.SelfKey);
    }

    [Fact]
    public void NothingIsEarned()
    {
        var r = Changed();
        var (xp, arousal, sins) = (r.Save.Xp, r.Save.Arousal, r.Save.Wallet.Sins);
        r.BobClimaxes();
        r.Run(300);
        Assert.Equal((xp, arousal, sins), (r.Save.Xp, r.Save.Arousal, r.Save.Wallet.Sins));
        Assert.Empty(r.Host.Layers);
        Assert.Empty(r.Host.Creampies);
    }

    [Fact]
    public void NotAloneEither()
    {
        var r = new EngineRig { BobVisible = false, Exclusion = Exclusion.Lalafell };
        r.Act = new ActEntry { ModDirectory = "m", Option = "o", EmoteMode = 50, Solo = true };
        r.Run(60);
        Assert.Equal(0, r.Save.Xp);
        Assert.Equal(0, r.Save.Arousal);
    }

    [Fact]
    public void ClimaxAndLickAreRefused()
    {
        var r = Changed();
        r.Save.Arousal = 90;
        Assert.Contains("Lalafell", r.Engine.TryManualClimax(r.Now));
        Assert.Contains("Lalafell", r.Engine.TryLickClean(r.Now));
        Assert.Equal(90, r.Save.Arousal);
    }

    [Fact]
    public void ARedrawStopsEarningButKeepsTheTags()
    {
        var r = Changed(Exclusion.Unreadable);
        Assert.False(r.Engine.IsVerified);
        Assert.NotNull(r.Host.Tags[^1]);
        Assert.Empty(r.Host.Scenes);
        Assert.NotNull(r.Engine.SelfKey);
        r.Exclusion = Exclusion.None;
        r.Run(1);
        Assert.True(r.Engine.IsVerified);
        Assert.Empty(r.Host.Scenes);
    }

    [Fact]
    public void ChangingBackBringsEverythingBack()
    {
        var r = Changed();
        r.Save.Level = 30;
        r.Save.Titles.Equipped = "x";
        r.Now = r.Now.AddDays(7);
        r.Run(5);
        r.Exclusion = Exclusion.None;
        r.Run(1);
        Assert.Equal(30, r.Save.Level);
        Assert.Equal("x", r.Save.Titles.Equipped);
        Assert.NotNull(r.Host.LastTag);
        // A week's decay, as after a logout.
        Assert.Equal(0, r.Save.Arousal);
    }

    [Fact]
    public void PluginsGetTheirOwnAnswer()
    {
        var r = Changed();
        Assert.Equal(ApiOutcomes.Excluded, r.Engine.AddArousalFromPlugin(r.Now, 10, "P"));
        Assert.Equal(ApiOutcomes.Excluded, r.Engine.ClimaxFromPlugin(r.Now, "P"));
        Assert.Equal(ApiOutcomes.Excluded, r.Engine.SetForceCreampieFromPlugin(r.Now, true, "P"));
        Assert.Equal(ApiOutcomes.Ok, r.Engine.SetForceCreampieFromPlugin(r.Now, false, "P"));
        Assert.Equal(ApiOutcomes.Excluded, r.Engine.BreedFromPlugin(r.Now, r.Bob, "P"));
        Assert.False(ApiSnapshots.Profile(r.Save, r.Engine.SelfKey, r.Balance).Ready);
    }

    [Fact]
    public void ALalafellCantBreedOrCreampieAnyone()
    {
        var r = new EngineRig(new FixedRandom(0), new Balance().WithoutMoon());
        PregnancyBook.Enable(r.Save.Pregnancy, true, false, 5, r.Now);
        r.Save.PluginConsent.Allowed = true;
        r.Playing = false;
        r.Run(2);
        r.Host.ExcludedPlayers.Add(r.Bob.Key);
        Assert.Equal(ApiOutcomes.Excluded, r.Engine.BreedFromPlugin(r.Now, r.Bob, "P"));
        Assert.Equal(0, r.Engine.BreedChanceFor(r.Now, r.Bob));
        r.Engine.CreampieFromCummy(r.Bob, CreampieAim.Pussy, r.Now);
        Assert.False(PregnancyBook.IsPregnant(r.Save.Pregnancy));
    }
}
