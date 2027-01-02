using System;
using System.Collections.Generic;
using System.Linq;
using Buttplug.Client;
using Corruption.Core;
using Corruption.Mods;
using Dalamud.Game.ClientState.Conditions;

namespace Corruption.Bridges;

/// Drives tier visuals, toys and Moodles from the engine. Each is off until the player turns it on, fails closed, and
/// never affects scenes. Framework thread.
public sealed class BridgeHub : IDisposable
{
    private readonly Settings settings;
    private readonly Dictionary<string, ToyController> toyControllers = new(StringComparer.Ordinal);

    /// Toys being tested, and until when.
    private readonly Dictionary<string, DateTime> toyTests = new(StringComparer.Ordinal);
    private ToyInput toyInput;
    private bool leftoversCleared;

    public GlamourerIpc Glamourer { get; }
    public TierVisualService Visuals { get; }

    /// Customize+, and the profile of the current trimester kept on through it.
    public CustomizePlusIpc Customize { get; } = new();
    public BellyProfileService BellyProfiles { get; }

    /// Writes the save, for a bridge that keeps something in it. Set by the scene service.
    public Action? SaveProgress { get; set; }

    /// A Customize+ profile is showing the belly now, so none is drawn on the bones.
    private bool profileShows;
    public IntifaceService Toys { get; } = new();
    public MoodlesService Moodles { get; } = new();

    /// The growing pregnancy belly, drawn on the bones.
    public Game.BellyPose Belly { get; } = new();

    /// From the Debug page: a belly this big whatever the pregnancy says. Null follows the pregnancy.
    public float? BellyOverride { get; set; }

    /// From Settings > Pregnancy: a full-term belly at the chosen size, to try it on this body. Only drawn here: other
    /// clients keep being told the real one.
    public bool BellyTest { get; set; }

    /// The belly being drawn on the local character, 0 for none.
    public float BellyAmount { get; private set; }

    /// Whether what the local character wears moves with a belly bone: false when a belly is wanted and nothing does.
    /// Null while no belly is wanted, or it isn't known yet.
    public bool? BellyFollows { get; private set; }

    /// What the local character's worn models are made for.
    public Game.WornBodyCheck Worn { get; } = new();

    /// The belly the pregnancy itself asks for, which is what other clients are told while a test is drawn.
    private float realBelly;

    /// The most other players' bellies drawn at once, nearest first.
    private const int MaxOtherBellies = 24;

    /// Nearby players whose own Corruption draws a belly on them, from their tag, nearest first. Set before Update.
    public IReadOnlyList<Game.BellyPose.Target> OtherBellies { get; set; } = [];

    /// Other players in labour, nearest first, from their bump tags.
    public IReadOnlyList<Game.BellyPose.Lying> OtherLabours { get; set; } = [];

    /// The Debug page: lie down now, in labour or not.
    public bool LieOverride { get; set; }

    /// The newborn that slides out during labour, on this client only.
    public Game.NewbornProp Newborn { get; }

    /// What labour sounds like, on this client only.
    public Game.LabourSounds Sounds { get; } = new();

    /// The Debug page: a newborn this far out now, 0 to 1, in labour or not. Null follows the labour.
    public float? NewbornOverride { get; set; }

    /// Where the carrier lay when last seen in labour, how many children she had then, and when the birth came.
    private (System.Numerics.Vector3 At, float Facing)? birthPlace;
    private int bornBefore;
    private bool labourSeen;
    private DateTime? bornAt;


    private const int MaxOtherLabours = 8;

    /// How many other players' bellies are being drawn.
    public int OthersDrawn { get; private set; }

    public BridgeHub(Settings settings, PenumbraIpc penumbra)
    {
        this.settings = settings;
        Glamourer = new GlamourerIpc();
        Visuals = new TierVisualService(Glamourer, penumbra);
        BellyProfiles = new BellyProfileService(Customize);
        Newborn = new Game.NewbornProp(Belly);
        if (settings.ToysEnabled) Toys.Connect(settings.IntifaceAddress);
    }

