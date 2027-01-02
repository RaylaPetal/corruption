using System.Numerics;

namespace Corruption.Core;

/// What the engine asks of the outside world.
public interface IEngineHost
{
    /// Writes this character's tag, or removes it when null. False when it couldn't be written, so it's tried again.
    bool PublishTag(string? value);

    /// Writes the extra tag (stars and bond request), or removes it when null. False when it couldn't be written.
    bool PublishExtraTag(string? value);

    /// Writes the body tag, or removes it when null. False when it couldn't be written.
    bool PublishBodyTag(string? value);

    /// Writes the title tag, or removes it when null. False when it couldn't be written.
    bool PublishTitleTag(string? value);

    /// Writes the persona tag, or removes it when null. False when it couldn't be written.
    bool PublishPersonaTag(string? value);

    /// Writes the signal tag, or removes it when null. False when it couldn't be written.
    bool PublishSignalTag(string? value);

    /// Writes the bonds tag, or removes it when null. False when it couldn't be written.
    bool PublishBondsTag(string? value);

    /// Writes the landing tag, or removes it when null. False when it couldn't be written.
    bool PublishLandingTag(string? value);

    /// Whether the local character's skeleton shows a penis, for a player whose anatomy is Not set.
    bool HasPenisBones() => false;

    /// Asks this player's own Cummy to layer them as if <paramref name="source"/> had. Cummy's outcome (layered, advanced,
    /// full, blocked, unknown-part, no-character), or null when Cummy can't do it.
    string? LayerSelf(PeerRecord source, string partId);

    /// Cummy parts from nearest to farthest from the giver's genitals, read from both skeletons. Null when either
    /// character's bones can't be read, such as when the giver isn't drawn.
    IReadOnlyList<string>? AimParts(PeerRecord giver, Anatomy anatomy);

    /// The local character's own parts from nearest to farthest from their own genitals. Null when the bones can't be read.
    IReadOnlyList<string>? AimSelf(Anatomy anatomy);

    /// A partner's parts from nearest to farthest from the local character's genitals: where their climax most likely
    /// landed on the partner. Null when either character's bones can't be read.
    IReadOnlyList<string>? AimOnto(PeerRecord partner, Anatomy own);

    /// The hole ("pussy", "ass") the giver's penis tip is inside on the local character, by bones. Null when it's outside,
    /// the giver has no penis, or either skeleton can't be read.
    string? InsideOf(PeerRecord giver, Anatomy giverAnatomy, Anatomy own);

    /// The hole the local character's penis tip is inside on a partner, by bones. Null as for <see cref="InsideOf"/>.
    string? InsideOnto(PeerRecord partner, Anatomy own, Anatomy theirs);

    /// Asks this player's own Cummy to creampie them in a hole as if <paramref name="source"/> had. Cummy's outcome
    /// (creampied, refreshed, blocked, blacklisted, unknown-hole, no-character), or null below Cummy version 6.
    string? CreampieSelf(PeerRecord source, string hole);

    /// Asks Cummy to lick a partner's part. Cummy's outcome, or null below Cummy version 5.
    string? SendLick(PeerRecord partner, string partId);

    /// The parts a Cummy partner is last known to block, or null when they aren't a Cummy partner.
    IReadOnlyCollection<string>? PartnerBlocks(PeerRecord partner);

    /// Writes the family tag, or removes it when null. False when it couldn't be written.
    bool PublishKinTag(string? value) => true;

    /// Asks Slappy & Grabby to show milk from the local character's breasts, once. Nothing comes back.
    void SlappyMilk() { }

    /// Asks Slappy & Grabby to put the local character's hands on a chest for a moment: their own for null, otherwise
    /// that player's. Nothing comes back.
    void SlappyGrope(PeerRecord? other) { }

    /// Writes the milking tag, or removes it when null. False when it couldn't be written.
    bool PublishMilkTag(string? value) => true;

    /// Asks Slappy & Grabby for its squirt on the local character, once: a push in labour. Nothing comes back.
    void SlappyPush() { }

    /// The player rubbed their own belly: the host can show it.
    void BellyRubbed() { }

    /// Writes the bump tag, or removes it when null. False when it couldn't be written.
    bool PublishBumpTag(string? value) => true;

    /// Writes the belly rub tag, or removes it when null. False when it couldn't be written.
    bool PublishRubTag(string? value) => true;

    /// Writes the stage tag, or removes it when null. False when it couldn't be written.
    bool PublishStageTag(string? value) => true;

    /// Writes the interest tag (role and status tags), or removes it when null. False when it couldn't be written.
    bool PublishInterestTag(string? value) => true;

    /// Writes the ping tag, or removes it when null. False when it couldn't be written.
    bool PublishPingTag(string? value) => true;

    /// Presses the local character's Slappy climax heart, for a climax Corruption fired. Nothing comes back.
    void SlappyClimax() { }

    /// Asks Slappy for a link from the local character into that hole of a partner. Empty when it started or the
    /// partner was asked, null when that link was already going by the player's own hand, otherwise why not.
    string? SlappyStartLink(PeerRecord partner, string hole) => "Slappy & Grabby isn't loaded.";

    /// Ends that link. False when it wasn't going.
    bool SlappyEndLink(PeerRecord partner, string hole) => false;

    void Notify(string text);

    /// The Dalamud log only, never chat: for things the player mustn't see, such as a secret conception roll.
    void Log(string text) { }

    /// A goal or achievement was completed, with the XP it actually paid.
    void Celebrate(GoalReward reward);

    /// A scene has ended, with what it added up to.
    void SceneEnded(SceneSummary summary);

    /// Whether this player is left out of Corruption, for calls that name someone outside a sample: another plugin's, or
    /// Cummy's. False for someone who isn't around to look at.
    bool IsExcluded(PeerRecord player) => false;

    /// Asks for a save now, rather than waiting for the periodic flush.
    void SaveProgress();
}

/// A nearby player whose Corruption tag this client can read: distance, and the looping pose this client can see on
/// them (null when they aren't in a loop).
/// Extra is null when they publish no extra tag, such as a client without prestige and bonds. Body is null for a client
/// without the body tag, which still sends Cummy layer tells.
/// TitleId is the id from their title tag, null for none or a client without titles. Persona is null for a client
/// without personalities. Signal is what they're telling one scene partner, null for nothing. Landing is where their
/// last climax lands on someone, null for nothing. Interest is null for a client that can't be pinged.
public readonly record struct VisiblePlayer(PeerRecord Player, double Distance, PoseKey? Pose, PresenceTag Tag, ExtraTag? Extra = null,
    BodyTag? Body = null, string? TitleId = null, PersonaTag? Persona = null, SignalTag? Signal = null,
    LandingTag? Landing = null, BondsTag? Bonds = null, bool OnStage = false, Vector3? Position = null,
    KinTag? Kin = null, MilkTag? Milk = null, BumpTag? Bump = null, RubTag? Rub = null,
    InterestTag? Interest = null, PingTag? Ping = null);

/// One second's worth of game state.
/// <param name="LayersWorn">Cummy layer stages worn, 0 when Cummy can't say.</param>
/// <param name="SelfKey">This character's `Name@World`, for reading bond requests.</param>
/// <param name="Stages">From Cummy version 5: each layered part's stage. Null below it.</param>
/// <param name="Blocked">From Cummy version 5: the parts the wearer blocks. Null below it.</param>
/// <param name="PartSizes">From Cummy version 5: each part's stage count. Null below it.</param>
/// <param name="Creampies">From Cummy version 6: seconds left per dripping hole ("pussy", "ass"). Null below it.</param>
/// <param name="Contact">What this character and their scene partner are doing with each other.</param>
/// <param name="Exclusion">Whether the local character is left out. Excluded players never get into Visible.</param>
/// <param name="SlappyHeart">What Slappy's heart can do now, as <see cref="SlappyRules"/> bits. Null while Slappy isn't available.</param>
/// <param name="SlappyLinks">Every Slappy link between the local character and another player. Null or empty for none.</param>
/// <param name="SlappyCames">What Slappy reported since the last sample: who came inside whom, and where. Null or empty for none.</param>
/// <param name="SlappyCameEvents">Slappy is new enough to report every climax inside, so being filled is no longer read as one.</param>
/// <param name="Performer">The nearest performer on stage the local character is watching, by their own facing and target. Null for none.</param>
public readonly record struct SceneSample(ActEntry? OwnAct, PoseKey? OwnPose, Vector3 OwnPosition, IReadOnlyList<VisiblePlayer> Visible, int Watchers = 0,
    int LayersWorn = 0, string? SelfKey = null, ActEntry? Excluded = null, IReadOnlyDictionary<string, int>? Stages = null,
    IReadOnlyCollection<string>? Blocked = null, IReadOnlyDictionary<string, int>? PartSizes = null,
    IReadOnlyDictionary<string, int>? Creampies = null, Exclusion Exclusion = Exclusion.None,
    ContactState Contact = default, int? SlappyHeart = null, IReadOnlyList<SlappyLink>? SlappyLinks = null,
    PeerRecord? Performer = null, IReadOnlyList<SlappyCame>? SlappyCames = null, bool SlappyCameEvents = false);

public enum SceneState { Idle, Waiting, Earning, Paused }

public sealed record SceneStatus(
    SceneState State,
    SceneFailure Failure,
    PeerRecord? Partner,
    ActEntry? Act,
    DateTime? SceneStartedUtc,
    double Fatigue,
    double LastTickXp,
    int Watchers,
    TickFactors Factors,
    ActEntry? Excluded = null,
    bool Solo = false)
{
    public static readonly SceneStatus Empty = new(SceneState.Idle, SceneFailure.NoKnownAct, null, null, null, 1, 0, 0, TickFactors.None);
}

/// One character's scene loop: ties the scene check to XP, arousal, climaxes and the tag. Everything here is decided from
/// this client's own view; all it shares is its tag.
public sealed partial class SceneEngine(CharacterSave save, Balance balance, IEngineHost host, Random? random = null)
{
    private readonly Random random = random ?? Random.Shared;

    private readonly GoalBook goals = new(save);
    private readonly TagPublisher publisher = new();
    private readonly ExtraTagPublisher extraPublisher = new();
    private readonly BodyTagPublisher bodyPublisher = new();
    private readonly TitleTagPublisher titlePublisher = new();
    private readonly PersonaTagPublisher personaPublisher = new();
    private readonly Dictionary<string, PersonaTag> personas = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, BodyTag> bodies = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, PresenceTag> tags = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ExtraTag> extras = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> titles = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> climaxCounts = new(StringComparer.OrdinalIgnoreCase);
    private readonly SceneTicker ticker = new();
    private readonly ContactTally contactTally = new();

    /// The openings used for a tick or more in the running scene, by either partner, for Full Service.
    private readonly HashSet<string> sceneOpenings = [];

    /// What the last tick's rhythm did to arousal; 1 when it did nothing.
    public double LastRhythmFactor { get; private set; } = 1;
    private readonly Dictionary<string, DateTime> partnerClimaxes = new(StringComparer.OrdinalIgnoreCase);
    private DateTime? lastOwnClimax;
    private DateTime? lastBondedClimax;
    private DateTime? lastTogetherPaid;
    private int ownClimaxCount;
    private bool tagPublished;
    private bool extraPublished;
    private bool bodyPublished;
    private bool titlePublished;
    private bool personaPublished;
    private bool signalPublished;
    private SignalTag? lastSignal;
    private int layersWorn;

    /// Lick clean, after the local character's climax with a partner. Null when none is offered.
    private LickOffer? lickOffer;

    /// When each player last had a verified tick with this character, for being licked clean by a recent partner.
    private readonly Dictionary<string, DateTime> lastTickWith = new(StringComparer.OrdinalIgnoreCase);
    private DateTime lastCleanedArousal = DateTime.MinValue;

    /// The arousal paid at <see cref="lastCleanedArousal"/>, so being licked out can top a plain lick up rather than add to it.
    private double lastCleanedPaid;

    /// What Cummy version 5 says about the wearer: stages, blocks and part sizes. Null below it.
    private IReadOnlyDictionary<string, int>? stages;
    private IReadOnlyCollection<string>? blocked;
    private IReadOnlyDictionary<string, int>? partSizes;

    /// What Cummy version 6 says is dripping: seconds left per hole. Null below it.
    private IReadOnlyDictionary<string, int>? creampies;

    /// The holes filled now: by Cummy version 6 (empty below it), or with Slappy the ones Corruption counts itself.
    public IReadOnlyCollection<string> DrippingHoles
        => SlappyOnly ? slappyFill.Holes : creampies?.Where(c => c.Value > 0).Select(c => c.Key).ToList() ?? [];

    private readonly Dictionary<string, DateTime> lastClimaxCredit = new(StringComparer.OrdinalIgnoreCase);

    private string? lastTickPartner;
    private DateTime lastTickUtc = DateTime.MinValue;
    private DateTime lastPassUtc = DateTime.MinValue;
    private DateTime? sceneStarted;

    /// Verified seconds in the current scene: one per verified sample, which comes once a second.
    private double sceneVerifiedSeconds;

