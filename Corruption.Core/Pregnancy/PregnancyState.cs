namespace Corruption.Core;

/// A birth, kept for the Profile's family record.
public sealed class BirthRecord
{
    public DateTime BornUtc { get; set; }
    public DateTime ConceivedUtc { get; set; }

    /// The father as `Name@World`.
    public string FatherKey { get; set; } = "";

    /// The children born, one or two. Empty for a birth from before children were kept, which was one child.
    public List<ChildRecord> Children { get; set; } = [];

    [System.Text.Json.Serialization.JsonIgnore]
    public int ChildCount => Math.Max(1, Children.Count);

    /// What the pregnancy's Nurture earned, and the Nurture it was born with.
    public BirthOutcome Outcome { get; set; }
    public double Nurture { get; set; }

    /// Labour: pushes counted, contractions that closed with no push, whether the last push ended it rather than time,
    /// and who was close (<see cref="Labour.Alone"/>, Someone or Close).
    public int Pushes { get; set; }
    public int Missed { get; set; }
    public bool PushedOut { get; set; }
    public int Companion { get; set; }
}

/// One character's opt-in pregnancy: roles, cycle and any pregnancy, all as timestamps so offline time counts.
/// Stored in the save.
public sealed class PregnancyState
{
    public bool Enabled { get; set; }
    public bool CanCarry { get; set; }
    public bool CanBreed { get; set; }

    /// The player's own conception chance multiplier from Settings, 0.1 to 5. 1 is the normal chance.
    public double ChanceFactor { get; set; } = 1;

    /// "Partners without Corruption can get me pregnant": a partner with no body tag counts as able to breed.
    public bool AllowUntaggedBreeders { get; set; }

    /// "Anal creampies can get me pregnant": a creampie in the ass rolls for conception as one in the pussy does.
    public bool AnalCanConceive { get; set; }

    /// Day 1 of the current cycle.
    public DateTime CycleStartUtc { get; set; }

    /// Set while pregnant.
    public DateTime? ConceivedUtc { get; set; }
    public DateTime? DueUtc { get; set; }

    /// The father as `Name@World`, while pregnant.
    public string? FatherKey { get; set; }

    /// When the pregnancy was confirmed, by a test or by showing. Null while it's still secret.
    public DateTime? ConfirmedUtc { get; set; }

    /// What started the pregnancy: "scene" or the name of the plugin whose Breed did.
    public string? ConceivedSource { get; set; }

    /// The save format, for one-time migrations. 0 is a save from before pregnancies could be secret.
    public int Version { get; set; }

    /// After a birth, until this time. Default when not recovering.
    public DateTime RecoveryUntilUtc { get; set; }

    public int Conceptions { get; set; }
    public int Births { get; set; }

    /// Every birth, oldest first.
    public List<BirthRecord> BirthLog { get; set; } = [];

    /// Times this player was told they fathered a child.
    public int Fathered { get; set; }

    /// The children of the current pregnancy, rolled at conception and shown from the birth. Null when not pregnant, or
    /// for a pregnancy from before children were kept, which is one child.
    public List<ChildRecord>? Expecting { get; set; }

    /// Children born, counting each twin.
    [System.Text.Json.Serialization.JsonIgnore]
    public int ChildrenBorn => BirthLog.Sum(b => b.ChildCount);