    public void Dispose()
    {
        EndSession();
        Toys.Dispose();
        Sounds.Dispose();
        Newborn.Dispose();
        Belly.Dispose();
        Visuals.Dispose();
        Glamourer.Dispose();
    }

    /// What a toy is doing now, for Settings.
    public double ToyIntensity(string name) => toyControllers.TryGetValue(name, out var controller) ? controller.Current : 0;

    /// A toy's settings, to read. One that has never been changed has the defaults.
    public ToySettings SettingsOf(string name) => settings.Toys.TryGetValue(name, out var toy) ? toy : new ToySettings();

    /// This toy is set to movement but uses arousal, since there are no bones to see movement by.
    public bool ToyFallsBack(string name) => toyInput.Live && ToyMapping.FallsBack(toyInput, SettingsOf(name));

    /// Runs one toy at its own maximum for a second, to tell it from the others.
    public void TestToy(string name) => toyTests[name] = DateTime.UtcNow.AddSeconds(1);

    /// Every frame: the newborn comes a little further out with each push, while the carrier lies in labour. At the
    /// birth it comes all the way out, and is gone a few seconds later. Only this client draws it.
    public void UpdateNewborn(DateTime now, SceneEngine engine)
    {
        Sounds.Update(engine, settings.LabourSounds, settings.LabourSoundVolume);
        float? target = null;
        var place = birthPlace;
        if (Plugin.ObjectTable.LocalPlayer is { } me && !engine.IsExcluded)
        {
            var p = engine.Save.Pregnancy;
            if (NewbornOverride is { } forced)
            {
                place = (me.Position, me.Rotation);
                target = forced;
            }
            else if (!settings.ShowNewborn)
            {
                labourSeen = false;
                bornAt = null;
            }
            else if (engine.InLabour)
            {
                // Only while she lies: from a body standing up it has nowhere to come from.
                var lies = Belly.LieWeight >= 0.99f;
                birthPlace = place = lies ? (me.Position, me.Rotation) : null;
                bornBefore = p.ChildrenBorn;
                labourSeen = true;
                bornAt = null;
                if (lies) target = BirthSlide.Target(p.LabourPushes, engine.PushesNeeded, false);
            }
            else
            {
                if (labourSeen)
                {
                    labourSeen = false;
                    bornAt = place is not null && p.ChildrenBorn > bornBefore ? now : null;
                }
                if (bornAt is { } born && (now - born).TotalSeconds < BirthSlide.RestSeconds && place is not null) target = 1f;
                else bornAt = null;
            }
        }
        if (target is null || place is not { } where)
        {
            Newborn.Update(null, default, 0f, settings.NewbornMinion, settings.NewbornSize);
            return;
        }
        Newborn.Update(target, where.At, where.Facing, settings.NewbornMinion, settings.NewbornSize);
    }

