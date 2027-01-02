namespace Corruption.Core;

/// Everything stored for one local character.
public sealed class CharacterSave
{
    /// Null until the player has done the first-time setup. Nothing earns before that.
    public ProfileSetup? Setup { get; set; }

    public int Level { get; set; } = 1;
    public double Xp { get; set; }

    public double Arousal { get; set; }

    /// When arousal was last accounted for; decay runs from here, which also covers time the plugin wasn't running.
    public DateTime ArousalAnchorUtc { get; set; }
    public DateTime RefractoryUntilUtc { get; set; }

    public HashSet<string> SeenPartners { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> SeenActs { get; set; } = [];

    /// The last verified tick, and how far fading has been applied; both drive corruption fading.
    public DateTime LastVerifiedUtc { get; set; }
    public DateTime FadedThroughUtc { get; set; }

    public int StreakDays { get; set; }

    /// The UTC day of the last verified tick.
    public DateTime LastSceneDayUtc { get; set; }

    public GoalSave Goals { get; set; } = new();

    public bool Paused { get; set; }

    /// Publishes no tag, so other clients see no plugin here. Scenes can't earn while hidden, since nobody can earn back.
    public bool Hidden { get; set; }

    /// Stars from prestiging. Fading never takes them; only a profile reset does.
    public int Prestige { get; set; }

    /// Bonds and bond requests, oldest first, up to <see cref="BondBook.MaxBonds"/>.
    public List<BondEntry> Bonds { get; set; } = [];

    /// From before several bonds: the one bond or request, as a `Name@World` key. Read from older saves, moved into
    /// <see cref="Bonds"/>, and never written again.
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public string? BondWith { get; set; }

    /// From before several bonds: true once both tags named each other.
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool BondFormed { get; set; }

    public Wallet Wallet { get; set; } = new();

    /// Indulgence ranks bought since the last prestige. Prestige and a reset start them over.
    public int IndulgenceRank { get; set; }

    /// Fading is held off until this time, and the decay grace counts from it. Default when never absolved.
    public DateTime AbsolvedUntilUtc { get; set; }

    /// The welcome window version this character finished, 0 before it.
    public int WelcomeVersion { get; set; }

    /// What this character has, for partners aiming a climax. A choice, not progress, so a reset keeps it.
    public Anatomy Anatomy { get; set; }

    /// What the character's worn models last showed they have. Not set until something showed it. It comes before the
    /// choice above, which only stands in while nothing has been seen.
    public Anatomy DetectedAnatomy { get; set; }

    /// What the character has: as seen on them, or else as chosen.
    [System.Text.Json.Serialization.JsonIgnore]
    public Anatomy OwnAnatomy => DetectedAnatomy != Anatomy.NotSet ? DetectedAnatomy : Anatomy;

    /// The role, body label and status tags shown to others, who may ping this character, and whose pings are never shown, as
    /// `Name@World` keys. Choices, not progress, so a reset keeps them.
    public Role Role { get; set; }
    public BodyLabel BodyLabel { get; set; }

    /// Further body labels shown after the one above, for a character that shows more than one.
    public List<BodyLabel> MoreBodyLabels { get; set; } = [];
    public List<string> StatusTags { get; set; } = [];
    public PingConsent PingsFrom { get; set; } = PingConsent.Anyone;
    public HashSet<string> MutedPings { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// What other plugins may do to this character through the API. A choice, not progress, so a reset keeps it.
    public PluginConsent PluginConsent { get; set; } = new();

    /// The longest verified scene, start to last passing check.
    public double LongestSceneSeconds { get; set; }

    /// The most verified seconds in one scene, gaps and pauses left out. For Marathon.
    public double LongestVerifiedSceneSeconds { get; set; }

    /// The most watchers at once during a verified scene. For Crowd Pleaser.
    public int PeakWatchers { get; set; }

    /// The UTC day solo time is counted for, the verified solo seconds spent that day, and extra seconds from Do Not
    /// Disturb Signs that day.
    public DateTime SoloDayUtc { get; set; }
    public double SoloSecondsToday { get; set; }
    public double SoloBonusSecondsToday { get; set; }

    /// Solo climaxes with 3 or more watching. For Caught in the Act.
    public int CaughtInTheAct { get; set; }

    /// Cummy version 5 has been connected for this character, so lick goals can be met.
    public bool HadCummyV5 { get; set; }

    /// Cummy version 6 has been connected for this character, so creampie goals and cravings can be met.
    public bool HadCummyV6 { get; set; }

    /// Slappy & Grabby has been in use as a climax effect for this character, so creampie goals and cravings can be met.
    public bool HadSlappy { get; set; }

    /// Times both holes dripped at once, and creampies refreshed while still dripping. For Both Ways and Seconds.
    public int BothWays { get; set; }

    /// 1 once a scene has used a pussy, an ass and a mouth.
    public int FullService { get; set; }
    public int CreampieRefreshes { get; set; }

    /// Hashes of the partners who've creampied this character, for Well Bred. Hashes, so no names are kept.
    public HashSet<string> CreampiePartners { get; set; } = [];

    /// Partners this character has come inside, as hashes, for Sower.
    public HashSet<string> CreampieGivenPartners { get; set; } = [];

    /// Times this character came inside both holes of one partner in one scene, and inside one who was still full.
    public int GivenBothWays { get; set; }
    public int GivenRefreshes { get; set; }

    /// Times Cummy showed every unblocked part layered, and the face at its top stage. For Head to Toe and Glazed.
    public int HeadToToe { get; set; }
    public int Glazed { get; set; }

    /// Climaxes that released an edge charge, those that released a full one, and the best released, 0 to 1.
    public int ChargedClimaxes { get; set; }
    public int FullChargeClimaxes { get; set; }
    public double BestCharge { get; set; }

    /// The most participants in one scene, and climaxes credited from participants other than the partner.
    public int PeakGroup { get; set; }
    public int GroupClimaxes { get; set; }

    /// Shared moments, the most others in one, and when one last paid.
    public int SharedMoments { get; set; }
    public int PeakShared { get; set; }
    public DateTime LastSharedPaidUtc { get; set; }

    /// Time in the audience of performers on stage: in all, the UTC day it's counted for and that day's seconds, and
    /// hashes of the performers watched, so no names are kept.
    public double AudienceSeconds { get; set; }
    public DateTime AudienceDayUtc { get; set; }
    public double AudienceSecondsToday { get; set; }
    public HashSet<string> Performers { get; set; } = [];

    /// Verified seconds of scenes left before a Hypersexual character stops being Pent Up. 0 when they aren't.
    public double PentUpSecondsLeft { get; set; }

    /// Different Full Moons with a verified tick, and the cycle of the last one counted. For Moon-Touched.
    public int FullMoonsSeen { get; set; }
    public long LastFullMoonCycle { get; set; } = long.MinValue;

    /// Items owned, by id, and items working now.
    public Dictionary<string, int> Inventory { get; set; } = [];
    public Dictionary<string, ActiveEffect> Effects { get; set; } = [];

    public PregnancyState Pregnancy { get; set; } = new();

    /// The last scene's summary, for the Profile page. Null before the first.
    public SceneSummary? LastScene { get; set; }

    /// Each partner's history, keyed `Name@World`.
    public Dictionary<string, PartnerRecord> Partners { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// True once older per-partner scene counts were turned into records.
    public bool PartnersSeeded { get; set; }

    /// Unlocked titles and the equipped one. Prestige keeps them; a reset clears them, bought ones too.
    public TitleSave Titles { get; set; } = new();

    /// From before several bonds: verified scene time with the bonded partner.
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public double BondSeconds { get; set; }

    /// The chosen look per tier, keyed by tier name. Kept through a reset, since it's a choice rather than progress.
    public Dictionary<string, TierVisual> TierVisuals { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// Back to the start, with setup to do again. The pause and hiding stay.
    public void ResetProgress(DateTime now)
    {
        Setup = null;
        LastVerifiedUtc = default;
        FadedThroughUtc = default;
        Level = 1;
        Xp = 0;
        Arousal = 0;
        ArousalAnchorUtc = now;
        RefractoryUntilUtc = default;
        StreakDays = 0;
        LastSceneDayUtc = default;
        LongestVerifiedSceneSeconds = 0;
        PeakWatchers = 0;
        FullMoonsSeen = 0;
        PentUpSecondsLeft = 0;
        SoloDayUtc = default;
        SoloSecondsToday = 0;
        SoloBonusSecondsToday = 0;
        CaughtInTheAct = 0;
        ChargedClimaxes = 0;
        PeakGroup = 0;
        GroupClimaxes = 0;
        SharedMoments = 0;
        PeakShared = 0;
        LastSharedPaidUtc = default;
        AudienceSeconds = 0;
        AudienceDayUtc = default;
        AudienceSecondsToday = 0;
        Performers.Clear();
        FullChargeClimaxes = 0;
        BestCharge = 0;
        HeadToToe = 0;
        Glazed = 0;
        BothWays = 0;
        FullService = 0;
        CreampieRefreshes = 0;
        CreampiePartners.Clear();
        CreampieGivenPartners.Clear();
        GivenBothWays = 0;
        GivenRefreshes = 0;
        LastFullMoonCycle = long.MinValue;
        Goals = new GoalSave();
        SeenPartners.Clear();
        SeenActs.Clear();
        Prestige = 0;
        BondWith = null;
        BondFormed = false;
        BondSeconds = 0;
        Bonds.Clear();
        Wallet = new Wallet();
        IndulgenceRank = 0;
        AbsolvedUntilUtc = default;
        Inventory.Clear();
        Effects.Clear();
        Pregnancy = new PregnancyState();
        LastScene = null;
        Partners.Clear();
        PartnersSeeded = true;
        // Nothing is earned after a reset, so there's nothing to unlock silently either.
        Titles = new TitleSave { Initialized = true };
    }
}

/// progress.json: one save per character, keyed by ContentId.
public sealed class ProgressFile : ISealed
{
    public string Seal { get; set; } = "";

    public Dictionary<string, CharacterSave> Characters { get; set; } = [];

    public CharacterSave ForCharacter(ulong contentId, DateTime now)
    {
        var key = contentId.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (!Characters.TryGetValue(key, out var save))
            Characters[key] = save = new CharacterSave { ArousalAnchorUtc = now };
        return save;
    }
}