    /// Children each carrier's pregnancy was credited to this player for, while those carriers stay pregnant.
    public Dictionary<string, int> ToldChildren { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// "Lactation after a birth" and "Show milk through Slappy & Grabby", from Settings.
    public bool LactationEnabled { get; set; } = true;
    public bool ShowMilk { get; set; } = true;

    /// Who else may milk this character.
    public MilkConsent MilkedBy { get; set; } = MilkConsent.Partners;

    /// Whether milking by hand has Slappy & Grabby put the hands on the chest for a moment.
    public bool GropeOnMilk { get; set; } = true;

    /// Lactation: the birth it started from, when it ends, and when the milk was last emptied, which the level counts
    /// from. All default when not lactating.
    public DateTime LactationStartUtc { get; set; }
    public DateTime LactatingUntilUtc { get; set; }
    public DateTime MilkEmptiedUtc { get; set; }

    /// The UTC day lactation was last looked at, and the last day with a milking in it.
    public string MilkDay { get; set; } = "";
    public string LastMilkedDay { get; set; } = "";

    /// A day ended full and unmilked: arousal builds slower until the next milking.
    public bool Aching { get; set; }

    /// Times milked, times a partner was milked in a scene with this player, and who milked this player last.
    public int Milkings { get; set; }
    public int MilkingsGiven { get; set; }
    public string? LastMilkedBy { get; set; }

    /// Today's craving while pregnant.
    public string CravingDay { get; set; } = "";
    public CravingKind? Craving { get; set; }
    public bool CravingMet { get; set; }
    public bool Unsatisfied { get; set; }

    /// Scene time toward a "ten minutes" craving today.
    public double CravingSeconds { get; set; }

    /// Carriers this player has been told they fathered, while those carriers stay pregnant.
    public HashSet<string> ToldFather { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// Nurture: the care a confirmed pregnancy has had, 0 to 100. Cleared when the pregnancy ends.
    public double Nurture { get; set; }

    /// The UTC day the counts below are for.
    public string NurtureDay { get; set; } = "";
    public int SceneNurtureToday { get; set; }
    public double CloseSceneSecondsToday { get; set; }
    public double OtherSceneSecondsToday { get; set; }
    public int RubsToday { get; set; }
    public HashSet<string> RubbedByToday { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public int KicksToday { get; set; }

    /// The last day the carrier rubbed their own belly, and the last day a queasy morning settled.
    public string SelfRubDay { get; set; } = "";
    public string SettledDay { get; set; } = "";

    /// Kicks this pregnancy and when the last one was.
    public int Kicks { get; set; }
    public DateTime LastKickUtc { get; set; }

    /// Totals that outlast a pregnancy: kicks of this character's babies, other players' kicks felt, belly rubs given
    /// and had.
    public int KicksTotal { get; set; }
    public int KicksFelt { get; set; }
    public int RubsGiven { get; set; }
    public int RubsReceived { get; set; }

    /// The trimesters a check-up was had in, this pregnancy.
    public HashSet<string> CheckUps { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// Told that the milk is coming in, this pregnancy.
    public bool MilkComingTold { get; set; }

    /// Who else may rub this character's belly: nobody, their scene partner with bonded partners and the father, or
    /// anyone standing close.
    public MilkConsent RubbedBy { get; set; } = MilkConsent.Partners;

    /// Whether a birth comes with labour. Off, the baby is simply born when it's due, as before labour existed.
    public bool LabourEnabled { get; set; } = true;

    /// Whether a push in labour asks Slappy & Grabby for its squirt, which strains the body with it.
    public bool ShowPush { get; set; } = true;

    /// Labour. Seconds left is null when not in labour, and counts only time logged in.
    public double? LabourSecondsLeft { get; set; }
    public double LabourSeconds { get; set; }
    public int LabourPushes { get; set; }
    public int LabourMissed { get; set; }
    public int LabourContraction { get; set; }
    public int LabourPushedContraction { get; set; } = -1;
    public int LabourCompanion { get; set; }
    public bool LabourPushedOut { get; set; }

    /// The whole-pregnancy belly, keyed Belly. Older saves may also hold a look per trimester, which is no longer applied.
    public Dictionary<string, TierVisual> Visuals { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// The Customize+ profile chosen per trimester, keyed First, Second and Third.
    public Dictionary<string, BellyProfile> BellyProfiles { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// The Customize+ profile Corruption switched on and still has to switch off, by its id. Null for none.
    public string? AppliedBellyProfile { get; set; }
}
