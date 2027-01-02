using System;
using System.Linq;
using System.Collections.Generic;
using System.Numerics;
using Corruption.Core;
using Corruption.Leaderboard;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Components;
using Dalamud.Interface.Utility.Raii;

namespace Corruption.Windows;

/// The Leaderboard page: joining and leaving, and the list.
public sealed partial class MainWindow
{
    private static readonly string[] BoardIdentityNames = ["My character name and world", "An alias"];

    private const string BoardConsent = "Joining shows your name or alias, your prestige and your level to every player who opens this page. "
        + "They're stored on an online service run by the plugin's author. "
        + "Leaving removes your name at once; a nameless record of your standing is kept for 30 days. "
        + "To report an entry, use the help button at the top of this window.";

    /// Set by the plugin once both exist.
    public BoardService? Leaderboard { get; set; }

    private bool boardConsent;
    private int boardIdentity;
    private string boardAlias = "";
    private string? boardFormNotice;
    private bool boardConfirmLeave;
    private BoardSync? boardFormFor;
    private int boardDrawnFrame = -2;

    /// The Leaderboard page. The list is for players who are on it: anyone else gets a way to join.
    private void DrawBoard(SceneEngine engine)
    {
        if (Leaderboard is not { } board) return;
        if (!board.Available || board.Sync is not { } sync)
        {
            DrawBoardPlaceholder(board.Available ? "One moment..." : "The leaderboard isn't switched on in this version yet.", offerJoin: false);
            return;
        }

        var state = sync.State;
        if (state.Blocked)
        {
            DrawBoardPlaceholder(BoardSync.BlockedNotice, offerJoin: false);
            return;
        }
        if (!state.Joined)
        {
            DrawBoardPlaceholder(state.DeletePending
                ? "You've left the leaderboard. Your entry is being removed."
                : "You're not on the leaderboard yet. Join to see where everyone stands.", offerJoin: true);
            return;
        }

        // Each board is loaded when it's opened, and after that only on its refresh button.
        var frame = ImGui.GetFrameCount();
        var opened = boardDrawnFrame != frame - 1;
        boardDrawnFrame = frame;
        if (DrawTextTabs("boardTab", BoardTabNames, ref boardTab, rule: true)) opened = true;

        // Each difficulty earns at its own pace, so each has its own boards. The page opens on the character's.
        var own = Array.IndexOf(BoardDifficultyIds, board.OwnDifficulty);
        var viewing = Math.Max(0, Array.IndexOf(BoardDifficultyIds, board.ViewDifficulty ?? board.OwnDifficulty));
        var names = BoardDifficultyNames.Select((name, i) => i == own ? name + " (yours)" : name).ToArray();
        if (DrawTextTabs("boardDifficulty", names, ref viewing, rule: false))
        {
            board.View(BoardDifficultyIds[viewing]);
            opened = true;
        }
        boardOnOwn = viewing == own;
        if (opened)
        {
            if (boardTab == 0) board.RequestList();
            else board.RequestRanked();
        }

        if (sync.Notice is { } notice && sync.NoticeIsWarning)
        {
            ImGui.PushTextWrapPos();
            ImGui.TextColored(Theme.Warning, notice);
            ImGui.PopTextWrapPos();
        }
        if (boardTab == 0) DrawBoardList(board, sync);
        else DrawRanked(board, sync);
    }

    private static readonly string[] BoardTabNames = ["Levels", "Ranked season"];
    private int boardTab;
    private static readonly string[] BoardDifficultyIds = ["relaxed", "normal", "hard"];
    private static readonly string[] BoardDifficultyNames = ["Relaxed", "Normal", "Hard"];

    /// The page is showing the boards of the difficulty the character plays on, so their own rank is on them.
    private bool boardOnOwn = true;

