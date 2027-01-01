using Corruption.Core;

namespace Corruption.Tests;

public class PregnancyVisualTests
{
    private static TierVisual Mod(string directory, string? size = null)
    {
        var mod = new TierVisual { Kind = VisualKind.Penumbra, ModDirectory = directory, Name = directory };
        if (size is not null) mod.Options["Size"] = size;
        return mod;
    }

    private static TierVisual Design(string name) => new() { Kind = VisualKind.Glamourer, DesignId = Guid.NewGuid(), Name = name };

    [Fact]
    public void ASetHoldsOneDesignAndSeveralMods()
    {
        var set = VisualSet.WithMod(VisualSet.WithMod(VisualSet.WithDesign(null, Design("glam")), Mod("belly", "Large")), Mod("glow"));
        Assert.Equal(["glam", "belly", "glow"], VisualSet.Parts(set).Select(p => p.Name));
        Assert.Equal("Design: glam + Mod: belly (Large) + Mod: glow", VisualSet.Describe(set));
    }

    [Fact]
    public void AnotherDesignReplacesTheFirstAndKeepsTheMods()
    {
        var set = VisualSet.WithMod(VisualSet.WithDesign(null, Design("old")), Mod("belly"));
        set = VisualSet.WithDesign(set, Design("new"));
        Assert.Equal(["new", "belly"], VisualSet.Parts(set).Select(p => p.Name));
        Assert.Equal(["belly"], VisualSet.Parts(VisualSet.WithDesign(set, null)).Select(p => p.Name));
    }

    [Fact]
    public void TheSameModAgainOnlyChangesItsOptions()
    {
        var set = VisualSet.WithMod(VisualSet.WithMod(null, Mod("belly", "Small")), Mod("glow"));
        set = VisualSet.WithMod(set, Mod("belly", "Large"));
        Assert.Equal("Mod: belly (Large) + Mod: glow", VisualSet.Describe(set));
    }

    [Fact]
    public void TakingTheLastPartOffLeavesNothing()
    {
        var set = VisualSet.WithMod(null, Mod("belly"));
        Assert.Null(VisualSet.WithoutMod(set, "belly"));
        Assert.Equal("Nothing", VisualSet.Describe(null));
    }

    [Fact]
    public void SetsAreTheSameOnlyWithTheSameParts()
    {
        var a = VisualSet.WithMod(VisualSet.WithMod(null, Mod("belly", "Large")), Mod("glow"));
        Assert.True(a!.SameAs(VisualSet.WithMod(VisualSet.WithMod(null, Mod("belly", "Large")), Mod("glow"))));
        Assert.False(a.SameAs(VisualSet.WithMod(null, Mod("belly", "Large"))));
        Assert.False(a.SameAs(VisualSet.WithMod(VisualSet.WithMod(null, Mod("belly", "Small")), Mod("glow"))));
    }

    [Fact]
    public void AChoiceSavedBeforeSetsIsASetOfOne()
    {
        var old = System.Text.Json.JsonSerializer.Deserialize<TierVisual>("{\"Kind\":1,\"ModDirectory\":\"belly\",\"Name\":\"Belly\",\"Options\":{\"Size\":\"Large\"}}")!;
        Assert.Equal("Mod: Belly (Large)", VisualSet.Describe(old));
    }

    [Fact]
    public void ASetSurvivesSavingAndLoading()
    {
        var set = VisualSet.WithMod(VisualSet.WithDesign(null, Design("glam")), Mod("belly", "Large"))!;
        var back = System.Text.Json.JsonSerializer.Deserialize<TierVisual>(System.Text.Json.JsonSerializer.Serialize(set))!;
        Assert.True(set.SameAs(back));
    }

    private static readonly DateTime T0 = EngineRig.T0;

    private static CharacterSave Pregnant()
    {
        var save = new CharacterSave { Setup = new ProfileSetup(), Level = 30 };
        PregnancyBook.Enable(save.Pregnancy, true, false, 4, T0);
        KnownPregnancy.Conceive(save.Pregnancy, T0, "Bob B@W");
        save.Pregnancy.Visuals[PregnancyVisualPlan.BellyKey] = new TierVisual { Kind = VisualKind.Penumbra, ModDirectory = "belly", Options = { ["Size"] = "Medium" } };
        save.Pregnancy.BellyProfiles["Second"] = new BellyProfile("id-2", "Second bump");
        save.Pregnancy.BellyProfiles["Third"] = new BellyProfile("id-3", "Third bump");
        save.TierVisuals["Tempted"] = new TierVisual { Name = "tempted" };
        return save;
    }

