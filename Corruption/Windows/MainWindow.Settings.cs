using System;
using System.Collections.Generic;
using System.Linq;
using Corruption.Core;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Keys;
using Dalamud.Interface;
using Dalamud.Interface.Components;

namespace Corruption.Windows;

/// The Settings page: a category list on the left, and that category's settings on the right.
public sealed partial class MainWindow
{
    private enum SettingsTab { General, Display, Integration, Pregnancy, Visuals, Extras, Leaderboard, Profile }

    private static readonly (SettingsTab Tab, FontAwesomeIcon Icon, string Label)[] SettingsTabs =
    [
        (SettingsTab.General, FontAwesomeIcon.Cog, "General"),
        (SettingsTab.Display, FontAwesomeIcon.Desktop, "Display"),
        (SettingsTab.Integration, FontAwesomeIcon.Plug, "Integration"),
        (SettingsTab.Pregnancy, FontAwesomeIcon.Seedling, "Pregnancy"),
        (SettingsTab.Visuals, FontAwesomeIcon.Magic, "Tier visuals"),
        (SettingsTab.Extras, FontAwesomeIcon.Bolt, "Toys & Moodles"),
        (SettingsTab.Leaderboard, FontAwesomeIcon.Crown, "Leaderboard"),
        (SettingsTab.Profile, FontAwesomeIcon.User, "Profile & backup"),
    ];

    private SettingsTab settingsTab;

    private void DrawSettings(SceneEngine engine)
    {
        // The tour points at cards on two of these tabs, so it brings the right one up.
        if (TourService.Wanted == TourAnchors.Card("safeword")) settingsTab = SettingsTab.General;
        else if (TourService.Wanted == TourAnchors.Card("climaxEffects")) settingsTab = SettingsTab.Integration;

        var listWidth = SettingsTabs.Max(t => Theme.NavButtonWidth(t.Icon, t.Label)) + 10f * Scale;
        ImGui.BeginChild("##settingsTabs", new System.Numerics.Vector2(listWidth, 0));
        foreach (var (tab, icon, label) in SettingsTabs)
            if (Theme.NavButton(icon, label, settingsTab == tab)) settingsTab = tab;
        ImGui.EndChild();

        ImGui.SameLine();
        ImGui.BeginChild("##settingsPage", new System.Numerics.Vector2(0, 0));
        switch (settingsTab)
        {
            case SettingsTab.General:
                DrawSettingsGeneral();
                DrawPingSettings(engine);
                break;
            case SettingsTab.Display: DrawSettingsDisplay(); break;
            case SettingsTab.Integration:
                DrawClimaxEffectSettings(engine);
                DrawCummySettings(engine);
                DrawOtherPlugins(engine);
                break;
            case SettingsTab.Pregnancy: DrawPregnancySettings(engine); break;
            case SettingsTab.Visuals: DrawTierVisuals(engine); break;
            case SettingsTab.Extras:
                DrawToys();
                DrawMoodles();
                break;
            case SettingsTab.Leaderboard: DrawBoardSettings(engine); break;
            default: DrawSettingsProfile(engine); break;
        }
        ImGui.EndChild();
    }

    private void DrawSettingsGeneral()
    {
        Theme.CardBox("safeword", () =>
        {
            Theme.Heading(FontAwesomeIcon.HandPaper, "Safeword");
            DrawSafewordKey();
            Theme.MutedWrapped("Stops scene XP and arousal at once. /corr resume to continue.");
        });

        DrawKeys();
        DrawFinish();
    }

