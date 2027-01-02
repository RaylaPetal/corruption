using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Corruption.Core;
using Corruption.Scene;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Components;
using Dalamud.Interface.Utility;

namespace Corruption.Windows;

/// Status and timers, prestige, bonds and the bridges.
public sealed partial class MainWindow
{
    private static readonly string[] VisualKindNames = ["Clear", "Glamourer design", "Penumbra mods"];
    private static readonly Tier[] VisualTiers = Enum.GetValues<Tier>().Where(t => t != Tier.Pure).ToArray();

    private bool confirmingPrestige;
    private int visualTier;
    private int visualKind;
    private string visualFilter = "";
    private Dictionary<string, string>? modList;
    private DateTime modListRead = DateTime.MinValue;

    // ── Profile: status and timers ───────────────────────────────────────────

    private void DrawStatusCard(SceneEngine engine)
    {
        var save = engine.Save;
        var now = DateTime.UtcNow;
        var status = ProfileTimers.StatusOf(save, engine.Status.State, now);
        var times = ProfileTimers.Compute(save, now);
        var (name, color) = status switch
        {
            ProfileStatus.Earning => ("Earning", Theme.Good),
            ProfileStatus.Waiting => ("Waiting", Theme.Warning),
            ProfileStatus.Paused => ("Paused", Theme.Danger),
            ProfileStatus.Hidden => ("Hidden", Theme.Muted),
            ProfileStatus.Fading => ("Fading", Theme.Warning),
            ProfileStatus.NeedsSetup => ("Setup needed", Theme.Muted),
            _ => ("Idle", Theme.VioletSoft),
        };

        Theme.CardBox("status", () =>
        {
            Theme.Heading(FontAwesomeIcon.Clock, "Status");
            ImGui.SameLine();
            Theme.StatusPill(name, color);

            Theme.Icon(FontAwesomeIcon.Heart, Theme.PinkSoft);
            ImGui.SameLine();
            if (times.SinceLastScene is { } since) ImGui.TextUnformatted($"Last scene {ProfileTimers.Describe(since)} ago");
            else Theme.MutedText("No scenes yet since setup");

            Theme.Icon(FontAwesomeIcon.HourglassHalf, times.Fading ? Theme.Warning : Theme.Violet);
            ImGui.SameLine();
            if (times.DecayOff) Theme.MutedText("Decay is off: your corruption never fades");
            else if (times.Fading && times.UntilNextFade is { } next)
                ImGui.TextColored(Theme.Warning, $"Fading. Next fade in {ProfileTimers.Describe(next)}. A scene stops it.");
            else if (times.UntilDecay is { } until) ImGui.TextUnformatted($"Decay starts in {ProfileTimers.Describe(until)}");
            else Theme.MutedText("Decay starts after your first scene");
            if (times.AbsolvedFor is { } absolved)
            {
                Theme.Icon(FontAwesomeIcon.Dove, Theme.Good);
                ImGui.SameLine();
                ImGui.TextColored(Theme.Good, $"Absolved for {ProfileTimers.Describe(absolved)}: nothing fades until then");
            }

            var wallet = save.Wallet;
            Theme.Icon(FontAwesomeIcon.Gem, Theme.PinkSoft);
            ImGui.SameLine();
            ImGui.TextUnformatted($"{wallet.Sins} Sins");
            ImGui.SameLine();
            Theme.MutedWrapped(wallet.CheckInStreak > 1
                ? $"Checked in {wallet.CheckInStreak} days in a row. Scenes pay 1 Sin a minute."
                : "Scenes pay 1 Sin a minute.");
        }, stripe: color);
    }

    // ── Profile: prestige ────────────────────────────────────────────────────

