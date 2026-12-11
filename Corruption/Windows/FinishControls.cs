using System;
using System.Numerics;
using Corruption.Core;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Components;

namespace Corruption.Windows;

/// Close, and finishing together, on the scene card and the HUD.
public static class FinishControls
{
    /// Draws nothing without a partner in a verified scene. <paramref name="width"/> is the countdown bar's.
    public static void Draw(SceneEngine engine, Settings settings, float width, bool compact)
    {
        var now = DateTime.UtcNow;
        var plan = engine.Finish;
        var status = engine.Status;
        if (status.Partner is not { } partner || status.Solo) return;
        if (plan.Phase == FinishPhase.Idle && status.State != SceneState.Earning) return;

        if (plan.PartnerIsClose)
        {
            Theme.Icon(FontAwesomeIcon.Heartbeat, Theme.Pink);
            ImGui.SameLine();
            ImGui.TextColored(Theme.Pink, $"{partner.Name} is close");
        }

        switch (plan.Phase)
        {
            case FinishPhase.Asking:
                Theme.MutedText($"Asked to finish together in {plan.Seconds}s");
                if (ImGuiComponents.IconButtonWithText(FontAwesomeIcon.Undo, "Take it back")) engine.CallOffFinish(now);
                break;

            case FinishPhase.Asked:
                ImGui.TextColored(Theme.PinkSoft, $"{partner.Name} wants to finish together in {plan.Seconds} seconds");
                Readiness(engine, now);
                if (Theme.PrimaryButton(FontAwesomeIcon.Check, "Yes")) Tell(engine.AcceptFinish(now));
                ImGui.SameLine();
                if (ImGuiComponents.IconButtonWithText(FontAwesomeIcon.Times, "Not yet")) engine.RefuseFinish(now);
                break;

            case FinishPhase.Counting:
                var left = plan.SecondsLeft(now);
                Theme.GradientBar((float)(left / plan.Seconds), Theme.PinkDeep, Theme.Pink, $"Together in {Math.Ceiling(left):0}", width: width);
                if (Theme.DangerButton(FontAwesomeIcon.Times, "Call it off")) engine.CallOffFinish(now);
                Close(engine, now);
                break;

            default:
                var refusal = engine.ClimaxRefusal(now);
                if (ImGuiComponents.IconButtonWithText(FontAwesomeIcon.Heart, $"Finish together ({settings.FinishSeconds}s)"))
                    Tell(engine.AskToFinish(now, settings.FinishSeconds));
                if (ImGui.IsItemHovered())
                    ImGui.SetTooltip($"Asks {partner.Name} for a countdown you both climax at the end of. Nothing starts until they accept.\n{ReadinessText(refusal)}");
                if (!compact)
                {
                    ImGui.SameLine();
                    Seconds(settings);
                }
                Close(engine, now, newLine: compact);
                if (!compact) Theme.MutedText(ReadinessText(refusal));
                break;
        }
    }

    /// The countdown's length, for the scene card and Settings.
    public static void Seconds(Settings settings)
    {
        ImGui.SetNextItemWidth(ImGui.CalcTextSize("30 seconds").X + ImGui.GetFrameHeight() * 2);
        if (!ImGui.BeginCombo("##finishSeconds", $"{settings.FinishSeconds} seconds")) return;
        foreach (var seconds in FinishPlan.Lengths)
        {
            if (!ImGui.Selectable($"{seconds} seconds", seconds == settings.FinishSeconds)) continue;
            settings.FinishSeconds = seconds;
            settings.Save();
        }
        ImGui.EndCombo();
    }

    private static void Close(SceneEngine engine, DateTime now, bool newLine = false)
    {
        if (!newLine) ImGui.SameLine();
        var on = engine.Finish.IsClose(now);
        var pressed = on ? Theme.PrimaryButton(FontAwesomeIcon.Heartbeat, "Close") : ImGuiComponents.IconButtonWithText(FontAwesomeIcon.Heartbeat, "Close");
        if (pressed) Tell(engine.ToggleClose(now));
        if (ImGui.IsItemHovered()) ImGui.SetTooltip(on ? "Your partner can see you're close. Press to take it back." : "Tells your partner you're close, for a minute.");
    }

    private static void Readiness(SceneEngine engine, DateTime now)
    {
        var refusal = engine.ClimaxRefusal(now);
        ImGui.TextColored(refusal is null ? Theme.Good : Theme.Warning, ReadinessText(refusal));
    }

    private static string ReadinessText(string? refusal) => refusal is null ? "You could climax now." : $"You couldn't climax yet. {refusal}";

    private static void Tell(string? refusal)
    {
        if (refusal is not null) Notifier.Info(refusal);
    }
}
