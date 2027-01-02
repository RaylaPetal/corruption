using System.Text.Json;

namespace Corruption.Core;

/// Every tunable constant. Ships as balance.json; these defaults apply when that file is missing or invalid.
public sealed class Balance
{
    public double TickXp { get; set; } = 6;
    public double ArousalPerTick { get; set; } = 1.5;

    public double XpPerOwnTier { get; set; } = 0.05;
    public double XpPerPartnerTierAbove { get; set; } = 0.1;
    public double PartnerFactorCap { get; set; } = 1.3;
    public double XpPerWatcher { get; set; } = 0.1;
    public double WatcherFactorCap { get; set; } = 1.5;
    public double XpPerStreakDay { get; set; } = 0.05;
    public double StreakFactorCap { get; set; } = 1.3;
    public double BondedFactor { get; set; } = 1.25;
    public double DevotedBondFactor { get; set; } = 1.35;
    public double InTuneArousalFactor { get; set; } = 1.1;
    public double TogetherSeconds { get; set; } = 30;
    public double TogetherXp { get; set; } = 60;
    public double MinimumRefractorySeconds { get; set; } = 15;
    public double XpPerLayerWorn { get; set; } = 0.03;
    public double MarkedFactorCap { get; set; } = 1.3;

    /// The least layer stages the marked factor counts while Slappy & Grabby reports fluid on or in the character.
    public int SlappyMarkedStages { get; set; } = 3;
    public double XpPerStar { get; set; } = 0.05;
    public int StarsWithBonus { get; set; } = 10;

    public double WatchRadiusYalms { get; set; } = 15;
    public double WatchCloseYalms { get; set; } = 8;
    public double WatchFacingDegrees { get; set; } = 60;

    public double FatigueGraceMinutes { get; set; } = 10;
    public double FatigueStep { get; set; } = 0.1;
    public double FatigueFloor { get; set; } = 0.2;
    public double FatigueForgetMinutes { get; set; } = 5;

    public double CurveBase { get; set; } = 100;
    public double CurveFactor { get; set; } = 10;
    public double CurveExponent { get; set; } = 1.5;
    /// The level prestige opens at. Levels go on past it, each for <see cref="XpPerLevelPastCap"/>.
    public int LevelCap { get; set; } = 100;

    /// The XP every level from <see cref="LevelCap"/> on takes: the curve stops growing there.
    public double XpPerLevelPastCap { get; set; } = 10000;

    public double FirstPartnerXp { get; set; } = 100;
    public double FirstActXp { get; set; } = 25;
    public double ClimaxXp { get; set; } = 60;
    public double PartnerClimaxShare { get; set; } = 0.5;
    public double LayerXp { get; set; } = 30;

    public double ArousalPerCorruptionTier { get; set; } = 0.05;
    /// Strokes a minute: up to the first the rhythm adds nothing, and from the second it adds the most.
    public double RhythmFrom { get; set; } = 20;
    public double RhythmFull { get; set; } = 60;
    public double RhythmArousalFactor { get; set; } = 1.3;
    public double ArousalDecayStep { get; set; } = 1;
    public double ArousalDecaySeconds { get; set; } = 30;

    /// With nothing going on for a while, arousal falls one step this often: from full to nothing in ten minutes.
    public double ArousalIdleDecaySeconds { get; set; } = 6;

    /// How long nothing has to be going on, with no scene and no arousal gained, before it falls that fast.
    public double ArousalIdleAfterSeconds { get; set; } = 60;
    public double ManualClimaxMinimum { get; set; } = 70;
    public double ArousalAfterClimax { get; set; } = 20;
    public double RefractorySeconds { get; set; } = 60;
    public double RefractoryGainFactor { get; set; } = 0.5;