    private void DrawPrestigeCard(SceneEngine engine)
    {
        var save = engine.Save;
        var atCap = save.Level >= balance.LevelCap;
        if (save.Prestige == 0 && !atCap) return;

        Theme.CardBox("prestige", () =>
        {
            Theme.Heading(FontAwesomeIcon.Star, "Prestige");
            if (save.Prestige > 0)
            {
                Theme.Pill(PrestigeRules.Label(save.Prestige, balance.StarsWithBonus), Theme.Warning);
                ImGui.SameLine();
                ImGui.AlignTextToFramePadding();
                var bonus = PrestigeRules.Factor(save.Prestige, balance) - 1;
                Theme.MutedText(save.Prestige > balance.StarsWithBonus
                    ? $"+{bonus:P0} XP, the most stars can give. The rest are for show."
                    : $"+{bonus:P0} XP on every tick, for good.");
            }
            if (!atCap) return;

            Theme.MutedWrapped("Start again at level 1 with no XP or arousal, for a star and +5% XP for good. Your stats, achievements, streak, setup and bond stay. "
                + "There's no hurry: levels go on past 100, so prestige whenever you like.");
            if (!confirmingPrestige)
            {
                if (Theme.PrimaryButton(FontAwesomeIcon.Star, "Prestige")) confirmingPrestige = true;
                return;
            }
            ImGui.TextColored(Theme.Warning, "Back to level 1 now?");
            if (Theme.DangerButton(FontAwesomeIcon.Star, "Yes, prestige"))
            {
                if (engine.Prestige(DateTime.UtcNow) is { } refusal) Notifier.Info(refusal);
                confirmingPrestige = false;
            }
            ImGui.SameLine();
            if (ImGui.Button("Cancel##prestige")) confirmingPrestige = false;
        }, stripe: Theme.Warning);
    }

    // ── Nearby: bonds ────────────────────────────────────────────────────────

    private static string NameOf(string key) => key.Split('@')[0];

    /// Every bond and request, even when they aren't nearby. Each levels on its own.
    private void DrawBondCard(SceneEngine engine)
    {
        var entries = engine.Bonds.Entries;
        if (entries.Count == 0) return;

        Theme.CardBox("bond", () =>
        {
            Theme.Heading(FontAwesomeIcon.Link, $"Bonds ({entries.Count}/{BondBook.MaxBonds})");
            foreach (var bond in entries.ToList())
            {
                ImGui.PushID(bond.Key);
                ImGui.AlignTextToFramePadding();
                if (bond.Formed)
                {
                    ImGui.TextColored(Theme.PinkSoft, NameOf(bond.Key));
                    ImGui.SameLine();
                    Theme.Pill($"Bond level {bond.Level}", Theme.Pink);
                }
                else ImGui.TextUnformatted($"Waiting for {NameOf(bond.Key)} to bond back");
                var label = bond.Formed ? "Unbond" : "Withdraw";
                Theme.AlignRight(Theme.IconButtonWidth(FontAwesomeIcon.Unlink, label));
                if (ImGuiComponents.IconButtonWithText(FontAwesomeIcon.Unlink, label)) engine.Unbond(bond.Key);
                if (bond.Formed)
                {
                    for (var unlocked = 1; unlocked <= bond.Level; unlocked++)
                    {
                        Theme.Icon(FontAwesomeIcon.Heart, Theme.Pink);
                        ImGui.SameLine();
                        ImGui.TextUnformatted(BondLevels.QuirkOf(unlocked));
                    }
                    if (BondLevels.UntilNext(bond.Seconds) is { } next)
                    {
                        Theme.Icon(FontAwesomeIcon.Lock, Theme.Faint);
                        ImGui.SameLine();
                        Theme.MutedWrapped($"Level {bond.Level + 1} in {ProfileTimers.Describe(next)} of scenes together: {BondLevels.QuirkOf(bond.Level + 1)}");
                    }
                }
                ImGui.PopID();
            }
            Theme.MutedWrapped("Each bond levels with your time together, and its quirks only apply with that partner.");
        }, stripe: Theme.Pink);
    }

    private void DrawBondRow(SceneEngine engine, VisiblePlayer nearby)
    {
        var key = nearby.Player.Key;
        var bonds = engine.Bonds;
        if (bonds.IsBondedWith(key))
        {
            Theme.Pill(nearby.Extra is null ? "Bonded (their Corruption can't show bonds)" : "Bonded", Theme.Pink);
            return;
        }
        if (bonds.IsRequesting(key))
        {
            Theme.Pill("Bond asked, waiting", Theme.PinkSoft);
            return;
        }
        if (nearby.Extra is null) return;

        var wants = bonds.WantsToBond.Contains(key);
        if (wants)
        {
            ImGui.TextColored(Theme.PinkSoft, "Wants to bond with you");
            ImGui.SameLine();
        }
        if (bonds.IsFull)
        {
            Theme.MutedText($"You have {BondBook.MaxBonds} bonds and requests");
            return;
        }
        if (ImGuiComponents.IconButtonWithText(FontAwesomeIcon.Link, wants ? $"Bond back##{key}" : $"Bond##{key}")
            && engine.RequestBond(nearby.Player) is { } refusal)
            Notifier.Info(refusal);
    }

