using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Corruption.Bridges;
using Corruption.Core;
using Corruption.Ipc;
using Corruption.Scene;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;

namespace Corruption.Windows;

/// The cycle and pregnancy on Profile, and the Pregnancy section in Settings.
public sealed partial class MainWindow
{
    private bool draftCarry = true;
    private bool draftBreed;
    private int draftCycleDay = PregnancyBook.DefaultStartDay;
    private bool confirmingPregnancyOff;
    private int bellyKind;
    private static readonly string[] BellyKindNames = ["Clear", "Glamourer design", "Penumbra mods", "Customize+"];
    private string bellyFilter = "";

    private static readonly string[] TrimesterNames = ["", "First", "Second", "Third"];

    private static Vector4 PhaseColor(CyclePhase phase) => phase switch
    {
        CyclePhase.Period => Theme.Danger,
        CyclePhase.Fertile => Theme.Pink,
        CyclePhase.Ovulation => Theme.Warning,
        _ => Theme.VioletSoft,
    };

    // ── Profile ──────────────────────────────────────────────────────────────

    private void DrawPregnancyCard(SceneEngine engine)
    {
        var save = engine.Save;
        var p = save.Pregnancy;
        if (!p.Enabled) return;
        var now = DateTime.UtcNow;

        // A secret pregnancy shows nothing here; the header cycle carries on as if it weren't there.
        if (PregnancyBook.IsConfirmed(p)) DrawPregnant(engine, now);
        else if (PregnancyBook.IsRecovering(p, now))
            Theme.CardBox("recovering", () =>
            {
                Theme.Heading(FontAwesomeIcon.Heart, "Recovering");
                Theme.MutedText($"Your cycle starts again in {ProfileTimers.Describe(p.RecoveryUntilUtc - now)}. Arousal builds a little slower until then.");
            }, stripe: Theme.PinkSoft);
        else if (!PregnancyBook.ShowsCycle(p, now))
            Theme.CardBox("breeder", () =>
            {
                Theme.Heading(FontAwesomeIcon.Seedling, "Pregnancy");
                Theme.MutedWrapped(ItemBook.Virile(save, now)
                    ? "You can breed, and your Virility Tonic is working: partners who can carry are more likely to conceive from your climaxes."
                    : "You can breed: partners who can carry may conceive when your climax counts in a scene with them.");
            }, stripe: Theme.Violet);
        DrawLactation(engine, now);
    }

    /// While lactating: the milk, when it ends, and whether it aches.
    private static void DrawLactation(SceneEngine engine, DateTime now)
    {
        if (!engine.IsLactating(now)) return;
        var p = engine.Save.Pregnancy;
        Theme.CardBox("lactating", () =>
        {
            Theme.Heading(FontAwesomeIcon.Tint, Lactation.IsFull(p, now) ? "Full of milk" : "Lactating");
            Theme.MilkBar(engine.MilkLevel(now), p.Aching);
            Theme.MutedText($"Ends in {ProfileTimers.Describe(p.LactatingUntilUtc - now)}. Every day you're milked adds a day, up to {Lactation.MaxDays} in all.");
            if (p.Aching) ImGui.TextColored(Theme.Warning, "Aching: you went a day full, so arousal builds ×0.9 as fast until you're milked.");
            else Theme.MutedText("Arousal builds ×1.1 as fast.");
            ImGui.BeginDisabled(engine.MilkLevel(now) < Lactation.MilkFrom);
            if (Theme.PrimaryButton(FontAwesomeIcon.Tint, "Milk") && engine.MilkByHand(now) is { } refusal) Notifier.Info(refusal);
            ImGui.EndDisabled();
            Theme.MutedWrapped($"Milk yourself any time with this button, the one on the HUD or /corr milk, from {Lactation.MilkFrom:0}% up. A climax in a scene does it too. A full chest pays {Lactation.SinsWhenFull} Sins.");
        }, stripe: Theme.PinkSoft);
    }

    private void DrawPregnant(SceneEngine engine, DateTime now)
    {
        var save = engine.Save;
        var p = save.Pregnancy;
        var days = PregnancyBook.DaysPregnant(p, now);
        var stage = PregnancyBook.StageOf(p, now);
        var left = (p.DueUtc!.Value - now).TotalDays;

        Theme.CardBox("pregnant", () =>
        {
            BabyIllustration.Draw(150 * Scale, days / PregnancyBook.DaysLong);
            ImGui.SameLine(0, 14 * Scale);
            ImGui.BeginGroup();
            ImGui.SetWindowFontScale(1.2f);
            ImGui.TextColored(Theme.PinkSoft, Labour.IsOn(p) ? "In labour" : $"{TrimesterNames[(int)stage]} trimester");
            ImGui.SetWindowFontScale(1f);
            if (Labour.IsOn(p)) Theme.Pill("The baby is coming", Theme.Pink);
            else Theme.Pill(left >= 1 ? $"{Math.Ceiling(left):0} days to go" : $"Due in {ProfileTimers.Describe(p.DueUtc.Value - now)}", Theme.Pink);
            Theme.MutedText($"About the size of {BabyIllustration.SizeOn(days)}");
            if (PregnancyBook.ExpectsTwins(p)) Theme.Pill("Expecting twins", Theme.PinkSoft);
            if (p.FatherKey is { } father) Theme.MutedText($"Father: {NameOf(father)}");

            ImGuiHelpers.ScaledDummy(4f);
            if (p.Craving is { } craving)
            {
                Theme.Icon(p.CravingMet ? FontAwesomeIcon.CheckCircle : FontAwesomeIcon.Cookie, p.CravingMet ? Theme.Good : Theme.Warning);
                ImGui.SameLine();
                ImGui.TextUnformatted(p.CravingMet ? $"Craving satisfied: {CravingBook.Describe(craving)}" : $"Craving: {CravingBook.Describe(craving)}");
            }
            if (p.Unsatisfied) ImGui.TextColored(Theme.Warning, "Unsatisfied: arousal builds slower until you meet a craving.");
            Theme.MutedText(stage switch
            {
                PregnancyStage.First => "Arousal builds a little slower. Scenes pay ×1.1 XP.",
                PregnancyStage.Second => "Desire: arousal builds ×1.25 as fast. Scenes pay ×1.1 XP, and the glow adds a further ×1.1 while you're watched or in a group scene.",
                _ => "Arousal builds ×1.1 as fast. Scenes pay ×1.1 XP, and closeness adds a further ×1.15 in a scene with the father or a bonded partner.",
            });
            if (stage == PregnancyStage.First)
            {
                if (Nurture.IsQueasy(p, now))
                    ImGui.TextColored(Theme.Warning, "Queasy this morning. Five minutes in a scene today, or your craving, settles it.");
                else ImGui.TextColored(Theme.Good, "Settled: arousal builds ×1.1 as fast for the rest of today.");
            }
            if (p.MilkComingTold && p.LactationEnabled) Theme.MutedText("Your milk is coming in: you'll have some from the moment of the birth.");
            ImGui.EndGroup();

            if (Labour.IsOn(p)) DrawLabour(engine, p);
            else if (engine.LabourDue) DrawDue(engine);
            DrawNurture(engine, p, now);
            DrawExpected(engine, p);
        }, stripe: Theme.Pink);
    }

