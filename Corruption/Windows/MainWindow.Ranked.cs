using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Corruption.Core;
using Corruption.Leaderboard;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Components;
using Dalamud.Interface.Utility.Raii;

namespace Corruption.Windows;

/// The Ranked season tab of the Leaderboard page: a monthly ladder where everyone starts at nothing.
public sealed partial class MainWindow
{
    private static Vector4 RankColor(int tier) => new(BoardRanks.Color(tier), 1f);

    private void DrawRanked(BoardService board, BoardSync sync)
    {
        var ranked = board.Ranked;
#if DEBUG
        if (boardSample > 0) ranked = RankedSample(boardSample == 1 ? 7 : 340);
#endif
        Theme.CardBox("rankedYou", () =>
        {
            Theme.Heading(FontAwesomeIcon.Medal, ranked is null ? "Ranked season" : $"{BoardRanks.MonthOf(ranked.Season):MMMM} season");
            if (ranked is null)
            {
                Theme.MutedText(board.RankedLoading ? "Loading..." : board.RankedError ?? "Nothing loaded yet.");
                return;
            }

            var left = DateTimeOffset.FromUnixTimeSeconds(ranked.EndsAt).UtcDateTime - DateTime.UtcNow;
            Theme.MutedText(left > TimeSpan.Zero
                ? $"Ends in {(left.TotalDays >= 1 ? $"{(int)left.TotalDays}d {left.Hours}h" : Left(left))}. Everyone starts again at Initiate."
                : "This season has ended. The next one starts with your next scene.");
            if (!boardOnOwn)
            {
                Theme.MutedWrapped("This is another difficulty's season. Your own tier and place are on the one for your difficulty.");
                return;
            }

            var you = ranked.You;
            var tier = you?.Tier ?? 0;
            var xp = you?.Xp ?? 0;
            // The pill is as tall as a button, so the text beside it sits on a button's baseline.
            ImGui.AlignTextToFramePadding();
            Theme.Pill(BoardRanks.Name(tier), RankColor(tier));
            ImGui.SameLine();
            ImGui.TextUnformatted(you?.Rank is { } place ? $"Rank {place:N0} of {ranked.Total:N0}" : "Not ranked yet");
            ImGui.SameLine();
            Theme.MutedText($"{xp:N0} season XP");

            // Up to the last threshold the bar fills toward the next tier. Past it, the top tier is a matter of place.
            var next = ranked.Tiers.FirstOrDefault(t => t > xp);
            if (next > 0)
            {
                var from = ranked.Tiers.LastOrDefault(t => t <= xp);
                var nextTier = ranked.Tiers.Count(t => t <= xp) + 1;
                Theme.GradientBar((float)(xp - from) / (next - from), RankColor(tier), RankColor(nextTier),
                    $"{next - xp:N0} XP to {BoardRanks.Name(nextTier)}");
            }
            else
            {
                Theme.MutedWrapped(tier == BoardRanks.Sovereign
                    ? $"You're one of the top {ranked.Top}. Hold your place until the season ends to keep Sovereign."
                    : $"The top {ranked.Top} Archons are Sovereigns when the season ends.");
            }

            if (ranked.Last is { } last)
            {
                ImGui.TextColored(RankColor(last.Tier), last.Rank is { } finished
                    ? $"Last season you finished as {BoardRanks.Name(last.Tier)}, rank {finished:N0}."
                    : $"Last season you finished as {BoardRanks.Name(last.Tier)}.");
            }
            Theme.MutedWrapped("Season XP is what you earn after joining, counted without the prestige and level bonuses, so a new player climbs as fast as a veteran. "
                + "It's sent every few minutes while you play. "
                + "Each tier you reach unlocks its title for good.");
        }, stripe: RankColor(boardOnOwn ? ranked?.You?.Tier ?? 0 : 0));

        Theme.CardBox("rankedList", () =>
        {
            Theme.Heading(FontAwesomeIcon.Crown, "This season");
            var wait = board.RankedWait;
            using (ImRaii.Disabled(board.RankedLoading || wait > TimeSpan.Zero))
            {
                if (ImGuiComponents.IconButtonWithText(FontAwesomeIcon.Sync, "Refresh##ranked")) board.RequestRanked();
            }
            if (wait > TimeSpan.Zero && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                ImGui.SetTooltip($"Again in {Math.Ceiling(wait.TotalSeconds):0} seconds.");
#if DEBUG
            ImGui.SameLine();
            if (ImGui.Button($"Sample: {BoardSampleNames[boardSample]}##rankedSample")) boardSample = (boardSample + 1) % BoardSampleNames.Length;
            if (ImGui.IsItemHovered()) ImGui.SetTooltip("Debug builds only. Made-up players, drawn here and never sent anywhere.");
#endif
            ImGui.SameLine();
            if (board.RankedLoading) Theme.MutedText("Loading...");
            else if (ranked is not null) Theme.MutedText(ranked.Total == 1 ? "1 player ranked" : $"{ranked.Total:N0} players ranked");
            if (board.RankedError is { } error) ImGui.TextColored(Theme.Warning, error);
            if (ranked is null) return;

            DrawRankedTiers(ranked);
            if (ranked.Entries.Count == 0)
            {
                Theme.MutedText("Nobody has earned anything this season yet. Be the first.");
                return;
            }
            DrawRankedTable(ranked, sync.State.Joined && boardOnOwn ? ranked.You : null);
        });
    }

    /// What each tier takes, as a row of pills.
    private static void DrawRankedTiers(RankedList ranked)
    {
        for (var tier = 0; tier <= BoardRanks.Sovereign; tier++)
        {
            var needs = tier == 0 ? "start" : tier <= ranked.Tiers.Count ? $"{ranked.Tiers[tier - 1]:N0}" : $"top {ranked.Top}";
            var text = $"{BoardRanks.Name(tier)} {needs}";
            if (tier > 0) Theme.SameLineOrWrap(Theme.PillWidth(text));
            Theme.Pill(text, RankColor(tier));
        }
    }

    private static void DrawRankedTable(RankedList ranked, RankedRow? you)
    {
        using var padding = ImRaii.PushStyle(ImGuiStyleVar.CellPadding, new Vector2(8 * Scale, 5 * Scale));
        if (!ImGui.BeginTable("##ranked", 4, ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.SizingFixedFit | ImGuiTableFlags.PadOuterX)) return;
        ImGui.TableSetupColumn("#", ImGuiTableColumnFlags.WidthFixed, 74 * Scale);
        ImGui.TableSetupColumn("Player", ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn("Tier", ImGuiTableColumnFlags.WidthFixed, 96 * Scale);
        ImGui.TableSetupColumn("Season XP", ImGuiTableColumnFlags.WidthFixed, 90 * Scale);

        ImGui.TableNextRow();
        foreach (var title in (string[])["RANK", "PLAYER", "TIER", "SEASON XP"])
        {
            ImGui.TableNextColumn();
            ImGui.TextColored(Theme.Faint, title);
        }

        foreach (var row in ranked.Entries) DrawRankedRow(row, you?.Rank is { } mine && row.Rank == mine && row.Name == you.Name);
        // Outside the top, or not ranked yet, the player's own row closes the list.
        if (you is not null && (you.Rank is null || you.Rank > ranked.Entries.Count))
        {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            Theme.MutedText("...");
            DrawRankedRow(you, mine: true);
        }
        ImGui.EndTable();
    }

    private static void DrawRankedRow(RankedRow row, bool mine)
    {
        DrawBoardRowStart(row.Rank, row.Name, row.World, row.Alias, mine);
        ImGui.TableNextColumn();
        ImGui.TextColored(RankColor(row.Tier), BoardRanks.Name(row.Tier));
        ImGui.TableNextColumn();
        ImGui.TextColored(Theme.Text, row.Xp.ToString("N0"));
    }

#if DEBUG
    /// A made-up season to look at, with the player's own row at <paramref name="yourRank"/>. Never sent anywhere.
    private static RankedList RankedSample(int yourRank)
    {
        long[] tiers = [10000, 40000, 120000, 300000];
        const int top = 10;
        var levels = BoardSample(yourRank);
        int Tier(long xp, int rank)
        {
            var tier = tiers.Count(t => xp >= t);
            return tier == tiers.Length && rank <= top ? tier + 1 : tier;
        }

        var rows = new List<RankedRow>();
        foreach (var row in levels.Entries)
        {
            // Falls from well past the last threshold at the top to a few thousand at the hundredth.
            var xp = (long)(520000 * Math.Pow(0.955, row.Rank - 1)) + 900;
            rows.Add(new RankedRow(row.Rank, row.Name, row.World, xp, Tier(xp, row.Rank), row.Alias));
        }
        var now = DateTime.UtcNow;
        var season = now.Year * 12 + now.Month - 1;
        var ends = new DateTimeOffset(BoardRanks.MonthOf(season + 1)).ToUnixTimeSeconds();
        var you = yourRank <= rows.Count ? rows[yourRank - 1] : new RankedRow(yourRank, "Your Character", "Yourworld", 1450, 0);
        return new RankedList(season, ends, tiers, top, rows, 1284, you, new RankedLast(3, 58));
    }
#endif
}