    // ── Settings: bridges ────────────────────────────────────────────────────

    /// What other plugins may do through Corruption's plugin API, per character, and who has tried this session.
    private void DrawOtherPlugins(SceneEngine engine)
    {
        var consent = engine.Save.PluginConsent;
        Theme.CardBox("otherPlugins", () =>
        {
            Theme.Heading(FontAwesomeIcon.Plug, "Other plugins");
            Theme.MutedWrapped("Lets other plugins act on you, not only read your stats. Off by default, for this character only.");
            var allowed = consent.Allowed;
            if (ImGui.Checkbox("Let other plugins control Corruption", ref allowed))
            {
                consent.Allowed = allowed;
                scene.SaveProgress();
            }
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip("Plugins can breed you as if a named player did, make a partner's climax always creampie your pussy, change your arousal (up to 25 at a time and 60 a minute each), and make you climax as /corr climax would. Your pregnancy settings, items and Cummy blocks still decide.");

            if (engine.ForcesCreampies)
                ImGui.TextColored(Theme.Warning, $"Always creampie on, by {string.Join(", ", engine.CreampieForcers)}: your climaxes in a scene fill your partner's pussy, and can get them pregnant.");

            var calls = engine.PluginCalls;
            if (calls.Count == 0)
            {
                Theme.MutedText("No plugin has tried anything this session.");
                return;
            }
            Theme.MutedText("This session:");
            foreach (var call in calls)
                Theme.MutedText($"{call.AtUtc.ToLocalTime():HH:mm:ss}  {call.Plugin}: {call.Call}, {call.Outcome}");
        });
    }

    private void DrawTierVisuals(SceneEngine engine)
    {
        var save = engine.Save;
        Theme.CardBox("visuals", () =>
        {
            Theme.Heading(FontAwesomeIcon.Magic, "Tier visuals");
            var enabled = settings.TierVisualsEnabled;
            if (ImGui.Checkbox("Change how I look at each tier", ref enabled)) bridges.SetTierVisualsEnabled(enabled);
            ImGui.SameLine();
            var paused = settings.RemoveVisualWhilePaused;
            if (ImGui.Checkbox("Remove while paused", ref paused))
            {
                settings.RemoveVisualWhilePaused = paused;
                settings.Save();
            }
            Theme.MutedWrapped("Synced players see these, with or without Corruption.");

            var visuals = bridges.Visuals;
            if (visuals.Problem is { } problem) ImGui.TextColored(Theme.Warning, problem);
            else if (visuals.Applied is not null)
                Theme.MutedText(visuals.Superseded
                    ? $"On now: {visuals.AppliedText}. Something else changed your look since, so Corruption won't undo it."
                    : $"On now: {visuals.AppliedText}");

            var slots = VisualSlots(save);
            foreach (var slot in slots)
            {
                slot.Store.TryGetValue(slot.Key, out var choice);
                ImGui.TextColored(slot.Color, slot.Label);
                ImGui.SameLine(150 * Scale);
                Theme.MutedWrapped(VisualSet.Describe(choice));
            }
            if (save.Pregnancy.Enabled && save.Pregnancy.CanCarry)
                Theme.MutedWrapped("The pregnancy's look is in Settings > Pregnancy: the pregnancy belly, with a Customize+ profile for each trimester as one of its options.");

            ImGuiHelpers.ScaledDummy(2f);
            var names = slots.Select(slot => slot.Label).ToArray();
            ImGui.SetNextItemWidth(160 * Scale);
            if (ImGui.Combo("Visual to change", ref visualTier, names, names.Length)) visualFilter = "";
            var editing = slots[Math.Clamp(visualTier, 0, slots.Count - 1)];
            if (Theme.Choice("visualKind", VisualKindNames, ref visualKind)) visualFilter = "";

            switch (visualKind)
            {
                case 0:
                    if (editing.Store.ContainsKey(editing.Key) && ImGui.Button($"Clear everything chosen for {editing.Label}"))
                        SetVisual(editing, null);
                    Theme.MutedWrapped("One Glamourer design plus any number of Penumbra mods.");
                    break;
                case 1:
                    DrawDesignPicker(editing, ref visualFilter);
                    break;
                default:
                    DrawModPicker(editing, ref visualFilter);
                    break;
            }
        });
    }