    /// The running scene's totals, while one is running.
    private SceneSummary? tally;
    private long tallySinsAtStart;
    private string? fatigueAct;
    private DateTime fatigueStart;
    private double lastTickXp;
    private TickFactors lastFactors = TickFactors.None;
    private int watchers;
    private DateTime lastSave = DateTime.MinValue;
    private bool dirty;
    private DateTime nextFadeCheck = DateTime.MinValue;

    private bool verified;

    /// The verified scene this second is solo: no partner, a solo-marked act.
    private bool solo;
    private ActEntry? verifiedAct;
    private PeerRecord? nearestInRange;

    public SceneStatus Status { get; private set; } = SceneStatus.Empty;

    /// "Get layered when a partner climaxes", from Settings.
    public bool LayerOnPartnerClimax { get; set; } = true;

    /// Whether the local character is left out, as of the last sample.
    public Exclusion Exclusion { get; private set; }

    /// The local character is a Lalafell, so nothing of Corruption applies to them.
    public bool IsExcluded => Exclusion == Exclusion.Lalafell;

    public CharacterSave Save => save;

    public Balance Balance => balance;

    public bool IsPaused => save.Paused;

    public BondBook Bonds { get; } = new(save);

    /// A verified scene is running this second.
    public bool IsVerified => verified;

    public DateTime? LastOwnClimaxUtc => lastOwnClimax;

    /// The layer count from the last sample.
    public int LayersWorn => layersWorn;

    /// What a nearby player's tag says about them, for their nameplate. Null when no tag can be read.
    public PlateValues? PlateOf(PeerRecord player)
        => tags.TryGetValue(player.Key, out var tag)
            ? new PlateValues(tag.Level, tag.Arousal, StarsOf(player), TitleOf(player), PersonaOf(player)?.Personality, onStage.Contains(player.Key),
                KinOf(player)?.Born ?? 0, KinOf(player)?.Fathered ?? 0, Role: InterestCatalog.RoleName(InterestOf(player)?.Role ?? Role.NotSet),
                Body: BodyLabelOf(player), StatusTags: InterestOf(player)?.StatusText ?? "")
            : null;

    /// A nearby player's stars, from their extra tag; 0 when they have none.
    public int StarsOf(PeerRecord player) => extras.TryGetValue(player.Key, out var extra) ? extra.Stars : 0;

    public PlateValues OwnPlate => new(save.Level, save.Arousal, save.Prestige, TitleBook.Equipped(save)?.Id, PersonaBook.Personality(save).Id, OnStage,
        save.Pregnancy.Enabled ? save.Pregnancy.ChildrenBorn : 0, save.Pregnancy.Enabled ? save.Pregnancy.Fathered : 0,
        Role: InterestCatalog.RoleName(save.Role), Body: OwnBodyLabel, StatusTags: InterestBook.TagOf(save).StatusText);

    public PlateScene OwnPlateScene => new(Status.Act is not null && !save.Paused, lastOwnClimax);

    public PlateScene PlateSceneOf(PeerRecord player)
        => new(tags.TryGetValue(player.Key, out var tag) && tag.Pose is not null,
            partnerClimaxes.TryGetValue(player.Key, out var at) ? at : null);

    /// The tag has to be written again, such as when SimpleHeels has just appeared.
    public void RepublishTag()
    {
        publisher.Forget();
        extraPublisher.Forget();
        bodyPublisher.Forget();
        titlePublisher.Forget();
        personaPublisher.Forget();
        lastSignal = null;
        lastLanding = null;
        lastBonds = null;
        stagePublished = false;
        lastKin = null;
        lastInterest = null;
    }

    /// A nearby player's body tag, or null when their client has none.
    public BodyTag? BodyOf(PeerRecord player) => bodies.TryGetValue(player.Key, out var body) ? body : null;

    /// The title id a nearby player's title tag shows, or null. It may be one this version doesn't know.
    public string? TitleOf(PeerRecord player) => titles.TryGetValue(player.Key, out var title) ? title : null;

    /// What this character's body tag says now.
    public BodyTag OwnBodyAt(DateTime now)
    {
        var p = save.Pregnancy;
        // A plugin forcing creampies on this side tells partners' clients, which decide where a climax lands.
        var anatomy = Anatomies.Flags(save.OwnAnatomy) | (ForcesCreampies ? BodyFlags.AlwaysInside : 0);
        if (!p.Enabled) return BodyTag.Empty with { Flags = anatomy };
        var flags = anatomy | (p.CanCarry ? BodyFlags.CanCarry : 0) | (p.CanBreed ? BodyFlags.CanBreed : 0)
                    | (p.CanBreed && ItemBook.Virile(save, now) ? BodyFlags.Virile : 0);
        // A secret pregnancy reads as none, so neither the father nor anyone else can tell.
        var father = PregnancyBook.IsConfirmed(p) && p.FatherKey is { } key ? BondHashes.Of(key) : null;
        return new BodyTag(flags, PregnancyBook.ShownStage(p, now), father);
    }

    /// When something last went on, and what arousal was left at after the last decay, to tell being idle by.
    private DateTime? busyAt;
    private double arousalAfterDecay = double.MaxValue;

    /// Run about once per second.
    public void Sample(DateTime now, in SceneSample sample)
    {
        Exclusion = sample.Exclusion;
        if (Exclusion != Exclusion.None)
        {
            SampleExcluded(now, sample);
            return;
        }
        // Idle is no scene, waiting or paused, and no arousal gained from anywhere, for a while. Until then, and all
        // through a scene, arousal falls at the slow pace, so it can be held between ticks.
        if (Status.State != SceneState.Idle || save.Arousal > arousalAfterDecay + 1e-9) busyAt = now;
        var idle = busyAt is not { } busy || (now - busy).TotalSeconds >= balance.ArousalIdleAfterSeconds;
        Arousal.ApplyDecay(save, now, balance, ModifierBook.For(save).ArousalDecay, idle);
        arousalAfterDecay = save.Arousal;
        ApplyFading(now);
        PregnancyBook.Migrate(save.Pregnancy);
        if (save.Setup is not null)
        {
            UpdateCare(now, sample.Visible);
            UpdatePregnancy(now);
            UpdateLactation(now);
            // No new craving starts in labour.
            if (!Labour.IsOn(save.Pregnancy) && CravingBook.Roll(save.Pregnancy, now, save.Goals.Seed, Bonds.HasFormedBond, save.HadCummyV6 || save.HadSlappy) is { } craving)
                host.Notify(save.Pregnancy.Unsatisfied
                    ? $"Today you crave: {CravingBook.Describe(craving).ToLowerInvariant()}. You're still unsatisfied from yesterday."
                    : $"Today you crave: {CravingBook.Describe(craving).ToLowerInvariant()}.");
        }
        if (save.Setup is not null)
        {
            goals.Roll(now);
            CheckIn(now);
            PartnerBook.Seed(save);
        }
        watchers = sample.Watchers;
        selfKey = sample.SelfKey;
        // What a plugin that isn't chosen says is dropped here, so nothing further on reads it.
        var cummy = CummyInUse;
        var slappy = SlappyChosen;
        layersWorn = cummy ? Math.Max(0, sample.LayersWorn) : 0;
        stages = cummy ? sample.Stages : null;
        blocked = cummy ? sample.Blocked : null;
        partSizes = cummy ? sample.PartSizes : null;
        creampies = cummy ? sample.Creampies : null;
        slappyHeart = slappy ? sample.SlappyHeart : null;
        // The character's own hand on themselves is a link too, and no scene.
        slappyLinks = !slappy ? [] : sample.SlappyLinks?.Where(l => !string.Equals(l.Other.Key, selfKey, StringComparison.OrdinalIgnoreCase)).ToList() ?? [];
        slappyCameEvents = slappy && sample.SlappyCameEvents;
        slappyCames = slappyCameEvents ? sample.SlappyCames ?? [] : [];
        NoteCummyStages();
        NoteCreampies();
        NoteSlappy(now);
        ItemBook.Expire(save, now);

        ReadTags(now, sample.Visible);
        ReadKin(now, sample.Visible);
        ReadCare(now, sample.Visible);
        ReadInterest(now, sample.Visible);
        LandWaiting(now);
        // After the tags, so a climax that arrives both ways in one second is credited from the tag.
        NoteSlappyClimax(now);
        NoticeFatherhood(sample.SelfKey, sample.Visible);
        var bondNews = Bonds.Observe(sample.SelfKey, sample.Visible.Select(v => (v.Player, v.Extra, v.Bonds)));
        foreach (var news in bondNews) host.Notify(news);
        if (bondNews.Count > 0) host.SaveProgress();

        // The partner is the nearest player actually in an act, if one's in range; otherwise whoever is nearest, so the
        // status can say what's missing.
        var inRange = sample.Visible.Where(v => v.Distance <= balance.SceneRangeYalms && v.Tag.Pose is not null).ToList();
        VisiblePlayer? nearest = inRange.Count > 0 ? inRange.MinBy(v => v.Distance)
            : sample.Visible.Count > 0 ? sample.Visible.MinBy(v => v.Distance) : null;
        nearestInRange = nearest is { } n && n.Distance <= balance.SceneRangeYalms ? n.Player : null;

        var (failure, isSolo) = SceneCheck.Check(new SceneInput(
            save.Paused,
            sample.OwnAct is not null,
            nearest is not null,
            nearest?.Distance ?? 0,
            nearest?.Tag.Pose,
            nearest?.Pose,
            save.Setup is null,
            save.Hidden,
            sample.OwnAct is null && sample.Excluded is not null,
            sample.OwnAct?.Solo == true,
            SoloBook.SecondsLeft(save, now, ModifierBook.For(save)) > 0), balance.SceneRangeYalms);

        verified = failure == SceneFailure.None;
        solo = verified && isSolo;
        // A Slappy link makes the scene when the animations and tags don't: any emote, a partner with or without
        // Corruption. It comes before a solo scene, and uses no solo time.
        var linked = !verified || solo ? LinkScenePartner(failure) : null;
        if (linked is not null)
        {
            verified = true;
            solo = false;
            failure = SceneFailure.None;
        }
        var act = linked is not null ? SlappyRules.LinkAct : sample.OwnAct;
        var scenePartner = linked ?? (solo ? null : nearest?.Player);
        // A linked partner may have no Corruption, and so no tag to be the nearest by: a climax is still with them.
        if (linked is not null) nearestInRange = linked;
        verifiedAct = verified ? act : null;

        if (verified)
        {
            // A long break also starts fatigue afresh, so yesterday's scene doesn't count against today's.
            if (act!.Key != fatigueAct || (now - lastPassUtc).TotalMinutes >= balance.FatigueForgetMinutes)
            {
                fatigueAct = act.Key;
                fatigueStart = now;
            }
            lastPassUtc = now;
            // A solo scene has no partner. One arriving later joins the same scene.
            var partnerKey = scenePartner?.Key;
            if (sceneStarted is null)
            {
                sceneStarted = now;
                sceneVerifiedSeconds = 0;
                sceneOpenings.Clear();
                LastRhythmFactor = 1;
                tally = new SceneSummary { StartedUtc = now };
                tallySinsAtStart = save.Wallet.EarnedTotal;
                if (partnerKey is not null) goals.RecordPartnerScene(partnerKey);
                SceneStarted?.Invoke(scenePartner, solo);
            }
            if (solo) SoloBook.Spend(save, now);
            sceneVerifiedSeconds++;
            if (save.PentUpSecondsLeft > 0) save.PentUpSecondsLeft = Math.Max(0, save.PentUpSecondsLeft - 1);
            save.LongestVerifiedSceneSeconds = Math.Max(save.LongestVerifiedSceneSeconds, sceneVerifiedSeconds);
            save.PeakWatchers = Math.Max(save.PeakWatchers, watchers);
            if (tally is not null)
            {
                tally.VerifiedSeconds = sceneVerifiedSeconds;
                tally.PeakWatchers = Math.Max(tally.PeakWatchers, watchers);
                if (partnerKey is not null)
                {
                    if (!tally.Partners.Contains(partnerKey, StringComparer.OrdinalIgnoreCase))
                    {
                        tally.Partners.Add(partnerKey);
                        PartnerBook.Started(save, partnerKey, now);
                    }
                    PartnerBook.Together(save, partnerKey, now, 1);
                }
            }
        }
        else if (sceneStarted is not null && (now - lastPassUtc).TotalSeconds >= balance.SceneEndSeconds)
        {
            save.LongestSceneSeconds = Math.Max(save.LongestSceneSeconds, (lastPassUtc - sceneStarted.Value).TotalSeconds);
            sceneStarted = null;
            EndLinks();
            EndTally();
            host.SaveProgress();
            dirty = false;
            lastSave = now;
        }

        UpdateGroup(sample.Visible, scenePartner);
        if (verified) NoteGroup();

        var partner = scenePartner;
        var fatigue = verified && !ItemBook.NoFatigue(save, now)
            ? Progression.Fatigue(now - fatigueStart, balance, ModifierBook.For(save).FatigueGraceMinutes)
            : 1.0;
        // A failed second voids the tick, and its contact with it. Alone there's nobody to be in contact with.
        if (verified && !solo) contactTally.Add(sample.Contact);
        else contactTally.Reset();
        if (verified && partner is not null) UpdateLinks(partner);
        if (ticker.Sample(now, verified, solo ? SoloRules.TickerKey : partner?.Key, act?.Key, balance.TickSeconds))
            AwardTick(now, act!, partner, fatigue);
        UpdateEdge(now);
        SettleSharedMoment(now);
        UpdateAudience(now, sample);

        if (dirty && (now - lastSave).TotalSeconds >= balance.SaveIntervalSeconds)
        {
            host.SaveProgress();
            dirty = false;
            lastSave = now;
        }

        Status = new SceneStatus(StateOf(failure), failure, partner, act, sceneStarted, fatigue, lastTickXp, watchers, lastFactors,
            sample.OwnAct is null ? sample.Excluded : null, solo);
        // The pose the game shows is what partners' clients read for this character. An act played through another
        // emote (BypassEmote) is that other emote's pose, not the act's own, so the tag carries the one they'll see.
        // Finishing together runs on tags, so only with a linked partner who is also the tagged one nearby.
        UpdateFinish(now, partner, linked is null || nearest?.Player.Key == linked.Key ? nearest : null);
        if (picker.Update(now) is { Alone: true }) LayerSelfAlone(null);
        PublishTag(now, sample.OwnAct is null ? null : sample.OwnPose ?? sample.OwnAct.Pose);
        PublishStage();
        PublishKin(now);
        PublishMilk(now);
        PublishBump(now);
        PublishRub(now);
        PublishInterest(now);
        PayRewards();
        SyncTitles();
        NoteApiTransitions(now);
    }