    [Fact]
    public void TheBellyGoesAlongsideTheTier()
    {
        var save = Pregnant();
        Assert.Equal("belly", PregnancyVisualPlan.Wanted(save, T0.AddDays(7), false)!.ModDirectory);
        Assert.Equal("tempted", TierVisualPlan.Wanted(save, false)!.Name);
    }

    [Fact]
    public void TheCustomizePlusProfileFollowsTheTrimester()
    {
        var save = Pregnant();
        Assert.Null(BellyProfilePlan.Wanted(save, T0.AddDays(2), false));
        Assert.Equal("id-2", BellyProfilePlan.Wanted(save, T0.AddDays(7), false)!.Id);
        Assert.Equal("id-3", BellyProfilePlan.Wanted(save, T0.AddDays(12), false)!.Id);
    }

    [Fact]
    public void NoProfileAtBirthOrWhilePausedWithRemoval()
    {
        var save = Pregnant();
        save.Paused = true;
        Assert.NotNull(BellyProfilePlan.Wanted(save, T0.AddDays(7), false));
        Assert.Null(BellyProfilePlan.Wanted(save, T0.AddDays(7), true));
        save.Paused = false;
        PregnancyBook.Update(save.Pregnancy, T0.AddDays(15));
        Assert.Null(BellyProfilePlan.Wanted(save, T0.AddDays(15), false));
    }

    [Fact]
    public void NoProfileWhileSecret()
    {
        var save = new CharacterSave { Setup = new ProfileSetup(), Level = 30 };
        PregnancyBook.Enable(save.Pregnancy, true, false, 4, T0);
        PregnancyBook.Conceive(save.Pregnancy, T0, "Bob B@W");
        save.Pregnancy.BellyProfiles["First"] = new BellyProfile("id-1", "First bump");
        Assert.Null(BellyProfilePlan.Wanted(save, T0.AddHours(1), false));
        PregnancyBook.Confirm(save.Pregnancy, T0.AddHours(1));
        Assert.Equal("id-1", BellyProfilePlan.Wanted(save, T0.AddHours(1), false)!.Id);
    }

    [Fact]
    public void OffAtBirthAndWhenTurnedOff()
    {
        var save = Pregnant();
        PregnancyBook.Update(save.Pregnancy, T0.AddDays(15));
        Assert.Null(PregnancyVisualPlan.Wanted(save, T0.AddDays(15), false));

        var other = Pregnant();
        PregnancyBook.Disable(other.Pregnancy);
        Assert.Null(PregnancyVisualPlan.Wanted(other, T0.AddDays(7), false));
    }

    [Fact]
    public void RemovedWhilePausedWhenChosen()
    {
        var save = Pregnant();
        save.Paused = true;
        Assert.NotNull(PregnancyVisualPlan.Wanted(save, T0.AddDays(7), false));
        Assert.Null(PregnancyVisualPlan.Wanted(save, T0.AddDays(7), true));
    }
}

public class PregnancyBellyTests
{
    private static readonly DateTime T0 = EngineRig.T0;

    private static CharacterSave WithBelly(bool confirmed = true)
    {
        var save = new CharacterSave { Setup = new ProfileSetup(), Level = 30 };
        PregnancyBook.Enable(save.Pregnancy, true, false, 4, T0);
        if (confirmed) KnownPregnancy.Conceive(save.Pregnancy, T0, "Bob B@W");
        else PregnancyBook.Conceive(save.Pregnancy, T0, "Bob B@W");
        save.Pregnancy.Visuals[PregnancyVisualPlan.BellyKey] = new TierVisual { Kind = VisualKind.Penumbra, ModDirectory = "belly" };
        save.Pregnancy.Visuals["Second"] = new TierVisual { Kind = VisualKind.Penumbra, ModDirectory = "second" };
        return save;
    }

    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(12)]
    public void BellyAllPregnancy(int day)
        => Assert.Equal("belly", PregnancyVisualPlan.Wanted(WithBelly(), T0.AddDays(day), false)!.ModDirectory);

    [Fact]
    public void ALookSavedForATrimesterIsNoLongerApplied()
    {
        var save = WithBelly();
        save.Pregnancy.Visuals.Remove(PregnancyVisualPlan.BellyKey);
        Assert.Null(PregnancyVisualPlan.Wanted(save, T0.AddDays(7), false));
    }

    [Fact]
    public void NoBellyWhileSecret()
        => Assert.Null(PregnancyVisualPlan.Wanted(WithBelly(confirmed: false), T0.AddDays(7), false));

    [Fact]
    public void NoBellyAfterBirthOrTurningOff()
    {
        var born = WithBelly();
        PregnancyBook.Update(born.Pregnancy, T0.AddDays(15));
        Assert.Null(PregnancyVisualPlan.Wanted(born, T0.AddDays(15), false));

        var off = WithBelly();
        PregnancyBook.Disable(off.Pregnancy);
        Assert.Null(PregnancyVisualPlan.Wanted(off, T0.AddDays(7), false));
    }

    [Fact]
    public void BellyRemovedWhilePausedWhenChosen()
    {
        var save = WithBelly();
        save.Paused = true;
        Assert.NotNull(PregnancyVisualPlan.Wanted(save, T0.AddDays(7), false));
        Assert.Null(PregnancyVisualPlan.Wanted(save, T0.AddDays(7), true));
    }
}

