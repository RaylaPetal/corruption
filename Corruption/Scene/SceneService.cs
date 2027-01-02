using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Corruption.Bridges;
using Corruption.Core;
using Corruption.Game;
using Corruption.Ipc;
using Corruption.Mods;
using Corruption.Plate;
using Dalamud.Game.ClientState.Keys;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.UI;
using Dalamud.Bindings.ImGui;

namespace Corruption.Scene;

/// The plugin's one running loop: finds the logged-in character, samples the game once a second, and connects the
/// engine to the tag, Cummy and the nameplate text. Framework thread.
public sealed class SceneService : IDisposable, IEngineHost
{
    private static readonly TimeSpan SampleInterval = TimeSpan.FromSeconds(1);

    /// How long a climax keeps showing on the nameplate.
    private const double PlateClimaxSeconds = 15;

    /// How far away tags are read, for nameplates. Scenes need far less.
    private const float TagReadRangeYalms = 50;

    private readonly Settings settings;
    private readonly Balance balance;

    public Balance Balance => balance;
    private readonly PenumbraIpc penumbra;
    private readonly ActsService acts;
    private readonly ActDetector detector;
    private readonly SimpleHeelsIpc heels;
    private readonly CummyBridge cummy;
    private readonly SlappyBridge slappy;
    private readonly PlateLabels plates;
    private readonly BridgeHub bridges;
    private readonly Action<GoalReward> celebrate;
    private readonly string progressPath;

    /// What this client has seen of other players' levels, to doubt one that rises faster than it can be earned.
    private readonly string seenPath;
    private readonly SeenFile seen;
    private DateTime seenSavedUtc = DateTime.UtcNow;
    private bool seenChanged;
    private const double SeenSaveSeconds = 300;
    private readonly string backupDirectory;
    private readonly ProgressFile progress;

    private ulong contentId;
    private DateTime nextSample = DateTime.MinValue;
    private readonly KeyWatcher keys = new();
    private string? startupError;

    /// The character the engine belongs to. 0 while there is none.
    public ulong CharacterId => currentEngine is null ? 0 : contentId;

    /// Null while no character is logged in.
    public SceneEngine? Engine
    {
        get => currentEngine;
        private set
        {
            if (currentEngine == value) return;
            currentEngine = value;
            EngineChanged?.Invoke(value);
        }
    }

    private SceneEngine? currentEngine;

    /// The engine changed, such as on a character change or logout (null). For the plugin API's event forwarding.
    public event Action<SceneEngine?>? EngineChanged;

    /// The engine was sampled, once a second on the framework thread. For the plugin API's change detection.
    public event Action<DateTime>? Sampled;

    /// Whether the climax picker would be seen: not on a cleared screen, nor in a cutscene or GPose unless windows show there.
    public bool PickerCanShow => !ScreenCleared
        && (settings.ShowInCutscenesAndGpose || !(Plugin.PluginInterface.UiBuilder.CutsceneActive || Plugin.ClientState.IsGPosing));

    /// One of the optional keys was pressed. The safeword isn't one: it's handled here.
    public event Action<QuickAction>? KeyPressed;

    /// `/corr clear`: nothing of Corruption is drawn on this client, while everything goes on as before. Only in memory,
    /// so a reload always brings it back.
    public bool ScreenCleared
    {
        get => plates.Hidden;
        set => plates.Hidden = value;
    }

    private readonly ContactService contact = new();

    /// What labour never starts in the middle of.
    private static readonly Dalamud.Game.ClientState.Conditions.ConditionFlag[] BusyFlags =
    [
        Dalamud.Game.ClientState.Conditions.ConditionFlag.BoundByDuty, Dalamud.Game.ClientState.Conditions.ConditionFlag.BoundByDuty56,
        Dalamud.Game.ClientState.Conditions.ConditionFlag.BoundByDuty95, Dalamud.Game.ClientState.Conditions.ConditionFlag.InCombat,
        Dalamud.Game.ClientState.Conditions.ConditionFlag.BetweenAreas, Dalamud.Game.ClientState.Conditions.ConditionFlag.BetweenAreas51,
        Dalamud.Game.ClientState.Conditions.ConditionFlag.OccupiedInCutSceneEvent, Dalamud.Game.ClientState.Conditions.ConditionFlag.WatchingCutscene,
        Dalamud.Game.ClientState.Conditions.ConditionFlag.WatchingCutscene78, Dalamud.Game.ClientState.Conditions.ConditionFlag.Occupied,
        Dalamud.Game.ClientState.Conditions.ConditionFlag.OccupiedInQuestEvent, Dalamud.Game.ClientState.Conditions.ConditionFlag.OccupiedInEvent,
        Dalamud.Game.ClientState.Conditions.ConditionFlag.Crafting, Dalamud.Game.ClientState.Conditions.ConditionFlag.Gathering,
        Dalamud.Game.ClientState.Conditions.ConditionFlag.Fishing, Dalamud.Game.ClientState.Conditions.ConditionFlag.Mounted,
        Dalamud.Game.ClientState.Conditions.ConditionFlag.Casting, Dalamud.Game.ClientState.Conditions.ConditionFlag.Performing,
        Dalamud.Game.ClientState.Conditions.ConditionFlag.Unconscious,
    ];

    /// What this character and their scene partner are doing with each other right now.
    public ContactState Contact => contact.State;

    /// What a contact reading costs, in milliseconds, for the Debug page.
    public double ContactCost => contact.AverageMilliseconds;

    /// Who's nearby with Corruption, as of the last sample.
    public IReadOnlyList<VisiblePlayer> Nearby { get; private set; } = [];