    /// Somewhere a visual can be chosen: a tier, or the pregnancy belly.
    private sealed record VisualSlot(Dictionary<string, TierVisual> Store, string Key, string Label, Vector4 Color);

    private static List<VisualSlot> VisualSlots(CharacterSave save)
    {

        return VisualTiers.Select(t => new VisualSlot(save.TierVisuals, t.ToString(), t.ToString(), Theme.TierColor(t))).ToList();
    }

    private void SetVisual(VisualSlot slot, TierVisual? visual)
    {
        if (visual is null) slot.Store.Remove(slot.Key);
        else slot.Store[slot.Key] = visual;
        scene.SaveProgress();
    }

    /// One design at a time: picking another replaces it, and picking the chosen one again takes it off. The slot's
    /// mods stay.
    private void DrawDesignPicker(VisualSlot slot, ref string filter)
    {
        if (!bridges.Glamourer.IsAvailable)
        {
            ImGui.TextColored(Theme.Warning, "Glamourer isn't available. Saved choices are kept for when it's back.");
            return;
        }
        slot.Store.TryGetValue(slot.Key, out var set);
        var current = VisualSet.Design(set);
        Theme.MutedWrapped(current is null
            ? "Pick one design. It goes on together with any mods chosen for this visual."
            : $"On: {current.Name}. Click it again to take it off; your mods for this visual stay.");
        ImGui.SetNextItemWidth(220 * Scale);
        ImGui.InputTextWithHint("##designFilter", "Search designs", ref filter, 64);
        if (!ImGui.BeginListBox("##designs", new Vector2(-1, 140 * Scale))) return;
        foreach (var design in bridges.Glamourer.Designs())
        {
            if (filter.Length > 0 && !design.Path.Contains(filter, StringComparison.OrdinalIgnoreCase)) continue;
            var selected = current is not null && current.DesignId == design.Id;
            if (ImGui.Selectable($"{design.Path}##{design.Id}", selected))
                SetVisual(slot, VisualSet.WithDesign(set, selected ? null : new TierVisual { Kind = VisualKind.Glamourer, DesignId = design.Id, Name = design.Name }));
        }
        ImGui.EndListBox();
    }

    /// Any number of mods: clicking one adds it, and clicking a chosen one takes it off. Each chosen mod has its own
    /// options below the list. The slot's design stays.
    private void DrawModPicker(VisualSlot slot, ref string filter)
    {
        if (!penumbra.IsAvailable)
        {
            ImGui.TextColored(Theme.Warning, "Penumbra isn't available. Saved choices are kept for when it's back.");
            return;
        }
        if (modList is null || DateTime.UtcNow - modListRead > TimeSpan.FromSeconds(30))
        {
            modList = penumbra.TryGetModList() ?? [];
            modListRead = DateTime.UtcNow;
        }

        slot.Store.TryGetValue(slot.Key, out var set);
        var chosen = VisualSet.Mods(set);
        Theme.MutedWrapped("Click a mod to add it, and a chosen one to take it off. You can choose several, and they go on together with the design.");
        ImGui.SetNextItemWidth(220 * Scale);
        ImGui.InputTextWithHint("##modFilter", "Search mods", ref filter, 64);
        var changed = false;
        if (ImGui.BeginListBox("##mods", new Vector2(-1, 140 * Scale)))
        {
            foreach (var (directory, name) in modList.OrderBy(m => m.Value, StringComparer.OrdinalIgnoreCase))
            {
                if (filter.Length > 0 && !name.Contains(filter, StringComparison.OrdinalIgnoreCase)) continue;
                var selected = chosen.Any(m => m.ModDirectory == directory);
                if (!ImGui.Selectable($"{name}##{directory}", selected)) continue;
                SetVisual(slot, selected
                    ? VisualSet.WithoutMod(set, directory)
                    : VisualSet.WithMod(set, new TierVisual { Kind = VisualKind.Penumbra, ModDirectory = directory, Name = name }));
                changed = true;
                break;
            }
            ImGui.EndListBox();
        }
        // The set just changed: what's below would draw the old one, so it waits for the next frame.
        if (changed) return;

        foreach (var mod in chosen)
        {
            ImGui.PushID(mod.ModDirectory);
            ImGuiHelpers.ScaledDummy(2f);
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(slot.Color, mod.Name);
            ImGui.SameLine();
            var removed = ImGui.SmallButton("Remove");
            if (removed) SetVisual(slot, VisualSet.WithoutMod(set, mod.ModDirectory));
            else DrawModOptions(slot, set, mod);
            ImGui.PopID();
            if (removed) return;
        }
    }

