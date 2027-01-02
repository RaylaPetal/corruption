using System;
using System.Linq;
using Corruption.Core;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Components;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

namespace Corruption.Windows;

/// Roles, status tags and pings: the Profile card, the Nearby row and the Settings card.
public sealed partial class MainWindow
{
    private static readonly string[] RoleNames = ["Not set", "Top", "Bottom", "Switch"];
    private static readonly string[] PingConsentNames = ["Nobody", "Bonded partners", "Anyone with Corruption nearby"];

    private string? statusTagNotice;

    /// What this character shows others about what they're looking for. Free to change, and nothing is earned from it.
    private void DrawInterestCard(SceneEngine engine)
    {
        var save = engine.Save;
        if (save.Setup is null) return;
        Theme.CardBox("interest", () =>
        {
            Theme.Heading(FontAwesomeIcon.Tags, "What you show others");
            var line = engine.OwnPlate.Interest;
            if (line.Length > 0) ImGui.TextColored(new System.Numerics.Vector4(PlateComposer.InterestColor, 1f), line);

            else Theme.MutedText("Nothing shown yet.");

            ImGui.AlignTextToFramePadding();
            Theme.MutedText("Body");
            ImGui.SameLine(110 * Scale);
            var shown = InterestBook.BodiesOf(save);
            foreach (var label in InterestCatalog.BodyLabels)
            {
                if (label == BodyLabel.NotSet) continue;
                var on = shown.Contains(label);
                if (ImGui.Checkbox($"{InterestCatalog.BodyName(label)}##interestBody{(int)label}", ref on)) engine.SetBodyLabel(label, on);
                if (label == BodyLabel.FemalePlus && ImGui.IsItemHovered()) ImGui.SetTooltip("F+ is a female body with a penis.");
                ImGui.SameLine();
            }
            ImGui.NewLine();

            ImGui.AlignTextToFramePadding();
            Theme.MutedText("Role");
            ImGui.SameLine(110 * Scale);
            var role = (int)save.Role;
            if (Theme.Choice("interestRole", RoleNames, ref role)) engine.SetRole((Role)role);

            ImGui.AlignTextToFramePadding();
            Theme.MutedText("Status tags");
            ImGui.SameLine(110 * Scale);
            ImGui.BeginGroup();
            var first = true;
            foreach (var tag in InterestCatalog.StatusTags)
            {
                var on = save.StatusTags.Contains(tag.Id);
                // The buttons wrap onto another line when the card is narrow.
                var width = ImGui.CalcTextSize(tag.Name).X + ImGui.GetStyle().FramePadding.X * 2;
                if (!first && ImGui.GetItemRectMax().X + 4f * Scale + width < ImGui.GetWindowPos().X + ImGui.GetWindowContentRegionMax().X)
                    ImGui.SameLine(0, 4f * Scale);
                first = false;
                using (ImRaii.PushColor(ImGuiCol.Button, on ? Theme.PinkDeep : Theme.Field).Push(ImGuiCol.ButtonHovered, on ? Theme.Pink : Theme.FieldHover))
                {
                    if (ImGui.Button($"{tag.Name}##status{tag.Id}")) statusTagNotice = engine.SetStatusTag(tag.Id, !on);
                }
                if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled)) ImGui.SetTooltip(tag.Hint);
            }
            ImGui.EndGroup();
            if (statusTagNotice is { } notice) ImGui.TextColored(Theme.Warning, notice);
            Theme.MutedWrapped($"Up to {InterestCatalog.MaxStatusTags} status tags. Synced players with Corruption see these; they don't affect what you earn.");
        });
    }

    /// A nearby player's labels, and the ping button for one who can be pinged.
    private void DrawNearbyInterest(SceneEngine engine, PeerRecord player)
    {
        var body = engine.BodyLabelOf(player);
        var interest = engine.InterestOf(player);
        var drew = false;
        void Next()
        {
            if (drew) ImGui.SameLine();
            drew = true;
        }
        if (body.Length > 0)
        {
            Next();
            Theme.Pill(body, Theme.Muted);
        }
        if (interest is { } tag)
        {
            if (tag.Role != Role.NotSet)
            {
                Next();
                Theme.Pill(InterestCatalog.RoleName(tag.Role), Theme.Violet);
            }
            foreach (var status in tag.KnownStatusTags)
            {
                Next();
                Theme.Pill(status.Name, Theme.PinkSoft);
                if (ImGui.IsItemHovered()) ImGui.SetTooltip(status.Hint);
            }
        }
        if (interest is null) return;

        Next();
        var popup = $"ping##{player.Key}";
        using (ImRaii.Disabled(!engine.CanPing(player)))
        {
            if (ImGuiComponents.IconButtonWithText(FontAwesomeIcon.Bell, $"Show interest##{player.Key}")) ImGui.OpenPopup(popup);
        }
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip("Pops up on their screen. You only hear back if they're interested too.");
        if (!ImGui.BeginPopup(popup)) return;
        foreach (var intent in InterestCatalog.Intents)
        {
            if (!ImGui.Selectable(intent.Name)) continue;
            if (engine.Ping(DateTime.UtcNow, player, intent.Id) is { } refusal) Notifier.Info(refusal);
        }
        ImGui.EndPopup();
    }

    /// Who may ping this character, the right-click entry, and the players whose pings are muted.
    private void DrawPingSettings(SceneEngine engine)
    {
        var save = engine.Save;
        Theme.CardBox("pings", () =>
        {
            Theme.Heading(FontAwesomeIcon.Bell, "Pings");
            var consent = (int)save.PingsFrom;
            ImGui.SetNextItemWidth(280 * Scale);
            if (ImGui.Combo("Who can ping me", ref consent, PingConsentNames, PingConsentNames.Length)) engine.SetPingsFrom((PingConsent)consent);
            Theme.MutedWrapped("A popup saying a nearby synced player is interested. They aren't told if it isn't shown.");

            var menu = settings.PingContextMenu;
            if (ImGui.Checkbox("\"Show interest\" in the right-click menu", ref menu))
            {
                settings.PingContextMenu = menu;
                settings.Save();
            }

            if (save.MutedPings.Count == 0) return;
            ImGuiHelpers.ScaledDummy(2f);
            ImGui.TextColored(Theme.Pink, "Muted");
            foreach (var key in save.MutedPings.OrderBy(k => k, StringComparer.OrdinalIgnoreCase).ToList())
            {
                if (ImGuiComponents.IconButton($"unmute{key}", FontAwesomeIcon.Times)) engine.Unmute(key);
                if (ImGui.IsItemHovered()) ImGui.SetTooltip("Show their pings again");
                ImGui.SameLine();
                ImGui.AlignTextToFramePadding();
                ImGui.TextUnformatted(key);
            }
        });
    }

