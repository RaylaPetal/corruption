using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Corruption.Core;
using Corruption.Game;
using Dalamud.Bindings.ImGui;
using Dalamud.Game;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Interface;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Utility;
using Lumina.Excel.Sheets;

namespace Corruption.Windows;

/// The Debug page, in dev builds only.
public sealed partial class MainWindow
{
#if DEBUG
    // ── Debug (dev builds only) ──────────────────────────────────────────────

    private string debugDump = "";
    private int debugMode = 50;
    private int debugVariant;

    private void DrawDebug(SceneEngine engine)
    {
        DrawDetectionSpike();
        ImGuiHelpers.ScaledDummy(4f);
        DrawSimulator(engine);
        ImGuiHelpers.ScaledDummy(4f);
        DrawPregnancyDebug(engine);
        ImGuiHelpers.ScaledDummy(4f);
        DrawBellyDebug();
        ImGuiHelpers.ScaledDummy(4f);
        DrawStatusIconBrowser();
        ImGuiHelpers.ScaledDummy(4f);
        DrawApiSelfTest();
        ImGuiHelpers.ScaledDummy(4f);
        DrawSlappyTest();
    }

    // ── Slappy & Grabby gates ───────────────────────────────────────────────

    private float bellyDebugAmount = 0.5f;
    private float newbornDebugOut = 1f;