    /// Choices as text tabs in the middle of the page, bright under the open one. <paramref name="rule"/>: the main
    /// row, with a faint line across the page under it; without it the row is smaller, for a choice inside a tab.
    private static bool DrawTextTabs(string id, string[] names, ref int selected, bool rule)
    {
        var pad = rule ? new Vector2(18 * Scale, 7 * Scale) : new Vector2(12 * Scale, 4 * Scale);
        var sizes = names.Select(name => ImGui.CalcTextSize(name) + pad * 2).ToArray();
        var width = sizes.Sum(size => size.X);
        var avail = ImGui.GetContentRegionAvail().X;
        var start = ImGui.GetCursorScreenPos();
        var draw = ImGui.GetWindowDrawList();
        var bottom = start.Y + sizes[0].Y;
        if (rule) draw.AddLine(new Vector2(start.X, bottom), new Vector2(start.X + avail, bottom), ImGui.GetColorU32(Theme.Border), 1f);

        var changed = false;
        var bright = rule ? Theme.Pink : Theme.VioletSoft;
        var x = start.X + MathF.Max(0, (avail - width) / 2);
        for (var i = 0; i < names.Length; i++)
        {
            ImGui.SetCursorScreenPos(new Vector2(x, start.Y));
            if (ImGui.InvisibleButton($"##{id}{i}", sizes[i]) && selected != i)
            {
                selected = i;
                changed = true;
            }
            var hovered = ImGui.IsItemHovered();
            if (hovered) ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            var open = selected == i;
            draw.AddText(new Vector2(x, start.Y) + pad, ImGui.GetColorU32(open ? bright : hovered ? Theme.Text : Theme.Muted), names[i]);
            if (open)
                draw.AddRectFilled(new Vector2(x + (rule ? 0 : pad.X), bottom - 2 * Scale), new Vector2(x + sizes[i].X - (rule ? 0 : pad.X), bottom + (rule ? 1 : 0)),
                    ImGui.GetColorU32(bright), 2 * Scale);
            x += sizes[i].X;
        }
        ImGui.SetCursorScreenPos(new Vector2(start.X, bottom + (rule ? 6 : 8) * Scale));
        ImGui.Dummy(Vector2.Zero);
        return changed;
    }