    /// Every frame: toys follow the scene closely, and a stop goes out on the frame it's needed.
    public void UpdateToys(DateTime now, SceneEngine engine, ContactState contact)
    {
        // A contact with no depth has no movement to follow: toys fall back as with bodies that can't be read.
        if (contact.Contact is { Measured: false }) contact = ContactState.Unreadable;
        if (!settings.ToysEnabled || !Toys.IsConnected)
        {
            toyControllers.Clear();
            return;
        }
        var save = engine.Save;
        var live = engine.IsVerified && !save.Paused && !save.Hidden;
        var climax = save.Paused || save.Hidden || engine.Exclusion != Exclusion.None ? null : engine.LastOwnClimaxUtc;
        var fighting = settings.ToysPauseInCombat && Plugin.Condition[ConditionFlag.InCombat];
        toyInput = new ToyInput(live, save.Arousal, contact, climax, settings.ToyMaxIntensity, settings.ToyClimax, fighting);
        if (save.Paused) toyTests.Clear();

        var changed = new List<(ButtplugClientDevice Device, double Intensity)>();
        var running = false;
        var toys = Toys.Toys;
        // A toy that went away starts over when it's back, since it isn't doing what it was last told.
        if (toyControllers.Count > toys.Count)
            foreach (var gone in toyControllers.Keys.Except(toys.Select(t => t.Name)).ToList()) toyControllers.Remove(gone);
        foreach (var (name, device) in toys)
        {
            var toy = SettingsOf(name);
            if (!toyControllers.TryGetValue(name, out var controller)) toyControllers[name] = controller = new ToyController();
            var top = ToyMapping.Top(toy, settings.ToyMaxIntensity);
            var testing = toyTests.TryGetValue(name, out var until) && now < until;
            var target = testing ? top : ToyMapping.Target(now, toyInput, toy);
            if (controller.Update(now, target, top, ToyMapping.IsFast(now, toyInput, toy)) is { } intensity) changed.Add((device, intensity));
            running |= controller.Current > 0;
        }
        if (changed.Count == 0) return;
        // With nothing left running, the protocol's own stop covers devices that came or went in between too.
        if (!running) Toys.StopAll();
        else foreach (var (device, intensity) in changed) Toys.Vibrate(device, intensity);
    }

    /// Once a second, after the engine's sample.
    public void Update(DateTime now, SceneEngine engine, string selfKey)
    {
        if (engine.IsExcluded)
        {
            Visuals.RemoveApplied();
            Moodles.RemoveAll();
            OtherBellies = [];
            SetBellies(0);
            OtherLabours = [];
            Belly.SetLying([]);
            return;
        }
        var save = engine.Save;
        Visuals.Update(now,
            settings.TierVisualsEnabled ? TierVisualPlan.Wanted(save, settings.RemoveVisualWhilePaused) : null,
            // The belly from the Pregnancy settings applies on its own, whether or not tier visuals are on.
            PregnancyVisualPlan.Wanted(save, now, settings.RemoveVisualWhilePaused));
        var profile = BellyProfilePlan.Wanted(save, now, settings.RemoveVisualWhilePaused);
        if (BellyProfiles.Update(now, save.Pregnancy, profile)) SaveProgress?.Invoke();
        profileShows = BellyProfiles.Shows(profile);
        UpdateBelly(now, save);
        UpdateLying(engine);

        if (!settings.MoodlesEnabled) return;
        if (!leftoversCleared && Plugin.ObjectTable.LocalPlayer is not null)
        {
            Moodles.RemoveLeftovers();
            leftoversCleared = true;
        }
        var partner = engine.Status.Partner;
        // Cummy counts its layers; Slappy only says there's fluid, which shows as one.
        var layers = Math.Max(engine.LayersWorn, engine.IsMarked ? 1 : 0);
        var input = MoodlesPlan.WithPregnancy(new MoodlesInput(
            save.Setup is not null && !save.Hidden,
            save.Arousal,
            layers,
            engine.IsVerified,
            engine.Status.Watchers,
            partner is not null && engine.Bonds.PaysWith(partner.Key),
            Arousal.InRefractory(save, now),
            Progression.IsFading(save, now),
            Dripping: engine.DrippingHoles), save.Pregnancy, now);
        Moodles.Update(MoodlesPlan.Plan(input), selfKey, save.Arousal, layers, input.Father);
    }

    /// The growing belly is its own setting, and needs no other plugin: it's drawn on this character's bones.
    private void UpdateBelly(DateTime now, CharacterSave save)
    {
        Belly.ClothesShare = Math.Clamp(settings.BellyClothes, 0f, 1f);
        var size = Math.Clamp(settings.BellySize, 0.5f, 3f);
        // A Customize+ profile for this trimester is the belly: drawing one on the bones too would double it.
        realBelly = profileShows ? 0 : Math.Max(0, (float)(BellyGrowth.Wanted(save, now, settings.GrowBelly, settings.RemoveVisualWhilePaused) * size));
        var amount = BellyOverride ?? (BellyTest && settings.GrowBelly ? size : realBelly);
        // Hidden shows nothing of Corruption to anyone, so nobody is told about the belly either.
        SetBellies(Math.Max(0, amount));
    }