    private void DrawSettingsDisplay()
    {
        Theme.CardBox("hud", () =>
        {
            Theme.Heading(FontAwesomeIcon.Desktop, "Windows");
            var show = settings.ShowHud;
            if (ImGui.Checkbox("Show HUD", ref show))
            {
                settings.ShowHud = show;
                settings.Save();
            }
            ImGui.SameLine();
            var locked = settings.HudLocked;
            if (ImGui.Checkbox("Lock", ref locked))
            {
                settings.HudLocked = locked;
                settings.Save();
            }
            ImGui.SameLine();
            var size = settings.HudSize;
            ImGui.SetNextItemWidth(100 * Scale);
            if (ImGui.Combo("Size", ref size, HudSizes, HudSizes.Length))
            {
                settings.HudSize = size;
                settings.Save();
            }
            var duringScenes = settings.HudDuringScenes;
            if (ImGui.Checkbox("Show the HUD during scenes, even when it's off", ref duringScenes))
            {
                settings.HudDuringScenes = duringScenes;
                settings.Save();
            }
            var contact = settings.ShowContact;
            if (ImGui.Checkbox("Show what you're doing with your partner on the scene card", ref contact))
            {
                settings.ShowContact = contact;
                settings.Save();
            }
            if (ImGui.IsItemHovered()) ImGui.SetTooltip("Which opening, how deep and how fast, read from both bodies' bones on your screen. Both need IVCS bodies. Nothing is sent to anyone.");
            var infoBar = settings.ShowInfoBar;
            if (ImGui.Checkbox("Show arousal and scene state in the server info bar", ref infoBar))
            {
                settings.ShowInfoBar = infoBar;
                settings.Save();
            }
            if (ImGui.IsItemHovered()) ImGui.SetTooltip("No partner or animation names. Click it for this window, right-click for the HUD.");
            var always = settings.ShowInCutscenesAndGpose;
            if (ImGui.Checkbox("Show windows in cutscenes and GPose", ref always))
            {
                settings.ShowInCutscenesAndGpose = always;
                settings.Save();
                Plugin.ApplyUiHide(settings);
            }
        });

        Theme.CardBox("rewards", () =>
        {
            Theme.Heading(FontAwesomeIcon.Trophy, "Alerts");
            var show = settings.ShowRewardPopup;
            if (ImGui.Checkbox("Show a popup", ref show))
            {
                settings.ShowRewardPopup = show;
                settings.Save();
            }
            ImGui.SameLine();
            var sound = settings.PlayRewardSound;
            if (ImGui.Checkbox("Play a sound", ref sound))
            {
                settings.PlayRewardSound = sound;
                settings.Save();
            }
            var scenes = settings.ShowScenePopup;
            if (ImGui.Checkbox("Sum up each scene of a minute or more", ref scenes))
            {
                settings.ShowScenePopup = scenes;
                settings.Save();
            }
            Theme.MutedText("Popups for goals, achievements, new tiers and titles, and the scene summary.");
            ImGui.SetNextItemWidth(180 * Scale);
            var effect = settings.RewardSound;
            if (ImGui.SliderInt("Sound", ref effect, 1, 16, "<se.%d>"))
            {
                settings.RewardSound = effect;
                settings.Save();
            }
            if (ImGui.IsItemDeactivatedAfterEdit()) RewardPopup.PlaySound(settings);
            ImGui.SameLine();
            if (ImGuiComponents.IconButtonWithText(FontAwesomeIcon.Play, "Test"))
            {
                if (settings.ShowRewardPopup) popup.Show(new GoalReward(RewardKind.Achievement, "Worked Up", "", 500));
                else RewardPopup.PlaySound(settings);
            }
            if (settings.ShowRewardPopup)
            {
                ImGui.SameLine();
                if (ImGui.Button("Tier")) popup.Show(new GoalReward(RewardKind.Tier, nameof(Tier.Tainted), "", 0, "Level 40"));
                ImGui.SameLine();
                if (ImGui.Button("Title")) popup.Show(new GoalReward(RewardKind.Title, "Insatiable", "", 0, "Refractory period ×0.75"));
                ImGui.SameLine();
                if (ImGui.Button("Scene"))
                    popup.Show(SceneSummaries.Reward(new SceneSummary
                    {
                        VerifiedSeconds = 860, Xp = 412, Sins = 18, OwnClimaxes = 1, PartnerClimaxes = 1, PeakWatchers = 3, Partners = ["Someone@World"],
                    }));
            }
            Theme.MutedText("The sound follows the game's system sound volume.");
        });

    }

    private void DrawSettingsProfile(SceneEngine engine)
    {
        Theme.CardBox("welcomeAgain", () =>
        {
            Theme.Heading(FontAwesomeIcon.Star, "Welcome");
            if (ImGuiComponents.IconButtonWithText(FontAwesomeIcon.Redo, "Go through the welcome again")) OpenWelcome?.Invoke();
            Theme.MutedText("Anatomy, pregnancy, layering and display, a step at a time. Your locked profile stays.");
        });

        DrawBackup(engine);

        Theme.CardBox("progress", () =>
        {
            Theme.Heading(FontAwesomeIcon.ExclamationTriangle, "Profile");
            if (!confirmingReset)
            {
                if (ImGuiComponents.IconButtonWithText(FontAwesomeIcon.Undo, "Reset this character's profile")) confirmingReset = true;
            }
            else
            {
                ImGui.TextColored(Theme.Warning, "Back to level 1 with no XP, streak, stars or bond, and you choose your setup again.");
                Theme.MutedText("Other characters aren't affected.");
                if (Theme.DangerButton(FontAwesomeIcon.Undo, "Yes, reset"))
                {
                    engine.ResetProgress(DateTime.UtcNow);
                    confirmingReset = false;
                    OpenWelcome?.Invoke();
                }
                ImGui.SameLine();
                if (ImGui.Button("Cancel")) confirmingReset = false;
            }
        });
    }