    public SceneService(Settings settings, Balance balance, PenumbraIpc penumbra, ActsService acts, ActDetector detector,
        SimpleHeelsIpc heels, CummyBridge cummy, SlappyBridge slappy, PlateLabels plates, BridgeHub bridges, Action<GoalReward> celebrate, string configDirectory)
    {
        this.bridges = bridges;
        this.settings = settings;
        this.balance = balance;
        this.penumbra = penumbra;
        this.acts = acts;
        this.detector = detector;
        this.heels = heels;
        this.cummy = cummy;
        this.slappy = slappy;
        this.plates = plates;
        this.celebrate = celebrate;
        bridges.SaveProgress = SaveProgress;

        progressPath = Path.Combine(configDirectory, "progress.json");
        backupDirectory = Path.Combine(configDirectory, "backups");
        // Once this install has written a sealed file, one without a good seal was edited by hand.
        progress = SaveBackups.LoadWithRecovery<ProgressFile>(progressPath, backupDirectory,
            settings.ProgressSealed ? SealRule.Required : SealRule.AcceptUnsealed, out var error);
        startupError = error ?? acts.LoadError;
        seenPath = Path.Combine(configDirectory, "seen.json");
        seen = JsonStore.Load<SeenFile>(seenPath, out var seenError);
        if (seenError is not null) Plugin.Log.Warning(seenError);

        heels.BecameAvailable += OnHeelsAvailable;
        cummy.LickResult += OnLickResult;
        cummy.PartChanged += OnPartChanged;
        cummy.CreampieChanged += OnCreampieChanged;
        Plugin.Framework.Update += OnUpdate;
    }

    public void Dispose()
    {
        Plugin.Framework.Update -= OnUpdate;
        heels.BecameAvailable -= OnHeelsAvailable;
        cummy.LickResult -= OnLickResult;
        cummy.PartChanged -= OnPartChanged;
        cummy.CreampieChanged -= OnCreampieChanged;
        Engine?.Flush();
        SaveSeen();
        bridges.EndSession();
    }

    private void SaveSeen()
    {
        if (!seenChanged) return;
        seenChanged = false;
        seenSavedUtc = DateTime.UtcNow;
        LevelWatch.Prune(seen);
        try { JsonStore.Save(seenPath, seen); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Plugin.Log.Warning(ex, "Couldn't save seen.json."); }
    }

    private void OnUpdate(IFramework framework)
    {
        CheckKeys();

        var now = DateTime.UtcNow;
        if (Engine is { } current)
        {
            contact.Update(now, current);
            // The heart is only asked while a scene, or a creampie still counted from one, depends on it.
            slappy.Update(now, current.SlappyChosen && (current.Status.State != SceneState.Idle || current.SlappyFilledHoles.Count > 0 || slappyLinked));
            bridges.UpdateToys(now, current, contact.State);
            bridges.UpdateNewborn(now, current);
        }
        if (now < nextSample) return;
        nextSample = now + SampleInterval;

        penumbra.Refresh();
        acts.Update();
        UpdateSession(now);

        if (Engine is { } engine && Plugin.ObjectTable.LocalPlayer is { } me)
        {
            var pose = PoseReader.Read(me);
            var act = detector.Update(now, pose, PoseReader.RaceCode(me));
            var labelled = ReadNearby(me);
            Nearby = labelled.Select(l => l.Player).ToList();
            var self = $"{me.Name.TextValue}@{me.HomeWorld.Value.Name.ExtractText()}";
            engine.LayerOnPartnerClimax = settings.LayerOnPartnerClimax;
            engine.LayerSelfWhenAlone = settings.LayerSelfWhenAlone;
            engine.AllowFinishAsks = settings.AllowFinishAsks;
            engine.ChooseLanding = settings.ChooseClimaxLanding && PickerCanShow;
            engine.ClimaxEffect = settings.ClimaxEffect;
            engine.StartSlappyLinks = settings.StartSlappyLinks;
            engine.CountSlappyLinks = settings.CountSlappyLinks;
            // With Cummy chosen, Slappy's links aren't read at all.
            var links = engine.SlappyChosen ? SlappyLinks(me) : [];
            slappyLinked = links.Count > 0;
            // Taken even when they won't be used, so old reports never wait for a later sample.
            var cames = SlappyCames(me);
            engine.NoteDetectedAnatomy(bridges.Worn.Anatomy(me));
            engine.Busy = act is not null || slappyLinked || !PoseReader.IsPlain(me) || BusyFlags.Any(flag => Plugin.Condition[flag]);
            engine.TakePussyCreampies = settings.TakePussyCreampies;
            engine.TakeAssCreampies = settings.TakeAssCreampies;
            engine.Sample(now, new SceneSample(act, pose, me.Position, Nearby, CountWatchers(me, engine.Status.Partner),
                cummy.LayerCount, self, detector.Excluded,
                cummy.HasV5 ? cummy.Stages : null, cummy.HasV5 ? cummy.Blocked : null, cummy.HasV5 ? cummy.PartSizes : null,
                cummy.HasV6 ? cummy.Creampies : null, PoseReader.ExclusionOf(me), contact.State, slappy.Heart, links, performer,
                engine.SlappyChosen ? cames : null, slappy.CameEvents));
            contact.PartnerId = engine.IsVerified && engine.Status.Partner is { } partner
                ? labelled.FirstOrDefault(l => l.Player.Player.Key == partner.Key).EntityId : 0;
            UpdatePlates(engine, me, labelled);
            bridges.Update(now, engine, self);
            PublishBelly(bridges.OwnBellyTag(engine.Save)?.Format());
            Sampled?.Invoke(now);
        }
        else if (plates.Current.Count > 0)
        {
            plates.Current = new Dictionary<uint, RenderedPlate>();
            Nearby = [];
        }
    }

    private void OnHeelsAvailable() => Engine?.RepublishTag();

    /// Cummy's answer to a lick sent from Lick clean.
    private void OnLickResult(string name, string world, string part, string result)
    {
        if (Engine is { CummyInUse: true } engine) engine.LickAnswered(name, world, result);
    }