    /// One chosen mod's option groups.
    private void DrawModOptions(VisualSlot slot, TierVisual? set, TierVisual mod)
    {
        if (penumbra.TryGetGroups(mod.ModDirectory) is not { } groups) return;
        if (groups.Count == 0) Theme.MutedText("This mod has no options: it's simply turned on.");
        foreach (var (group, options) in groups)
        {
            if (options.Length == 0) continue;
            mod.Options.TryGetValue(group, out var picked);
            ImGui.SetNextItemWidth(220 * Scale);
            if (!ImGui.BeginCombo(group, picked ?? "(as it is now)")) continue;
            if (ImGui.Selectable("(as it is now)", picked is null))
            {
                var copy = VisualSet.Alone(mod);
                copy.Options.Remove(group);
                SetVisual(slot, VisualSet.WithMod(set, copy));
            }
            foreach (var option in options)
            {
                if (!ImGui.Selectable(option, option == picked)) continue;
                var copy = VisualSet.Alone(mod);
                copy.Options[group] = option;
                SetVisual(slot, VisualSet.WithMod(set, copy));
            }
            ImGui.EndCombo();
        }
    }

    private static readonly string[] AnatomyNames = ["Not set", "Penis", "Vagina", "Both"];

    private static readonly string[] ClimaxEffectNames = ["Slappy & Grabby", "Cummy", "Both"];

    /// Which of the two plugins Corruption works with, or both, and their own settings.
    private void DrawClimaxEffectSettings(SceneEngine engine)
    {
        Theme.CardBox("climaxEffects", () =>
        {
            Theme.Heading(FontAwesomeIcon.Heart, "Integration");
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted("Corruption works with");
            ImGui.SameLine();
            var effect = (int)settings.ClimaxEffect;
            if (Theme.Choice("climaxEffect", ClimaxEffectNames, ref effect))
            {
                settings.ClimaxEffect = (ClimaxEffect)effect;
                settings.Save();
            }
            Theme.MutedWrapped("Slappy & Grabby plays your climax, and its links count as scenes. Cummy layers you and handles creampies. Both runs them together.");
            if (settings.ClimaxEffect != ClimaxEffect.Slappy)
                ImGui.TextColored(cummy.CanLayerSelf ? Theme.Good : Theme.Warning, $"Cummy: {cummy.Status}");
            if (settings.ClimaxEffect == ClimaxEffect.Cummy) return;
            ImGui.TextColored(slappy.IsAvailable ? Theme.Good : Theme.Warning, $"Slappy & Grabby: {slappy.Status}");
            SlappyNotice.Draw(slappy, settings, "settings");

            ImGuiHelpers.ScaledDummy(2f);
            var links = settings.StartSlappyLinks;
            if (ImGui.Checkbox("Start Slappy links in scenes", ref links))
            {
                settings.StartSlappyLinks = links;
                settings.Save();
            }
            Theme.MutedWrapped("Asks Slappy for a link while you're inside a partner, once per scene. They must be a Slappy pair of yours.");
            if (slappy.LastRefusal is { } refusal) ImGui.TextColored(Theme.Warning, $"Slappy's last answer: {refusal}");

            ImGuiHelpers.ScaledDummy(2f);
            var linkScenes = settings.CountSlappyLinks;
            if (ImGui.Checkbox("Count Slappy links as scenes", ref linkScenes))
            {
                settings.CountSlappyLinks = linkScenes;
                settings.Save();
            }
            Theme.MutedWrapped("A Slappy link with anyone counts as a scene for you, and being filled is read as their climax.");

            ImGuiHelpers.ScaledDummy(2f);
            var plainCum = settings.SlappyPlainCum;
            if (ImGui.Checkbox("Play my climax as a plain cum shot", ref plainCum))
            {
                settings.SlappyPlainCum = plainCum;
                settings.Save();
            }
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip("Corruption presses Slappy's Cum button and never its heart climax.\nThe heart climax has a wait after it that also blocks Slappy's own cum command, which gets in the way of macros.\nDuring a link, Slappy may not show your partner filled by a plain cum shot.");
            Theme.MutedWrapped("For macros that chain several Slappy cum shots. Off: the heart's climax, as before.");

            ImGuiHelpers.ScaledDummy(2f);
            ImGui.TextUnformatted("Take creampies in");
            var pussy = settings.TakePussyCreampies;
            if (ImGui.Checkbox("Pussy##takePussy", ref pussy))
            {
                settings.TakePussyCreampies = pussy;
                settings.Save();
            }
            ImGui.SameLine();
            var ass = settings.TakeAssCreampies;
            if (ImGui.Checkbox("Ass##takeAss", ref ass))
            {
                settings.TakeAssCreampies = ass;
                settings.Save();
            }
            Theme.MutedWrapped("A hole turned off gives no creampie XP and can't conceive.");

            ImGuiHelpers.ScaledDummy(2f);
            var choose = settings.ChooseClimaxLanding;
            if (ImGui.Checkbox("Choose which hole your climax lands in", ref choose))
            {
                settings.ChooseClimaxLanding = choose;
                settings.Save();
            }
            Theme.MutedWrapped("After a climax, pick a hole within 10 seconds. With no pick it lands where your bodies are.");
            DrawAnatomyChoice(engine);
        });
    }