    /// In labour: the contraction, the pushes and the time left.
    private string newbornFilter = "";

    /// Whether a newborn slides out in labour, which minion it's drawn as, and how big.
    private void DrawNewbornSettings()
    {
        var show = settings.ShowNewborn;
        if (ImGui.Checkbox("Show the newborn coming out", ref show))
        {
            settings.ShowNewborn = show;
            settings.Save();
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("While you lie in labour, a small figure comes out a little further with each push, comes all the way out at the\nbirth, and is gone a few seconds later. It's a swaddled newborn that Corruption makes itself, which needs Penumbra, or any of the\ngame's minions you choose. Only your own screen shows it.");
        if (!show) return;
        var newborn = bridges.Newborn;
        var current = newborn.ModelFor(settings.NewbornMinion).Name;
        ImGui.SetNextItemWidth(320 * Scale);
        if (ImGui.BeginCombo("Drawn as", current.Length > 0 ? current : "nothing found"))
        {
            ImGui.SetNextItemWidth(-1);
            ImGui.InputTextWithHint("##newbornFilter", "Search minions", ref newbornFilter, 64);
            if (ImGui.Selectable(Game.NewbornProp.SwaddledName, settings.NewbornMinion.Length == 0))
            {
                settings.NewbornMinion = "";
                settings.Save();
            }
            foreach (var (name, _) in newborn.Minions)
            {
                if (newbornFilter.Length > 0 && !name.Contains(newbornFilter, StringComparison.OrdinalIgnoreCase)) continue;
                if (!ImGui.Selectable(name, string.Equals(name, settings.NewbornMinion, StringComparison.OrdinalIgnoreCase))) continue;
                settings.NewbornMinion = name;
                settings.Save();
            }
            ImGui.EndCombo();
        }
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("The swaddled newborn, or any minion in the game, owned or not. Try it from the Debug page without being in labour.");
        var size = settings.NewbornSize;
        ImGui.SetNextItemWidth(320 * Scale);
        if (ImGui.SliderFloat("Newborn size", ref size, 0.2f, 3f, "%.2f"))
        {
            settings.NewbornSize = Math.Clamp(size, 0.2f, 3f);
            settings.Save();
        }
        if (newborn.Problem is { } problem) Theme.MutedWrapped(problem);
    }

    /// The baby is due: labour waits for this button.
    private static void DrawDue(SceneEngine engine)
    {
        ImGuiHelpers.ScaledDummy(4f);
        Theme.Heading(FontAwesomeIcon.Heartbeat, "Your baby is due");
        if (Theme.PrimaryButton(FontAwesomeIcon.Heartbeat, "Start labour") && engine.StartLabour(DateTime.UtcNow) is { } notNow) Notifier.Info(notNow);
        Theme.MutedWrapped("Labour starts when you say so, never by itself, so pick your place and company first. It can't start in a duty, a fight, a cutscene, on a mount or while an emote or scene is running. /corr labour does the same.");
    }

    private static void DrawLabour(SceneEngine engine, PregnancyState p)
    {
        ImGuiHelpers.ScaledDummy(4f);
        Theme.Heading(FontAwesomeIcon.Heartbeat, "Labour");
        var elapsed = Labour.Elapsed(p);
        var open = Labour.IsOpenAt(elapsed);
        var pushed = p.LabourPushedContraction == Labour.ContractionAt(elapsed);
        var left = p.LabourSecondsLeft ?? 0;
        ImGui.TextColored(open && !pushed ? Theme.Pink : Theme.Muted,
            open ? pushed ? "Contraction: pushed. Wait for the next." : "Contraction: push now!" : $"Next contraction in {Math.Ceiling(Labour.UntilOpen(elapsed)):0} seconds.");
        if (Theme.PrimaryButton(FontAwesomeIcon.Heartbeat, "Push") && engine.Push(DateTime.UtcNow) is { } refusal) Notifier.Info(refusal);
        ImGui.SameLine();
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted($"{p.LabourPushes} of {engine.PushesNeeded} pushes · {(int)left / 60}:{(int)left % 60:00} left");
        Theme.MutedWrapped(engine.LabourCompany switch
        {
            Labour.Close => "Someone dear is close, so it takes one push fewer.",
            Labour.Someone => "Someone is close, so it takes one push fewer.",
            _ => $"Push once in each contraction, here, on the HUD or with /corr push. A missed one costs nothing, and the birth comes by itself when the time runs out. With someone with Corruption within {Labour.ReachYalms:0} yalms it takes one push fewer.",
        });
    }

    /// Nurture: the bar, what it has earned and what's next, what raised it today, and the daily belly rub.
    private static void DrawNurture(SceneEngine engine, PregnancyState p, DateTime now)
    {
        ImGuiHelpers.ScaledDummy(4f);
        Theme.NurtureBar(p.Nurture);
        var outcome = Nurture.Outcome(p.Nurture);
        var reached = outcome == BirthOutcome.None ? "Nothing extra at the birth yet." : $"{Nurture.Name(outcome)}: {Nurture.Describe(outcome)}.";
        Theme.MutedWrapped(Nurture.Next(p.Nurture) is { } next
            ? $"{reached} {Nurture.Name(next.Outcome)} at {next.From:0}: {Nurture.Describe(next.Outcome)}."
            : reached);

        var today = p.NurtureDay == Nurture.Day(now);
        var done = new System.Collections.Generic.List<string>
        {
            $"craving {(p.CravingMet ? "met" : "not yet")}",
            $"scene time {(today ? p.SceneNurtureToday : 0)}/{Nurture.SceneADay}",
            $"your own rub {(p.SelfRubDay == Nurture.Day(now) ? "done" : "not yet")}",
            $"rubs from others {(today ? p.RubsToday : 0)}/{Nurture.RubsADay}",
        };
        if (PregnancyBook.DaysPregnant(p, now) >= PregnancyBook.KickDay) done.Add($"kicks {(today ? p.KicksToday : 0)}");
        Theme.MutedWrapped($"Today: {string.Join(" · ", done)}.");

        ImGui.BeginDisabled(p.SelfRubDay == Nurture.Day(now));
        if (Theme.PrimaryButton(FontAwesomeIcon.HandHoldingHeart, "Rub your belly") && engine.RubOwnBelly(now) is { } refusal) Notifier.Info(refusal);
        ImGui.EndDisabled();
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip($"Once a day, anywhere: Nurture +{Nurture.SelfRub:0}. The HUD has the button too, and /corr rub.");
        Theme.MutedWrapped($"Nurture comes from the day's craving (+{Nurture.Craving:0}), time in scenes (up to +{Nurture.SceneADay} a day, fastest with the father or a bonded partner), belly rubs (+{Nurture.SelfRub:0} your own, +{Nurture.Rub:0} from each of up to {Nurture.RubsADay} others), kicks (+{Nurture.Kick:0}), a Check-up from the Shop (+{Nurture.CheckUp:0}, once a trimester), and pushing in labour. It never goes down.");
    }

    /// The children on the way: a name to give each, and what a check-up has shown of them.
    private static void DrawExpected(SceneEngine engine, PregnancyState p)
    {
        if (p.Expecting is not { Count: > 0 } expecting) return;
        ImGuiHelpers.ScaledDummy(4f);
        for (var index = 0; index < expecting.Count; index++)
        {
            var child = expecting[index];
            Theme.Icon(FontAwesomeIcon.Baby, Theme.Pink);
            ImGui.SameLine();
            var name = child.Name;
            ImGui.SetNextItemWidth(170f * Scale);
            if (ImGui.InputTextWithHint($"##expecting{index}", "Name them", ref name, ChildRecord.MaxNameLength)) child.Name = name;
            if (ImGui.IsItemDeactivatedAfterEdit()) engine.NameChild(child, child.Name);
            ImGui.SameLine();
            var known = Math.Min(child.Known, child.Traits.Count);
            Theme.MutedWrapped(known == 0 ? "Traits unknown until a Check-up or the birth"
                : string.Join(" · ", child.Traits.GetRange(0, known)) + (known < child.Traits.Count ? " · ?" : ""));
        }
    }

    /// The cycle in the header, under arousal, in its own section: the week as seven dots, today's phase and chance.
    private void DrawHeaderCycle(CharacterSave save, float width)
    {
        var p = save.Pregnancy;
        var now = DateTime.UtcNow;
        if (!PregnancyBook.ShowsCycle(p, now)) return;

        var day = CycleClock.DayAt(p.CycleStartUtc, now);
        var phase = CycleClock.PhaseOf(day);
        var chance = PregnancyBook.ShownConceptionChance(save, now, false, 0, false);

        ImGuiHelpers.ScaledDummy(2f);
        var y = ImGui.GetCursorScreenPos().Y;
        var x = ImGui.GetCursorScreenPos().X;
        ImGui.GetWindowDrawList().AddLine(new Vector2(x, y), new Vector2(x + width, y), ImGui.GetColorU32(Theme.Alpha(Theme.Violet, 0.35f)), 1f);
        ImGuiHelpers.ScaledDummy(4f);

        DrawCycleStrip(day);
        ImGui.SameLine(0, 10f * Scale);
        ImGui.BeginGroup();
        ImGui.TextColored(PhaseColor(phase.Phase), $"Day {day} · {phase.Phase}");
        Theme.MutedText(ItemBook.PreventsConception(save, now)
            ? "Contraceptive working"
            : $"{chance:P0} to conceive · next phase in {ProfileTimers.Describe(CycleClock.NextPhaseAt(p.CycleStartUtc, now) - now)}");
        ImGui.EndGroup();
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip($"Arousal ×{phase.ArousalFactor:0.##} today. Only a breeder's creampie in your pussy can make you pregnant.");
    }

    /// Seven dots, one per day, coloured by phase, with today ringed.
    private static void DrawCycleStrip(int today)
    {
        var dl = ImGui.GetWindowDrawList();
        var start = ImGui.GetCursorScreenPos();
        var radius = 7f * Scale;
        var gap = 22f * Scale;
        for (var day = 1; day <= CycleClock.Length; day++)
        {
            var at = start + new Vector2(radius + (day - 1) * gap, radius + 2 * Scale);
            var color = PhaseColor(CycleClock.PhaseOf(day).Phase);
            dl.AddCircleFilled(at, radius, ImGui.GetColorU32(day == today ? color : Theme.Alpha(color, 0.35f)), 20);
            if (day == today) dl.AddCircle(at, radius + 3 * Scale, ImGui.GetColorU32(Theme.Text), 20, 1.5f);
        }
        ImGui.Dummy(new Vector2(CycleClock.Length * gap, radius * 2 + 6 * Scale));
    }

#if DEBUG
    // ── Debug ────────────────────────────────────────────────────────────────

    private int debugCycleDay = 4;

    /// A pregnancy to try things on, leaving the real one alone: while it runs nothing is saved, and ending it puts the
    /// save back as it was.
    private void DrawTestPregnancy(SceneEngine engine, DateTime now)
    {
        if (!scene.DebugSandbox)
        {
            if (ImGui.Button("Start a test pregnancy"))
            {
                scene.DebugSandboxStart();
                if (scene.DebugSandbox) TestStage(engine, now, 1, false);
            }
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip("Sets your real pregnancy aside and starts a scratch one to try each stage, labour and the birth on.\n"
                    + "Nothing is saved until you end the test, and ending it puts everything back.");
            return;
        }

        ImGui.TextColored(Theme.Warning, "Test pregnancy running. Nothing is saved; your real save comes back when you end the test, log out or reload the plugin.");
        if (ImGui.Button("1st trimester")) TestStage(engine, now, 1, false);
        ImGui.SameLine();
        if (ImGui.Button("2nd trimester")) TestStage(engine, now, 6, false);
        ImGui.SameLine();
        if (ImGui.Button("3rd trimester")) TestStage(engine, now, 11, false);
        ImGui.SameLine();
        if (ImGui.Button("Due")) TestStage(engine, now, PregnancyBook.DaysLong, false);
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("Due and waiting for Start labour, as a real one does.");
        ImGui.SameLine();
        if (ImGui.Button("In labour")) TestStage(engine, now, PregnancyBook.DaysLong, true);
        ImGui.SameLine();
        if (ImGui.Button("Birth"))
        {
            if (!Labour.IsOn(engine.Save.Pregnancy)) TestStage(engine, now, PregnancyBook.DaysLong, true);
            Labour.Finish(engine.Save.Pregnancy, false);
        }
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("The birth now, with whatever pushes were made.");
        ImGui.SameLine();
        if (Theme.DangerButton(FontAwesomeIcon.Undo, "End test and restore")) scene.DebugSandboxEnd();
        Theme.MutedText("Each button starts a new scratch pregnancy at that point. The buttons below work on it too.");
    }

    private static void TestStage(SceneEngine engine, DateTime now, double days, bool labour)
        => engine.DebugPregnancyAt(now, new PeerRecord { Name = SceneService.DebugName, World = SceneService.DebugWorld }, days, labour);

    /// Pregnancy runs on real days, so this moves it along. Outside a test pregnancy, everything here changes the real
    /// save.
    private void DrawPregnancyDebug(SceneEngine engine)
    {
        Theme.Heading(FontAwesomeIcon.Seedling, "Pregnancy");
        var now = DateTime.UtcNow;
        DrawTestPregnancy(engine, now);
        var save = engine.Save;
        var p = save.Pregnancy;
        if (!p.Enabled)
        {
            Theme.MutedText("Off. Turn it on in Settings, or:");
            ImGui.SameLine();
            if (ImGui.SmallButton("Carrier and breeder now")) engine.EnablePregnancy(true, true, 4, now);
            return;
        }

        var stage = PregnancyBook.StageOf(p, now);
        Theme.MutedText($"Roles: {(p.CanCarry ? "carry " : "")}{(p.CanBreed ? "breed" : "")}  Stage: {stage}  Births: {p.Births}  Conceptions: {p.Conceptions}  Fathered: {p.Fathered}");
        if (PregnancyBook.IsSecret(p))
        {
            Theme.MutedText($"Secret pregnancy (from {p.ConceivedSource ?? "?"}): nothing shows until a test or day {PregnancyBook.RevealDay:0}.");
            ImGui.SameLine();
            if (ImGui.SmallButton("Confirm now")) PregnancyBook.Confirm(p, now);
        }
        if (PregnancyBook.HasCycle(p, now))
        {
            var day = CycleClock.DayAt(p.CycleStartUtc, now);
            var chance = PregnancyBook.ConceptionChance(save, now, false, 0, false);
            Theme.MutedText($"Cycle day {day} ({CycleClock.PhaseOf(day).Phase}), chance now {chance:P0} with slider ×{p.ChanceFactor:0.##}, arousal ×{PregnancyBook.ArousalFactor(p, now):0.##}");
            ImGui.SetNextItemWidth(120 * Scale);
            ImGui.SliderInt("##debugCycleDay", ref debugCycleDay, 1, CycleClock.Length, "Day %d");
            ImGui.SameLine();
            if (ImGui.Button("Set cycle day")) p.CycleStartUtc = now.Date.AddDays(-(debugCycleDay - 1));
            ImGui.SameLine();
            if (ImGui.Button("Conceive now")) engine.DebugConceive(now, new PeerRecord { Name = SceneService.DebugName, World = SceneService.DebugWorld });
            ImGui.SameLine();
            var twins = engine.ForceTwins;
            if (ImGui.Checkbox("Twins next time", ref twins)) engine.ForceTwins = twins;
        }
        if (PregnancyBook.IsPregnant(p))
        {
            var days = PregnancyBook.DaysPregnant(p, now);
            Theme.MutedText($"Day {days:0.0} of {PregnancyBook.DaysLong:0}, due {p.DueUtc:g} UTC, father {p.FatherKey}");
            Theme.MutedText($"Craving: {p.Craving?.ToString() ?? "none"} (day {p.CravingDay}), met {p.CravingMet}, unsatisfied {p.Unsatisfied}, scene seconds {p.CravingSeconds:0}");
            if (ImGui.Button("-1 day")) Shift(p, 1);
            ImGui.SameLine();
            if (ImGui.Button("+1 day")) Shift(p, -1);
            ImGui.SameLine();
            if (ImGui.Button("Next trimester")) Shift(p, -(stage == PregnancyStage.First ? 5 - days : stage == PregnancyStage.Second ? 10 - days : 0));
            ImGui.SameLine();
            if (ImGui.Button("Make it due")) engine.DebugDue(now);
            if (ImGui.IsItemHovered()) ImGui.SetTooltip("The pregnancy is due now and waits for Start labour, as a real one does.");
            ImGui.SameLine();
            if (ImGui.Button("Go into labour")) engine.DebugLabour(now);
            if (ImGui.IsItemHovered()) ImGui.SetTooltip("The pregnancy is due now and labour starts at once, busy or not.");
            ImGui.SameLine();
            if (ImGui.Button("Open a contraction")) engine.DebugContraction();
            ImGui.SameLine();
            if (ImGui.Button("Test push")) SlappyCommands.Squirt();
            if (ImGui.IsItemHovered()) ImGui.SetTooltip("Runs Slappy & Grabby's squirt command now, whatever the settings say.");
            ImGui.SameLine();
            if (ImGui.Button("End labour now") && Labour.IsOn(p)) Labour.Finish(p, false);
            if (ImGui.IsItemHovered()) ImGui.SetTooltip("As when the five minutes run out: the birth, with no push counted.");

            Theme.MutedText($"Nurture {p.Nurture:0.#} ({Nurture.Outcome(p.Nurture)}). Today: scenes {p.SceneNurtureToday}/{Nurture.SceneADay} (close {p.CloseSceneSecondsToday:0}s, other {p.OtherSceneSecondsToday:0}s), rubs {p.RubsToday}, kicks {p.KicksToday}. Kicks {p.Kicks}, settled {(p.SettledDay.Length > 0 ? p.SettledDay : "never")}, check-ups {string.Join(",", p.CheckUps)}.");
            Theme.MutedText(Labour.IsOn(p)
                ? $"In labour: {Labour.Elapsed(p):0}s in, {p.LabourSecondsLeft:0}s left, pushes {p.LabourPushes}/{engine.PushesNeeded}, missed {p.LabourMissed}, company {engine.LabourCompany}."
                : "Not in labour.");
            foreach (var mark in new[] { 0, 39, 40, 70, 100 })
            {
                if (ImGui.Button($"Nurture {mark}")) engine.DebugNurture(mark);
                ImGui.SameLine();
            }
            if (ImGui.Button("Kick now")) engine.DebugKick(now);
            ImGui.SameLine();
            if (ImGui.Button("Rub again today")) p.SelfRubDay = "";
            ImGui.SameLine();
            if (ImGui.Button("Queasy again")) p.SettledDay = "";
            ImGui.SameLine();
            if (ImGui.Button("Check-up again")) p.CheckUps.Clear();
            if (ImGui.Button("New craving")) p.CravingDay = "";
            ImGui.SameLine();
            if (ImGui.Button("Make unsatisfied")) p.Unsatisfied = true;
            ImGui.SameLine();
            if (ImGui.Button("End without birth")) PregnancyBook.MorningAfter(p, p.ConceivedUtc!.Value);

            ImGuiHelpers.ScaledDummy(2f);
            for (var preview = 0; preview <= 4; preview++)
            {
                if (preview > 0) ImGui.SameLine();
                BabyIllustration.Draw(70 * Scale, preview / 4.0);
            }
            Theme.MutedText("The baby at days 0, 3.5, 7, 10.5 and 14.");
        }
        if (PregnancyBook.IsRecovering(p, now))
        {
            Theme.MutedText($"Recovering until {p.RecoveryUntilUtc:g} UTC");
            ImGui.SameLine();
            if (ImGui.SmallButton("End recovery")) p.RecoveryUntilUtc = now;
        }
        ImGuiHelpers.ScaledDummy(2f);
        Theme.MutedText(engine.IsLactating(now)
            ? $"Lactating until {p.LactatingUntilUtc:g} UTC, milk {engine.MilkLevel(now):0.0}%, aching {p.Aching}. Milked {p.Milkings}, given {p.MilkingsGiven}, last by {p.LastMilkedBy ?? "nobody"}."
            : $"Not lactating. Milked {p.Milkings}, given {p.MilkingsGiven}.");
        Theme.MutedText($"Expecting: {PregnancyBook.ChildrenExpected(p)}. Children born: {p.ChildrenBorn}. Family tag: {engine.OwnKinAt(now)?.Format() ?? "none"}. Milk command found: {(SlappyCommands.Found ? "yes" : "no")}.");
        foreach (var (who, kin) in engine.Kins)
            Theme.MutedText($"  {NameOf(who)}: born {kin.Born}, fathered {kin.Fathered}, milkings {kin.Milkings}, expecting {kin.Expecting}, milk {kin.Milk}");
        Theme.MutedText($"Bump tag: {engine.OwnBumpAt(now)?.Format() ?? "none"}. Kicks felt {p.KicksFelt}, rubs given {p.RubsGiven}, rubs had {p.RubsReceived}, kicks in all {p.KicksTotal}.");
        foreach (var (who, bump) in engine.Bumps)
            Theme.MutedText($"  {NameOf(who)}: kicks {bump.Kicks}, rubs {bump.Rubs}, labour {bump.Labour}");
        if (ImGui.Button("Start lactation")) engine.DebugLactation(now, false);
        ImGui.SameLine();
        if (ImGui.Button("Stop lactation")) Lactation.Clear(p);
        ImGui.SameLine();
        if (ImGui.Button("Fill the milk")) engine.DebugLactation(now, true);
        ImGui.SameLine();
        if (ImGui.Button("Make aching")) p.Aching = true;
        ImGui.SameLine();
        if (ImGui.Button("Test milk")) SlappyCommands.Milk();
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("Runs Slappy & Grabby's milk command now, whatever the settings say.");
        if (scene.DebugPartnerActive)
        {
            var theirs = scene.DebugKin ?? new KinTag(0, 0, 0, 0);
            if (ImGui.Button("Simulated player: has a family tag")) scene.DebugKin = scene.DebugKin is null ? new KinTag(1, 0, 0, 0) : null;
            ImGui.SameLine();
            if (ImGui.Button("is milked")) scene.DebugKin = theirs with { Milkings = theirs.Milkings + 1 };
            ImGui.SameLine();
            if (ImGui.Button("expects twins")) scene.DebugKin = theirs with { Expecting = ChildTraits.TwinCount };
            ImGui.SameLine();
            if (ImGui.Button("has milk")) scene.DebugKin = theirs with { Milk = theirs.Milk >= KinTag.MilkReady ? KinTag.MilkNone : KinTag.MilkFull };
            if (ImGui.IsItemHovered()) ImGui.SetTooltip("Stand close: the HUD then offers to milk them.");
            ImGui.SameLine();
            if (ImGui.Button("asks to milk me") && engine.SelfKey is { } self)
                scene.DebugMilk = new MilkTag(BondHashes.Of(self), (scene.DebugMilk?.Count ?? 0) % MilkTag.MaxCount + 1);
            if (ImGui.IsItemHovered()) ImGui.SetTooltip("Goes by \"Who else can milk me\" in Settings, and they have to stand within 5 yalms.");
        }
        if (scene.DebugPartnerActive)
        {
            var bump = scene.DebugBump ?? new BumpTag(0, 0, false);
            if (ImGui.Button("Simulated player: is confirmed pregnant")) scene.DebugBump = scene.DebugBump is null ? new BumpTag(0, 0, false) : null;
            if (ImGui.IsItemHovered()) ImGui.SetTooltip("Stand close: the HUD then offers to rub their belly.");
            ImGui.SameLine();
            if (ImGui.Button("kicks")) scene.DebugBump = bump with { Kicks = bump.Kicks + 1 };
            ImGui.SameLine();
            if (ImGui.Button("is rubbed")) scene.DebugBump = bump with { Rubs = bump.Rubs + 1 };
            if (ImGui.IsItemHovered()) ImGui.SetTooltip("Within 15 seconds of your asking, it counts as your rub.");
            ImGui.SameLine();
            if (ImGui.Button("in labour")) scene.DebugBump = bump with { Labour = !bump.Labour };
            ImGui.SameLine();
            if (ImGui.Button("asks to rub me") && engine.SelfKey is { } rubbed)
                scene.DebugRub = new RubTag(BondHashes.Of(rubbed), (scene.DebugRub?.Count ?? 0) % RubTag.MaxCount + 1);
            if (ImGui.IsItemHovered()) ImGui.SetTooltip("Goes by \"Who can rub my belly\" in Settings. Within 5 yalms they also count as company in labour.");
        }
        if (ImGui.Button("Save pregnancy changes")) scene.SaveProgress();
    }

    /// Moves the pregnancy as if <paramref name="days"/> fewer had passed; negative moves it forward.
    private static void Shift(PregnancyState p, double days)
    {
        p.ConceivedUtc = p.ConceivedUtc!.Value.AddDays(days);
        p.DueUtc = p.DueUtc!.Value.AddDays(days);
    }
#endif

    // ── Settings ─────────────────────────────────────────────────────────────

    /// A belly that grows through the pregnancy, drawn on the body's own belly bone.
    private void DrawBellyGrowth()
    {
        ImGuiHelpers.ScaledDummy(2f);
        ImGui.TextColored(Theme.Pink, "Growing belly");
        var grow = settings.GrowBelly;
        if (ImGui.Checkbox("Grow my belly through a pregnancy", ref grow))
        {
            settings.GrowBelly = grow;
            settings.Save();
        }
        ImGui.BeginDisabled(!grow);
        var size = settings.BellySize * 100f;
        ImGui.SetNextItemWidth(200 * Scale);
        if (ImGui.SliderFloat("Size at full term", ref size, 50f, 300f, "%.0f%%")) settings.BellySize = size / 100f;
        if (ImGui.IsItemDeactivatedAfterEdit()) settings.Save();
        var test = bridges.BellyTest;
        if (ImGui.Checkbox("Test it: show a full-term belly on me now", ref test)) bridges.BellyTest = test;
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("Shows the belly at the size above without being pregnant, so you can check it on your body and pick a size.\nOnly you see the test. It ends when you untick it or close this window.");
        ImGui.EndDisabled();
        var clothes = settings.BellyClothes * 100f;
        ImGui.SetNextItemWidth(200 * Scale);
        if (ImGui.SliderFloat("Clothes follow the belly", ref clothes, 0f, 100f, "%.0f%%")) settings.BellyClothes = clothes / 100f;
        if (ImGui.IsItemDeactivatedAfterEdit()) settings.Save();
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Most clothes don't move with a belly bone, so a big belly pokes through them.\nHigher: more of the belly comes from the waist, which clothes do follow, so less shows through, but it's less round.\n0%: the roundest belly, best naked or in clothes made for a belly. It applies to every belly you see.");
        var others = settings.ShowOthersBellies;
        if (ImGui.Checkbox("Show other players' growing bellies", ref others))
        {
            settings.ShowOthersBellies = others;
            settings.Save();
        }
        if (bridges.Belly.Problem is { } problem) ImGui.TextColored(Theme.Warning, problem);
        else if (bridges.BellyAmount > 0 && bridges.BellyFollows == false)
        {
            ImGui.PushStyleColor(ImGuiCol.Text, Theme.Warning);
            ImGui.TextWrapped("Your body and clothes don't move with a belly bone, so the growing belly can't show on them. Use a Penumbra belly mod instead, under \"Penumbra mods\" above.");
            ImGui.PopStyleColor();
        }
        else if (bridges.BellyTest && grow && bridges.BellyAmount > 0) ImGui.TextColored(Theme.Good, $"Test belly showing, using {bridges.Belly.LastUsed}.");
        else if (bridges.BellyAmount > 0) ImGui.TextColored(Theme.Good, $"Showing now, at {bridges.BellyAmount:P0} of full term, using {bridges.Belly.LastUsed}.");
        Theme.MutedWrapped("Grows a little every day once a pregnancy is confirmed. Players with Corruption see it. If clothes clip, raise \"Clothes follow the belly\".");
        Theme.MutedWrapped("It doesn't work on every body: the body needs a belly bone it moves with. Rue has one. Use the test above to check yours.");
    }

    /// Customize+'s profiles, read when the section is first drawn and on Refresh: asking every frame is wasteful.
    private List<CustomizeProfile>? customizeProfiles;

    /// A Customize+ profile per trimester, switched on as the pregnancy reaches it and off again after.
    private void DrawBellyProfiles(PregnancyState p)
    {
        if (bridges.Customize.Problem is { } missing)
        {
            ImGui.TextColored(Theme.Warning, $"{missing} Saved choices are kept for when it's back.");
            customizeProfiles = null;
        }
        else
        {
            customizeProfiles ??= bridges.Customize.Profiles();
            foreach (var trimester in PregnancyVisualPlan.Keys)
            {
                p.BellyProfiles.TryGetValue(trimester, out var chosen);
                ImGui.SetNextItemWidth(240 * Scale);
                if (ImGui.BeginCombo($"{trimester} trimester##bellyProfile", chosen?.Name ?? "None"))
                {
                    if (ImGui.Selectable("None", chosen is null) && p.BellyProfiles.Remove(trimester)) scene.SaveProgress();
                    foreach (var profile in customizeProfiles)
                    {
                        var id = profile.Id.ToString();
                        if (!ImGui.Selectable($"{profile.Name}##{id}", chosen?.Id == id)) continue;
                        p.BellyProfiles[trimester] = new BellyProfile(id, profile.Name);
                        scene.SaveProgress();
                    }
                    ImGui.EndCombo();
                }
            }
            if (ImGui.SmallButton("Refresh the list")) customizeProfiles = bridges.Customize.Profiles();
            if (customizeProfiles.Count == 0)
            {
                ImGui.SameLine();
                Theme.MutedText("No profiles found in Customize+.");
            }
        }
        if (bridges.BellyProfiles.Problem is { } problem) ImGui.TextColored(Theme.Warning, problem);
        else if (bridges.BellyProfiles.AppliedName is { } name) ImGui.TextColored(Theme.Good, $"On now: {name}.");
        Theme.MutedWrapped("Pick one of your Customize+ profiles for each trimester. It's switched on when you reach it and off after, and the growing belly isn't drawn while one is on.");
    }

    private static readonly string[] MilkConsentNames = ["Nobody", "My scene partner and bonded partners", "Anyone standing close"];

    /// Lactation after a birth, and whether a milking is drawn.
    private void DrawLactationSettings(SceneEngine engine)
    {
        var p = engine.Save.Pregnancy;
        ImGuiHelpers.ScaledDummy(2f);
        ImGui.TextColored(Theme.Pink, "Lactation");
        var on = p.LactationEnabled;
        if (ImGui.Checkbox("Lactation after a birth", ref on)) engine.SetLactation(on);
        if (settings.ClimaxEffect != ClimaxEffect.Cummy)
        {
            ImGui.BeginDisabled(!on);
            var show = p.ShowMilk;
            if (ImGui.Checkbox("Show milk through Slappy & Grabby", ref show)) engine.SetShowMilk(show);
            var grope = p.GropeOnMilk;
            if (ImGui.Checkbox("Put hands on the chest when milking by hand", ref grope)) engine.SetGropeOnMilk(grope);
            if (ImGui.IsItemHovered()) ImGui.SetTooltip("Uses Slappy & Grabby's Grab Tits for a few seconds: your own chest when you milk yourself,\nyour partner's when you milk them. They have to be a Slappy pair with Touch on for you.");
            ImGui.EndDisabled();
        }
        var consent = (int)p.MilkedBy;
        ImGui.SetNextItemWidth(260 * Scale);
        if (ImGui.Combo("Who else can milk me", ref consent, MilkConsentNames, MilkConsentNames.Length)) engine.SetMilkedBy((MilkConsent)consent);
        var now = DateTime.UtcNow;
        if (engine.IsLactating(now))
            ImGui.TextColored(Theme.Good, $"Lactating now: milk at {Math.Floor(engine.MilkLevel(now)):0}%, ending in {ProfileTimers.Describe(p.LactatingUntilUtc - now)}{(p.Aching ? ", aching" : "")}.");
        Theme.MutedWrapped($"A birth starts {Lactation.Days} days of milk, up to {Lactation.MaxDays} when you're milked every day. A scene climax, the Milk button or /corr milk milks you.");
    }

    private static readonly string[] RubConsentNames = ["Nobody", "My scene partner, bonded partners and the father", "Anyone standing close"];

    /// Who may rub the belly, and what there is to do during a pregnancy.
    private void DrawCareSettings(SceneEngine engine)
    {
        var p = engine.Save.Pregnancy;
        ImGuiHelpers.ScaledDummy(2f);
        ImGui.TextColored(Theme.Pink, "During a pregnancy");
        var consent = (int)p.RubbedBy;
        ImGui.SetNextItemWidth(320 * Scale);
        if (ImGui.Combo("Who can rub my belly", ref consent, RubConsentNames, RubConsentNames.Length)) engine.SetRubbedBy((MilkConsent)consent);
        var rubHand = settings.ShowBellyRub;
        if (ImGui.Checkbox("Lay a hand on your belly when you rub it", ref rubHand))
        {
            settings.ShowBellyRub = rubHand;
            settings.Save();
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Your right hand goes to your belly and rubs it in small circles for a few seconds.\nCorruption draws it, like the growing belly, and for now only your own screen shows it.");
        var labour = p.LabourEnabled;
        if (ImGui.Checkbox("Labour before a birth", ref labour)) engine.SetLabour(labour);
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("On: when the baby is due it waits for you to start labour, and you push it out.\nOff: no labour at all. The baby is simply born when it's due, with nothing to start or press.\nTurning it off during labour brings the birth at once.");
        ImGui.BeginDisabled(!labour);
        var lie = settings.LieInLabour;
        if (ImGui.Checkbox("Lie back during labour", ref lie))
        {
            settings.LieInLabour = lie;
            settings.Save();
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("While you're in labour and standing still, your character lies on their back with the knees up and apart.\nCorruption draws it, like the growing belly, so players with Corruption see it and nobody else does.\nAn emote, a seat, a mount or walking keeps its own pose.");
        DrawNewbornSettings();
        var sounds = settings.LabourSounds;
        if (ImGui.Checkbox("Sounds during labour", ref sounds))
        {
            settings.LabourSounds = sounds;
            settings.Save();
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Panting as each contraction opens, a gasp with each push, and the birth. Only you hear them.\nThey play through Windows and not the game, so the game's volume sliders don't change them: use the one here.");
        if (sounds)
        {
            ImGui.SameLine();
            var volume = settings.LabourSoundVolume * 100f;
            ImGui.SetNextItemWidth(160 * Scale);
            if (ImGui.SliderFloat("##labourVolume", ref volume, 0f, 100f, "Volume %.0f%%")) settings.LabourSoundVolume = Math.Clamp(volume / 100f, 0f, 1f);
            if (ImGui.IsItemDeactivatedAfterEdit())
            {
                settings.Save();
                bridges.Sounds.Play(Game.LabourSounds.Sound.Push, settings.LabourSoundVolume);
            }
        }
        if (settings.ClimaxEffect != ClimaxEffect.Cummy)
        {
            var push = p.ShowPush;
            if (ImGui.Checkbox("Strain with each push through Slappy & Grabby", ref push)) engine.SetShowPush(push);
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip("Each push in labour runs Slappy & Grabby's squirt, which makes your body strain and shows to its other users.\nIt needs your pussy spot set up in Slappy & Grabby's Configure Holes, and Cum enabled there.");
        }
        ImGui.EndDisabled();
        // About other players, so it doesn't depend on your own labour being on.
        var othersLie = settings.ShowOthersLabour;
        if (ImGui.Checkbox("Show other players lying back in labour", ref othersLie))
        {
            settings.ShowOthersLabour = othersLie;
            settings.Save();
        }
        Theme.MutedWrapped($"Nurture: a meter to {Nurture.Max:0}, raised by cravings, scenes, rubs, kicks and a Check-up. The higher it is, the better the birth.");
        Theme.MutedWrapped($"Belly rubs: your own once a day (/corr rub). Others within {Labour.ReachYalms:0} yalms can too, if allowed above.");
        Theme.MutedWrapped("Trimesters: each gives its own small bonus.");
        Theme.MutedWrapped($"Labour: start it when the baby is due (/corr labour), then push through {Labour.Pushes} contractions (/corr push).");
    }

    /// The whole-pregnancy belly, which goes on once a pregnancy is confirmed whether or not tier visuals are on.
    private void DrawBellyPicker(PregnancyState p)
    {
        ImGuiHelpers.ScaledDummy(2f);
        ImGui.TextColored(Theme.Pink, "Pregnancy belly");
        var slot = new VisualSlot(p.Visuals, PregnancyVisualPlan.BellyKey, "Belly", Theme.Pink);
        p.Visuals.TryGetValue(slot.Key, out var choice);
        ImGui.SameLine();
        var profiles = p.BellyProfiles.Count == 0 ? "" : $"Customize+: {string.Join(", ", PregnancyVisualPlan.Keys.Where(p.BellyProfiles.ContainsKey).Select(k => p.BellyProfiles[k].Name))}";
        Theme.MutedWrapped(choice is null && profiles.Length > 0 ? profiles : profiles.Length > 0 ? $"{VisualSet.Describe(choice)}. {profiles}" : VisualSet.Describe(choice));
        Theme.MutedWrapped("One Glamourer design plus any number of Penumbra mods, from confirmation to the birth, or a Customize+ profile for each trimester.");

        ImGui.PushID("belly");
        if (Theme.Choice("bellyKind", BellyKindNames, ref bellyKind)) bellyFilter = "";
        switch (bellyKind)
        {
            case 0:
                if ((choice is not null || p.BellyProfiles.Count > 0) && ImGui.Button("Clear everything chosen for the belly"))
                {
                    p.BellyProfiles.Clear();
                    SetVisual(slot, null);
                }
                break;
            case 1:
                DrawDesignPicker(slot, ref bellyFilter);
                break;
            case 2:
                DrawModPicker(slot, ref bellyFilter);
                break;
            default:
                DrawBellyProfiles(p);
                break;
        }
        ImGui.PopID();
    }

    private void DrawPregnancySettings(SceneEngine engine)
    {
        var p = engine.Save.Pregnancy;
        Theme.CardBox("pregnancy", () =>
        {
            Theme.Heading(FontAwesomeIcon.Seedling, "Pregnancy");
            if (!p.Enabled)
            {
                Theme.MutedWrapped("Off. Turn it on for a 7-day cycle, conception in scenes and a 14-day pregnancy.");
                ImGui.Checkbox("I can carry", ref draftCarry);
                ImGui.SameLine();
                ImGui.Checkbox("I can breed", ref draftBreed);
                if (draftCarry)
                {
                    ImGui.SetNextItemWidth(160 * Scale);
                    ImGui.SliderInt("Today's cycle day", ref draftCycleDay, 1, CycleClock.Length);
                    ImGui.SameLine();
                    Theme.MutedWrapped(CycleClock.PhaseOf(draftCycleDay).Phase.ToString());
                }
                if (Theme.PrimaryButton(FontAwesomeIcon.Check, "Turn on")
                    && engine.EnablePregnancy(draftCarry, draftBreed, draftCycleDay, DateTime.UtcNow) is { } refusal)
                    Notifier.Info(refusal);
                return;
            }

            Theme.Pill(p.CanCarry && p.CanBreed ? "Can carry and breed" : p.CanCarry ? "Can carry" : "Can breed", Theme.Pink);
            ImGui.SameLine();
            ImGui.AlignTextToFramePadding();
            Theme.MutedWrapped($"{p.Births} {(p.Births == 1 ? "birth" : "births")} so far");
            if (p.CanCarry)
            {
                var factor = (float)p.ChanceFactor;
                ImGui.SetNextItemWidth(200 * Scale);
                if (ImGui.SliderFloat("Conception chance", ref factor, (float)PregnancyBook.MinChanceFactor, (float)PregnancyBook.MaxChanceFactor, "×%.2f",
                        ImGuiSliderFlags.Logarithmic))
                {
                    p.ChanceFactor = Math.Round(factor, 2);
                    scene.SaveProgress();
                }
                if (ImGui.IsItemDeactivatedAfterEdit()) scene.SaveProgress();
                Theme.MutedWrapped($"×1 is normal: up to {CycleClock.PhaseOf(5).ConceptionChance:P0} on ovulation day. Only a partner's creampie can make you pregnant.");
                var untagged = p.AllowUntaggedBreeders;
                if (ImGui.Checkbox("Partners without Corruption can get me pregnant", ref untagged))
                {
                    p.AllowUntaggedBreeders = untagged;
                    scene.SaveProgress();
                }
                Theme.MutedWrapped("On: a partner without Corruption can get you pregnant too.");
                var anal = p.AnalCanConceive;
                if (ImGui.Checkbox("Anal creampies can get me pregnant", ref anal))
                {
                    p.AnalCanConceive = anal;
                    scene.SaveProgress();
                }
                Theme.MutedWrapped("On: a creampie in your ass can make you pregnant too.");
                if (settings.ClimaxEffect == ClimaxEffect.Cummy)
                {
                    if (!cummy.HasV6)
                        ImGui.TextColored(Theme.Warning, cummy.IsAvailable
                            ? "Your Cummy is too old for creampies, so you can't conceive until it's updated."
                            : "Cummy isn't connected, so you can't conceive until it's installed and updated.");
                }
                // With both chosen, Cummy's creampies are enough on their own.
                else if (settings.ClimaxEffect == ClimaxEffect.Both && cummy.HasV6) { }
                else if (!slappy.IsAvailable) SlappyNotice.Draw(slappy, settings, "pregnancy");
                else if (!settings.TakePussyCreampies)
                    ImGui.TextColored(Theme.Warning, anal && settings.TakeAssCreampies
                        ? "You turned off pussy creampies in Settings > Integration, so only one in your ass can get you pregnant."
                        : "You turned off pussy creampies in Settings > Integration, so you can't conceive.");
                DrawBellyPicker(p);
                DrawBellyGrowth();
                DrawLactationSettings(engine);
                DrawCareSettings(engine);
            }
            // Breeding can change any time. Carrying is locked during a confirmed pregnancy, since turning it off would
            // end it; a secret pregnancy can't lock it, or the lock would give it away.
            {
                var pregnant = PregnancyBook.IsConfirmed(p);
                var carry = p.CanCarry;
                var breed = p.CanBreed;
                ImGui.BeginDisabled(pregnant);
                var carryChanged = ImGui.Checkbox("I can carry##now", ref carry);
                ImGui.EndDisabled();
                if (pregnant && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                    ImGui.SetTooltip("Locked while you're pregnant. Turning pregnancy off ends the pregnancy.");
                if (carryChanged | ImGui.Checkbox("I can breed##now", ref breed))
                {
                    if (engine.EnablePregnancy(carry, breed, carry && !p.CanCarry ? PregnancyBook.DefaultStartDay
                            : CycleClock.DayAt(p.CycleStartUtc, DateTime.UtcNow), DateTime.UtcNow) is { } refusal)
                        Notifier.Info(refusal);
                }
            }

            if (!confirmingPregnancyOff)
            {
                if (ImGui.Button("Turn pregnancy off")) confirmingPregnancyOff = true;
                return;
            }
            ImGui.TextColored(Theme.Warning, PregnancyBook.IsConfirmed(p)
                ? "This ends your pregnancy with no birth, and stops your cycle."
                : "This stops your cycle and cravings.");
            if (Theme.DangerButton(FontAwesomeIcon.Ban, "Yes, turn it off"))
            {
                engine.DisablePregnancy();
                confirmingPregnancyOff = false;
            }
            ImGui.SameLine();
            if (ImGui.Button("Cancel##pregnancyOff")) confirmingPregnancyOff = false;
        }, stripe: p.Enabled ? Theme.Pink : null);
    }
}