    /// In labour the carrier lies on her back, drawn on her bones like the belly, and so do others in labour nearby.
    private void UpdateLying(SceneEngine engine)
    {
        var list = new List<Game.BellyPose.Lying>();
        if ((LieOverride || (settings.LieInLabour && engine.InLabour)) && Plugin.ObjectTable.LocalPlayer is { } me)
            list.Add(new Game.BellyPose.Lying(me.ObjectIndex, me.EntityId));
        if (settings.ShowOthersLabour) list.AddRange(OtherLabours.Take(MaxOtherLabours));
        if (list.Count == 0 && !Belly.IsOn) return;
        Belly.SetLying(list);
    }

    /// The local character's belly and, with the setting on, other players' from their tags.
    private void SetBellies(float own)
    {
        var list = new List<Game.BellyPose.Target>();
        if (own > 0 && Plugin.ObjectTable.LocalPlayer is { } me) list.Add(new Game.BellyPose.Target(me.ObjectIndex, me.EntityId, own));
        BellyAmount = list.Count > 0 ? own : 0;
        BellyFollows = BellyAmount > 0 && Plugin.ObjectTable.LocalPlayer is { } body ? Worn.FollowsBelly(body) : null;
        var others = settings.ShowOthersBellies ? OtherBellies.Take(MaxOtherBellies).ToList() : [];
        OthersDrawn = others.Count;
        list.AddRange(others);
        if (list.Count == 0 && !Belly.IsOn) return;
        Belly.Set(list);
    }

    private void NoBelly()
    {
        OtherBellies = [];
        SetBellies(0);
        OtherLabours = [];
        LieOverride = false;
        Belly.SetLying([]);
    }

    /// The belly to tell other clients about: what's drawn on the local character, unless they're hidden.
    public BellyTag? OwnBellyTag(CharacterSave save) => save.Hidden ? null : BellyTag.Of(BellyTest && BellyOverride is null ? Math.Min(realBelly, BellyAmount) : BellyAmount);

    /// The safeword, hiding, or turning toys off: every device stops now, without waiting for a tick.
    public void StopToysNow()
    {
        Toys.StopAll();
        toyTests.Clear();
        foreach (var controller in toyControllers.Values) controller.Stopped();
    }

    public void SetToysEnabled(bool enabled)
    {
        settings.ToysEnabled = enabled;
        settings.Save();
        if (enabled) Toys.Connect(settings.IntifaceAddress);
        else
        {
            StopToysNow();
            Toys.Disconnect();
        }
    }

    public void SetMoodlesEnabled(bool enabled)
    {
        settings.MoodlesEnabled = enabled;
        settings.Save();
        if (!enabled) Moodles.RemoveAll();
    }

    public void SetTierVisualsEnabled(bool enabled)
    {
        settings.TierVisualsEnabled = enabled;
        settings.Save();
        // This takes the pregnancy belly off too; the next Update puts it back within a second.
        if (!enabled) Visuals.RemoveApplied();
    }

    /// Logout, a character change or unload: take off everything Corruption put on.
    public void EndSession()
    {
        StopToysNow();
        Moodles.RemoveAll();
        Visuals.RemoveApplied();
        BellyOverride = null;
        BellyTest = false;
        NewbornOverride = null;
        labourSeen = false;
        bornAt = null;
        birthPlace = null;
        Newborn.Update(null, default, 0f, settings.NewbornMinion, settings.NewbornSize);
        NoBelly();
        leftoversCleared = false;
    }
}