    private void DrawAnatomyChoice(SceneEngine engine)
    {
        ImGuiHelpers.ScaledDummy(2f);
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted("Your anatomy");
        ImGui.SameLine();
        var anatomy = (int)engine.Save.Anatomy;
        if (Theme.Choice("anatomy", AnatomyNames, ref anatomy)) engine.SetAnatomy((Anatomy)anatomy);
        var seen = engine.Save.DetectedAnatomy;
        Theme.MutedWrapped(seen == Anatomy.NotSet
            ? "Corruption reads this from your body when it can, and hasn't seen it yet. Until then this choice is used. Not set guesses from your bones."
            : $"Seen on your body: {AnatomyNames[(int)seen]}. That is what's used, and it updates when your body changes. The choice here only stands in when nothing can be seen.");
    }

    /// Cummy's own settings, only while it's chosen.
    private void DrawCummySettings(SceneEngine engine)
    {
        if (settings.ClimaxEffect == ClimaxEffect.Slappy) return;
        Theme.CardBox("cummy", () =>
        {
            Theme.Heading(FontAwesomeIcon.Tint, "Cummy");
            var layer = settings.LayerOnPartnerClimax;
            if (ImGui.Checkbox("Get layered when a partner climaxes", ref layer))
            {
                settings.LayerOnPartnerClimax = layer;
                settings.Save();
            }
            Theme.MutedWrapped("Cummy layers you where your partner's climax lands. Parts you block are skipped.");
            var choose = settings.ChooseClimaxLanding;
            if (ImGui.Checkbox("Choose where your climax lands", ref choose))
            {
                settings.ChooseClimaxLanding = choose;
                settings.Save();
            }
            Theme.MutedWrapped("After a climax, pick where it lands within 10 seconds. Their blocks still apply.");
            var self = settings.LayerSelfWhenAlone;
            if (ImGui.Checkbox("Layer yourself when you climax alone", ref self))
            {
                settings.LayerSelfWhenAlone = self;
                settings.Save();
            }
            Theme.MutedWrapped("In a solo scene, your climax lands on you.");
            if (!cummy.CanLayerSelf) ImGui.TextColored(Theme.Warning, cummy.Status);
            DrawAnatomyChoice(engine);
        });
    }