#if DEBUG
    private int simulatedPing;
    private int simulatedRole;

    /// What the simulated player shows and pings, as their interest and ping tags would.
    private void DrawSimulatedInterest(SceneEngine engine)
    {
        if (engine.SelfKey is not { } key) return;
        var pingable = scene.DebugInterest is not null;
        if (ImGui.Checkbox("Has interest tag##simulated", ref pingable)) scene.DebugInterest = pingable ? InterestTag.Empty : null;
        if (scene.DebugInterest is { } interest)
        {
            ImGui.SameLine();
            ImGui.SetNextItemWidth(100 * Scale);
            if (ImGui.Combo("Role##simulated", ref simulatedRole, RoleNames, RoleNames.Length))
                scene.DebugInterest = interest with { Role = (Role)simulatedRole };
            ImGui.SameLine();
            if (ImGui.Button("F+, DTF + Free Use##simulated")) scene.DebugInterest = interest with { Body = BodyLabel.FemalePlus, StatusTags = ["dtf", "free"] };
        }
        var mine = BondHashes.Of(key);
        if (ImGui.Button("Ping me: top")) scene.DebugPing = new PingTag(mine, ++simulatedPing, "top");
        ImGui.SameLine();
        if (ImGui.Button("Ping me: unknown intent")) scene.DebugPing = new PingTag(mine, ++simulatedPing, "somethingnew");
        ImGui.SameLine();
        if (ImGui.Button("Answer yes")) scene.DebugPing = new PingTag(mine, ++simulatedPing, InterestCatalog.Yes);
        ImGui.SameLine();
        if (ImGui.Button("No ping")) scene.DebugPing = null;
    }
#endif
}