    /// A second in which the local character can't take part. The save isn't touched, so when they're back, everything that
    /// runs on the clock catches up as after a logout.
    private void SampleExcluded(DateTime now, in SceneSample sample)
    {
        verified = false;
        solo = false;
        verifiedAct = null;
        nearestInRange = null;
        watchers = 0;
        ticker.Reset();
        selfKey = sample.SelfKey;
        if (Exclusion != Exclusion.Lalafell)
        {
            // A body between draws. Its tags stay up, since taking them down and back would only make partners blink.
            Status = Status with { State = SceneState.Idle, Failure = SceneFailure.NoKnownAct, Act = null, Partner = null };
            return;
        }
        lickOffer = null;
        picker.Reset();
        landingWait.Clear();
        finish.Reset();
        heldClimax = false;
        edge.Clear();
        shared.Reset();
        OnStage = false;
        Audience = null;
        UpdateGroup([], null);
        ReadTags(now, []);
        ReadInterest(now, []);
        EndLinks();
        if (sceneStarted is not null)
        {
            sceneStarted = null;
            EndTally();
            host.SaveProgress();
            dirty = false;
            lastSave = now;
        }
        Status = SceneStatus.Empty with { Failure = SceneFailure.Lalafell };
        PublishTag(now, null);
        PublishStage();
        PublishKin(now);
        PublishMilk(now);
        PublishBump(now);
        PublishRub(now);
        PublishInterest(now);
    }

    /// The scene has ended: its summary becomes the last scene and goes to the host.
    private void EndTally()
    {
        if (tally is not { } summary) return;
        tally = null;
        summary.EndedUtc = lastPassUtc;
        summary.Sins = save.Wallet.EarnedTotal - tallySinsAtStart;
        save.LastScene = summary;
        host.SceneEnded(summary);
        SceneFinished?.Invoke(summary.VerifiedSeconds, summary.Xp);
    }

    private void CheckIn(DateTime now)
    {
        var paid = Sins.CheckIn(save.Wallet, now);
        if (paid <= 0) return;
        if (ModifierBook.For(save).CheckInBonus is > 0 and var extra)
        {
            Sins.Earn(save.Wallet, extra);
            paid += extra;
        }
        var streak = save.Wallet.CheckInStreak;
        host.Notify(streak > 1
            ? $"Daily check-in: +{paid} Sins ({streak} days in a row)."
            : $"Daily check-in: +{paid} Sins.");
        dirty = true;
    }

    private void PayRewards()
    {
        if (save.Setup is null) return;
        foreach (var reward in goals.TakeRewards())
        {
            var sins = Sins.ForReward(reward.Kind);
            Sins.Earn(save.Wallet, sins);
            host.Notify($"{reward.Message} +{sins} Sins.");
            GiveXp(reward.Xp);
            host.Celebrate(reward with { Xp = reward.Xp * save.Setup.XpMultiplier });
            host.SaveProgress();
        }
    }

    /// No setup, being hidden or being a Lalafell means no tag, so nobody counts this character as having Corruption.
    private void PublishTag(DateTime now, PoseKey? ownAct)
    {
        if (save.Setup is null || save.Hidden || IsExcluded)
        {
            if (tagPublished && host.PublishTag(null)) tagPublished = false;
            if (extraPublished && host.PublishExtraTag(null)) extraPublished = false;
            if (bondsPublished && host.PublishBondsTag(null)) bondsPublished = false;
            lastBonds = null;
            if (bodyPublished && host.PublishBodyTag(null)) bodyPublished = false;
            if (titlePublished && host.PublishTitleTag(null)) titlePublished = false;
            if (personaPublished && host.PublishPersonaTag(null)) personaPublished = false;
            PublishSignal(null);
            PublishLanding(null);
            publisher.Forget();
            extraPublisher.Forget();
            bodyPublisher.Forget();
            titlePublisher.Forget();
            personaPublisher.Forget();
            return;
        }
        if (publisher.Update(now, ownAct, save.Level, save.Arousal, ownClimaxCount, save.Paused) is { } tag)
        {
            if (host.PublishTag(tag.Format())) tagPublished = true;
            else publisher.Forget();
        }
        if (extraPublisher.Update(save.Prestige, Bonds.OwnTagHash) is { } extra)
        {
            if (host.PublishExtraTag(extra.Format())) extraPublished = true;
            else extraPublisher.Forget();
        }
        var bonds = Bonds.OwnBondsTag;
        if (lastBonds != bonds && host.PublishBondsTag(bonds.Format()))
        {
            lastBonds = bonds;
            bondsPublished = true;
        }
        if (bodyPublisher.Update(OwnBodyAt(now)) is { } body)
        {
            if (host.PublishBodyTag(body.Format())) bodyPublished = true;
            else bodyPublisher.Forget();
        }
        if (titlePublisher.Update(new TitleTag(TitleBook.Equipped(save)?.Id)) is { } title)
        {
            if (host.PublishTitleTag(title.Format())) titlePublished = true;
            else titlePublisher.Forget();
        }
        if (personaPublisher.Update(PersonaTag.Of(save)) is { } persona)
        {
            if (host.PublishPersonaTag(persona.Format())) personaPublished = true;
            else personaPublisher.Forget();
        }
        PublishSignal(finish.Tag(now));
        PublishLanding(picker.Tag(now));
    }

    private void PublishLanding(LandingTag? tag)
    {
        if (tag == lastLanding && landingPublished == tag is not null) return;
        if (tag is null && !landingPublished) return;
        if (!host.PublishLandingTag(tag?.Format())) return;
        lastLanding = tag;
        landingPublished = tag is not null;
    }

    /// Written only when it changes, and gone when there's nothing to say.
    private void PublishSignal(SignalTag? tag)
    {
        if (tag == lastSignal && signalPublished == tag is not null) return;
        if (tag is null && !signalPublished) return;
        if (!host.PublishSignalTag(tag?.Format())) return;
        lastSignal = tag;
        signalPublished = tag is not null;
    }

    /// Takes in what nearby players' tags say. A climax shows as their count going up. The first time a player is seen
    /// doesn't count, since the count could be from earlier.
    private void ReadTags(DateTime now, IReadOnlyList<VisiblePlayer> visible)
    {
        tags.Clear();
        extras.Clear();
        bodies.Clear();
        titles.Clear();
        personas.Clear();
        landings.Clear();
        onStage.Clear();
        foreach (var player in visible)
        {
            if (player.OnStage) onStage.Add(player.Player.Key);
            if (player.Landing is { } landing) landings[player.Player.Key] = landing;
            if (player.Persona is { } persona) personas[player.Player.Key] = persona;
            tags[player.Player.Key] = player.Tag;
            if (player.Extra is { } extra) extras[player.Player.Key] = extra;
            if (player.Body is { } body) bodies[player.Player.Key] = body;
            // The creator's title shows only on the creator: anyone else sending it wears nothing.
            if (CreatorTitle.Shown(player.TitleId, player.Player.Key) is { } title) titles[player.Player.Key] = title;
        }

        // Every climax seen this second goes into the group window first, so the order players are read in doesn't
        // decide whether a credited climax becomes Full Body.
        var climaxed = new List<PeerRecord>();
        foreach (var player in visible)
        {
            var count = player.Tag.ClimaxCount;
            if (climaxCounts.TryGetValue(player.Player.Key, out var last) && count != last && count > 0)
            {
                climaxed.Add(player.Player);
                if (player.Distance <= balance.SceneRangeYalms && player.Tag.Pose is not null) groupClimaxes.Add(now);
                if (player.Distance <= balance.SharedMomentYalms) shared.NoteRise(player.Player.Key, now);
            }
            climaxCounts[player.Player.Key] = count;
        }
        foreach (var player in climaxed)
        {
            partnerClimaxes[player.Key] = now;
            // Someone else in the pile is credited as a participant; the partner, and anyone outside it, as before.
            if (groupKeys.Contains(player.Key) && !string.Equals(lastTickPartner, player.Key, StringComparison.OrdinalIgnoreCase))
                CreditParticipantClimax(now, player);
            else CreditPartnerClimax(now, player);
        }
    }

    /// Times of climaxes from nearby players in acts, credited or not, for Full Body.
    private readonly List<DateTime> groupClimaxes = [];

    /// Three climaxes nearby within the last 60 seconds, with Cummy version 5.
    private bool FullBodyDue(DateTime now)
    {
        groupClimaxes.RemoveAll(t => now - t > FullBodyWindow);
        return stages is not null && groupClimaxes.Count >= FullBodyClimaxes;
    }

    public static readonly TimeSpan FullBodyWindow = TimeSpan.FromSeconds(60);
    public const int FullBodyClimaxes = 3;

    private static SceneState StateOf(SceneFailure failure) => failure switch
    {
        SceneFailure.None => SceneState.Earning,
        SceneFailure.Paused => SceneState.Paused,
        SceneFailure.NoKnownAct => SceneState.Idle,
        _ => SceneState.Waiting,
    };

    private void ApplyFading(DateTime now)
    {
        if (now < nextFadeCheck) return;
        nextFadeCheck = now.AddMinutes(1);
        if (Progression.ApplyFading(save, now, balance))
        {
            host.Notify($"Your corruption is fading. You're level {save.Level}.");
            host.SaveProgress();
        }
    }

    /// The first-time setup is done, so scenes can earn. Time before now doesn't count as being away.
    public void CompleteSetup(ProfileSetup setup, DateTime now)
    {
        save.Setup = setup;
        save.LastVerifiedUtc = now;
        save.FadedThroughUtc = now;
        host.SaveProgress();
    }

    /// <paramref name="partner"/> is null for a solo tick.
    private void AwardTick(DateTime now, ActEntry act, PeerRecord? partner, double fatigue)
    {
        lastTickPartner = partner?.Key;
        if (partner is not null) lastTickWith[partner.Key] = now;
        lastTickUtc = now;
        var title = ModifierBook.For(save);
        // Back after a day or more: a Hypersexual character is Pent Up until they've had a while in scenes again.
        if (title.PentUp && save.LastVerifiedUtc != default && now - save.LastVerifiedUtc >= PersonaCatalog.PentUpAfter)
            save.PentUpSecondsLeft = PersonaCatalog.PentUpSeconds;
        save.LastVerifiedUtc = now;

        Progression.UpdateStreak(save, now, () => ItemBook.TrySpendUse(save, ItemIds.StreakCharm), title.StreakEndsOnMiss);
        var bondLevel = partner is null ? 0 : Bonds.LevelWith(partner.Key);
        var seenWatchers = SeenWatchers(now, title, partner is null);
        lastFactors = Progression.Factors(save.Level, partner is null ? null : PlateOf(partner)?.Level, seenWatchers, save.StreakDays, fatigue, balance,
            bondLevel, layersWorn, save.Prestige, title, FullMoonAt(now)) with
            {
                Items = ItemBook.TickXpFactor(save, now),
                Pregnancy = PregnancyBook.TickXpFactor(save.Pregnancy),
                Persona = PersonaTickFactor(partner, title),
                // Cummy version 5 knows each part, so the marked factor can weigh the face and a full coat.
                Marked = stages is not null
                    ? Progression.WeightedMarkedFactor(stages, blocked ?? [], balance, title, DrippingHoles.Count, SlappyMarkedStages)
                    : Progression.MarkedFactor(layersWorn, balance, title.MarkedCap, title.MarkedPerLayer, SlappyMarkedStages),
                Solo = partner is null ? SoloRules.TickXp * title.SoloTickXp : 1,
                Indulgence = Indulgences.Factor(save.IndulgenceRank),
                Group = partner is null ? 1 : GroupCheck.Factor(GroupSize, balance),
                Trimester = TrimesterFactor(now, partner),
            };
        var xp = balance.TickXp * lastFactors.Total;
        if (partner is not null && save.SeenPartners.Add(partner.Key)) xp += balance.FirstPartnerXp * title.FirstPartnerXp;
        if (!SlappyRules.IsLinkAct(act) && save.SeenActs.Add(act.Key)) xp += balance.FirstActXp * title.FirstActXp;
        lastTickXp = xp;
        GiveXp(xp);
        RecordTick(now, act, partner);
        CareFromTick(now, partner);
        var contact = contactTally.Take();
        RecordContact(contact);
        LastRhythmFactor = Rhythm.ArousalFactor(contact, balance);
        CountFullMoon(now);
        if (partner is not null) GrowBond(partner);
        Sins.ForScene(save.Wallet, balance.TickSeconds * title.SceneSins * SceneSinsMoonFactor(now));

        var refractory = Arousal.InRefractory(save, now);
        var tier = Progression.TierOf(save.Level);
        save.Arousal = Math.Min(100, save.Arousal + Arousal.Gain(tier, seenWatchers, refractory, balance, title.WatcherCap)
            * (save.Setup?.ArousalGain ?? 1) * ArousalFactor(now, bondLevel) * LastRhythmFactor * (partner is null ? SoloArousalFactor(now, title) : 1));
        save.ArousalAnchorUtc = now;
        dirty = true;

        if (save.Arousal < 100 || refractory || save.Setup?.AutoClimax == false) return;
        // A countdown decides when instead, or whoever got there first would end it.
        if (finish.Phase == FinishPhase.Counting) heldClimax = true;
        else FireClimax(now, partner);
    }