    /// The growing belly by hand: any size without being pregnant, and the shape's numbers, for tuning them on a body.
    private void DrawBellyDebug()
    {
        Theme.Heading(FontAwesomeIcon.Baby, "Belly growth");
        var belly = bridges.Belly;
        Theme.MutedText($"Hook {(belly.IsOn ? "on" : "off")}  Drawing {bridges.BellyAmount:P0}  Others drawn: {bridges.OthersDrawn}  Using: {belly.LastUsed}{(belly.Problem is { } p ? $"  Problem: {p}" : "")}");

        var forced = bridges.BellyOverride is not null;
        if (ImGui.Checkbox("Show a belly of this size", ref forced)) bridges.BellyOverride = forced ? bellyDebugAmount : null;
        ImGui.SameLine();
        ImGui.SetNextItemWidth(220 * Scale);
        if (ImGui.SliderFloat("##bellyAmount", ref bellyDebugAmount, 0f, 3f, "%.2f of full term") && forced) bridges.BellyOverride = bellyDebugAmount;
        for (var day = 5; day <= 14; day += 3)
        {
            if (ImGui.SmallButton($"Day {day}##bellyDay"))
                bridges.BellyOverride = bellyDebugAmount = (float)BellyGrowth.AmountOf(day);
            ImGui.SameLine();
        }
        if (ImGui.SmallButton("Follow the pregnancy")) bridges.BellyOverride = null;
        if (Plugin.ObjectTable.LocalPlayer is { } wearer && ImGui.TreeNode("Worn models: belly bone, penis, pussy"))
        {
            Theme.MutedText($"Anatomy seen now: {bridges.Worn.Anatomy(wearer)?.ToString() ?? "nothing"}  Kept: {scene.Engine?.Save.DetectedAnatomy}  Belly follows: {bridges.Worn.FollowsBelly(wearer)?.ToString() ?? "unknown"}");
            foreach (var line in bridges.Worn.Describe(wearer)) Theme.MutedText(line);
            ImGui.TreePop();
        }

        // The lying pose of labour, by hand and with its numbers, for tuning it on a body.
        var lieNow = bridges.LieOverride;
        if (ImGui.Checkbox("Lie down as in labour", ref lieNow)) bridges.LieOverride = lieNow;
        ImGui.SameLine();
        Theme.MutedText($"Down {belly.LieWeight:P0}. Stand still, with no emote: it takes a second to start.");
        if (ImGui.SmallButton("Rub the belly now") && Plugin.ObjectTable.LocalPlayer is { } rubber) belly.Rub(rubber.ObjectIndex, rubber.EntityId);
        ImGui.SameLine();
        Theme.MutedText(belly.Rubbing ? "Rubbing" : "The hand-on-belly pose, whenever you like and without the once-a-day limit.");
        var rub = belly.RubShape;
        var (rubUp, rubForward, rubRadius, rubRounds) = (rub.Up, rub.Forward, rub.Radius, rub.Rounds);
        var rubChanged = false;
        ImGui.SetNextItemWidth(220 * Scale);
        rubChanged |= ImGui.SliderFloat("Hand above the hips (m)", ref rubUp, -0.1f, 0.3f, "%.3f");
        ImGui.SetNextItemWidth(220 * Scale);
        rubChanged |= ImGui.SliderFloat("Hand in front of the hips (m)", ref rubForward, 0f, 0.4f, "%.3f");
        ImGui.SetNextItemWidth(220 * Scale);
        rubChanged |= ImGui.SliderFloat("Circle (m)", ref rubRadius, 0f, 0.1f, "%.3f");
        ImGui.SetNextItemWidth(220 * Scale);
        rubChanged |= ImGui.SliderFloat("Circles a second", ref rubRounds, 0f, 2f, "%.2f");
        if (rubChanged) belly.RubShape = new RubShape(rubUp, rubForward, rubRadius, rubRounds);
        Theme.MutedText("Labour sounds:");
        foreach (var sound in Enum.GetValues<Game.LabourSounds.Sound>())
        {
            ImGui.SameLine();
            if (ImGui.SmallButton(sound.ToString())) bridges.Sounds.Play(sound, settings.LabourSoundVolume);
        }
        // The newborn, by hand: how far out it is, from where you stand.
        var newbornNow = bridges.NewbornOverride is not null;
        if (ImGui.Checkbox("Show the newborn this far out", ref newbornNow)) bridges.NewbornOverride = newbornNow ? newbornDebugOut : null;
        ImGui.SameLine();
        ImGui.SetNextItemWidth(160 * Scale);
        if (ImGui.SliderFloat("##newbornOut", ref newbornDebugOut, 0.01f, 1f, "%.2f") && newbornNow) bridges.NewbornOverride = newbornDebugOut;
        ImGui.SameLine();
        Theme.MutedText($"{(bridges.Newborn.IsOut ? $"Out {bridges.Newborn.Shown:P0}" : "Not made")}{(bridges.Newborn.Problem is { } newbornProblem ? $"  Problem: {newbornProblem}" : "")}");
        var lie = belly.Lie;
        var (tilt, floor, slide, raise, spread, ankle) = (lie.TiltDegrees, lie.Floor, lie.Slide, lie.RaiseDegrees, lie.SpreadDegrees, lie.AnkleHeight);
        var lieChanged = false;
        ImGui.SetNextItemWidth(220 * Scale);
        lieChanged |= ImGui.SliderFloat("Tilt back (degrees)", ref tilt, 0f, 120f, "%.0f");
        ImGui.SetNextItemWidth(220 * Scale);
        lieChanged |= ImGui.SliderFloat("Hips above the floor (m)", ref floor, 0f, 0.5f, "%.3f");
        ImGui.SetNextItemWidth(220 * Scale);
        lieChanged |= ImGui.SliderFloat("Hips slide forward (m)", ref slide, -0.6f, 0.6f, "%.3f");
        ImGui.SetNextItemWidth(220 * Scale);
        lieChanged |= ImGui.SliderFloat("Thighs lift (degrees)", ref raise, 0f, 110f, "%.0f");
        ImGui.SetNextItemWidth(220 * Scale);
        lieChanged |= ImGui.SliderFloat("Thighs apart (degrees)", ref spread, 0f, 70f, "%.0f");
        ImGui.SetNextItemWidth(220 * Scale);
        lieChanged |= ImGui.SliderFloat("Ankles above the floor (m)", ref ankle, 0f, 0.4f, "%.3f");
        if (lieChanged) belly.Lie = new LieShape(tilt, floor, slide, raise, spread, ankle);
        if (ImGui.SmallButton("Lying defaults")) belly.Lie = LieShape.Default;
        ImGui.SameLine();
        if (ImGui.SmallButton("Copy the lying numbers"))
            ImGui.SetClipboardText(FormattableString.Invariant($"new LieShape({tilt:0.#}f, {floor:0.###}f, {slide:0.###}f, {raise:0.#}f, {spread:0.#}f, {ankle:0.###}f)"));
        ImGuiHelpers.ScaledDummy(2f);

        var shape = belly.Shape;
        var (outBy, drop, grow, forward, across) = (shape.Out, shape.Drop, shape.Grow, shape.SpineForward, shape.SpineAcross);
        var changed = false;
        ImGui.SetNextItemWidth(220 * Scale);
        changed |= ImGui.SliderFloat("Out at full term (m)", ref outBy, 0f, 0.8f, "%.3f");
        ImGui.SetNextItemWidth(220 * Scale);
        changed |= ImGui.SliderFloat("Drop, as a share of out", ref drop, -0.5f, 0.5f, "%.2f");
        ImGui.SetNextItemWidth(220 * Scale);
        changed |= ImGui.DragFloat3("Grow per metre: wide, tall, deep", ref grow, 0.05f, 0f, 20f, "%.2f");
        ImGui.SetNextItemWidth(220 * Scale);
        changed |= ImGui.SliderFloat("No belly bone: spine forward", ref forward, 0f, 2f, "%.2f");
        ImGui.SetNextItemWidth(220 * Scale);
        changed |= ImGui.SliderFloat("No belly bone: spine across", ref across, 0f, 1f, "%.2f");
        if (changed) belly.Shape = new BellyShape(outBy, drop, grow, forward, across);
        if (ImGui.SmallButton("Defaults")) belly.Shape = BellyShape.Default;
        ImGui.SameLine();
        if (ImGui.SmallButton("Copy these numbers"))
            ImGui.SetClipboardText(FormattableString.Invariant($"new BellyShape({outBy:0.###}f, {drop:0.##}f, new Vector3({grow.X:0.##}f, {grow.Y:0.##}f, {grow.Z:0.##}f), {forward:0.##}f, {across:0.##}f)"));
        Theme.MutedWrapped("The numbers here last until the plugin reloads. When a shape looks right, copy the numbers and send them over to become the default.");
    }