    /// A part of the wearer changed. Only a lick or kiss that cleaned it, by someone named, matters to Corruption.
    private void OnPartChanged(string part, int from, int to, string cause, string name, string world)
    {
        if (Engine is not { CummyInUse: true } || to >= from || name.Length == 0 || cause is not (CummyIpcClient.CummyStrings.CauseLick or CummyIpcClient.CummyStrings.CauseKiss)) return;
        Engine?.CleanedBy(new PeerRecord { Name = name, World = world }, DateTime.UtcNow);
    }

    /// A creampie on the wearer started or ended. A new one can lead to conception; one licked away by someone named is
    /// being licked out.
    private void OnCreampieChanged(string hole, bool active, int secondsLeft, string cause, string name, string world)
    {
        if (Engine is not { CummyInUse: true } || name.Length == 0) return;
        var who = new PeerRecord { Name = name, World = world };
        if (active && cause == CummyIpcClient.CummyStrings.CauseCreampie) Engine?.CreampieFromCummy(who, hole, DateTime.UtcNow);
        else if (!active && cause == CummyIpcClient.CummyStrings.CauseLick) Engine?.LickedOut(who, DateTime.UtcNow);
    }

    /// Who gets nameplate text: this character, and nearby players whose tag this client can read.
    private void UpdatePlates(SceneEngine engine, IPlayerCharacter me, List<(uint EntityId, VisiblePlayer Player)> nearby)
    {
        var now = DateTime.UtcNow;
        var texts = new PlateTexts(settings.PlateTemplate, settings.PlateActTemplate, settings.PlateClimaxTemplate,
            settings.PlateCycleSeconds, PlateClimaxSeconds);
        var labels = new Dictionary<uint, RenderedPlate>();
        var titles = settings.TitlePosition != TitlePosition.Off;

        // With the text turned off, the title and the interest line can still show on their own.
        RenderedPlate? Label(bool showText, PlateValues values, PlateScene scene)
        {
            var interest = settings.ShowInterestLine ? values.Interest : "";
            var label = showText ? PlateComposer.ComposeNow(now, texts, values, scene) : titles ? PlateComposer.TitleOnly(values) : null;
            if (label is null) return interest.Length > 0 ? new RenderedPlate("", Vector3.One, null, null, interest) : null;
            return label with { Title = titles ? label.Title : null, Interest = interest };
        }

        if (!engine.IsExcluded && Label(settings.PlateShowOwn, engine.OwnPlate, engine.OwnPlateScene) is { } own) labels[me.EntityId] = own;
        foreach (var (entityId, player) in nearby)
        {
            if (entityId == 0 || engine.PlateOf(player.Player) is not { } values) continue;
            // Remembered whether or not their plate is drawn, so turning plates off doesn't lose track of anyone.
            values = values with { Doubted = !LevelWatch.Believe(seen, player.Player.Key, values.Level, values.Prestige, now, balance) };
            seenChanged = true;
            if (Label(settings.PlateShowPartners, values, engine.PlateSceneOf(player.Player)) is { } label) labels[entityId] = label;
        }
        plates.Current = labels;
        if ((now - seenSavedUtc).TotalSeconds >= SeenSaveSeconds) SaveSeen();
    }

    private void UpdateSession(DateTime now)
    {
        var id = Plugin.PlayerState.ContentId;
        if (id == contentId) return;

#if DEBUG
        // Logging out or switching character ends a test pregnancy, so it can't be saved under the next session.
        DebugSandboxEnd();
#endif
        Engine?.Flush();
        bridges.EndSession();
        contentId = id;
        Engine = null;
        ScreenCleared = false;
        contact.PartnerId = 0;
        heels.Publish(null);
        heels.PublishExtra(null);
        heels.PublishBody(null);
        heels.PublishTitle(null);
        heels.PublishPersona(null);
        heels.PublishSignal(null);
        heels.PublishLanding(null);
        heels.PublishBonds(null);
        heels.PublishStage(null);
        heels.PublishKin(null);
        heels.PublishMilk(null);
        heels.PublishBump(null);
        heels.PublishRub(null);
        PublishBelly(null);
        if (id == 0) return;
        cummy.ReadLayerCount();

        var save = progress.ForCharacter(id, now);
        Engine = new SceneEngine(save, balance, this);
        Engine.NoteCreator(CreatorTitle.IsCreator(id));

        if (startupError is { } error)
        {
            Notifier.Error(error);
            startupError = null;
        }
        if (save.Paused) Notifier.Info("You're still paused. /corr resume to continue.");
    }

    /// Every nearby player with a Corruption tag, except those Corruption leaves out: everything that looks at who's
    /// nearby starts here, so nothing further on has to check again. Reading a tag only touches this client's SimpleHeels, so it costs no
    /// traffic. Tags are limited to what's close enough to matter.
    private string? publishedBelly;

    /// The belly tag only goes out when it changes: it's the same for hours at a time.
    private void PublishBelly(string? value)
    {
        if (value == publishedBelly) return;
        if (heels.PublishBelly(value)) publishedBelly = value;
    }

    /// The nearest performer on stage this character is watching, as of the last sample. Null for none.
    private PeerRecord? performer;