    /// Everything beyond tier, watchers and the setup gain that speeds or slows arousal on a tick.
    private double ArousalFactor(DateTime now, int bondLevel)
    {
        var mods = ModifierBook.For(save);
        return (bondLevel >= BondLevels.InTuneLevel ? balance.InTuneArousalFactor : 1) * ItemBook.ArousalFactor(save, now)
               * PregnancyBook.ArousalFactor(save.Pregnancy, now) * Lactation.ArousalFactor(save.Pregnancy, now) * ArousalMoonFactor(now)
               * mods.Arousal * (save.Arousal >= TitleRules.HighArousal ? mods.HighArousal : 1)
               * (watchers == 0 ? mods.QuietArousal : 1);
    }

    /// The personality's and traits' part of a tick: their own factor, quiet scenes, time away from the bond, Pent Up
    /// and chemistry with the partner.
    private double PersonaTickFactor(PeerRecord? partner, Modifiers mods)
    {
        // Alone isn't time away from the bond, and has no one to have chemistry with.
        var awayFromBond = partner is not null && Bonds.HasFormedBond && !Bonds.IsBondedWith(partner.Key);
        return mods.PersonaTickXp
               * (watchers == 0 ? mods.QuietTickXp : 1)
               * (awayFromBond ? mods.AwayFromBondTickXp : 1)
               * (IsPentUp ? PersonaCatalog.PentUpXp : 1)
               * (partner is not null && HasChemistryWith(partner) ? PersonaCatalog.ChemistryXp : 1);
    }

    /// Watchers as a tick counts them: each one weighed by items, titles and the persona, and alone, a Vanity Mirror
    /// counts as one more.
    private double SeenWatchers(DateTime now, Modifiers mods, bool alone)
        => (watchers + (alone && ItemBook.IsActive(save, ItemIds.VanityMirror, now) ? 1 : 0))
           * ItemBook.WatcherMultiplier(save, now) * mods.WatcherCount * (alone ? mods.SoloWatcherCount : 1);

    /// What speeds arousal only alone: a Toy, and solo titles.
    private double SoloArousalFactor(DateTime now, Modifiers mods)
        => mods.SoloArousal * (ItemBook.IsActive(save, ItemIds.Toy, now) ? ItemBook.ToyArousal : 1);

    /// The verified scene right now is solo.
    public bool IsSolo => solo;

    /// "Layer yourself when you climax alone", from Settings.
    public bool LayerSelfWhenAlone { get; set; } = true;

    /// This character as `Name@World`, from the last sample, so a solo climax can name them as its source.
    private string? selfKey;

    /// A solo climax layers this character on the part they picked, or else aimed from their own genitals as measured at
    /// the climax. Pays no layer XP.
    private void LayerSelfAlone(string? picked)
    {
        var aimed = soloAim ?? SelfAimOrder(save.OwnAnatomy, host.AimSelf(save.OwnAnatomy));
        soloAim = null;
        // With Slappy only, Cummy isn't asked for anything.
        if (SlappyOnly) return;
        if (!LayerSelfWhenAlone || selfKey is not { } key || key.IndexOf('@') is not (> 0 and var at)) return;
        var self = new PeerRecord { Name = key[..at], World = key[(at + 1)..] };
        IEnumerable<string> order = picked is null ? aimed : [picked, .. aimed.Where(p => p != picked)];
        foreach (var part in Unblocked(order))
        {
            var outcome = host.LayerSelf(self, part);
            if (outcome is "layered" or "advanced") return;
            // A full or blocked part moves on to the next nearest, as with a partner.
            if (outcome is not ("blocked" or "full")) return;
        }
    }

    /// Where a solo climax lands. A vagina gets the groin first. Otherwise the groin is left out, since its anchor sits
    /// at the genitals and would always be nearest; the next nearest is usually a hand. Without bones, Cummy's order.
    public static IReadOnlyList<string> SelfAimOrder(Anatomy anatomy, IReadOnlyList<string>? aimed)
    {
        var order = (aimed is { Count: > 0 } ? aimed : CummyParts.All).ToList();
        if (anatomy == Anatomy.Vagina)
        {
            order.Remove(CummyParts.Groin);
            order.Insert(0, CummyParts.Groin);
            return order;
        }
        order.Remove(CummyParts.Groin);
        return order;
    }

    /// What Cummy version 5's stages unlock: lick goals, Head to Toe and Glazed.
    private void NoteCummyStages()
    {
        if (stages is null || save.Setup is null) return;
        if (!save.HadCummyV5)
        {
            save.HadCummyV5 = true;
            dirty = true;
        }
        if (save.HeadToToe == 0 && Progression.IsFullCoat(stages, blocked ?? []))
        {
            save.HeadToToe = 1;
            dirty = true;
        }
        if (save.Glazed == 0 && partSizes?.GetValueOrDefault("mo") is > 0 and var top && stages.GetValueOrDefault("mo") >= top)
        {
            save.Glazed = 1;
            dirty = true;
        }
    }

    /// What Cummy version 6 unlocks: creampie goals and cravings, and Both Ways.
    private void NoteCreampies()
    {
        if (creampies is null || save.Setup is null) return;
        if (!save.HadCummyV6)
        {
            save.HadCummyV6 = true;
            dirty = true;
        }
        if (save.BothWays == 0 && DrippingHoles.Count >= 2)
        {
            save.BothWays = 1;
            dirty = true;
        }
    }

    /// Parts the wearer doesn't block in Cummy, so Cummy is never asked for one it would refuse. Below version 5 the
    /// blocks aren't known, and Cummy's "blocked" answer moves the aim on instead.
    private IEnumerable<string> Unblocked(IEnumerable<string> parts) => blocked is null ? parts : parts.Where(p => !blocked.Contains(p));

    /// Solo seconds left today.
    public double SoloSecondsLeft(DateTime now) => SoloBook.SecondsLeft(save, now, ModifierBook.For(save));

    /// Pent Up right now, with the verified seconds it has left.
    public bool IsPentUp => save.PentUpSecondsLeft > 0 && ModifierBook.For(save).PentUp;

    /// Whether this character's personality suits the partner's, from their persona tag.
    public bool HasChemistryWith(PeerRecord partner)
        => PersonaCatalog.HaveChemistry(PersonaBook.Personality(save).Id, PersonaOf(partner)?.Personality);

    /// A nearby player's persona tag, or null for a client without personalities.
    public PersonaTag? PersonaOf(PeerRecord player) => personas.TryGetValue(player.Key, out var persona) ? persona : null;

    /// The moon right now, which every client works out the same way.
    public MoonInfo MoonAt(DateTime now) => EorzeaMoon.At(now, balance);

    private bool FullMoonAt(DateTime now) => MoonAt(now).Phase == MoonPhase.FullMoon;

    private double ArousalMoonFactor(DateTime now) => FullMoonAt(now) ? balance.FullMoonArousalFactor : 1;

    private double SceneSinsMoonFactor(DateTime now) => MoonAt(now).Phase == MoonPhase.NewMoon ? balance.NewMoonSceneSinsFactor : 1;

    /// Each Full Moon with a verified tick counts once toward Moon-Touched.
    private void CountFullMoon(DateTime now)
    {
        var moon = MoonAt(now);
        if (moon.Phase != MoonPhase.FullMoon || moon.Cycle == save.LastFullMoonCycle) return;
        save.LastFullMoonCycle = moon.Cycle;
        save.FullMoonsSeen++;
    }

    /// Time with the bonded partner raises the bond's level.
    private void GrowBond(PeerRecord partner)
    {
        if (!Bonds.PaysWith(partner.Key)) return;
        if (Bonds.AddSeconds(partner.Key, balance.TickSeconds * ModifierBook.For(save).BondTime) is not var (before, after)) return;
        if (after > before)
        {
            host.Notify($"Your bond with {partner.Name} reached level {after}. {BondLevels.QuirkOf(after)}.");
            host.SaveProgress();
        }
    }

    /// At bond level 3, the player's own climax and the bonded partner's credited one within 30 seconds pay once.
    private void CheckTogether(DateTime now, PeerRecord partner)
    {
        if (Bonds.LevelWith(partner.Key) < BondLevels.TogetherLevel) return;
        if (lastOwnClimax is not { } mine || lastBondedClimax is not { } theirs) return;
        var title = ModifierBook.For(save);
        if (Math.Abs((mine - theirs).TotalSeconds) > (title.TogetherSeconds ?? balance.TogetherSeconds)) return;
        var pair = mine > theirs ? mine : theirs;
        if (lastTogetherPaid == pair) return;
        lastTogetherPaid = pair;
        var sins = (int)Math.Round(Sins.Together * title.TogetherPay);
        GiveXp(balance.TogetherXp * title.TogetherPay);
        Sins.Earn(save.Wallet, sins);
        goals.Record(GoalKind.ClimaxesTogether);
        host.Notify($"You and {partner.Name} climaxed together. +{sins} Sins.");
    }