    private void DrawToys()
    {
        var toys = bridges.Toys;
        Theme.CardBox("toys", () =>
        {
            Theme.Heading(FontAwesomeIcon.Heartbeat, "Toys");
            var enabled = settings.ToysEnabled;
            if (ImGui.Checkbox("Vibrate toys during scenes", ref enabled)) bridges.SetToysEnabled(enabled);
            Theme.MutedWrapped("Through Intiface Central. Toys follow your arousal or movement in a scene, and the safeword stops them.");

            var address = settings.IntifaceAddress;
            ImGui.SetNextItemWidth(220 * Scale);
            if (ImGui.InputText("Intiface address", ref address, 128))
            {
                settings.IntifaceAddress = address.Trim();
                settings.Save();
            }

            var max = settings.ToyMaxIntensity * 100f;
            ImGui.SetNextItemWidth(220 * Scale);
            if (ImGui.SliderFloat("Maximum intensity", ref max, 5f, 100f, "%.0f%%"))
            {
                settings.ToyMaxIntensity = max / 100f;
                settings.Save();
            }
            if (ImGui.IsItemHovered()) ImGui.SetTooltip("Over every toy's own range: nothing ever goes above it.");

            ImGui.AlignTextToFramePadding();
            Theme.MutedText("Climax");
            ImGui.SameLine(110 * Scale);
            var climax = (int)settings.ToyClimax;
            if (Theme.Choice("toyClimax", ToyClimaxNames, ref climax))
            {
                settings.ToyClimax = (ToyClimax)climax;
                settings.Save();
            }
            var combat = settings.ToysPauseInCombat;
            if (ImGui.Checkbox("Stop toys in combat", ref combat))
            {
                settings.ToysPauseInCombat = combat;
                settings.Save();
            }

            if (!settings.ToysEnabled) return;
            if (toys.IsConnected)
            {
                Theme.StatusPill("Connected", Theme.Good);
                ImGui.SameLine();
                ImGui.AlignTextToFramePadding();
                Theme.MutedWrapped($"{(toys.Toys.Count == 0 ? "No toys that vibrate. Turn one on and scan in Intiface Central." : toys.Toys.Count == 1 ? "1 toy" : $"{toys.Toys.Count} toys")}");
                foreach (var (name, _) in toys.Toys) DrawToy(name);
            }
            else if (toys.IsConnecting)
            {
                Theme.StatusPill("Connecting", Theme.Warning);
            }
            else
            {
                Theme.StatusPill("Can't connect", Theme.Danger);
                ImGui.SameLine();
                if (ImGuiComponents.IconButtonWithText(FontAwesomeIcon.Redo, "Retry")) toys.Connect(settings.IntifaceAddress);
                Theme.MutedWrapped(toys.LastError is { } error
                    ? $"Is Intiface Central running, with its server started? ({error})"
                    : "Is Intiface Central running, with its server started?");
            }
        });
    }

    private static readonly string[] ToyClimaxNames = ["Steady", "Pulses"];
    private static readonly string[] ToySourceNames = ["Arousal", "Movement", "Both"];
    private static readonly string[] ToyDirectionNames = ["Either way", "Being entered", "Entering"];
    private static readonly string[] ToyCurveNames = ["Gentle", "Even", "Strong"];

    /// One toy: what it does now, and its own settings, saved under its name the first time one changes.
    private void DrawToy(string name)
    {
        var toy = bridges.SettingsOf(name);
        var changed = false;
        ImGui.PushID(name);

        var enabled = toy.Enabled;
        if (ImGui.Checkbox(name, ref enabled)) (toy.Enabled, changed) = (enabled, true);
        ImGui.SameLine();
        Theme.MutedText($"now at {bridges.ToyIntensity(name):P0}");
        ImGui.SameLine();
        if (ImGui.SmallButton("Test")) bridges.TestToy(name);
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("Runs only this toy for a second, at its own maximum.");

        if (toy.Enabled)
        {
            ImGui.Indent();
            var source = (int)toy.Source;
            ImGui.SetNextItemWidth(110 * Scale);
            if (ImGui.Combo("Follows", ref source, ToySourceNames, ToySourceNames.Length)) (toy.Source, changed) = ((ToySource)source, true);
            if (ImGui.IsItemHovered()) ImGui.SetTooltip("Movement is how deep and how fast you and your partner are going. Both bodies need IVCS bones for it.\nBoth uses whichever is stronger.");
            if (toy.Source != ToySource.Arousal)
            {
                ImGui.SameLine();
                var direction = (int)toy.Direction;
                ImGui.SetNextItemWidth(130 * Scale);
                if (ImGui.Combo("##direction", ref direction, ToyDirectionNames, ToyDirectionNames.Length)) (toy.Direction, changed) = ((ToyDirection)direction, true);
                if (bridges.ToyFallsBack(name))
                    ImGui.TextColored(Theme.Warning, "Following arousal for now: one of your bodies has no IVCS bones to see movement by.");
            }
            var curve = (int)toy.Curve;
            ImGui.SetNextItemWidth(110 * Scale);
            if (ImGui.Combo("Response", ref curve, ToyCurveNames, ToyCurveNames.Length)) (toy.Curve, changed) = ((ToyCurve)curve, true);
            if (ImGui.IsItemHovered()) ImGui.SetTooltip("Gentle stays low until the end. Strong comes up early.");
            ImGui.SameLine();
            var (low, high) = (toy.Min * 100f, toy.Max * 100f);
            ImGui.SetNextItemWidth(170 * Scale);
            if (ImGui.DragFloatRange2("Range", ref low, ref high, 1f, 0f, 100f, "%.0f%%", "%.0f%%", ImGuiSliderFlags.AlwaysClamp))
                (toy.Min, toy.Max, changed) = (low / 100f, high / 100f, true);
            ImGui.Unindent();
        }

        ImGui.PopID();
        if (!changed) return;
        settings.Toys[name] = toy;
        settings.Save();
    }