    private List<(uint EntityId, VisiblePlayer Player)> ReadNearby(IPlayerCharacter me)
    {
        performer = null;
        var performerDistance = float.MaxValue;
        var nearby = new List<(uint, VisiblePlayer)>();
        var bellies = new List<(float Distance, BellyPose.Target Target)>();
        var labours = new List<(float Distance, BellyPose.Lying Target)>();
        foreach (var obj in Plugin.ObjectTable)
        {
            if (obj is not IPlayerCharacter pc || pc.Address == me.Address) continue;
            var distance = Vector3.Distance(me.Position, pc.Position);
            if (distance > TagReadRangeYalms || heels.Read(pc.ObjectIndex) is not { } tag) continue;
            if (PoseReader.ExclusionOf(pc) != Exclusion.None) continue;
            if (heels.ReadBelly(pc.ObjectIndex) is { } belly) bellies.Add((distance, new BellyPose.Target(pc.ObjectIndex, pc.EntityId, belly.Amount)));
            var player = new PeerRecord { Name = pc.Name.TextValue, World = pc.HomeWorld.Value.Name.ExtractText() };
            var onStage = heels.ReadStage(pc.ObjectIndex);
            // Watching is this client's own view: its target, or where it stands and faces.
            if (distance < performerDistance && AudienceCheck.IsPerforming(onStage, tag)
                && AudienceCheck.IsWatching(me.Position, me.Rotation, me.TargetObjectId == pc.GameObjectId, pc.Position, balance))
            {
                performer = player;
                performerDistance = distance;
            }
            var bump = heels.ReadBump(pc.ObjectIndex);
            if (bump is { Labour: true }) labours.Add((distance, new BellyPose.Lying(pc.ObjectIndex, pc.EntityId)));
            nearby.Add((pc.EntityId, new VisiblePlayer(player, distance, PoseReader.Read(pc), tag, heels.ReadExtra(pc.ObjectIndex),
                heels.ReadBody(pc.ObjectIndex), heels.ReadTitle(pc.ObjectIndex), heels.ReadPersona(pc.ObjectIndex), heels.ReadSignal(pc.ObjectIndex), heels.ReadLanding(pc.ObjectIndex), heels.ReadBonds(pc.ObjectIndex), onStage, pc.Position, heels.ReadKin(pc.ObjectIndex), heels.ReadMilk(pc.ObjectIndex),
                bump, heels.ReadRub(pc.ObjectIndex), heels.ReadInterest(pc.ObjectIndex), heels.ReadPing(pc.ObjectIndex))));
        }
        bridges.OtherBellies = [.. bellies.OrderBy(b => b.Distance).Select(b => b.Target)];
        bridges.OtherLabours = [.. labours.OrderBy(b => b.Distance).Select(b => b.Target)];
#if DEBUG
        if (DebugPartnerActive)
        {
            var debug = new PeerRecord { Name = DebugName, World = DebugWorld };
            nearby.Add((0, new VisiblePlayer(debug, DebugDistance, DebugTag.Pose, DebugTag, DebugExtra, DebugBody, DebugTitle, DebugPersona, DebugSignal, DebugLanding, OnStage: DebugOnStage, Kin: DebugKin, Milk: DebugMilk, Bump: DebugBump, Rub: DebugRub, Interest: DebugInterest, Ping: DebugPing)));
            // The simulated player has no body to face, so being on stage is enough to be watched.
            if (performer is null && AudienceCheck.IsPerforming(DebugOnStage, DebugTag)) performer = debug;
        }
#endif
        return nearby;
    }

    /// Other players watching this scene. The scene partner doesn't count, and only the number is kept.
    private int CountWatchers(IPlayerCharacter me, PeerRecord? partner)
    {
        var partnerId = ulong.MaxValue;
        var others = new List<IPlayerCharacter>();
        foreach (var obj in Plugin.ObjectTable)
        {
            if (obj is not IPlayerCharacter pc || pc.Address == me.Address || PoseReader.ExclusionOf(pc) != Exclusion.None) continue;
            var world = pc.HomeWorld.Value.Name.ExtractText();
            if (partner is not null && partner.Matches(pc.Name.TextValue, world)) partnerId = pc.GameObjectId;
            // Someone taking part in the scene isn't watching it: the group factor counts them instead.
            else if (Engine?.IsParticipant(pc.Name.TextValue, world) != true) others.Add(pc);
        }

        var count = 0;
        foreach (var pc in others)
        {
            var targetsScene = pc.TargetObjectId == me.GameObjectId || pc.TargetObjectId == partnerId;
            if (WatcherCheck.IsWatching(pc.Position, pc.Rotation, targetsScene, me.Position, balance)) count++;
        }
        return count;
    }

    private void CheckKeys()
    {
        var state = Plugin.KeyState;
        var down = new KeysDown(state[VirtualKey.CONTROL], state[VirtualKey.SHIFT], state[VirtualKey.MENU],
            key => state.IsVirtualKeyValid(key) && state[key]);
        var (safeword, actions) = keys.Update(down, settings.SafewordCombo(), settings.Keys, IsTyping());
        if (safeword) Pause();
        foreach (var action in actions) KeyPressed?.Invoke(action);
    }

    /// In the game's chat or any other text field, or one in a plugin's window.
    private static unsafe bool IsTyping()
    {
        if (ImGui.GetIO().WantTextInput) return true;
        var module = RaptureAtkModule.Instance();
        return module != null && module->IsTextInputActive();
    }

    /// The safeword: toys stop on this frame, then scenes stop. A cleared screen comes back, so the player can see that
    /// it stopped and how to carry on.
    public void Pause()
    {
        bridges.StopToysNow();
        ScreenCleared = false;
        // The safeword: nothing more is pressed in Slappy, and the engine ends the links it started.
        slappy.CancelPress();
        Engine?.Pause();
    }

    public void SetHidden(bool hidden)
    {
        if (hidden) bridges.StopToysNow();
        Engine?.SetHidden(hidden);
    }

    // ── Engine host ────────────────────────────────────────────────────────────

    public bool PublishTag(string? value) => heels.Publish(value);

    public bool PublishExtraTag(string? value) => heels.PublishExtra(value);

    public bool PublishBodyTag(string? value) => heels.PublishBody(value);

    public bool PublishTitleTag(string? value) => heels.PublishTitle(value);

    public bool PublishPersonaTag(string? value) => heels.PublishPersona(value);