public class PregnancyMoodleTests
{
    private static MoodlesInput Base => new(true, 0, 0, false, 0, false, false, false);

    [Fact]
    public void PregnancyStatuses()
    {
        var plan = MoodlesPlan.Plan(Base with { Trimester = 2, Craving = true, Unsatisfied = true });
        Assert.Equal(2, plan[MoodleKind.Pregnant]);
        Assert.True(plan.ContainsKey(MoodleKind.Craving));
        Assert.True(plan.ContainsKey(MoodleKind.Unsatisfied));
    }

    [Fact]
    public void InLabourReplacesPregnant()
    {
        var plan = MoodlesPlan.Plan(Base with { Trimester = 3, Labour = true });
        Assert.Equal(1, plan[MoodleKind.InLabour]);
        Assert.False(plan.ContainsKey(MoodleKind.Pregnant));

        var p = Expecting.State(14, EngineRig.T0);
        Assert.False(MoodlesPlan.WithPregnancy(Base, p, EngineRig.T0).Labour);
        Labour.Start(p, 300);
        Assert.True(MoodlesPlan.WithPregnancy(Base, p, EngineRig.T0).Labour);
        PregnancyBook.Disable(p);
        Assert.False(MoodlesPlan.WithPregnancy(Base, p, EngineRig.T0).Labour);
    }

    [Fact]
    public void FertileAndRecovering()
    {
        Assert.True(MoodlesPlan.Plan(Base with { Fertile = true }).ContainsKey(MoodleKind.Fertile));
        Assert.True(MoodlesPlan.Plan(Base with { Recovering = true }).ContainsKey(MoodleKind.Recovering));
    }

    [Fact]
    public void HiddenShowsNoPregnancy()
        => Assert.Empty(MoodlesPlan.Plan(Base with { Visible = false, Trimester = 3, Fertile = true }));

    [Theory]
    [InlineData("Bob Smith", "Carrying Bob Smith's child.")]
    [InlineData(" Bob Smith ", "Carrying Bob Smith's child.")]
    [InlineData(null, "Carrying a child.")]
    [InlineData("", "Carrying a child.")]
    [InlineData("  ", "Carrying a child.")]
    public void PregnantDescriptionNamesTheFather(string? father, string expected)
        => Assert.Equal(expected, MoodlesPlan.PregnantDescription(father));

    private static PregnancyState Carrier()
    {
        var p = new PregnancyState();
        PregnancyBook.Enable(p, true, false, 4, EngineRig.T0);
        return p;
    }

    [Fact]
    public void FatherIsTheNameWithoutTheWorld()
    {
        var p = Carrier();
        KnownPregnancy.Conceive(p, EngineRig.T0, "Bob Smith@Balmung");
        var input = MoodlesPlan.WithPregnancy(Base, p, EngineRig.T0.AddDays(1));
        Assert.Equal("Bob Smith", input.Father);
        Assert.DoesNotContain("Balmung", MoodlesPlan.PregnantDescription(input.Father));
    }

    [Fact]
    public void BareFatherNameFromAPlugin()
    {
        var p = Carrier();
        KnownPregnancy.Conceive(p, EngineRig.T0, "Bob Smith");
        Assert.Equal("Bob Smith", MoodlesPlan.WithPregnancy(Base, p, EngineRig.T0.AddDays(1)).Father);
    }

    [Fact]
    public void EmptyFatherKeyGivesNoName()
    {
        var p = Carrier();
        KnownPregnancy.Conceive(p, EngineRig.T0, "");
        Assert.Null(MoodlesPlan.WithPregnancy(Base, p, EngineRig.T0.AddDays(1)).Father);
    }

    [Fact]
    public void SecretPregnancyShowsNoFather()
    {
        var p = Carrier();
        PregnancyBook.Conceive(p, EngineRig.T0, "Bob Smith@Balmung");
        var input = MoodlesPlan.WithPregnancy(Base, p, EngineRig.T0.AddDays(1));
        Assert.Null(input.Father);
        Assert.False(MoodlesPlan.Plan(input).ContainsKey(MoodleKind.Pregnant));
    }
}