    private Ipc.SlappyIpc? slappyTest;
    private readonly List<string> slappyLog = [];
    private int slappySpot;
    private bool slappyReceive;
    private int slappyLastState = -1;

    private void LogSlappy(string line)
    {
        slappyLog.Add($"{DateTime.Now:HH:mm:ss.fff} {line}");
        if (slappyLog.Count > 16) slappyLog.RemoveAt(0);
    }

    /// Each gate Corruption uses, by hand, against the target. The heart's state is asked every frame here, so Slappy
    /// keeps working it out, and every change is logged with its time: that's how long a press trails the click.
    private void DrawSlappyTest()
    {
        Theme.Heading(FontAwesomeIcon.Heart, "Slappy & Grabby gates");
        var s = slappyTest ??= new Ipc.SlappyIpc(Plugin.PluginInterface);
        var state = s.HeartState();
        if (state != slappyLastState)
        {
            LogSlappy($"Heart.State {slappyLastState} -> {state}");
            slappyLastState = state;
        }
        Theme.MutedText($"API version {s.ApiVersion()}, enabled {s.IsEnabled()}, links on {s.LinksOn()}");
        Theme.MutedText($"Slappy version {slappy.Version?.ToString() ?? "not read"}. Came reports (0.2.83 and later): {(slappy.CameEvents ? "in use, being filled isn't read as a climax" : "not in use, being filled is read as a climax")}. Each report goes to the scene debug log.");
        Theme.MutedText($"Heart.State {state}: climax {(state & Ipc.SlappyIpc.CanClimax) != 0}, cum {(state & Ipc.SlappyIpc.CanCum) != 0}, dirty {(state & Ipc.SlappyIpc.Dirty) != 0}, filled {(state & Ipc.SlappyIpc.Filled) != 0}");
        foreach (var (giver, receiver, spot, mine) in s.Links()) Theme.MutedText($"Link: {giver} into {receiver} at spot {spot}, mine {mine}");

        var target = Plugin.TargetManager.Target as IPlayerCharacter;
        ImGui.SetNextItemWidth(120 * ImGuiHelpers.GlobalScale);
        ImGui.SliderInt("Spot (0 pussy, 1 anus, 2 oral)##slappySpot", ref slappySpot, 0, 2);
        ImGui.Checkbox("Theirs into mine##slappyReceive", ref slappyReceive);
        if (ImGui.Button("Press heart")) LogSlappy($"Heart.Press(0): {s.PressClimax()}");
        ImGui.SameLine();
        if (ImGui.Button("Start link (target)") && target is not null)
            LogSlappy($"Dps.Live.Start({target.ObjectIndex}, {slappySpot}, {slappyReceive}): '{s.StartLink(target.ObjectIndex, slappySpot, slappyReceive, false)}'");
        ImGui.SameLine();
        if (ImGui.Button("End link (target)") && target is not null)
            LogSlappy($"Dps.Live.End({target.ObjectIndex}, {slappySpot}, {slappyReceive}): {s.EndLink(target.ObjectIndex, slappySpot, slappyReceive)}");
        foreach (var line in slappyLog) Theme.MutedText(line);
    }

    // ── Plugin API self-test ────────────────────────────────────────────────

    /// Corruption's own client file, used as another plugin would, so the gates and the client are checked together.
    private CorruptionIpcClient.CorruptionIpc? apiClient;
    private readonly List<string> apiEvents = [];
    private string apiLastWrite = "";
    private float apiBreedFactor = 1;

    /// Drops the self-test's client, so its event subscriptions end with the plugin.
    public void DisposeDebug() => apiClient?.Dispose();

    private void LogApiEvent(string line)
    {
        apiEvents.Add($"{DateTime.Now:HH:mm:ss} {line}");
        if (apiEvents.Count > 14) apiEvents.RemoveAt(0);
    }

    private CorruptionIpcClient.CorruptionIpc ApiClient()
    {
        if (apiClient is not null) return apiClient;
        var c = new CorruptionIpcClient.CorruptionIpc(Plugin.PluginInterface);
        c.Ready += () => LogApiEvent("Ready");
        c.Climax += () => LogApiEvent("Climax");
        c.PartnerClimax += (n, w) => LogApiEvent($"PartnerClimax {n}@{w}");
        c.Creampie += (n, w, hole, outcome) => LogApiEvent($"Creampie {n}@{w} {hole} {outcome}");
        c.SceneStarted += (n, w, solo) => LogApiEvent($"SceneStarted {n}@{w} solo={solo}");
        c.SceneEnded += (sec, xp) => LogApiEvent($"SceneEnded {sec:0}s {xp:0} XP");
        c.LevelUp += l => LogApiEvent($"LevelUp {l}");
        c.CyclePhaseChanged += p => LogApiEvent($"CyclePhaseChanged {p}");
        c.Conceived += (n, w, src) => LogApiEvent($"Conceived {n}@{w} via {src}");
        c.TrimesterChanged += t => LogApiEvent($"TrimesterChanged {t}");
        c.Birth += (n, w) => LogApiEvent($"Birth {n}@{w}");
        c.RecoveryEnded += () => LogApiEvent("RecoveryEnded");
        c.ArousalChanged += a => LogApiEvent($"ArousalChanged {a}");
        c.StateChanged += () => LogApiEvent("StateChanged");
        return apiClient = c;
    }

    private void DrawApiSelfTest()
    {
        Theme.Heading(FontAwesomeIcon.Plug, "Plugin API self-test");
        var c = ApiClient();
        Theme.MutedText($"API version {c.ApiVersion()}, available {c.IsAvailable}");
        Theme.MutedWrapped(c.GetProfile().ToString());
        Theme.MutedWrapped(c.GetArousal().ToString());
        Theme.MutedWrapped(c.GetScene().ToString());
        Theme.MutedWrapped(c.GetBond().ToString());
        Theme.MutedWrapped(c.GetCycle().ToString());
        Theme.MutedWrapped(c.GetPregnancy().ToString());
        Theme.MutedText($"Births: {c.GetBirths().Count}");
        foreach (var n in c.GetNearby()) Theme.MutedWrapped(n.ToString());

        var target = Plugin.TargetManager.Target as IPlayerCharacter;
        var (name, world) = target is null ? ("", "") : (target.Name.TextValue, target.HomeWorld.Value.Name.ExtractText());
        ImGui.SetNextItemWidth(120 * ImGuiHelpers.GlobalScale);
        ImGui.SliderFloat("Chance factor##apiFactor", ref apiBreedFactor, 0.25f, 3f, "×%.2f");
        if (target is not null) Theme.MutedText($"Breed chance from {name}: {c.BreedChance(name, world, apiBreedFactor):P1}");
        if (ImGui.Button("Breed me (target)") && target is not null) apiLastWrite = $"Breed: {c.Breed(name, world, "Self-test", apiBreedFactor)}";
        ImGui.SameLine();
        if (ImGui.Button("Arousal +10")) apiLastWrite = $"AddArousal: {c.AddArousal(10, "Self-test")}";
        ImGui.SameLine();
        if (ImGui.Button("Arousal -10")) apiLastWrite = $"AddArousal: {c.AddArousal(-10, "Self-test")}";
        ImGui.SameLine();
        if (ImGui.Button("Climax")) apiLastWrite = $"Climax: {c.RequestClimax("Self-test")}";
        var forced = c.GetForceCreampie();
        if (ImGui.Checkbox("My climaxes always creampie##apiForce", ref forced))
            apiLastWrite = $"SetForceCreampie: {c.SetForceCreampie("Self-test", forced)}";
        if (apiLastWrite.Length > 0) Theme.MutedText(apiLastWrite);
        Theme.MutedText("Events:");
        foreach (var line in apiEvents) Theme.MutedText(line);
    }

    // ── Status icon browser ─────────────────────────────────────────────────

    /// Every game status with an icon, one entry per icon: (icon, name). Read once.
    private List<(uint Icon, string Name)>? statusIcons;
    private string iconSearch = "";
    private uint pickedIcon;

    /// Finds game status icons by name, for pinning the Moodles icons of the cum statuses. Click one to copy its id.
    private void DrawStatusIconBrowser()
    {
        Theme.Heading(FontAwesomeIcon.Icons, "Status icons");
        statusIcons ??= Plugin.DataManager.GetExcelSheet<Status>(ClientLanguage.English)
            .Where(r => r.Icon != 0 && !r.Name.IsEmpty)
            .Select(r => (r.Icon, Name: r.Name.ExtractText()))
            .DistinctBy(r => r.Icon)
            .ToList();
        ImGui.SetNextItemWidth(220 * Scale);
        ImGui.InputTextWithHint("##iconSearch", "Search by status name", ref iconSearch, 64);
        ImGui.SameLine();
        Theme.MutedText(pickedIcon == 0 ? "Click an icon to pick it." : $"Picked {pickedIcon} (copied).");
        if (pickedIcon != 0)
        {
            if (ImGui.Button("Preview as layers"))
                bridges.Moodles.Preview(MoodleKind.Marked, 3, (int)pickedIcon, "Corruption");
            ImGui.SameLine();
            if (ImGui.Button("Preview as creampie"))
                bridges.Moodles.Preview(MoodleKind.Dripping, MoodlesPlan.DrippingPussy, (int)pickedIcon, "Corruption");
        }
        if (iconSearch.Trim().Length < 2)
        {
            Theme.MutedText("Type at least two letters.");
            return;
        }
        var matches = statusIcons.Where(s => s.Name.Contains(iconSearch.Trim(), StringComparison.OrdinalIgnoreCase)).Take(200).ToList();
        Theme.MutedText(matches.Count == 200 ? "The first 200 matches." : $"{matches.Count} matches.");
        var size = new Vector2(32 * Scale, 42 * Scale);
        var perRow = Math.Max(1, (int)(ImGui.GetContentRegionAvail().X / (size.X + ImGui.GetStyle().ItemSpacing.X)));
        for (var i = 0; i < matches.Count; i++)
        {
            var (icon, name) = matches[i];
            if (i % perRow != 0) ImGui.SameLine();
            var wrap = Plugin.TextureProvider.GetFromGameIcon(new GameIconLookup(icon)).GetWrapOrEmpty();
            ImGui.PushID((int)icon);
            if (ImGui.ImageButton(wrap.Handle, size with { Y = size.X * wrap.Height / Math.Max(1, wrap.Width) }))
            {
                pickedIcon = icon;
                ImGui.SetClipboardText(icon.ToString());
            }
            if (ImGui.IsItemHovered()) ImGui.SetTooltip($"{name}\nIcon {icon}");
            ImGui.PopID();
        }
    }

    /// What the in-game spike needs: raw pose state, and what Penumbra serves for the current pose.
    private void DrawDetectionSpike()
    {
        Theme.Heading(FontAwesomeIcon.Search, "Detection");
        var me = Plugin.ObjectTable.LocalPlayer;
        var pose = PoseReader.Read(me);
        var race = PoseReader.RaceCode(me);
        Theme.MutedText($"You: {PoseReader.Describe(me)}; pose {pose?.ToString() ?? "none"}; race {race ?? "?"}; {DescribeRace(me)}");
        var target = Plugin.TargetManager.Target as IPlayerCharacter;
        Theme.MutedText($"Target: {(target is null ? "none" : $"{PoseReader.Describe(target)}; pose {PoseReader.Read(target)?.ToString() ?? "none"}; {DescribeRace(target)}")}");
        var contact = scene.Contact;
        Theme.MutedText($"Contact: {(contact.Contact is { } c ? $"{(c.Entering ? "entering" : "entered")} {c.Opening} {(c.Measured ? $"{c.Depth:P0}" : "by the link only, no depth")}" : "none")}; "
                        + $"{contact.Strokes:0} strokes a minute, speed {contact.Speed:0.00}, readable {contact.Readable}, {scene.ContactCost:0.000} ms a reading");
        Theme.MutedText($"Signal tag: {scene.DebugOwnSignal?.Format() ?? "none"}; countdown {scene.Engine?.Finish.Phase}");
        Theme.MutedText($"Landing tag: {scene.DebugOwnLanding?.Format() ?? "none"}; picker {(scene.Engine?.Picker is { } pick ? $"open, {pick.Spots.Count} places" : "closed")}");
        var nonLooping = acts.Candidates.Count(c => c.Pose is null);
        Theme.MutedWrapped($"Nameplate: {plateRenderer.Diagnostics}");
        Theme.MutedText($"Candidates: {acts.Candidates.Count}, of which {nonLooping} don't loop. Picked mods: {acts.File.Mods.Count}.");

        if (ImGui.Button("Explain current pose") && pose is { } current)
        {
            debugDump = string.Join("\n", detector.Explain(current, race).DefaultIfEmpty("No candidate for this pose."));
            Plugin.Log.Information($"Corruption detection dump:\n{debugDump}");
        }
        ImGui.SameLine();
        if (ImGui.Button("Log non-looping candidates"))
        {
            foreach (var candidate in acts.Candidates.Where(c => c.Pose is null))
                Plugin.Log.Information($"Non-looping: {candidate.ModName} / {candidate.Group} / {candidate.Option}: {candidate.Trigger}");
        }
        if (debugDump.Length > 0)
        {
            ImGui.BeginChild("##dump", new Vector2(0, 120 * Scale), true, ImGuiWindowFlags.HorizontalScrollbar);
            ImGui.TextUnformatted(debugDump);
            ImGui.EndChild();
        }
    }

    private static string DescribeRace(IPlayerCharacter? player)
        => player is null ? "" : $"drawn race {PoseReader.DrawnRace(player)?.ToString() ?? "?"}, own {PoseReader.OwnRace(player)}: {PoseReader.ExclusionOf(player)}";

    private void DrawSimulator(SceneEngine engine)
    {
        Theme.Heading(FontAwesomeIcon.Robot, "Partner simulator");
        var active = scene.DebugPartnerActive;
        if (ImGui.Checkbox("Simulated player is here", ref active)) scene.DebugPartnerActive = active;
        if (!active) return;

        var distance = scene.DebugDistance;
        ImGui.SetNextItemWidth(160 * Scale);
        if (ImGui.SliderFloat("Distance", ref distance, 0, 15, "%.1f y")) scene.DebugDistance = distance;

        var tag = scene.DebugTag;
        var playing = tag.Pose is not null;
        if (ImGui.Checkbox("In an act", ref playing)) tag = tag with { Pose = playing ? new PoseKey(50, 0) : null };
        ImGui.SameLine();
        var paused = tag.Paused;
        if (ImGui.Checkbox("Paused", ref paused)) tag = tag with { Paused = paused };
        ImGui.SameLine();
        var staged = scene.DebugOnStage;
        if (ImGui.Checkbox("On stage", ref staged)) scene.DebugOnStage = staged;
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("With no scene of your own, you're in their audience while they're in an act.");
        Theme.MutedText($"Group: {engine.GroupSize} taking part, {engine.Status.Watchers} watching. "
            + (engine.Audience is { } audience ? $"In {audience.Performer.Name}'s audience, {audience.SecondsLeft:0}s left today." : "Not in an audience.")
            + (engine.OnStage ? " You're on stage." : ""));
        ImGui.SetNextItemWidth(160 * Scale);
        var level = tag.Level;
        if (ImGui.SliderInt("Level", ref level, 1, 100)) tag = tag with { Level = level };
        if (ImGui.Button("Climax")) tag = tag with { ClimaxCount = tag.ClimaxCount + 1, Arousal = 20 };
        ImGui.SameLine();
        if (ImGui.Button("Layer me through Cummy")) scene.DebugLayerMe();
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("A real layer on a random part, through Cummy plugin API 3, whichever integration is chosen. It pays no XP.");
        ImGui.SameLine();
        if (ImGui.Button("Aim from my target")) scene.DebugAimFromTarget();
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("Shows the nearest parts on you to your target's genitals, as a climax from them would land. Nothing is layered.");
        scene.DebugTag = tag;
        DrawSimulatedSignal(engine);
        DrawSimulatedLanding(engine);
        DrawSimulatedInterest(engine);

        if (ImGui.Button("Arousal +10")) engine.Save.Arousal = Math.Min(99, engine.Save.Arousal + 10);
        ImGui.SameLine();
        if (ImGui.Button("Arousal 100")) engine.Save.Arousal = 100;
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("With climax by hand it holds there. With automatic climax, the next tick climaxes.");
        var edge = (float)engine.EdgeFraction * 100f;
        ImGui.SetNextItemWidth(200 * Scale);
        if (ImGui.SliderFloat("Edge charge", ref edge, 0f, 100f, "%.0f%%")) engine.ForceEdge(edge / 100f);
        ImGui.SameLine();
        Theme.MutedText(engine.EdgeFraction <= 0 ? "none"
            : engine.EdgeDraining ? "draining"
            : engine.IsVerified && engine.Save.Arousal >= balance.EdgeArousal ? "building" : "holding");
        ImGui.SameLine();
        if (ImGui.Button("Level 100")) engine.Save.Level = 100;
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("Test prestige. This changes your real save.");
        DrawSimulatedExtra(engine);

        Theme.MutedText($"Status: {SceneCheck.Describe(engine.Status.Failure)}; last tick {engine.Status.LastTickXp:0.##} XP");
        foreach (var line in scene.DebugMessages) Theme.MutedText(line);
    }

    /// The simulated player climaxes with their picker, and picks a moment later, as their landing tag would say.
    private void DrawSimulatedLanding(SceneEngine engine)
    {
        if (engine.SelfKey is not { } key) return;
        ImGui.TextUnformatted("Climax and pick:");
        foreach (var spot in new[] { "mo", "ch", "bt", CreampieAim.Pussy, CreampieAim.Ass, LandingTag.ByItself })
        {
            ImGui.SameLine();
            if (!ImGui.SmallButton(spot)) continue;
            var count = scene.DebugTag.ClimaxCount + 1;
            scene.DebugTag = scene.DebugTag with { ClimaxCount = count, Arousal = 20 };
            scene.DebugLanding = new LandingTag(BondHashes.Of(key), count, spot);
        }
        ImGui.SameLine();
        if (ImGui.SmallButton("old client"))
        {
            scene.DebugTag = scene.DebugTag with { ClimaxCount = scene.DebugTag.ClimaxCount + 1, Arousal = 20 };
            scene.DebugLanding = null;
        }
    }

    private int simulatedAsk;

    /// What the simulated player says about finishing together, as their signal tag would.
    private void DrawSimulatedSignal(SceneEngine engine)
    {
        if (engine.SelfKey is not { } key) return;
        var signal = scene.DebugSignal ?? new SignalTag(BondHashes.Of(key), false, SignalState.None, 0, 0);
        var now = DateTime.UtcNow;
        var close = signal.Close;
        if (ImGui.Checkbox("Close##simulated", ref close)) signal = signal with { Close = close };
        ImGui.SameLine();
        if (ImGui.Button("Ask 20s")) signal = signal with { State = SignalState.Ask, Ask = ++simulatedAsk, Seconds = 20 };
        ImGui.SameLine();
        // Answers the own ask when there is one, otherwise goes on with the simulated player's.
        var own = engine.Finish.Tag(now) is { State: SignalState.Ask or SignalState.Run } mine ? mine : signal;
        var length = own.Seconds == 0 ? 20 : own.Seconds;
        if (ImGui.Button("Accept")) signal = signal with { State = SignalState.Run, Ask = own.Ask, Seconds = length };
        ImGui.SameLine();
        if (ImGui.Button("Refuse")) signal = signal with { State = SignalState.No, Ask = own.Ask, Seconds = length };
        ImGui.SameLine();
        if (ImGui.Button("Call off")) signal = signal with { State = SignalState.Off, Ask = own.Ask, Seconds = length };
        ImGui.SameLine();
        if (ImGui.Button("Nothing")) signal = signal with { State = SignalState.None, Ask = 0, Seconds = 0 };
        scene.DebugSignal = signal;
    }
#endif
}