    public bool PublishSignalTag(string? value) => heels.PublishSignal(value);

    public bool PublishLandingTag(string? value) => heels.PublishLanding(value);

    public bool PublishBondsTag(string? value) => heels.PublishBonds(value);

    public bool PublishStageTag(string? value) => heels.PublishStage(value);

    public bool PublishKinTag(string? value) => heels.PublishKin(value);

    /// The engine only asks while Slappy & Grabby is the one in use and the setting is on.
    public void SlappyMilk() => SlappyCommands.Milk();

    public bool PublishMilkTag(string? value) => heels.PublishMilk(value);

    /// The engine only asks while Slappy & Grabby is the one in use and the setting is on.
    public void SlappyPush() => SlappyCommands.Squirt();

    /// The hand on the belly, drawn on this character's bones for a few seconds.
    public void BellyRubbed()
    {
        if (settings.ShowBellyRub && Plugin.ObjectTable.LocalPlayer is { } me) bridges.Belly.Rub(me.ObjectIndex, me.EntityId);
    }

    public bool PublishBumpTag(string? value) => heels.PublishBump(value);

    public bool PublishRubTag(string? value) => heels.PublishRub(value);

    public bool PublishInterestTag(string? value) => heels.PublishInterest(value);

    public bool PublishPingTag(string? value) => heels.PublishPing(value);

    /// Their own chest for null, otherwise that player's, who has to be in view.
    public void SlappyGrope(PeerRecord? other)
    {
        if (Plugin.ObjectTable.LocalPlayer is not { } me) return;
        if (other is null) SlappyCommands.Grope(null);
        else if (Find(other, me) is { } them) SlappyCommands.Grope(them);
    }

    /// The player targeted now, or null for nobody or something that isn't a player.
    public PeerRecord? TargetPeer()
        => Plugin.TargetManager.Target is IPlayerCharacter pc && pc.Address != Plugin.ObjectTable.LocalPlayer?.Address
            ? new PeerRecord { Name = pc.Name.TextValue, World = pc.HomeWorld.Value.Name.ExtractText() }
            : null;

    /// A Not set body chooses its source by what its skeleton shows, as the aim does.
    public bool HasPenisBones()
    {
        if (Plugin.ObjectTable.LocalPlayer is not { } me || BoneReader.Snapshot(me) is not { } mine) return false;
        ShotAim.BoneLookup bones = names => BoneReader.Average(mine.Bones, names);
        return ShotAim.GiverAim(bones, ShotAim.BodyFrame(bones, ShotAim.Facing(mine.Yaw)))?.Source is "penis" or "shaft";
    }

    /// A scene long enough to be worth it gets a summary popup. The Last scene card shows every scene.
    public void SceneEnded(SceneSummary summary)
    {
        if (SceneSummaries.WorthAPopup(summary)) celebrate(SceneSummaries.Reward(summary));
    }

    public string? LayerSelf(PeerRecord source, string partId)
    {
        var outcome = cummy.LayerSelf(partId, source.Name, source.World);
        Plugin.Log.Debug($"Cummy.LayerSelf({partId}, from {source.Key}): {outcome ?? "bridge off or too old"}");
        // Worth a line in the log: these mean nothing was layered for a reason the player may want to know.
        if (outcome is CummyIpcClient.CummyStrings.Blacklisted or CummyIpcClient.CummyStrings.WrongThread or CummyIpcClient.CummyStrings.Error)
            Plugin.Log.Information($"Cummy didn't layer you on {partId} for {source.Key}: {outcome}.");
#if DEBUG
        DebugLog($"Layered myself on {partId} for {source.Name}: {outcome ?? "Cummy off or too old"}");
#endif
        return outcome;
    }

    public IReadOnlyList<string>? AimSelf(Anatomy anatomy)
        => Plugin.ObjectTable.LocalPlayer is { } me ? AimFrom(me, me, anatomy) : null;

    public IReadOnlyList<string>? AimOnto(PeerRecord partner, Anatomy own)
        => Plugin.ObjectTable.LocalPlayer is { } me && Find(partner, me) is { } them ? AimFrom(them, me, own) : null;

    public string? SendLick(PeerRecord partner, string partId) => cummy.SendLick(partner.Name, partner.World, partId);

    public string? InsideOf(PeerRecord giver, Anatomy giverAnatomy, Anatomy own)
        => Plugin.ObjectTable.LocalPlayer is { } me && Find(giver, me) is { } them ? InsideFrom(them, me, giverAnatomy, own) : null;

    public string? InsideOnto(PeerRecord partner, Anatomy own, Anatomy theirs)
        => Plugin.ObjectTable.LocalPlayer is { } me && Find(partner, me) is { } them ? InsideFrom(me, them, own, theirs) : null;

#if DEBUG
    private string? lastInsideTest;
#endif

    /// The hole on <paramref name="receiver"/> that <paramref name="giver"/>'s penis tip is inside, or null.
    private string? InsideFrom(IPlayerCharacter giver, IPlayerCharacter receiver, Anatomy giverAnatomy, Anatomy receiverAnatomy)
    {
        if (BoneReader.Snapshot(giver) is not { } from || BoneReader.Snapshot(receiver) is not { } to) return null;
        ShotAim.BoneLookup giverBones = names => BoneReader.Average(from.Bones, names);
        ShotAim.BoneLookup receiverBones = names => BoneReader.Average(to.Bones, names);
        var hole = CreampieAim.Inside(giverBones, receiverBones, giverAnatomy, receiverAnatomy);
#if DEBUG
        // Asked every second for Slappy links, so only a change is worth a line.
        var tested = $"{giver.Name.TextValue} into {receiver.Name.TextValue}: {hole ?? "outside"}";
        if (tested != lastInsideTest)
            DebugLog($"Inside test ({tested}); " + DescribeDistances(CreampieAim.Distances(giverBones, receiverBones)));
        lastInsideTest = tested;
#endif
        return hole;
    }