    private void DrawMoodles()
    {
        var moodles = bridges.Moodles;
        Theme.CardBox("moodles", () =>
        {
            Theme.Heading(FontAwesomeIcon.Smile, "Moodles");
            var enabled = settings.MoodlesEnabled;
            if (ImGui.Checkbox("Show statuses on my character", ref enabled)) bridges.SetMoodlesEnabled(enabled);
            Theme.MutedWrapped("Shows statuses such as Aroused, Bonded and Pregnant to synced players with Moodles. Your other Moodles aren't touched.");
            if (!settings.MoodlesEnabled) return;
            if (!moodles.IsAvailable) ImGui.TextColored(Theme.Warning, "Moodles isn't available.");
            else if (moodles.Problem is { } problem) ImGui.TextColored(Theme.Warning, problem);
            else Theme.MutedText(moodles.AppliedCount == 1 ? "1 status on now" : $"{moodles.AppliedCount} statuses on now");
        });
    }

#if DEBUG
    // ── Debug: the simulated player's extra tag ──────────────────────────────

    private int debugStars;

    private int debugPersona;

    private void DrawSimulatedExtra(SceneEngine engine)
    {
        // The simulated player's personality, for chemistry and the Nearby card. "None" is a client without personas.
        var names = PersonaCatalog.Personalities.Select(p => p.Name).Prepend("None").ToArray();
        ImGui.SetNextItemWidth(160 * Scale);
        if (ImGui.Combo("Their personality", ref debugPersona, names, names.Length))
            scene.DebugPersona = debugPersona == 0 ? null : new PersonaTag(PersonaCatalog.Personalities[debugPersona - 1].Id, [PersonaIds.Sensitive]);
        var extra = scene.DebugExtra;
        var has = extra is not null;
        if (ImGui.Checkbox("Has the extra tag", ref has)) extra = has ? new ExtraTag(0, null) : null;
        if (extra is { } tag)
        {
            ImGui.SameLine();
            ImGui.SetNextItemWidth(100 * Scale);
            debugStars = tag.Stars;
            if (ImGui.SliderInt("Stars", ref debugStars, 0, 15)) tag = tag with { Stars = debugStars };
            ImGui.SameLine();
            var namesMe = tag.BondHash is not null;
            if (ImGui.Checkbox("Names me", ref namesMe) && Plugin.ObjectTable.LocalPlayer is { } me)
                tag = tag with { BondHash = namesMe ? BondHashes.Of($"{me.Name.TextValue}@{me.HomeWorld.Value.Name.ExtractText()}") : null };
            extra = tag;
        }
        scene.DebugExtra = extra;
        var bondList = string.Join(", ", engine.Bonds.Entries.Select(b => $"{b.Key}{(b.Formed ? $" (level {b.Level})" : " (asked)")}"));
        Theme.MutedText($"Bonds: {(bondList.Length == 0 ? "none" : bondList)}; layers worn {engine.LayersWorn}");

        var breeds = scene.DebugBody is { CanBreed: true };
        if (ImGui.Checkbox("Simulated player can breed", ref breeds))
            scene.DebugBody = new BodyTag(breeds ? BodyFlags.CanBreed : BodyFlags.None, PregnancyStage.None, null);

        if (ImGui.Button("+100 Sins")) engine.Save.Wallet.Sins += 100;
    }
#endif
}
