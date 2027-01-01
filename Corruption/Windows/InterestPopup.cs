using System;
using System.Numerics;
using Corruption.Core;
using Corruption.Scene;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Components;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Windowing;

namespace Corruption.Windows;

/// A ping from a nearby player: who, what they'd like and their labels, with the answers. One at a time near the top
/// of the screen, below where rewards show. Left alone it closes by itself, which sends nothing.
public sealed class InterestPopup : Window
{
    private const ImGuiWindowFlags PopupFlags = ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.AlwaysAutoResize
        | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav;

    private readonly Settings settings;
    private readonly SceneService scene;
    private IncomingPing? sounded;

    public InterestPopup(Settings settings, SceneService scene) : base("Corruption ping###CorruptionPing", PopupFlags)
    {
        this.settings = settings;
        this.scene = scene;
        RespectCloseHotkey = false;
        IsOpen = true;
    }

    public override bool DrawConditions()
    {
        var showing = scene.Engine?.Inbox.Showing;
        // Each ping sounds once, when it first shows.
        if (showing is not null && !ReferenceEquals(showing, sounded) && settings.PlayRewardSound) RewardPopup.PlaySound(settings);
        sounded = showing;
        return showing is not null;
    }

    public override void PreDraw()
    {
        var viewport = ImGui.GetMainViewport();
        ImGui.SetNextWindowPos(viewport.Pos + new Vector2(viewport.Size.X / 2f, viewport.Size.Y * 0.26f), ImGuiCond.Appearing, new Vector2(0.5f, 0f));
    }

    public override void Draw()
    {
        using var content = Theme.Content();
        if (scene.Engine is not { Inbox.Showing: { } ping } engine) return;
        var now = DateTime.UtcNow;
        var scale = ImGuiHelpers.GlobalScale;

        ImGui.Dummy(new Vector2(300 * scale, 0));
        ImGui.SetWindowFontScale(1.5f);
        Theme.Icon(ping.IsYes ? FontAwesomeIcon.Heart : FontAwesomeIcon.Bell, Theme.Pink);
        ImGui.SetWindowFontScale(1f);
        ImGui.SameLine();
        ImGui.BeginGroup();
        ImGui.TextColored(Theme.Pink, ping.IsYes ? "They're interested too" : "Someone's interested");
        ImGui.SetWindowFontScale(1.2f);
        ImGui.TextUnformatted(ping.Text);
        ImGui.SetWindowFontScale(1f);
        if (ping.Labels.Length > 0) ImGui.TextColored(new Vector4(PlateComposer.InterestColor, 1f), ping.Labels);
        Theme.MutedText($"{ping.From.Name}@{ping.From.World}");
        ImGui.EndGroup();

        Theme.GradientBar((float)engine.Inbox.Left(now), Theme.VioletDeep, Theme.Pink, "");
        if (ping.IsYes)
        {
            if (ImGui.Button("Close")) engine.DismissPing(now);
        }
        else
        {
            if (ImGuiComponents.IconButtonWithText(FontAwesomeIcon.Heart, "Interested too")) engine.AnswerPing(now);
            if (ImGui.IsItemHovered()) ImGui.SetTooltip("They'll see that you're interested too.");
            ImGui.SameLine();
            if (ImGui.Button("Dismiss")) engine.DismissPing(now);
            if (ImGui.IsItemHovered()) ImGui.SetTooltip("Closes this. They aren't told.");
            ImGui.SameLine();
            if (ImGuiComponents.IconButtonWithText(FontAwesomeIcon.VolumeMute, "Mute")) engine.MutePing(now);
            if (ImGui.IsItemHovered()) ImGui.SetTooltip("Never show their pings again. Undo in Settings.");
        }
        if (engine.Inbox.Waiting > 0) Theme.MutedText(engine.Inbox.Waiting == 1 ? "1 more waiting" : $"{engine.Inbox.Waiting} more waiting");
    }
}