    public string? CreampieSelf(PeerRecord source, string hole)
    {
        var outcome = cummy.CreampieSelf(hole, source.Name, source.World);
        Plugin.Log.Debug($"Cummy.CreampieSelf({hole}, from {source.Key}): {outcome ?? "bridge off or too old"}");
        if (outcome is CummyIpcClient.CummyStrings.Blacklisted or CummyIpcClient.CummyStrings.WrongThread or CummyIpcClient.CummyStrings.Error)
            Plugin.Log.Information($"Cummy didn't creampie you ({hole}) for {source.Key}: {outcome}.");
#if DEBUG
        DebugLog($"Creampied myself ({hole}) for {source.Name}: {outcome ?? "Cummy off or too old"}");
#endif
        return outcome;
    }

    // ── Slappy & Grabby ─────────────────────────────────────────────────────

    /// By the bones for a link into an opening, as Slappy's own reach has it; by how close the two stand otherwise.
    private static bool LinkInReach(IPlayerCharacter giver, IPlayerCharacter receiver, int spot)
    {
        if (SlappyRules.OpeningOf(spot) is { } opening && BoneReader.Snapshot(giver) is { } from && BoneReader.Snapshot(receiver) is { } to
            && ContactAim.LinkInReach(names => BoneReader.Average(from.Bones, names), names => BoneReader.Average(to.Bones, names), opening) is { } reach)
            return reach;
        return System.Numerics.Vector3.Distance(giver.Position, receiver.Position) <= ContactAim.LinkReachYalms;
    }

    /// There was a Slappy link at the last sample, so the heart is worth asking even before a scene is verified.
    private bool slappyLinked;

    /// The Slappy links between the local player and other drawn players, with names for the engine. A link with
    /// themselves, or with an actor that isn't a player, is left out, and so is one out of reach: Slappy lists a link
    /// until it's stopped, even after the two have walked apart.
    private List<SlappyLink> SlappyLinks(IPlayerCharacter me)
    {
        var links = new List<SlappyLink>();
        foreach (var (giver, receiver, spot, _) in slappy.Links())
        {
            var intoMe = receiver == me.ObjectIndex;
            if (!intoMe && giver != me.ObjectIndex) continue;
            var other = intoMe ? giver : receiver;
            if (other == me.ObjectIndex || other < 0 || other >= Plugin.ObjectTable.Length) continue;
            if (Plugin.ObjectTable[other] is not IPlayerCharacter pc) continue;
            if (!LinkInReach(intoMe ? pc : me, intoMe ? me : pc, spot)) continue;
            links.Add(new SlappyLink(new PeerRecord { Name = pc.Name.TextValue, World = pc.HomeWorld.Value.Name.ExtractText() }, intoMe, spot));
        }
        return links;
    }

    /// What Slappy reported since the last sample, with names for the engine. A report that names an actor who isn't
    /// a drawn player is left out.
    private List<SlappyCame> SlappyCames(IPlayerCharacter me)
    {
        var cames = new List<SlappyCame>();
        foreach (var (giver, receiver, spot) in slappy.TakeCames())
        {
            if (PlayerAt(giver) is not { } from || PlayerAt(receiver) is not { } into) continue;
            cames.Add(new SlappyCame(from, into, spot));
#if DEBUG
            DebugLog($"Slappy came: {from.Name} in {into.Name}, spot {spot}{(giver == me.ObjectIndex ? " (you came)" : receiver == me.ObjectIndex ? " (in you)" : " (others)")}");
#endif
        }
        return cames;
    }

    private static PeerRecord? PlayerAt(int index)
        => index >= 0 && index < Plugin.ObjectTable.Length && Plugin.ObjectTable[index] is IPlayerCharacter pc
            ? new PeerRecord { Name = pc.Name.TextValue, World = pc.HomeWorld.Value.Name.ExtractText() } : null;

    public void SlappyClimax()
    {
        slappy.PlainCum = settings.SlappyPlainCum;
        slappy.PressClimax(DateTime.UtcNow);
    }

    public string? SlappyStartLink(PeerRecord partner, string hole)
    {
        if (Plugin.ObjectTable.LocalPlayer is not { } me || Find(partner, me) is not { } them) return "They aren't drawn.";
        var reply = slappy.StartLink(them.ObjectIndex, me.ObjectIndex, hole);
        if (reply is { Length: > 0 }) Plugin.Log.Information($"Slappy & Grabby didn't start a link with {partner.Key} ({hole}): {reply}");
#if DEBUG
        DebugLog($"Slappy link into {partner.Name} ({hole}): {reply switch { null => "already going by hand", "" => "started or asked", _ => reply }}");
#endif
        return reply;
    }

    public bool SlappyEndLink(PeerRecord partner, string hole)
        => Plugin.ObjectTable.LocalPlayer is { } me && Find(partner, me) is { } them && slappy.EndLink(them.ObjectIndex, hole);

    public bool IsExcluded(PeerRecord player)
        => Plugin.ObjectTable.LocalPlayer is { } me && Find(player, me) is { } them && PoseReader.ExclusionOf(them) != Exclusion.None;

    public IReadOnlyCollection<string>? PartnerBlocks(PeerRecord partner) => cummy.PartnerBlocks(partner.Name, partner.World);

    /// A drawn player other than the local one, by name and world.
    private static IPlayerCharacter? Find(PeerRecord player, IPlayerCharacter me)
    {
        foreach (var obj in Plugin.ObjectTable)
            if (obj is IPlayerCharacter pc && pc.Address != me.Address && player.Matches(pc.Name.TextValue, pc.HomeWorld.Value.Name.ExtractText()))
                return pc;
        return null;
    }