    /// Edging, with climax by hand: arousal at or above the first builds a charge, full after the second's seconds held.
    /// Not held, it waits out the grace and then drains at the factor times the rate it builds. A full one doubles the
    /// climax and adds the Sins.
    public double EdgeArousal { get; set; } = 90;
    public double EdgeFullSeconds { get; set; } = 300;
    public double EdgeGraceSeconds { get; set; } = 30;
    public double EdgeDrainFactor { get; set; } = 2;
    public double EdgeSins { get; set; } = 10;

    /// How long labour lasts before the birth comes by itself, in seconds logged in. 0 is no labour: the birth comes
    /// the moment it's due.
    public double LabourSeconds { get; set; } = 300;

    /// The chance of a kick on a verified tick while one is allowed, and how many a day and how far apart.
    public double KickChance { get; set; } = 1.0 / 30;
    public int KicksADay { get; set; } = 4;
    public double KickGapSeconds { get; set; } = 600;

    /// The chance a conception is twins.
    public double TwinChance { get; set; } = 0.1;

    /// Group scenes: each participant beyond the pair adds this to a tick, up to the cap. Their climaxes pay this share
    /// of a partner's, and no more than this many are credited in a minute.
    public double XpPerGroupMember { get; set; } = 0.15;
    public double GroupFactorCap { get; set; } = 1.45;
    public double GroupClimaxShare { get; set; } = 0.5;
    public int GroupClimaxesPerMinute { get; set; } = 4;

    /// Shared moments: this many others or more, within the yalms, climaxing within the seconds of the local climax.
    /// Pays the XP for each other up to the most, and the Sins, once per gap.
    public double SharedMomentYalms { get; set; } = 15;
    public double SharedMomentSeconds { get; set; } = 20;
    public int SharedMomentMinOthers { get; set; } = 2;
    public int SharedMomentMaxOthers { get; set; } = 4;
    public double SharedMomentXp { get; set; } = 15;
    public double SharedMomentSins { get; set; } = 10;
    public double SharedMomentGapMinutes { get; set; } = 15;

    /// The audience of a performer on stage: this share of a plain tick and of a tick's arousal, which stops at the cap,
    /// for this many minutes a day.
    public double AudienceTickShare { get; set; } = 0.25;
    public double AudienceArousalShare { get; set; } = 0.5;
    public double AudienceArousalCap { get; set; } = 99;
    public double AudienceDailyMinutes { get; set; } = 30;

    public double TickSeconds { get; set; } = 10;
    public double SceneRangeYalms { get; set; } = 3;
    public double SceneEndSeconds { get; set; } = 30;
    public double PartnerClimaxRecencySeconds { get; set; } = 30;
    public double PartnerClimaxLimitSeconds { get; set; } = 60;

    /// Slappy reporting the same two players again within this long is the same climax.
    public double SlappyCameRepeatSeconds { get; set; } = 15;
    public double SaveIntervalSeconds { get; set; } = 60;

    /// Eorzean days added before working out the moon's phase, to line it up with the game's moon.
    public int MoonOffsetDays { get; set; }
    public double FullMoonArousalFactor { get; set; } = 1.1;
    public double NewMoonSceneSinsFactor { get; set; } = 1.5;

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// The shipped constants, or the defaults and a warning when they can't be used.
    public static Balance Load(string path, out string? warning)
    {
        warning = null;
        try
        {
            var loaded = JsonSerializer.Deserialize<Balance>(File.ReadAllText(path), Options);
            if (loaded is not null && loaded.IsValid()) return loaded;
            warning = $"{path} has invalid values; using built-in defaults.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            warning = $"Couldn't read {path} ({ex.Message}); using built-in defaults.";
        }
        return new Balance();
    }

    private bool IsValid()
        => TickXp > 0 && ArousalPerTick > 0
        && TickSeconds > 0 && ArousalDecaySeconds > 0 && ArousalIdleDecaySeconds > 0 && ArousalIdleAfterSeconds >= 0 && LevelCap >= 2 && XpPerLevelPastCap >= 1 && SaveIntervalSeconds > 0;
}