    /// One line in the middle of the page, with the button to the joining setting under it when that's the way on.
    private void DrawBoardPlaceholder(string text, bool offerJoin)
    {
        const string Button = "Join in Settings";
        var avail = ImGui.GetContentRegionAvail();
        var wrap = Math.Min(avail.X - 40 * Scale, 420 * Scale);
        var size = ImGui.CalcTextSize(text, false, wrap);
        ImGui.SetCursorPosY(ImGui.GetCursorPosY() + Math.Max(0, avail.Y * 0.35f - size.Y));
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + Math.Max(0, (avail.X - size.X) / 2));
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + wrap);
        ImGui.TextColored(Theme.Muted, text);
        ImGui.PopTextWrapPos();
        if (!offerJoin) return;

        ImGui.Spacing();
        var width = Theme.IconButtonWidth(FontAwesomeIcon.Crown, Button);
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + Math.Max(0, (avail.X - width) / 2));
        if (Theme.PrimaryButton(FontAwesomeIcon.Crown, Button)) OpenBoardSettings();
    }

    /// Turns to the Leaderboard tab of Settings, where joining and leaving are.
    private void OpenBoardSettings()
    {
        page = Page.Settings;
        settingsTab = SettingsTab.Leaderboard;
    }

    /// Settings > Leaderboard: the consent, how the character is shown, and leaving.
    private void DrawBoardSettings(SceneEngine engine)
    {
        if (Leaderboard is not { } board) return;
        if (board.Available)
        {
            Theme.CardBox("boardOnline", () =>
            {
                Theme.Heading(FontAwesomeIcon.Users, "Players online");
                var count = settings.CountOnline;
                if (ImGui.Checkbox("Count me and show how many players are online", ref count))
                {
                    settings.CountOnline = count;
                    settings.Save();
                }
                Theme.MutedWrapped("While you're logged in, the plugin tells the Corruption server every 10 minutes that a player is here, and gets the count back for the top of this window. "
                    + "It sends a random number that changes each time the plugin loads: no name, world, character or progress. Switched off, nothing is sent.");
            });
        }
        if (!board.Available || board.Sync is not { } sync)
        {
            Theme.CardBox("boardOff", () =>
            {
                Theme.Heading(FontAwesomeIcon.Crown, "Leaderboard");
                Theme.MutedWrapped(board.Available ? "One moment..." : "The leaderboard isn't switched on in this version yet.");
            });
            return;
        }

        // The form starts from what this character has saved.
        if (boardFormFor != sync)
        {
            boardFormFor = sync;
            boardConsent = false;
            boardConfirmLeave = false;
            boardFormNotice = null;
            boardIdentity = sync.State.UseAlias ? 1 : 0;
            boardAlias = sync.State.Alias;
        }
        DrawBoardJoin(engine, board, sync);
        Theme.MutedWrapped("Moving to another PC? Your backup code, in Settings under Profile, brings this character's progress and its leaderboard entry with it.");
    }

    private void DrawBoardJoin(SceneEngine engine, BoardService board, BoardSync sync)
    {
        var state = sync.State;
        Theme.CardBox("boardJoin", () =>
        {
            if (state.Blocked)
            {
                Theme.Heading(FontAwesomeIcon.Ban, "Your entry");
                ImGui.PushTextWrapPos();
                ImGui.TextColored(Theme.Warning, BoardSync.BlockedNotice);
                ImGui.PopTextWrapPos();
                return;
            }

            if (!state.Joined)
            {
                Theme.Heading(FontAwesomeIcon.UserPlus, "Join the leaderboard");
                Theme.MutedWrapped(BoardConsent);
                ImGui.Checkbox("I understand. Show me on the leaderboard.", ref boardConsent);
                DrawBoardIdentity();
                using (ImRaii.Disabled(!boardConsent || sync.Busy))
                {
                    if (Theme.PrimaryButton(FontAwesomeIcon.Crown, "Join")) SubmitBoardIdentity(board);
                }
            }
            else
            {
                Theme.Heading(FontAwesomeIcon.UserCheck, "Your entry");
                var me = Plugin.ObjectTable.LocalPlayer;
                var shown = state.UseAlias ? state.Alias : me is null ? "your character" : $"{me.Name.TextValue} ({me.HomeWorld.Value.Name.ExtractText()})";
                ImGui.TextUnformatted($"You're on the leaderboard as {shown}.");
                if (ImGuiComponents.IconButtonWithText(FontAwesomeIcon.Crown, "Open the leaderboard")) page = Page.Board;
                DrawBoardIdentity();
                var changed = (boardIdentity == 1) != state.UseAlias || (boardIdentity == 1 && boardAlias != state.Alias);
                using (ImRaii.Disabled(!changed || sync.Busy))
                {
                    if (ImGuiComponents.IconButtonWithText(FontAwesomeIcon.Save, "Save how I'm shown")) SubmitBoardIdentity(board);
                }
                ImGui.SameLine();
                if (!boardConfirmLeave)
                {
                    if (ImGuiComponents.IconButtonWithText(FontAwesomeIcon.UserMinus, "Remove me from the leaderboard")) boardConfirmLeave = true;
                }
                else
                {
                    if (Theme.DangerButton(FontAwesomeIcon.UserMinus, "Yes, remove me"))
                    {
                        board.Leave();
                        boardConfirmLeave = false;
                        boardConsent = false;
                    }
                    ImGui.SameLine();
                    if (ImGui.Button("Cancel##boardLeave")) boardConfirmLeave = false;
                }
            }

            // One line on how things stand: the form's own complaint first, then what the relay said.
            var standing = BoardIdentityNow(sync, out var identity)
                && !sync.InSync(engine.Save.Prestige, engine.Save.Level, identity);
            if (boardFormNotice is { } problem) ImGui.TextColored(Theme.Warning, problem);
            else if (sync.Notice is { } notice)
            {
                ImGui.PushTextWrapPos();
                ImGui.TextColored(sync.NoticeIsWarning ? Theme.Warning : Theme.Good, notice);
                ImGui.PopTextWrapPos();
            }
            else if (state.DeletePending) Theme.MutedText("Removing your entry...");
            else if (state.Joined && standing) Theme.MutedText("Sending your progress...");
        }, stripe: state.Joined && !state.Blocked ? Theme.Pink : null);
    }

    /// What the character would be shown as right now. False when there's nothing to show yet.
    private static bool BoardIdentityNow(BoardSync sync, out BoardIdentity identity)
    {
        identity = default;
        if (sync.State.UseAlias) identity = BoardIdentity.Aliased(sync.State.Alias);
        else if (Plugin.ObjectTable.LocalPlayer is { } me) identity = BoardIdentity.Real(me.Name.TextValue, me.HomeWorld.Value.Name.ExtractText());
        else return false;
        return true;
    }

    private void DrawBoardIdentity()
    {
        ImGui.AlignTextToFramePadding();
        Theme.MutedText("Show me as");
        ImGui.SameLine(110 * Scale);
        if (Theme.Choice("boardIdentity", BoardIdentityNames, ref boardIdentity)) boardFormNotice = null;
        if (boardIdentity != 1) return;

        ImGui.AlignTextToFramePadding();
        Theme.MutedText("Alias");
        ImGui.SameLine(110 * Scale);
        ImGui.SetNextItemWidth(220 * Scale);
        if (ImGui.InputText("##boardAlias", ref boardAlias, BoardNames.AliasMax)) boardFormNotice = null;
        ImGui.SameLine();
        Theme.MutedText($"{BoardNames.AliasMin} to {BoardNames.AliasMax} characters. Shown marked as an alias.");
    }

    private void SubmitBoardIdentity(BoardService board)
    {
        var alias = boardAlias.Trim();
        boardFormNotice = boardIdentity == 1 ? BoardNames.AliasProblem(alias) : null;
        if (boardFormNotice is not null) return;
        boardAlias = alias;
        board.Join(boardIdentity == 1, alias);
    }

    private void DrawBoardList(BoardService board, BoardSync sync)
    {
        Theme.CardBox("boardList", () =>
        {
            Theme.Heading(FontAwesomeIcon.Crown, "Leaderboard");
            var wait = board.RefreshWait;
            using (ImRaii.Disabled(board.ListLoading || wait > TimeSpan.Zero))
            {
                if (ImGuiComponents.IconButtonWithText(FontAwesomeIcon.Sync, "Refresh")) board.RequestList();
            }
            if (wait > TimeSpan.Zero && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                ImGui.SetTooltip($"Again in {Math.Ceiling(wait.TotalSeconds):0} seconds.");

            var list = board.List;
#if DEBUG
            ImGui.SameLine();
            if (ImGui.Button($"Sample: {BoardSampleNames[boardSample]}##boardSample")) boardSample = (boardSample + 1) % BoardSampleNames.Length;
            if (ImGui.IsItemHovered()) ImGui.SetTooltip("Debug builds only. Made-up players, drawn here and never sent anywhere.");
            if (boardSample > 0) list = BoardSample(boardSample == 1 ? 7 : 340);
#endif
            ImGui.SameLine();
            if (board.ListLoading) Theme.MutedText("Loading...");
            else if (list is not null) Theme.MutedText(list.Total == 1 ? "1 player" : $"{list.Total:N0} players");

            if (board.ListError is { } error)
            {
                ImGui.TextColored(Theme.Warning, error);
                if (list is null) return;
            }
            if (list is null) return;

            var you = sync.State.Joined ? list.You : null;
            DrawBoardSearch(board);
            if (board.Found is { } found)
            {
                Theme.MutedText(found.Count == 0 ? $"Nobody found for \"{board.FoundFor}\"."
                    : found.Count >= 20 ? $"The first 20 found for \"{board.FoundFor}\"."
                    : $"{found.Count} found for \"{board.FoundFor}\".");
                if (found.Count > 0) DrawBoardTable(found, you, ownRowAfter: false);
                return;
            }
            if (!boardOnOwn) Theme.MutedText("Your own rank is on the board for your difficulty.");
            if (you is not null)
            {
                Theme.Icon(FontAwesomeIcon.Star, Theme.Pink);
                ImGui.SameLine();
                ImGui.TextColored(Theme.PinkSoft, $"You're rank {you.Rank:N0} of {list.Total:N0}.");
            }
            if (list.Entries.Count == 0)
            {
                Theme.MutedText("Nobody has joined yet.");
                return;
            }

            DrawBoardTable(list.Entries, you, ownRowAfter: true);
        });
    }

    private string boardSearch = "";
    private string? boardSearchNotice;

    /// A box to look a player up by name, wherever they rank.
    private void DrawBoardSearch(BoardService board)
    {
        ImGui.SetNextItemWidth(220 * Scale);
        var enter = ImGui.InputTextWithHint("##boardSearch", "Find a player by name", ref boardSearch, BoardNames.AliasMax, ImGuiInputTextFlags.EnterReturnsTrue);
        ImGui.SameLine();
        bool pressed;
        using (ImRaii.Disabled(!board.CanSearch)) pressed = ImGuiComponents.IconButtonWithText(FontAwesomeIcon.Search, "Search");
        if ((enter || pressed) && board.CanSearch)
        {
            var text = boardSearch.Trim();
            boardSearchNotice = BoardNames.SearchProblem(text);
            if (boardSearchNotice is null) board.Search(text);
        }
        if (board.Found is not null)
        {
            ImGui.SameLine();
            if (ImGuiComponents.IconButtonWithText(FontAwesomeIcon.Times, "Back to the top"))
            {
                board.ClearSearch();
                boardSearch = "";
                boardSearchNotice = null;
            }
        }
        if (board.Searching)
        {
            ImGui.SameLine();
            Theme.MutedText("Searching...");
        }
        if (boardSearchNotice is { } notice) ImGui.TextColored(Theme.Warning, notice);
        else if (board.SearchError is { } error) ImGui.TextColored(Theme.Warning, error);
    }

    /// The rows, crowned and coloured. <paramref name="ownRowAfter"/>: the player's own row closes the list when it isn't in it.
    private void DrawBoardTable(IReadOnlyList<BoardRow> rows, BoardRow? you, bool ownRowAfter)
    {
        {
            using var padding = ImRaii.PushStyle(ImGuiStyleVar.CellPadding, new Vector2(8 * Scale, 5 * Scale));
            if (!ImGui.BeginTable("##board", 4, ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.SizingFixedFit | ImGuiTableFlags.PadOuterX)) return;
            ImGui.TableSetupColumn("#", ImGuiTableColumnFlags.WidthFixed, 74 * Scale);
            ImGui.TableSetupColumn("Player", ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableSetupColumn("Prestige", ImGuiTableColumnFlags.WidthFixed, 110 * Scale);
            ImGui.TableSetupColumn("Level", ImGuiTableColumnFlags.WidthFixed, 56 * Scale);

            // A plain header in small faint letters, not the grey bar a table draws by itself.
            ImGui.TableNextRow();
            foreach (var title in (string[])["RANK", "PLAYER", "PRESTIGE", "LEVEL"])
            {
                ImGui.TableNextColumn();
                ImGui.TextColored(Theme.Faint, title);
            }

            foreach (var row in rows) DrawBoardRow(row, you is not null && row.Rank == you.Rank && row.Name == you.Name);
            // Outside the top, the player's own row closes the list.
            if (ownRowAfter && you is not null && you.Rank > rows.Count)
            {
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                Theme.MutedText("...");
                DrawBoardRow(you, mine: true);
            }
            ImGui.EndTable();
        }
    }

    private static readonly Vector4 BoardGold = new(1.00f, 0.84f, 0.30f, 1f);
    private static readonly Vector4 BoardSilver = new(0.85f, 0.88f, 0.94f, 1f);
    private static readonly Vector4 BoardBronze = new(0.90f, 0.58f, 0.36f, 1f);

    /// The crown's colour for the first ten: gold, silver, bronze, then pink fading into violet.
    private static Vector4? BoardCrown(int rank) => rank switch
    {
        1 => BoardGold,
        2 => BoardSilver,
        3 => BoardBronze,
        <= 10 => Vector4.Lerp(Theme.Pink, Theme.VioletDeep, (rank - 4) / 6f),
        _ => null,
    };

    private void DrawBoardRow(BoardRow row, bool mine)
    {
        DrawBoardRowStart(row.Rank, row.Name, row.World, row.Alias, mine);
        ImGui.TableNextColumn();
        var stars = PrestigeRules.Label(row.Prestige, balance.StarsWithBonus);
        ImGui.TextColored(stars.Length > 0 ? Theme.VioletSoft : Theme.Faint, stars.Length > 0 ? stars : "-");
        ImGui.TableNextColumn();
        ImGui.TextColored(Theme.TierColor(Progression.TierOf(row.Level)), row.Level.ToString());
    }

    /// A new row with its first two cells: the place, crowned for the first ten, and who it is. No place shows a dash.
    private static void DrawBoardRowStart(int? place, string name, string? world, bool alias, bool mine)
    {
        var rank = place ?? 0;
        var crown = place is null ? null : BoardCrown(rank);
        var podium = rank is >= 1 and <= 3;
        ImGui.TableNextRow();
        // The podium glows faintly in its own colour, and the player's own row in pink.
        if (mine) ImGui.TableSetBgColor(ImGuiTableBgTarget.RowBg0, ImGui.GetColorU32(Theme.Alpha(Theme.Pink, 0.16f)));
        else if (podium) ImGui.TableSetBgColor(ImGuiTableBgTarget.RowBg0, ImGui.GetColorU32(Theme.Alpha(crown!.Value, 0.07f)));

        ImGui.TableNextColumn();
        if (crown is { } color)
        {
            // Bigger for the first, smaller from the fourth down.
            ImGui.SetWindowFontScale(rank == 1 ? 1.25f : podium ? 1.1f : 0.85f);
            Theme.Icon(FontAwesomeIcon.Crown, color);
            ImGui.SetWindowFontScale(1f);
            ImGui.SameLine();
            ImGui.TextColored(color, rank.ToString());
        }
        else ImGui.TextColored(mine ? Theme.Pink : Theme.Muted, place is null ? "-" : rank.ToString("N0"));

        ImGui.TableNextColumn();
        ImGui.TextColored(mine ? Theme.Pink : podium ? crown!.Value : Theme.Text, name);
        if (!string.IsNullOrEmpty(world))
        {
            ImGui.SameLine();
            Theme.MutedText(world);
        }
        else if (alias)
        {
            // An alias can look like a real name, so it's always said to be one.
            ImGui.SameLine();
            ImGui.TextColored(Theme.Faint, "alias");
        }
        if (mine)
        {
            ImGui.SameLine();
            // Drawn inside the text line, so the row stays as tall as the others.
            var size = new Vector2(ImGui.CalcTextSize("you").X + 14 * Scale, ImGui.GetTextLineHeight());
            var at = ImGui.GetCursorScreenPos();
            var draw = ImGui.GetWindowDrawList();
            draw.AddRectFilled(at, at + size, ImGui.GetColorU32(Theme.Alpha(Theme.Pink, 0.18f)), size.Y / 2f);
            draw.AddRect(at, at + size, ImGui.GetColorU32(Theme.Alpha(Theme.Pink, 0.45f)), size.Y / 2f);
            draw.AddText(at + new Vector2(7 * Scale, 0), ImGui.GetColorU32(Theme.PinkSoft), "you");
            ImGui.Dummy(size);
        }
    }

#if DEBUG
    private static readonly string[] BoardSampleNames = ["off", "you 7th", "you 340th"];
    private int boardSample;

    /// A made-up full board to look at, with the player's own row at <paramref name="yourRank"/>. Never sent anywhere.
    private static BoardList BoardSample(int yourRank)
    {
        string[] first = ["Aria", "Lilith", "Mira", "Selene", "Nyx", "Vesper", "Ember", "Isolde", "Raven", "Celeste", "Kira", "Thalia", "Odette", "Zara", "Freya", "Luna"];
        string[] last = ["Nightbloom", "Ashveil", "Thornheart", "Moonwhisper", "Velvet", "Starfall", "Duskwind", "Rosethorn", "Silverfang", "Emberlyn", "Frostpetal", "Shadowmere"];
        string[] worlds = ["Balmung", "Mateus", "Lamia", "Crystal", "Zalera", "Gilgamesh", "Siren", "Faerie", "Odin", "Phoenix"];
        string[] aliases = ["Nightbloom", "velvet_thorn", "Miss Mischief", "Sinful Rose", "xXLilithXx", "Moonlit", "the Duchess"];
        var random = new Random(12345);
        BoardRow Make(int rank)
        {
            // Standing falls with rank: a dozen stars at the top, level 1 somewhere far down.
            var prestige = Math.Max(0, 12 - rank / 4);
            var level = prestige > 0 ? 100 - (rank * 37 % 97) : Math.Max(1, 99 - (rank - 48) * 2);
            return rank % 5 == 3
                ? new BoardRow(rank, aliases[rank % aliases.Length], null, prestige, level, Alias: true)
                : new BoardRow(rank, $"{first[random.Next(first.Length)]} {last[random.Next(last.Length)]}", worlds[random.Next(worlds.Length)], prestige, level);
        }

        var rows = new System.Collections.Generic.List<BoardRow>();
        for (var rank = 1; rank <= 100; rank++) rows.Add(Make(rank));
        var you = new BoardRow(yourRank, "Your Character", "Yourworld", yourRank <= 100 ? rows[yourRank - 1].Prestige : 0, yourRank <= 100 ? rows[yourRank - 1].Level : 12);
        if (yourRank <= 100) rows[yourRank - 1] = you;
        return new BoardList(rows, 1284, you);
    }
#endif
}