    public IReadOnlyList<string>? AimParts(PeerRecord giver, Anatomy anatomy)
    {
        if (Plugin.ObjectTable.LocalPlayer is not { } me) return null;
        IPlayerCharacter? them = null;
        foreach (var obj in Plugin.ObjectTable)
        {
            if (obj is IPlayerCharacter pc && pc.Address != me.Address && giver.Matches(pc.Name.TextValue, pc.HomeWorld.Value.Name.ExtractText()))
            {
                them = pc;
                break;
            }
        }
        return them is null ? null : AimFrom(me, them, anatomy);
    }

    /// Parts on <paramref name="me"/> by distance from <paramref name="them"/>'s genitals, or null without bones.
    private IReadOnlyList<string>? AimFrom(IPlayerCharacter me, IPlayerCharacter them, Anatomy anatomy)
    {
        if (BoneReader.Snapshot(them) is not { } theirs || BoneReader.Snapshot(me) is not { } mine) return null;

        ShotAim.BoneLookup giverBones = names => BoneReader.Average(theirs.Bones, names);
        ShotAim.BoneLookup receiverBones = names => BoneReader.Average(mine.Bones, names);
        var giverFrame = ShotAim.BodyFrame(giverBones, ShotAim.Facing(theirs.Yaw));
        if (ShotAim.GiverAim(giverBones, giverFrame, anatomy) is not var (from, source)) return null;
        var frame = ShotAim.BodyFrame(receiverBones, ShotAim.Facing(mine.Yaw));
        var points = ShotAim.PartPoints(receiverBones, frame);
        var order = ShotAim.Order(from, points, CummyParts.All);
#if DEBUG
        var penis = "";
        if (anatomy == Anatomy.NotSet && ShotAim.PenisReadings(giverBones) is var (shaft, fromHips) && (shaft ?? fromHips) is not null)
            penis = $"; penis shaft {shaft?.ToString("0.00") ?? "-"}y, tip from hips {fromHips?.ToString("0.00") ?? "-"}y";
        DebugLog($"Aimed from {source} onto {(frame.FromBones ? "body" : "yaw")} frame: "
                 + string.Join(", ", order.Take(4).Select(p => points.TryGetValue(p, out var at) ? $"{p} {Vector3.Distance(at, from):0.00}y" : p))
                 + penis);
#endif
        return order;
    }

    public void Notify(string text) => Notifier.Info(text);

    public void Log(string text) => Plugin.Log.Information(text);

    public void Celebrate(GoalReward reward) => celebrate(reward);

    /// Public too, for windows that change the save directly, such as tier visual choices.
    public void SaveProgress()
    {
#if DEBUG
        // A test pregnancy never reaches the file, so whatever happens the real one is what's on disk.
        if (DebugSandbox) return;
#endif
        try { JsonStore.SaveSealed(progressPath, progress); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Plugin.Log.Error(ex, "Couldn't save progress.json.");
            return;
        }
        if (!settings.ProgressSealed)
        {
            settings.ProgressSealed = true;
            settings.Save();
        }
        // Copied from the file just written, so a damaged file never becomes a backup.
        if (SaveBackups.TryDaily(progressPath, backupDirectory, DateTime.UtcNow) is { } error) Plugin.Log.Warning(error);
    }

    // ── Export and import ─────────────────────────────────────────────────────

    private static string PluginVersion => typeof(Plugin).Assembly.GetName().Version?.ToString() ?? "";

    /// `Name@World` of the logged-in character, or null when there's none.
    public static string? LocalCharacter
        => Plugin.ObjectTable.LocalPlayer is { } me ? $"{me.Name.TextValue}@{me.HomeWorld.Value.Name.ExtractText()}" : null;

    /// Writes the logged-in character's progress to <paramref name="path"/>. Returns an error, or null when it worked.
    public string? Export(string path, DateTime now)
    {
        if (Engine is not { } engine || contentId == 0) return "Log in to a character first.";
        engine.Flush();
        var save = progress.ForCharacter(contentId, now);
        try
        {
            JsonStore.WriteDurably(path, ProgressExport.Create(save, LocalCharacter ?? "", PluginVersion, now).Serialize());
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Plugin.Log.Error(ex, "Couldn't export progress.");
            return $"Couldn't write the export: {ex.Message}";
        }
    }

    /// The logged-in character's progress as the text of an export, for a backup. Null when there's nothing to take:
    /// nobody logged in, setup not done, or a Debug test running on a scratch copy.
    public string? ExportText(DateTime now)
    {
        if (Engine is not { IsExcluded: false, Save.Setup: not null } engine || contentId == 0) return null;
#if DEBUG
        if (DebugSandbox) return null;
#endif
        engine.Flush();
        return ProgressExport.Create(progress.ForCharacter(contentId, now), LocalCharacter ?? "", PluginVersion, now).Serialize();
    }

    /// Why an import can't happen right now, or null when it can.
    public string? ImportRefusal()
        => Engine is not { } engine || contentId == 0 ? "Log in to a character first."
            : engine.Status.State is SceneState.Earning or SceneState.Waiting ? "Finish your scene before importing."
            : null;

    /// Replaces the logged-in character's progress with <paramref name="export"/>'s, after copying the current file
    /// aside. The session is rebuilt next frame, as on a login. Returns an error, or null when it worked.
    public string? Import(ProgressExport export, DateTime now)
    {
        if (ImportRefusal() is { } refusal) return refusal;
        if (export.Save is null) return "That file isn't a Corruption progress export.";

        Engine!.Flush();
        try { SaveBackups.Safety(progressPath, backupDirectory, now); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Plugin.Log.Error(ex, "Couldn't back up before import.");
            return $"Couldn't back up your current progress first, so nothing was imported: {ex.Message}";
        }

        var key = contentId.ToString(System.Globalization.CultureInfo.InvariantCulture);
        progress.Characters[key] = ProgressExport.PrepareForImport(export.Save, now);
        SaveProgress();
        // Next frame's UpdateSession sees a "new" character and rebuilds the engine, tags and bridges from the save.
        contentId = 0;
        return null;
    }

#if DEBUG
    // ── Debug test pregnancy ───────────────────────────────────────────────────