    private static readonly (QuickAction Action, string Label)[] KeyRows =
    [
        (QuickAction.Climax, "Climax"),
        (QuickAction.Close, "Close"),
        (QuickAction.Hud, "HUD"),
        (QuickAction.MainWindow, "This window"),
        (QuickAction.ClearScreen, "Clear screen"),
    ];

    /// Why the last key wasn't set, or which ones the safeword took.
    private string? keyNotice;

    private void DrawSafewordKey()
    {
        if (DrawCombo("safeword", settings.SafewordCombo(), false) is not { } combo) return;
        settings.SafewordKey = (VirtualKey)combo.Key;
        settings.SafewordCtrl = combo.Ctrl;
        settings.SafewordShift = combo.Shift;
        settings.SafewordAlt = combo.Alt;
        var taken = QuickKeys.MakeRoom(settings.Keys, combo);
        keyNotice = taken.Count == 0 ? null : $"The safeword uses it now, so it's off: {string.Join(", ", taken.Select(t => KeyRows.First(r => r.Action == t).Label))}.";
        settings.Save();
    }

    private void DrawKeys()
    {
        Theme.CardBox("keys", () =>
        {
            Theme.Heading(FontAwesomeIcon.Keyboard, "Keys");
            Theme.MutedWrapped("Once per press, never while you type. Pick keys the game doesn't use.");
            foreach (var (action, label) in KeyRows)
            {
                ImGui.AlignTextToFramePadding();
                ImGui.TextUnformatted(label);
                ImGui.SameLine(110 * Scale);
                var current = settings.Keys.GetValueOrDefault(action) ?? new KeyCombo();
                if (DrawCombo(label, current, true) is not { } combo) continue;
                keyNotice = QuickKeys.Set(settings.Keys, settings.SafewordCombo(), action, combo);
                if (keyNotice is null) settings.Save();
            }
            if (keyNotice is not null) ImGui.TextColored(Theme.Warning, keyNotice);
            Theme.MutedWrapped("Clear screen hides Corruption on your screen only, until you press it again.");
        });
    }

    private void DrawFinish()
    {
        Theme.CardBox("finish", () =>
        {
            Theme.Heading(FontAwesomeIcon.Heart, "Finishing together");
            var allow = settings.AllowFinishAsks;
            if (ImGui.Checkbox("Let partners ask to finish together", ref allow))
            {
                settings.AllowFinishAsks = allow;
                settings.Save();
            }
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted("Ask for a countdown of");
            ImGui.SameLine();
            FinishControls.Seconds(settings);
            Theme.MutedWrapped("Nothing starts until you both agree, and either of you can call it off.");
        });
    }

    /// Modifiers and a key. The new combination when it changed, otherwise null.
    private KeyCombo? DrawCombo(string id, KeyCombo combo, bool optional)
    {
        ImGui.PushID(id);
        var (ctrl, shift, alt, key) = (combo.Ctrl, combo.Shift, combo.Alt, combo.Key);
        var changed = ImGui.Checkbox("Ctrl", ref ctrl);
        ImGui.SameLine();
        changed |= ImGui.Checkbox("Shift", ref shift);
        ImGui.SameLine();
        changed |= ImGui.Checkbox("Alt", ref alt);
        ImGui.SameLine();
        ImGui.SetNextItemWidth(130 * Scale);
        if (ImGui.BeginCombo(optional ? "##key" : "Key", combo.IsSet ? ((VirtualKey)combo.Key).ToString() : "None"))
        {
            if (optional && ImGui.Selectable("None", !combo.IsSet)) (key, changed) = (0, true);
            foreach (var valid in Plugin.KeyState.GetValidVirtualKeys())
            {
                if (valid is VirtualKey.NO_KEY or VirtualKey.CONTROL or VirtualKey.SHIFT or VirtualKey.MENU) continue;
                if (ImGui.Selectable(valid.ToString(), (int)valid == combo.Key)) (key, changed) = ((int)valid, true);
            }
            ImGui.EndCombo();
        }
        ImGui.PopID();
        return changed ? new KeyCombo { Key = key, Ctrl = ctrl, Shift = shift, Alt = alt } : null;
    }
}