    private void RecordTick(DateTime now, ActEntry act, PeerRecord? partner)
    {
        CravingsFromTick(now, act, partner);
        var seconds = (long)balance.TickSeconds;
        goals.Record(GoalKind.SceneSeconds, seconds);
        if (partner is null) goals.Record(GoalKind.SoloSeconds, seconds);
        if (watchers > 0) goals.Record(GoalKind.WatchedSeconds, seconds);
        if (watchers >= 3) goals.Record(GoalKind.CrowdSeconds, seconds);
        if (partner is not null && IsGroupScene) goals.Record(GoalKind.GroupSeconds, seconds);
        if (save.Arousal >= 100) goals.Record(GoalKind.EdgedSeconds, (long)Math.Round(seconds * ModifierBook.For(save).EdgedCount));
        if (!SlappyRules.IsLinkAct(act)) goals.RecordOnce(GoalKind.DistinctAnimations, act.Key);
        if (partner is not null) goals.RecordOnce(GoalKind.DistinctPartners, partner.Key);
        goals.RecordOnce(GoalKind.ActiveDays, now.Date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
    }

    /// A tick with contact, for goals. Both partners count it, whichever of them is entering.
    private void RecordContact(in ContactTick tick)
    {
        if (!tick.Counted) return;
        var seconds = (long)balance.TickSeconds;
        goals.Record(GoalKind.ContactSeconds, seconds);
        if (tick.Opening == ContactAim.Mouth) goals.Record(GoalKind.MouthSeconds, seconds);
        if (tick.IsFast) goals.Record(GoalKind.FastSeconds, seconds);
        if (tick.IsDeep) goals.Record(GoalKind.DeepSeconds, seconds);
        sceneOpenings.Add(tick.Opening!);
        if (sceneOpenings.Count >= 3) save.FullService = 1;
    }

    private void GiveXp(double amount)
    {
        var scaled = amount * (save.Setup?.XpMultiplier ?? 1);
        if (tally is not null) tally.Xp += scaled;
        var result = Progression.AddXp(save, scaled, balance);
        dirty = true;
        if (result.LevelsGained > 0)
        {
            var sins = 0;
            for (var level = save.Level - result.LevelsGained + 1; level <= save.Level; level++) sins += Sins.ForLevel(level);
            Sins.Earn(save.Wallet, sins);
            host.Notify(result.NewTier is { } tier
                ? $"You reached level {save.Level} and the {tier} tier. +{sins} Sins."
                : $"You reached level {save.Level}. +{sins} Sins.");
            if (result.NewTier is { } reached)
                host.Celebrate(new GoalReward(RewardKind.Tier, reached.ToString(), "", 0, $"Level {save.Level}"));
            // Said once, on the level that opens it.
            if (save.Level >= balance.LevelCap && save.Level - result.LevelsGained < balance.LevelCap)
                host.Notify($"You've reached level {balance.LevelCap}. You can prestige from the Profile page or with /corr prestige, whenever you like: levels go on from here.");
            host.SaveProgress();
            LeveledUp?.Invoke(save.Level);
        }
    }

    // ── Edging ─────────────────────────────────────────────────────────────────

    private readonly EdgeCharge edge = new();

    /// The edge charge now, 0 to 1, and whether it's draining.
    public double EdgeFraction => edge.Fraction;
    public bool EdgeDraining => edge.IsDraining;

    /// For the Debug page.
    public void ForceEdge(double fraction) => edge.Force(fraction, balance);

    /// Once a second. Only climax by hand can hold, so only it builds; a pause or hiding empties it.
    private void UpdateEdge(DateTime now)
    {
        if (save.Setup?.AutoClimax != false || save.Paused || save.Hidden)
        {
            edge.Clear();
            return;
        }
        if (verified && save.Arousal >= balance.EdgeArousal && !Arousal.InRefractory(save, now)) edge.Build(1, balance);
        else edge.Idle(1, balance);
    }

    /// The climax takes the charge: its XP again times the charge, and Sins. Returns the XP to pay.
    private double ReleaseEdge(double climaxXp)
    {
        var charge = edge.Release();
        if (charge <= 0) return climaxXp;
        var added = climaxXp * charge;
        var sins = (int)Math.Round(balance.EdgeSins * charge, MidpointRounding.AwayFromZero);
        Sins.Earn(save.Wallet, sins);
        save.ChargedClimaxes++;
        if (charge >= 1) save.FullChargeClimaxes++;
        save.BestCharge = Math.Max(save.BestCharge, charge);
        var shown = added * (save.Setup?.XpMultiplier ?? 1);
        if (tally is not null)
        {
            tally.BestEdge = Math.Max(tally.BestEdge, charge);
            tally.EdgeXp += shown;
        }
        host.Notify(charge >= 1
            ? $"Holding back doubled it: +{shown:0} XP, +{sins} Sins."
            : $"Holding back added {charge * 100:0}%: +{shown:0} XP, +{sins} Sins.");
        return climaxXp + added;
    }

    /// <paramref name="partner"/> is null for a climax alone.
    private void FireClimax(DateTime now, PeerRecord? partner)
    {
        lastOwnClimax = now;
        ownClimaxCount++;
        heldClimax = false;
        finish.Climaxed(now);
        if (tally is not null) tally.OwnClimaxes++;
        Crave(now, CravingKind.Climax);
        goals.Record(GoalKind.Climaxes);
        var mods = ModifierBook.For(save);
        var share = 1.0;
        if (partner is null)
        {
            // Alone pays half, unless an Afterglow Candle use makes it whole.
            share = (ItemBook.TrySpendUse(save, ItemIds.AfterglowCandle) ? 1 : SoloRules.ClimaxXp) * mods.SoloClimaxXp;
            goals.Record(GoalKind.SoloClimaxes);
            if (watchers >= 3) save.CaughtInTheAct++;
        }
        GiveXp(ReleaseEdge(balance.ClimaxXp * mods.ClimaxXp * share));
        save.Arousal = mods.ArousalAfterClimax ?? balance.ArousalAfterClimax;
        save.ArousalAnchorUtc = now;
        save.RefractoryUntilUtc = now.AddSeconds(RefractorySeconds(now, partner));

        // The partner's own client layers them when it credits this climax, so nothing is sent from here. Alone, this
        // client layers its own character.
        host.Notify("You climaxed.");
        // Slappy shows it. Nothing here waits for it or hears back.
        if (SlappyInUse) host.SlappyClimax();
        if (partner is not null) CheckTogether(now, partner);
        // Only a climax with a partner can be one of several together.
        if (partner is not null) shared.OwnClimax(now);
        // A climax with milk to give is a milking.
        if (Lactation.Level(save.Pregnancy, now) >= Lactation.MilkFrom) TakeMilk(now, partner);
        OpenPicker(now, partner);
        // Aftercare: with Cummy version 5, the partner can be licked clean for a while.
        // With version 6, a climax inside them is licked up from that hole.
        if (partner is not null && stages is not null)
            lickOffer = new LickOffer(partner, now + AftercareRules.OfferFor,
                Hole: creampies is null ? null : host.InsideOnto(partner, save.OwnAnatomy, BodyOf(partner)?.Anatomy ?? Anatomy.NotSet));
        host.SaveProgress();
        Climaxed?.Invoke();
    }

    // ── Aftercare ──────────────────────────────────────────────────────────────

    /// Lick clean as it stands now, while it's offered or waiting; null otherwise. Message is the last answer, if any.
    public LickOffer? LickOfferAt(DateTime now) => lickOffer is { } offer && offer.IsOpen(now) ? offer : null;

    /// The last lick's outcome, kept a little while for the UI even after the offer closes.
    public LickOffer? LastLick => lickOffer;

    /// Licks the partner's part nearest this character's genitals. Null when sent, otherwise why not.
    public string? TryLickClean(DateTime now)
    {
        if (Exclusion != Exclusion.None) return SceneCheck.Describe(SceneFailure.Lalafell) + ".";
        if (lickOffer is not { } offer || !offer.IsOpen(now)) return "There's nobody to lick clean right now.";
        if (offer.State == LickState.Waiting) return "The lick is on its way.";
        var blocks = host.PartnerBlocks(offer.Partner);
        var holePart = offer.Hole is { } hole ? CreampieAim.PartOf(hole) : null;
        var part = holePart is not null && blocks?.Contains(holePart) != true
            ? holePart
            : (host.AimOnto(offer.Partner, save.OwnAnatomy) ?? []).FirstOrDefault(p => blocks?.Contains(p) != true) ?? AftercareRules.FallbackPart;
        var outcome = host.SendLick(offer.Partner, part);
        if (outcome == "sent")
        {
            lickOffer = offer with { State = LickState.Waiting, Message = null, AtHole = part == holePart };
            return null;
        }
        var why = outcome switch
        {
            null => "Licking needs Cummy's plugin API 5.",
            "not-paired" => $"{offer.Partner.Name} isn't your Cummy partner, and Cummy isn't in Public mode.",
            "out-of-range" => $"{offer.Partner.Name} is too far away to lick.",
            "blacklisted" => $"{offer.Partner.Name} is on your Cummy blacklist.",
            "queue-full" => "Cummy is busy. Try again in a moment.",
            _ => $"Cummy couldn't send the lick ({outcome}).",
        };
        lickOffer = offer with { Message = why };
        return why;
    }

    /// Cummy's answer to a lick this client sent. Pays once per climax for "licked"; "nothing" allows one more try.
    public void LickAnswered(string name, string world, string result)
    {
        if (lickOffer is not { State: LickState.Waiting } offer || !offer.Partner.Matches(name, world)) return;
        if (result != "licked")
        {
            lickOffer = offer.Retried
                ? offer with { State = LickState.Done, Message = "Nothing came off. Your climax must have landed somewhere else." }
                : offer with { State = LickState.Offered, Retried = true, Message = "Nothing came off there. You can try once more." };
            return;
        }
        var mods = ModifierBook.For(save);
        GiveXp((offer.AtHole ? AftercareRules.CreampieLickXp : AftercareRules.LickXp) * mods.LickXp);
        goals.Record(GoalKind.Licks);
        Bonds.AddSeconds(offer.Partner.Key, AftercareRules.LickBondSeconds);
        var done = offer.AtHole ? $"You licked your creampie out of {offer.Partner.Name}." : $"You licked {offer.Partner.Name} clean.";
        lickOffer = offer with { State = LickState.Paid, Message = done };
        host.Notify(done);
        host.SaveProgress();
    }

    /// A part of this character was licked or kissed clean by that player. A recent scene partner's touch is arousing.
    public void CleanedBy(PeerRecord who, DateTime now) => TouchedBy(who, now, AftercareRules.CleanedArousal);

    /// A lick from that player ended one of this character's creampies. Cummy also reports the same lick lowering Groin
    /// or Butt, in either order, so within the 30-second gap this tops a plain lick's arousal up to the lick-out amount
    /// instead of adding both.
    public void LickedOut(PeerRecord who, DateTime now) => TouchedBy(who, now, AftercareRules.LickedOutArousal);

    /// Arousal from a recent scene partner's lick or kiss, at most <paramref name="amount"/> in each 30-second gap.
    private void TouchedBy(PeerRecord who, DateTime now, double amount)
    {
        if (save.Paused || Exclusion != Exclusion.None || !lastTickWith.TryGetValue(who.Key, out var last) || now - last > AftercareRules.RecentPartner) return;
        var pay = amount;
        if (now - lastCleanedArousal < AftercareRules.CleanedGap)
        {
            pay = amount - lastCleanedPaid;
            if (pay <= 0) return;
            lastCleanedPaid = amount;
        }
        else
        {
            lastCleanedArousal = now;
            lastCleanedPaid = amount;
        }
        save.Arousal = Math.Min(100, save.Arousal + pay);
        dirty = true;
    }

    private double RefractorySeconds(DateTime now, PeerRecord? partner)
    {
        var seconds = balance.RefractorySeconds * ItemBook.RefractoryFactor(save, now) * ModifierBook.For(save).Refractory;
        if (partner is not null && Bonds.LevelWith(partner.Key) >= BondLevels.DevotedLevel) seconds /= 2;
        return Math.Max(balance.MinimumRefractorySeconds, seconds);
    }

    // ── Titles ─────────────────────────────────────────────────────────────────

    /// Why the title can't change right now, or null when it can: not during a scene, nor during refractory. Arousal left
    /// over after a scene doesn't count.
    public string? TitleLock(DateTime now)
    {
        if (sceneStarted is not null) return "Titles can only change outside a scene.";
        if (Arousal.InRefractory(save, now))
            return $"Titles can't change while you recover. {Math.Ceiling((save.RefractoryUntilUtc - now).TotalSeconds):0} seconds left.";
        return null;
    }

    /// Equips a title, or none with null. Null when done, otherwise why not.
    public string? TryEquipTitle(string? id, DateTime now)
    {
        if (save.Setup is null) return "Finish your profile setup first.";
        if (TitleBook.EquipRefusal(save, id) is { } refusal) return refusal;
        if (TitleLock(now) is { } locked) return locked;
        if (save.Titles.Equipped == id) return null;
        save.Titles.Equipped = id;
        host.SaveProgress();
        return null;
    }

    /// Buys a shop title. Null when done, otherwise why not.
    public string? BuyTitle(string id)
    {
        if (save.Setup is null) return "Finish your profile setup first.";
        if (TitleCatalog.Find(id) is not { } title) return "There's no such title.";
        if (TitleBook.BuyRefusal(save, title) is { } refusal) return refusal;
        if (!TitleBook.Buy(save, title)) return "It couldn't be bought.";
        host.Notify($"You bought the {title.Name} title for {title.Price} Sins.");
        host.SaveProgress();
        return null;
    }

    /// What rerolling a daily goal costs right now.
    public long RerollPrice(DateTime now) => goals.RerollPrice(now);

    /// Rerolls today's daily goal at <paramref name="index"/>. Null when done, otherwise why not.
    public string? RerollGoal(int index, DateTime now)
    {
        var old = index >= 0 && index < save.Goals.Daily.Count ? GoalCatalog.Find(save.Goals.Daily[index].Id)?.Text : null;
        if (goals.Reroll(index, now) is { } refusal) return refusal;
        var replacement = GoalCatalog.Find(save.Goals.Daily[index].Id)?.Text;
        host.Notify($"Rerolled \"{old}\" into \"{replacement}\".");
        host.SaveProgress();
        return null;
    }

    /// Buys 3 days of Absolution, after applying any fading owed up to now. Null when done, otherwise why not.
    public string? BuyAbsolution(DateTime now)
    {
        if (Absolution.Refusal(save, now) is { } refusal) return refusal;
        if (Progression.ApplyFading(save, now, balance)) host.Notify($"Your corruption is fading. You're level {save.Level}.");
        if (Absolution.Buy(save, now) is { } failed) return failed;
        host.Notify($"Absolved for {ProfileTimers.Describe(save.AbsolvedUntilUtc - now)}: nothing fades until then, and decay waits its usual time after.");
        host.SaveProgress();
        return null;
    }

    /// Buys the next Indulgence rank. Null when done, otherwise why not.
    public string? BuyIndulgence()
    {
        var price = Indulgences.PriceFor(save);
        if (Indulgences.Buy(save) is { } refusal) return refusal;
        host.Notify($"Indulgence rank {save.IndulgenceRank} for {price} Sins: scene XP ×{Indulgences.Factor(save.IndulgenceRank):0.00} until you prestige.");
        host.SaveProgress();
        return null;
    }

    /// Titles unlocked since the last sample, for the popups. Taken by the engine itself; kept for tests.
    public IReadOnlyList<TitleDef> LastUnlockedTitles { get; private set; } = [];

    private void SyncTitles()
    {
        if (save.Setup is null) return;
        LastUnlockedTitles = TitleBook.Sync(save);
        foreach (var title in LastUnlockedTitles)
        {
            host.Notify(title.IsCosmetic ? $"Title unlocked: {title.Name}." : $"Title unlocked: {title.Name}. {title.Effect}.");
            host.Celebrate(new GoalReward(RewardKind.Title, title.Name, "", 0, title.IsCosmetic ? "Just for show" : title.Effect));
        }
        if (LastUnlockedTitles.Count > 0) host.SaveProgress();
    }

    /// Whether `/corr climax` would fire now, and whether it needs a Hair Trigger use to.
    private (string? Refusal, bool SpendsHairTrigger) CheckManualClimax(DateTime now)
    {
        if (IsExcluded) return (SceneCheck.Describe(SceneFailure.Lalafell) + ".", false);
        if (save.Paused) return ("You're paused.", false);
        if (!verified || verifiedAct is null || (nearestInRange is null && !solo)) return ("There's no verified scene right now.", false);
        if (Arousal.InRefractory(save, now)) return ("You're still recovering from the last one.", false);
        // A title can lower the threshold for free, and a personality can raise every threshold. A Hair Trigger lowers it
        // further, and is only spent when it's needed.
        var mods = ModifierBook.For(save);
        var free = Math.Min(balance.ManualClimaxMinimum, mods.ManualClimaxMinimum ?? double.MaxValue) + mods.ManualClimaxShift;
        var hairTrigger = ItemBook.IsActive(save, ItemIds.HairTrigger, now);
        var minimum = hairTrigger ? Math.Min(ItemBook.HairTriggerMinimum + mods.ManualClimaxShift, free) : free;
        return save.Arousal < minimum
            ? ($"Your arousal needs to be at least {minimum:0} (it's {Math.Floor(save.Arousal):0}).", false)
            : (null, save.Arousal < free);
    }

    /// `/corr climax`. Null when it fired, otherwise why it didn't.
    public string? TryManualClimax(DateTime now)
    {
        var (refusal, spends) = CheckManualClimax(now);
        if (refusal is not null) return refusal;
        if (spends) ItemBook.TrySpendUse(save, ItemIds.HairTrigger);
        FireClimax(now, solo ? null : nearestInRange);
        return null;
    }

    // ── Finishing together ─────────────────────────────────────────────────────

    private readonly FinishPlan finish = new(random);

    /// Automatic climax reached 100 during a countdown and is waiting for its end.
    private bool heldClimax;

    /// "Let partners ask to finish together", from Settings.
    public bool AllowFinishAsks { get; set; } = true;

    /// The close signal and the countdown, to show. Its presses go through the engine below.
    public FinishPlan Finish => finish;

    private void UpdateFinish(DateTime now, PeerRecord? partner, VisiblePlayer? nearest)
    {
        if (save.Paused || save.Hidden || save.Setup is null)
        {
            finish.Reset();
            heldClimax = false;
            return;
        }
        // Only a tag that names this character is for them.
        var theirs = nearest?.Signal is { } signal && selfKey is { } key && signal.TargetHash == BondHashes.Of(key) ? nearest.Value.Signal : null;
        var name = partner?.Name ?? "Your partner";
        foreach (var news in finish.Update(now, verified && !solo ? partner?.Key : null, theirs, nearest?.Tag.Paused == true, AllowFinishAsks))
        {
            switch (news)
            {
                case FinishEvent.PartnerClose: host.Notify($"{name} is close."); break;
                case FinishEvent.PartnerAsked: host.Notify($"{name} wants to finish together in {finish.Seconds} seconds. /corr together to accept. {(ClimaxRefusal(now) is { } notYet ? $"You couldn't climax yet. {notYet}" : "You could climax now.")}"); break;
                case FinishEvent.Started: host.Notify($"{name} is in. {finish.Seconds} seconds."); break;
                case FinishEvent.Refused: host.Notify($"{name} isn't ready to finish yet."); break;
                case FinishEvent.NoAnswer: host.Notify($"{name} didn't answer. Their Corruption may be older, or they've turned asking off."); break;
                case FinishEvent.CalledOff: host.Notify($"{name} called the countdown off."); ReleaseHeld(now); break;
                case FinishEvent.Lost: host.Notify("The countdown ended with the scene."); ReleaseHeld(now); break;
                case FinishEvent.Zero:
                    heldClimax = false;
                    if (TryManualClimax(now) is { } why) host.Notify($"The countdown ended, but you didn't climax. {why}");
                    break;
            }
        }
    }

    /// A countdown that isn't going to end leaves an automatic climax where it would have been without one.
    private void ReleaseHeld(DateTime now)
    {
        if (!heldClimax) return;
        heldClimax = false;
        if (verified && save.Arousal >= 100 && !Arousal.InRefractory(save, now) && save.Setup?.AutoClimax != false)
            FireClimax(now, solo ? null : nearestInRange);
    }

    /// Why a countdown ending now wouldn't end in a climax, or null when it would.
    public string? ClimaxRefusal(DateTime now) => CheckManualClimax(now).Refusal;

    /// Whether to offer the Cum button: climaxes are by hand, arousal is full, and pressing it would fire.
    public bool CanCum(DateTime now) => save.Setup?.AutoClimax == false && save.Arousal >= 100 && CheckManualClimax(now).Refusal is null;

    /// Null when done, otherwise why not. The tag goes out on the next sample, within a second.
    public string? AskToFinish(DateTime now, int seconds)
        => !verified || solo ? "That needs a scene with a partner." : finish.Ask(now, seconds);

    public string? AcceptFinish(DateTime now) => finish.Accept(now) ? null : "Nobody's asking right now.";

    public void RefuseFinish(DateTime now) => finish.Refuse(now);

    public void CallOffFinish(DateTime now)
    {
        if (finish.CallOff(now)) ReleaseHeld(now);
    }

    /// `/corr close`: tells the partner, or takes it back. Null when done, otherwise why not.
    public string? ToggleClose(DateTime now)
    {
        var close = !finish.IsClose(now);
        if (close && (!verified || solo || !finish.SetClose(now, true))) return "That needs a scene with a partner.";
        if (!close) finish.SetClose(now, false);
        return null;
    }

    /// `/corr together`: accepts the partner's ask, calls off a countdown or an ask, or asks.
    public string? Together(DateTime now, int seconds)
    {
        switch (finish.Phase)
        {
            case FinishPhase.Asked: return AcceptFinish(now);
            case FinishPhase.Idle: return AskToFinish(now, seconds);
            default:
                CallOffFinish(now);
                return null;
        }
    }

    // ── Partner's climax and layers ────────────────────────────────────────────

    /// <paramref name="slappyHole"/>: the hole, for a climax read from Slappy filling this character; null for one seen in a tag.
    /// <paramref name="landsNothing"/>: a climax in the mouth, read from Slappy: credited, with nothing to land.
    private void CreditPartnerClimax(DateTime now, PeerRecord peer, string? slappyHole = null, bool landsNothing = false)
    {
        if (save.Paused) return;
        if (!string.Equals(lastTickPartner, peer.Key, StringComparison.OrdinalIgnoreCase)
            || (now - lastTickUtc).TotalSeconds > balance.PartnerClimaxRecencySeconds) return;
        if (lastClimaxCredit.TryGetValue(peer.Key, out var last)
            && (now - last).TotalSeconds < balance.PartnerClimaxLimitSeconds) return;

        lastClimaxCredit[peer.Key] = now;
        PartnerClimaxed?.Invoke(peer);
        if (tally is not null) tally.PartnerClimaxes++;
        GiveXp(balance.ClimaxXp * (ModifierBook.For(save).PartnerClimaxShare ?? balance.PartnerClimaxShare));
        goals.Record(GoalKind.PartnerClimaxes);
        host.Notify($"{peer.Name} climaxed.");
        if (Bonds.PaysWith(peer.Key))
        {
            lastBondedClimax = now;
            CheckTogether(now, peer);
        }
        // Inside, the climax is a creampie; it only lands outside when the hole is blocked (or it isn't inside at all).
        // One read from Slappy already has its hole and waits for nobody's choice.
        if (landsNothing) return;
        if (slappyHole is null) ExpectLanding(now, peer);
        else LandFromSlappy(now, peer, slappyHole);
    }

    // ── Where climaxes land ────────────────────────────────────────────────────

    private readonly ClimaxPicker picker = new();
    private readonly LandingWait landingWait = new();
    private readonly Dictionary<string, LandingTag> landings = new(StringComparer.OrdinalIgnoreCase);
    private bool landingPublished;
    private bool bondsPublished;
    private BondsTag? lastBonds;
    private LandingTag? lastLanding;

    /// A solo climax's own aim, measured at the climax, for when the picker closes.
    private IReadOnlyList<string>? soloAim;

    /// "Choose where your climax lands", from Settings, and only while the picker can be seen. Off until the host says.
    public bool ChooseLanding { get; set; }

    /// The picker as it stands, or null when it's closed.
    public LandingPick? Picker => picker.Open;

    /// The player's pick, or null to let it land by itself. Null when done, otherwise why not.
    public string? PickLanding(DateTime now, string? spot)
    {
        if (picker.Choose(now, spot) is not { } pick) return picker.Open is null ? "There's no climax to choose for." : "That place isn't offered.";
        if (pick.Alone) LayerSelfAlone(spot);
        return null;
    }

    /// After this character's own climax: the picker, or the partner told at once that it lands by itself.
    private void OpenPicker(DateTime now, PeerRecord? partner)
    {
        if (partner is null)
        {
            soloAim = SelfAimOrder(save.OwnAnatomy, host.AimSelf(save.OwnAnatomy));
            // With Slappy only there's nothing to choose alone: Slappy lands it where the body is.
            if (SlappyOnly || !ChooseLanding || !LayerSelfWhenAlone)
            {
                picker.Reset();
                LayerSelfAlone(null);
                return;
            }
        }
        else if (!ChooseLanding)
        {
            picker.Skip(now, partner, ownClimaxCount);
            return;
        }
        var spots = partner is null ? CummyParts.All : LandingSpots.Offered(save.OwnAnatomy, host.HasPenisBones(), BodyOf(partner));
        if (SlappyOnly)
        {
            // Slappy can't be aimed at a part, so only inside is a choice. With none, the climax lands by itself.
            spots = LandingSpots.InsideOnly(spots);
            if (spots.Count == 0)
            {
                picker.Skip(now, partner, ownClimaxCount);
                return;
            }
        }
        picker.Start(now, new LandingPick(partner, ownClimaxCount, spots, now + ClimaxPicker.OpenFor));
    }

    /// A partner's credited climax waits for their choice. Where it would land without one is measured now, while the
    /// bodies are still where they were.
    private void ExpectLanding(DateTime now, PeerRecord peer)
    {
        var body = BodyOf(peer);
        // Inside needs a judge: Cummy from version 6, or Corruption itself with Slappy only. A Slappy link from them into
        // this character is already showing where they are, so it comes before the bones.
        var canInside = body is not null && (creampies is not null || SlappyInUse);
        var linked = canInside && SlappyInUse && LinkedHole(peer) is { } link
            && LandingSpots.CanTake(link, body!.Value.Anatomy, save.OwnAnatomy) ? link : null;
        var hole = canInside ? linked ?? host.InsideOf(peer, body!.Value.Anatomy, save.OwnAnatomy) ?? ForcedHole(body.Value) : null;
        var parts = host.AimParts(peer, body?.Anatomy ?? Anatomy.NotSet) is { Count: > 0 } aimed ? aimed : null;
        var count = tags.TryGetValue(peer.Key, out var tag) ? tag.ClimaxCount : 0;
        if (landingWait.Expect(now, peer, count, new Landing(hole, parts, FullBodyDue(now), body)) is { } older) Land(now, older);
        LandWaiting(now);
    }

    private void LandWaiting(DateTime now)
    {
        var mine = selfKey is { } key ? BondHashes.Of(key) : null;
        foreach (var due in landingWait.Update(now, giver => landings.TryGetValue(giver, out var t) && t.TargetHash == mine ? t : null))
            Land(now, due);
    }

    /// A chosen hole is inside without asking the bones; a chosen part goes first, then the aim. Otherwise as measured.
    private void Land(DateTime now, LandingDue due)
    {
        var (peer, fallback) = (due.Giver, due.Fallback);
        if ((!LayerOnPartnerClimax && !SlappyChosen) || fallback.Body is not { } body) return;
        var aimed = fallback.Parts ?? Shuffled();
        var (hole, parts) = due.Spot switch
        {
            { } spot when LandingSpots.IsHole(spot) => (LandingSpots.CanTake(spot, body.Anatomy, save.OwnAnatomy) ? spot : null, aimed),
            { } spot => (null, [spot, .. aimed.Where(p => p != spot)]),
            _ => (fallback.Hole, aimed),
        };
        if (hole is not null && CreampieFor(now, peer, hole, parts)) return;
        LayerSelfFor(peer, parts, fallback.FullBody);
    }

    private IReadOnlyList<string> Shuffled()
    {
        var parts = CummyParts.All.ToArray();
        random.Shuffle(parts);
        return parts;
    }

    /// A credited partner's climax with their penis tip inside this character: a creampie through its own Cummy, which
    /// steps Groin or Butt itself. True when that settles the climax; false when it should land outside instead, because
    /// it wasn't inside, Cummy is older than version 6, or the hole is blocked. Only a pussy creampie can lead to
    /// conception. Full Body never applies to an inside climax, and its window keeps its climaxes.
    private bool CreampieFor(DateTime now, PeerRecord peer, string hole, IReadOnlyList<string> parts)
    {
        string? outcome;
        // Cummy judges when it's chosen, can, and layering is on. Otherwise Corruption does, with Slappy & Grabby.
        if (!(CummyInUse && creampies is not null && LayerOnPartnerClimax))
        {
            // Corruption is the judge: Cummy isn't asked, so its blocks don't apply and the player's own choices do.
            // Without Slappy nothing shows it, so nothing is counted.
            if (!SlappyInUse || !TakesCreampie(hole)) return false;
            outcome = slappyFill.Creampie(now, hole);
        }
        else
        {
            sentCreampies[(peer.Key, hole)] = now;
            outcome = host.CreampieSelf(peer, hole);
            if (outcome == "blocked") return false;
        }
        // Blacklisted, an unknown hole, no character, or Cummy unusable: nothing lands, and the credit still stands.
        if (outcome is not ("creampied" or "refreshed")) return true;
        lastCreampieFrom[peer.Key] = now;
        Creampied?.Invoke(peer, hole, outcome);

        var mods = ModifierBook.For(save);
        GiveXp(CreampieRules.Xp * mods.CreampieXp);
        goals.Record(GoalKind.Creampies);
        save.CreampiePartners.Add(BondHashes.Of(peer.Key));
        if (outcome == "refreshed")
        {
            save.CreampieRefreshes++;
            if (mods.RefreshArousal > 0) save.Arousal = Math.Min(100, save.Arousal + mods.RefreshArousal);
        }
        Crave(lastTickUtc, CravingKind.Creampie);
        Crave(lastTickUtc, CravingKind.Layer);
        host.Notify(hole == CreampieAim.Pussy ? $"{peer.Name} came inside your pussy." : $"{peer.Name} came inside your ass.");
        // Cum Magnet: one more layer outside, on the nearest part the creampie doesn't already step.
        if (ItemBook.IsActive(save, ItemIds.CumMagnet, DateTime.MaxValue) && LayerOutside(peer, parts, except: [CummyParts.Groin, CummyParts.Butt]))
            ItemBook.TrySpendUse(save, ItemIds.CumMagnet);
        if (CanConceiveIn(hole)) RollConception(now, peer);
        dirty = true;
        return true;
    }

    /// One aimed outside layer from a partner, leaving out <paramref name="except"/>. True when one landed.
    private bool LayerOutside(PeerRecord peer, IReadOnlyList<string> parts, IReadOnlyCollection<string> except)
    {
        if (SlappyOnly) return false;
        foreach (var part in Unblocked(parts).Where(p => !except.Contains(p)))
        {
            var outcome = host.LayerSelf(peer, part);
            if (outcome is "layered" or "advanced")
            {
                PayLayer();
                return true;
            }
            if (outcome is not ("blocked" or "full")) return false;
        }
        return false;
    }

    private void PayLayer()
    {
        GiveXp(balance.LayerXp);
        goals.Record(GoalKind.LayersReceived);
        Crave(lastTickUtc, CravingKind.Layer);
    }

    /// Layers this character through its own Cummy for a partner's credited climax: a random part, trying others while
    /// Cummy says the part is blocked. Only for partners whose client layers itself too (they publish the body tag); an
    /// older client still sends Cummy's own tell instead.
    /// The shot goes to the part nearest the giver's genitals, then the next nearest while a part is full or blocked.
    /// Random only when the bones can't be read. An outside shot never leads to conception, wherever it lands.
    private void LayerSelfFor(PeerRecord peer, IReadOnlyList<string> parts, bool fullBody = false)
    {
        // With Slappy only nothing is layered: no layer XP, no Full Body, and the group window keeps its climaxes.
        if (SlappyOnly || !LayerOnPartnerClimax) return;
        // A group's third climax in a minute coats every unblocked part one stage. Anything but a landed layer falls back
        // to the usual aim.
        if (fullBody && host.LayerSelf(peer, CummyParts.FullBody) is "layered" or "advanced")
        {
            groupClimaxes.Clear();
            PayLayer();
            goals.Record(GoalKind.FullBodyLayers);
            host.Notify("You were drenched head to toe.");
            return;
        }
        var wanted = ItemBook.IsActive(save, ItemIds.CumMagnet, DateTime.MaxValue) ? 2 : 1;
        var landed = 0;
        foreach (var part in Unblocked(parts))
        {
            var outcome = host.LayerSelf(peer, part);
            if (outcome is "layered" or "advanced")
            {
                PayLayer();
                if (++landed >= wanted) break;
                continue;
            }
            // A full part still took the shot, so try another for the layer.
            if (outcome is not ("blocked" or "full")) break;
        }
        if (landed > 0 && wanted > 1) ItemBook.TrySpendUse(save, ItemIds.CumMagnet);
    }


    // ── Pregnancy ──────────────────────────────────────────────────────────────

    /// Whether the player is in the middle of something labour shouldn't start in: a duty, a fight, a cutscene, a
    /// loading screen, an emote or any other animation. Set by the host before each sample. Labour already under way
    /// carries on.
    public bool Busy { get; set; }

    /// Whether the baby is due and labour is waiting for the player to start it. It never starts by itself.
    public bool LabourDue => LabourLength > 0 && PregnancyBook.IsPregnant(save.Pregnancy)
        && !Labour.IsOn(save.Pregnancy) && lastTickOrNow >= save.Pregnancy.DueUtc;

    private DateTime lastTickOrNow;
    private bool labourDueTold;

    /// "Start labour" and `/corr labour`. Null when it started, otherwise why not. Works while paused.
    public string? StartLabour(DateTime now)
    {
        if (IsExcluded) return SceneCheck.Describe(SceneFailure.Lalafell) + ".";
        var p = save.Pregnancy;
        if (Labour.IsOn(p)) return "You're already in labour.";
        if (LabourLength <= 0 || !PregnancyBook.IsPregnant(p) || now < p.DueUtc) return "Your baby isn't due yet.";
        if (Busy) return "Not now. Labour can start once you're free: out of duties and fights, standing with no emote running.";
        PregnancyBook.Confirm(p, now);
        Labour.Start(p, LabourLength);
        host.Notify("You've gone into labour. Push with each contraction: the Push button, or /corr push. "
            + "The birth comes by itself in a few minutes either way.");
        host.SaveProgress();
        return null;
    }

    private void UpdatePregnancy(DateTime now)
    {
        lastTickOrNow = now;
        if (!LabourDue) labourDueTold = false;
        else if (!labourDueTold)
        {
            labourDueTold = true;
            host.Notify("Your baby is due. When you're ready, start labour from your Profile or the HUD in Corruption, or with /corr labour.");
        }
        // Labour is held until the player starts it, so a due pregnancy only waits here.
        switch (PregnancyBook.Update(save.Pregnancy, now, LabourLength, true))
        {
            case PregnancyEvent.Birth:
                var born = save.Pregnancy.BirthLog.LastOrDefault();
                var outcome = born?.Outcome ?? BirthOutcome.None;
                var birthSins = (int)Math.Round(Sins.Birth * ModifierBook.For(save).BirthSins * Nurture.SinsFactor(outcome));
                Sins.Earn(save.Wallet, birthSins);
                if (outcome == BirthOutcome.DotedOn)
                    foreach (var child in born!.Children) ChildTraits.AddThird(random, child);
                var twins = born?.ChildCount >= ChildTraits.TwinCount;
                var father = born?.FatherKey is { Length: > 0 } key ? $" {key.Split('@')[0]}'s {(twins ? "twins" : "child")}" : twins ? " twins" : "";
                Lactation.Start(save.Pregnancy, now, Nurture.LactationDays(outcome), PregnancyBook.MilkAtBirth);
                host.Notify($"You gave birth{(father.Length > 0 ? " to" + father : "")}.{(outcome == BirthOutcome.None ? "" : $" {Nurture.Name(outcome)}:")} +{birthSins} Sins. Rest for two days before your cycle starts again."
                    + (Lactation.IsLactating(save.Pregnancy, now) ? " You're lactating." : ""));
                host.SaveProgress();
                var (fatherName, fatherWorld) = ApiSnapshots.Split(save.Pregnancy.BirthLog.LastOrDefault()?.FatherKey);
                Born?.Invoke(fatherName, fatherWorld);
                break;
            case PregnancyEvent.Revealed:
                host.Notify($"Your belly is starting to show. You're pregnant with {FatherName()}'s {ChildOrTwins()}.");
                host.SaveProgress();
                RaiseConceived();
                break;
            case PregnancyEvent.RecoveryEnded:
                if (save.Pregnancy.CanCarry) host.Notify("You've recovered, and your cycle starts again at day 1.");
                host.SaveProgress();
                RecoveryEnded?.Invoke();
                break;
        }
    }

    /// A carrier nearby whose body tag names this player as the father: told once per pregnancy. The tag only holds a hash,
    /// so nobody else can tell.
    private void NoticeFatherhood(string? selfKey, IReadOnlyList<VisiblePlayer> visible)
    {
        if (selfKey is null || save.Setup is null) return;
        var myHash = BondHashes.Of(selfKey);
        var told = save.Pregnancy.ToldFather;
        foreach (var player in visible)
        {
            if (player.Body is not { } body) continue;
            var credited = save.Pregnancy.ToldChildren;
            if (!body.IsPregnant || body.FatherHash != myHash)
            {
                told.Remove(player.Player.Key);
                credited.Remove(player.Player.Key);
                continue;
            }
            // Her family tag says how many she's carrying. Without one it's a child; a count that turns up a moment
            // after the body tag tops the credit up.
            var children = Math.Max(1, player.Kin?.Expecting ?? 1);
            var already = told.Contains(player.Player.Key) ? Math.Max(1, credited.GetValueOrDefault(player.Player.Key, 1)) : 0;
            if (children <= already) continue;
            var first = told.Add(player.Player.Key);
            credited[player.Player.Key] = children;
            save.Pregnancy.Fathered += children - already;
            host.Notify(children >= ChildTraits.TwinCount ? $"{player.Player.Name} is carrying your twins."
                : first ? $"{player.Player.Name} is carrying your child." : $"{player.Player.Name} is carrying your children.");
            host.SaveProgress();
        }
    }

    /// A breeder's credited climax can lead to conception, decided here on the carrier's side.
    /// Creampies this client sent Cummy itself, so Cummy's own report of them doesn't roll a second time.
    private readonly Dictionary<(string Key, string Hole), DateTime> sentCreampies = new();
    private readonly Dictionary<string, DateTime> lastCummyRoll = new(StringComparer.OrdinalIgnoreCase);

    /// How long after sending a creampie Cummy's report of it still counts as ours, and how often one partner's direct
    /// creampies can roll.
    public static readonly TimeSpan OwnCreampieWindow = TimeSpan.FromSeconds(10);
    public static readonly TimeSpan CummyRollGap = TimeSpan.FromSeconds(60);

    /// Cummy says a creampie started or restarted on this character. One made directly in Cummy (its menu, or another
    /// plugin through it) into the pussy rolls for conception, at most once a minute per partner. A partner whose body
    /// tag is seen needs "can breed"; one without Corruption rolls with no virility factor, as a plugin's Breed does.
    public void CreampieFromCummy(PeerRecord source, string hole, DateTime now)
    {
        if (!CummyInUse || save.Setup is null || !CanConceiveIn(hole) || source.Name.Length == 0) return;
        if (Exclusion != Exclusion.None || host.IsExcluded(source)) return;
        if (sentCreampies.TryGetValue((source.Key, hole), out var sent) && now - sent < OwnCreampieWindow) return;
        if (lastCummyRoll.TryGetValue(source.Key, out var last) && now - last < CummyRollGap)
        {
            host.Log($"Cummy creampie from {source.Key}: no roll, {(now - last).TotalSeconds:0}s since the last one (one a minute).");
            return;
        }
        var body = BodyOf(source);
        if (body is { CanBreed: false })
        {
            host.Log($"Cummy creampie from {source.Key}: no roll, their Corruption doesn't have \"I can breed\" on.");
            return;
        }
        if (!PregnancyBook.HasCycle(save.Pregnancy, now))
        {
            host.Log($"Cummy creampie from {source.Key}: no roll, no running cycle (pregnancy off, can't carry, pregnant or recovering).");
            return;
        }
        lastCummyRoll[source.Key] = now;
        TryConceive(now, source, ConceptionChanceFor(now, source, body), ApiOutcomes.CummySource);
    }

    /// Whether a creampie in this hole rolls for conception: the pussy always, the ass only with the carrier's setting on.
    private bool CanConceiveIn(string hole)
        => hole == CreampieAim.Pussy || (hole == CreampieAim.Ass && save.Pregnancy.AnalCanConceive);

    private void RollConception(DateTime now, PeerRecord peer)
    {
        // A partner with no body tag has no Corruption to say whether they can breed: the carrier's own setting decides,
        // and nothing of theirs raises the chance.
        if (BodyOf(peer) is null)
        {
            if (save.Pregnancy.AllowUntaggedBreeders) TryConceive(now, peer, ConceptionChanceFor(now, peer, null), ApiOutcomes.SceneSource);
            else host.Log($"Creampie from {peer.Key}: no roll, they don't have Corruption and \"Partners without Corruption can get me pregnant\" is off.");
            return;
        }
        if (BodyOf(peer) is not { CanBreed: true } body)
        {
            host.Log($"Creampie from {peer.Key}: no roll, their Corruption doesn't have \"I can breed\" on.");
            return;
        }
        TryConceive(now, peer, ConceptionChanceFor(now, peer, body), ApiOutcomes.SceneSource);
    }

    /// The chance this partner's breeding has now. Their title (Sire) and traits (Virile) raise it when their tags are
    /// known; their Virility Tonic counts through their body tag, which an untagged breeder doesn't have.
    /// <paramref name="callerFactor"/> is a plugin's chance factor; <paramref name="shown"/> gives the chance a secret
    /// pregnancy would have had.
    private double ConceptionChanceFor(DateTime now, PeerRecord peer, BodyTag? body, double callerFactor = 1, bool shown = false)
    {
        var partnerTraits = PersonaOf(peer)?.KnownTraits.Select(t => t.Effects) ?? [];
        var partner = Modifiers.Combine(partnerTraits.Prepend(TitleCatalog.Find(TitleOf(peer))?.Bonus ?? Modifiers.None));
        var titles = ModifierBook.For(save).ConceptionOwn * partner.ConceptionPartner * callerFactor;
        var blocked = save.Paused || save.Hidden;
        return shown
            ? PregnancyBook.ShownConceptionChance(save, now, body?.Virile == true, Bonds.LevelWith(peer.Key), blocked, titles)
            : PregnancyBook.ConceptionChance(save, now, body?.Virile == true, Bonds.LevelWith(peer.Key), blocked, titles);
    }

    /// Rolls once. A conception is secret: the partner is the father and the source is kept, but nobody is told until a
    /// test or day 5 confirms it.
    private bool TryConceive(DateTime now, PeerRecord peer, double chance, string source)
    {
        if (chance <= 0)
        {
            host.Log($"Conception roll from {peer.Key} ({source}): chance 0 (cycle phase, Contraceptive, paused or hidden).");
            return false;
        }
        var roll = random.NextDouble();
        host.Log($"Conception roll from {peer.Key} ({source}): chance {chance:P0}, rolled {roll:0.00}, {(roll < chance ? "conceived" : "missed")}.");
        if (roll >= chance) return false;
        PregnancyBook.Conceive(save.Pregnancy, now, peer.Key, source);
        ExpectChildren(peer);
        host.SaveProgress();
        return true;
    }

    /// The father's name, from the saved `Name@World`.
    private string FatherName() => ApiSnapshots.Split(save.Pregnancy.FatherKey).Name is { Length: > 0 } name ? name : "someone";

    /// Conceived, at confirmation, with the saved father and source.
    private void RaiseConceived()
    {
        var (name, world) = ApiSnapshots.Split(save.Pregnancy.FatherKey);
        Conceived?.Invoke(name, world, save.Pregnancy.ConceivedSource ?? ApiOutcomes.SceneSource);
    }

    /// A Pregnancy Test. Always used up unless the pregnancy is already known.
    private string? TakeTest(DateTime now)
    {
        switch (PregnancyBook.Test(save.Pregnancy, now))
        {
            case PregnancyBook.TestResult.AlreadyKnown:
                return "You already know you're pregnant.";
            case PregnancyBook.TestResult.Positive:
                host.Notify($"Positive. You're pregnant with {FatherName()}'s {ChildOrTwins()}.");
                RaiseConceived();
                return null;
            default:
                host.Notify("Negative. You aren't pregnant.");
                return null;
        }
    }

    private void CravingsFromTick(DateTime now, ActEntry act, PeerRecord? partner)
    {
        var p = save.Pregnancy;
        if (!PregnancyBook.IsConfirmed(p) || p.Craving is not { } craving || p.CravingMet) return;
        p.CravingSeconds += balance.TickSeconds;
        var newToday = !SlappyRules.IsLinkAct(act) && !save.Goals.DaySeen.Contains($"{GoalKind.DistinctAnimations}:{act.Key}");
        var met = craving switch
        {
            CravingKind.BondedScene => partner is not null && Bonds.PaysWith(partner.Key),
            CravingKind.TenMinutes => p.CravingSeconds >= CravingBook.TenMinutesSeconds,
            CravingKind.Watched => watchers > 0,
            CravingKind.NewAnimation => newToday,
            _ => false,
        };
        if (met) Crave(now, craving);
    }

    private void Crave(DateTime now, CravingKind kind)
    {
        if (CravingBook.Met(save.Pregnancy, kind)) Satisfied(now);
    }

    private bool SatisfyCraving(DateTime now)
    {
        if (!CravingBook.Treat(save.Pregnancy)) return false;
        Satisfied(now);
        return true;
    }

    private void Satisfied(DateTime now)
    {
        var sins = (int)Math.Round(Sins.Craving * ModifierBook.For(save).CravingSins);
        Sins.Earn(save.Wallet, sins);
        goals.Record(GoalKind.CravingsSatisfied);
        save.Arousal = Math.Min(100, save.Arousal + CravingBook.SatisfiedArousal);
        save.ArousalAnchorUtc = now;
        host.Notify($"Your craving is satisfied. +{sins} Sins.");
        CareFromCraving(now);
        dirty = true;
    }

    /// Settings: turn pregnancy on with these roles. Null when done, otherwise why not.
    public string? EnablePregnancy(bool carry, bool breed, int startDay, DateTime now)
    {
        if (PregnancyBook.Enable(save.Pregnancy, carry, breed, startDay, now) is { } refusal) return refusal;
        host.SaveProgress();
        return null;
    }

    /// The welcome window's choices, all at once. The profile setup only applies before setup is done, since it's locked
    /// afterward. Null when done, otherwise why not, with nothing changed.
    public string? CompleteWelcome(WelcomeChoices choices, DateTime now)
    {
        var p = choices.Pregnancy;
        if (save.Setup is null && choices.Setup is null) return "Choose your profile setup first.";
        if (p.On && !p.Carry && !p.Breed) return "Choose at least one pregnancy role, or leave pregnancy off.";
        // The persona is locked once chosen, so it's only taken when none is set yet.
        var choosing = Welcome.NeedsPersona(save);
        if (choosing && PersonaBook.Refusal(choices.Persona?.Personality, choices.Persona?.Traits ?? []) is { } personaRefusal)
            return personaRefusal;

        if (save.Setup is null) CompleteSetup(choices.Setup!, now);
        if (choosing)
        {
            save.Setup!.Personality = choices.Persona!.Personality;
            save.Setup.Traits = [.. choices.Persona.Traits];
        }
        save.Anatomy = choices.Anatomy;
        if (p.On)
        {
            // While pregnant only breeding can change, and carrying stays on whatever was chosen.
            PregnancyBook.Enable(save.Pregnancy, p.Carry || PregnancyBook.IsConfirmed(save.Pregnancy), p.Breed, p.StartDay, now);
            save.Pregnancy.Enabled = true;
            save.Pregnancy.ChanceFactor = Math.Clamp(p.ChanceFactor, PregnancyBook.MinChanceFactor, PregnancyBook.MaxChanceFactor);
        }
        else if (save.Pregnancy.Enabled) PregnancyBook.Disable(save.Pregnancy);

        save.WelcomeVersion = Welcome.CurrentVersion;
        host.Notify("You're all set. Everything here can be changed later in Settings, except your locked profile.");
        host.SaveProgress();
        return null;
    }

    /// Profile: climax automatically at 100, or only by hand. Can change any time.
    public void SetAutoClimax(bool auto)
    {
        if (save.Setup is not { } setup || setup.AutoClimax == auto) return;
        setup.AutoClimax = auto;
        if (auto) edge.Clear();
        host.SaveProgress();
    }

    /// Profile: how fast arousal builds, within the setup's range. Can change any time.
    public void SetArousalGain(double gain)
    {
        if (save.Setup is not { } setup) return;
        setup.ArousalGain = Math.Round(Math.Clamp(gain, ProfileSetup.MinArousalGain, ProfileSetup.MaxArousalGain), 2);
        host.SaveProgress();
    }

    /// Settings: what this character has, sent to partners in the body tag.
    public void SetAnatomy(Anatomy anatomy)
    {
        save.Anatomy = anatomy;
        host.SaveProgress();
    }

    /// Settings, after asking: ends any pregnancy, the cycle and cravings.
    public void DisablePregnancy()
    {
        PregnancyBook.Disable(save.Pregnancy);
        host.Notify("Pregnancy is off.");
        host.SaveProgress();
    }

    // ── Items ──────────────────────────────────────────────────────────────────

    /// Null when bought, otherwise why not.
    public string? BuyItem(string id)
    {
        if (ItemBook.Buy(save, id) is { } refusal) return refusal;
        host.SaveProgress();
        return null;
    }

    /// Null when used, otherwise why not. Instant items go through <see cref="UseInstant"/>.
    public string? UseItem(string id, DateTime now)
    {
        if (ItemBook.Use(save, id, now, item => UseInstant(item, now)) is { } refusal) return refusal;
        // The test and the pill say what happened themselves.
        if (id is not (ItemIds.PregnancyTest or ItemIds.MorningAfter or ItemIds.CheckUp)) host.Notify($"You used {ItemCatalog.Find(id)!.Name}.");
        goals.Record(GoalKind.ItemsUsed);
        host.SaveProgress();
        return null;
    }

    /// A Do Not Disturb Sign: 20 more solo minutes today. Always useful, so never refused.
    private string? AddSoloTime(DateTime now)
    {
        SoloBook.Rollover(save, now);
        save.SoloBonusSecondsToday += SoloBook.SignSeconds;
        return null;
    }

    private string? Said(string message)
    {
        host.Notify(message);
        return null;
    }

    /// Instant items act on pregnancy or solo time. Null when it applied, otherwise why not.
    private string? UseInstant(ItemDef item, DateTime now) => item.Id switch
    {
        ItemIds.PregnancyTest => TakeTest(now),
        ItemIds.MorningAfter => PregnancyBook.MorningAfter(save.Pregnancy, now) is { } tooLate ? tooLate : Said(PregnancyBook.PillTaken),
        ItemIds.HormoneTea => PregnancyBook.HormoneTea(save.Pregnancy, now),
        ItemIds.SwiftLabour => PregnancyBook.SwiftLabour(save.Pregnancy),
        ItemIds.CravingTreat => !PregnancyBook.IsConfirmed(save.Pregnancy) ? PregnancyBook.NeedsConfirmed
            : SatisfyCraving(now) ? null : "You have no craving to satisfy right now.",
        ItemIds.CheckUp => HaveCheckUp(now),
        ItemIds.DoNotDisturb => AddSoloTime(now),
        _ => $"{item.Name} can't be used right now.",
    };

    // ── Safeword ───────────────────────────────────────────────────────────────

    /// Stops everything at once. The tag goes out on the next sample, and nothing here waits for the partner.
    public void Pause()
    {
        if (save.Paused) return;
        save.Paused = true;
        ticker.Reset();
        verified = false;
        verifiedAct = null;
        finish.Reset();
        heldClimax = false;
        edge.Clear();
        OnStage = false;
        picker.Reset();
        landingWait.Clear();
        EndLinks();
        Status = Status with { State = SceneState.Paused, Failure = SceneFailure.Paused };
        host.Notify("Paused: scene XP and arousal have stopped. /corr resume to continue.");
        host.SaveProgress();
    }

    /// Hiding takes this character's tag down on the next sample, and cancels any layer still waiting to go out.
    public void SetHidden(bool hidden)
    {
        if (save.Hidden == hidden) return;
        save.Hidden = hidden;
        finish.Reset();
        picker.Reset();
        landingWait.Clear();
        heldClimax = false;
        if (hidden)
        {
            edge.Clear();
            OnStage = false;
        }
        host.Notify(hidden
            ? "You're hidden: other players can't see you have Corruption, and scenes can't earn."
            : "You're visible again.");
        host.SaveProgress();
    }

    public void Resume()
    {
        if (!save.Paused) return;
        save.Paused = false;
        host.Notify("Resumed.");
        host.SaveProgress();
    }

    /// `/corr prestige confirm` or the Profile button. Null when it happened, otherwise why not.
    public string? Prestige(DateTime now)
    {
        if (PrestigeRules.Refusal(save, balance) is { } refusal) return refusal;
        PrestigeRules.Apply(save, now, balance);
        ticker.Reset();
        lastTickXp = 0;
        host.Notify($"You prestiged. You're back at level 1 with {PrestigeRules.Label(save.Prestige, balance.StarsWithBonus)}.");
        host.SaveProgress();
        PayRewards();
        return null;
    }

    /// Bond, or Bond back. Null on success, otherwise why not.
    public string? RequestBond(PeerRecord player)
    {
        if (Bonds.Request(player.Key) is { } refusal) return refusal;
        host.SaveProgress();
        return null;
    }

    /// Ends the bond with this player, or withdraws the request to them.
    public void Unbond(string playerKey)
    {
        if (Bonds.Unbond(playerKey)) host.SaveProgress();
    }

    public void ResetProgress(DateTime now)
    {
        save.ResetProgress(now);
        edge.Clear();
        ticker.Reset();
        lastTickXp = 0;
        host.SaveProgress();
    }

    /// Ends the session cleanly: the final save happens through the host.
    public void Flush()
    {
        host.SaveProgress();
        dirty = false;
    }
}