    /// The character's save as it was when the test started. Null when no test is running.
    private string? sandboxSnapshot;
    private ulong sandboxContentId;

    /// A test pregnancy is running: the save in memory is a scratch copy, and nothing is written to progress.json.
    public bool DebugSandbox => sandboxSnapshot is not null;

    /// Saves the real state, then stops saving, so the Debug page can run a pregnancy through its stages.
    public void DebugSandboxStart()
    {
        if (DebugSandbox || Engine is not { } engine || contentId == 0) return;
        engine.Flush();
        SaveProgress();
        sandboxSnapshot = JsonStore.Serialize(engine.Save);
        sandboxContentId = contentId;
    }

    /// Puts the save back as it was when the test started. The session is rebuilt next frame, as on a login.
    public void DebugSandboxEnd()
    {
        if (sandboxSnapshot is not { } snapshot) return;
        sandboxSnapshot = null;
        var key = sandboxContentId.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (JsonStore.Deserialize<CharacterSave>(snapshot) is { } real) progress.Characters[key] = real;
        if (contentId == sandboxContentId) contentId = 0;
    }

    // ── Debug partner simulator ────────────────────────────────────────────────

    public const string DebugName = "Debug Partner";
    public const string DebugWorld = "Debug";

    public bool DebugPartnerActive { get; set; }
    public float DebugDistance { get; set; } = 1;
    public PresenceTag DebugTag { get; set; } = new(new PoseKey(50, 0), 30, 40, 0, false);
    public ExtraTag? DebugExtra { get; set; }
    public BodyTag? DebugBody { get; set; } = BodyTag.Empty;
    public string? DebugTitle { get; set; }
    public PersonaTag? DebugPersona { get; set; }
    public SignalTag? DebugSignal { get; set; }
    public LandingTag? DebugLanding { get; set; }
    public bool DebugOnStage { get; set; }
    public KinTag? DebugKin { get; set; }
    public MilkTag? DebugMilk { get; set; }
    public BumpTag? DebugBump { get; set; }
    public RubTag? DebugRub { get; set; }

    /// The simulated player can be pinged, and can ping.
    public InterestTag? DebugInterest { get; set; } = InterestTag.Empty;
    public PingTag? DebugPing { get; set; }

    /// This character's own landing tag, as SimpleHeels has it.
    public LandingTag? DebugOwnLanding => heels.ReadLanding(0);

    /// This character's own signal tag, as SimpleHeels has it.
    public SignalTag? DebugOwnSignal => heels.ReadSignal(0);

    private readonly List<string> debugLog = [];

    public IReadOnlyList<string> DebugMessages => debugLog;

    public void DebugLog(string line)
    {
        Plugin.Log.Debug(line);
        debugLog.Add($"{DateTime.Now:HH:mm:ss} {line}");
        if (debugLog.Count > 12) debugLog.RemoveAt(0);
    }

    /// Where a climax from the current target would land on this character, without layering anything.
    public void DebugAimFromTarget()
    {
        if (Plugin.ObjectTable.LocalPlayer is not { } me || Plugin.TargetManager.Target is not IPlayerCharacter target)
        {
            DebugLog("Target a player first.");
            return;
        }
        var anatomy = Engine?.BodyOf(new PeerRecord { Name = target.Name.TextValue, World = target.HomeWorld.Value.Name.ExtractText() })?.Anatomy ?? Anatomy.NotSet;
        DebugLog($"Their anatomy: {anatomy}.");
        if (AimFrom(me, target, anatomy) is null) DebugLog("Couldn't read both skeletons.");
        DebugInside(target, me, "Their tip to my holes");
        DebugInside(me, target, "My tip to their holes");
    }

    /// The tip-to-hole distances between two characters, for tuning the inside radius.
    private void DebugInside(IPlayerCharacter giver, IPlayerCharacter receiver, string label)
    {
        if (BoneReader.Snapshot(giver) is not { } from || BoneReader.Snapshot(receiver) is not { } to)
        {
            DebugLog($"{label}: couldn't read both skeletons.");
            return;
        }
        var distances = CreampieAim.Distances(names => BoneReader.Average(from.Bones, names), names => BoneReader.Average(to.Bones, names));
        DebugLog($"{label}: {DescribeDistances(distances)} (inside within {ShotAim.InsideRadius:0.00}y).");
        var readings = ContactAim.Readings(names => BoneReader.Average(from.Bones, names), names => BoneReader.Average(to.Bones, names),
            [CreampieAim.Pussy, CreampieAim.Ass, ContactAim.Mouth]);
        DebugLog($"{label}, by the shaft: " + (readings.Count == 0 ? "no shaft or opening bones" : string.Join("; ", readings.Select(r =>
            $"{r.Opening} {r.Distance:0.000}y away, depth {r.Depth:P0}, {r.Angle?.ToString("0") ?? "?"}°{(r.IsInside ? " (in)" : "")}"))));
    }

    private static string DescribeDistances(IReadOnlyDictionary<string, float> distances)
        => distances.Count == 0 ? "no tip or hole bones" : string.Join(", ", distances.Select(d => $"{d.Key} {d.Value:0.000}y"));

    /// A real layer on this character through Cummy, as a partner's climax would give.
    public void DebugLayerMe()
    {
        var part = CummyParts.All[Random.Shared.Next(CummyParts.All.Count)];
        DebugLog(cummy.LayerSelf(part, DebugName, DebugWorld) is { } outcome
            ? $"Cummy layered {part}: {outcome}."
            : "Cummy is missing or older than plugin API version 3.");
    }
#endif
}
