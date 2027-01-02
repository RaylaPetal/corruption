using Corruption.Core;

namespace Corruption.Tests;

/// What the character's worn models show they have comes before the choice in Settings.
public class DetectedAnatomyTests
{
    [Fact]
    public void UntilSomethingIsSeenTheChoiceStands()
    {
        var r = new EngineRig();
        r.Save.Anatomy = Anatomy.Vagina;
        r.Engine.NoteDetectedAnatomy(null);
        Assert.Equal(Anatomy.Vagina, r.Save.OwnAnatomy);
    }

    [Fact]
    public void WhatIsSeenComesBeforeTheChoice()
    {
        var r = new EngineRig();
        r.Save.Anatomy = Anatomy.Vagina;
        r.Engine.NoteDetectedAnatomy(Anatomy.Both);
        Assert.Equal(Anatomy.Both, r.Save.OwnAnatomy);
        Assert.Equal(Anatomy.Vagina, r.Save.Anatomy);
    }

    [Fact]
    public void SeeingNothingLaterKeepsWhatWasSeen()
    {
        var r = new EngineRig();
        r.Engine.NoteDetectedAnatomy(Anatomy.Penis);
        // In clothes nothing shows either way.
        r.Engine.NoteDetectedAnatomy(null);
        Assert.Equal(Anatomy.Penis, r.Save.OwnAnatomy);
    }

    [Fact]
    public void ABodyThatChangesIsSeenAgain()
    {
        var r = new EngineRig();
        r.Engine.NoteDetectedAnatomy(Anatomy.Both);
        r.Engine.NoteDetectedAnatomy(Anatomy.Vagina);
        Assert.Equal(Anatomy.Vagina, r.Save.OwnAnatomy);
    }
}
