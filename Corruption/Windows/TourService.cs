using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

namespace Corruption.Windows;

/// One step of the tour: it outlines the control reported under <see cref="Anchor"/>, after bringing its page up. With
/// no anchor it's text alone, in the middle of the main window.
public sealed record TourStep(string Title, string Text, string? Anchor = null, string? Page = null, string? MissingText = null);

/// The keys controls report themselves under. Every card reports as `card:id` and every nav button as `nav:Name`, so
/// most steps need nothing added where the control is drawn.
public static class TourAnchors
{
    public const string Header = "main:header";
    public const string Footer = "main:footer";
    public const string Hud = "hud";
    public const string ActFolders = "acts:folders";
    public const string ActMods = "acts:mods";

    public static string Card(string id) => "card:" + id;
    public static string Nav(string name) => "nav:" + name;
}

/// The guided tour: one control outlined per step, with a bubble beside it saying what it's for. Draw code reports a
/// control with <see cref="Anchor"/> or <see cref="AnchorRect"/> right after drawing it, and <see cref="Draw"/> runs
/// after every window, so the rectangle is from this frame. The tour only opens the main window and turns its pages:
/// it never changes a setting or does anything for the player. The idea and the shape follow Oathbound's tour.
public sealed class TourService : IDisposable
{
    /// Frames to wait for a control to show up before the bubble goes to the middle and says it isn't there.
    private const int MissingAfterFrames = 10;
    private const float BubbleWidth = 340f;
    private const float Gap = 12f;

    public static TourService? Current { get; private set; }

    private readonly Settings settings;
    private readonly MainWindow mainWindow;
    private readonly Func<bool> isSetUp;

    private IReadOnlyList<TourStep>? steps;
    private int stepIndex;
    private int stepStartFrame;
    private bool scrolled;
    private int anchorFrame = -1;
    private Vector2 anchorMin;
    private Vector2 anchorMax;
    private Vector2 lastBubbleSize = new(BubbleWidth, 160f);

    /// <param name="isSetUp">A character is logged in and has finished setup, so the pages the tour shows exist.</param>
    public TourService(Settings settings, MainWindow mainWindow, Func<bool> isSetUp)
    {
        this.settings = settings;
        this.mainWindow = mainWindow;
        this.isSetUp = isSetUp;
        Current = this;
    }

    public bool IsRunning => steps is not null;

    private TourStep? Step => steps is { } s && stepIndex < s.Count ? s[stepIndex] : null;

    /// The control the running tour's step is about, so a page with tabs can bring the right one up. Null for none.
    public static string? Wanted => Current?.Step?.Anchor;

    /// Reports the item just drawn. It's kept only when it's the control the current step is about, and the first
    /// report in a frame wins.
    public static void Anchor(string key)
    {
        if (Current is { Step.Anchor: { } wanted } tour && wanted == key)
            tour.Report(ImGui.GetItemRectMin(), ImGui.GetItemRectMax(), scroll: true);
    }

    /// For an area that isn't one item, like the header. Screen coordinates.
    public static void AnchorRect(string key, Vector2 min, Vector2 max)
    {
        if (Current is { Step.Anchor: { } wanted } tour && wanted == key) tour.Report(min, max, scroll: false);
    }

    private void Report(Vector2 min, Vector2 max, bool scroll)
    {
        var frame = ImGui.GetFrameCount();
        if (anchorFrame == frame) return;
        anchorFrame = frame;
        anchorMin = min;
        anchorMax = max;
        if (scroll && !scrolled)
        {
            scrolled = true;
            ImGuiP.ScrollToItem(ImGuiScrollFlags.KeepVisibleCenterY);
        }
    }

    public void Start()
    {
        if (!isSetUp())
        {
            Notifier.Info("The tour starts once you're logged in and have finished Corruption's setup.");
            return;
        }
        steps = TourCatalog.Overview;
        GoTo(0);
    }

    /// Once, after the first setup: finishing, skipping and closing all count as having seen it.
    public void StartIfUnseen()
    {
        if (!settings.HasSeenTour) Start();
    }

    private void GoTo(int index)
    {
        stepIndex = index;
        stepStartFrame = ImGui.GetFrameCount();
        scrolled = false;
        anchorFrame = -1;
        if (Step is not { } step) return;
        mainWindow.IsOpen = true;
        mainWindow.Collapsed = false;
        if (step.Page is { } page) mainWindow.ShowPage(page);
    }

    private void Move(int by)
    {
        if (steps is not { } s) return;
        var next = stepIndex + by;
        if (next < 0) return;
        if (next < s.Count) GoTo(next);
        else End();
    }

    public void End()
    {
        if (steps is null) return;
        steps = null;
        mainWindow.Collapsed = null;
        if (settings.HasSeenTour) return;
        settings.HasSeenTour = true;
        settings.Save();
    }

    /// After every window, each frame.
    public void Draw()
    {
        if (Step is not { } step || steps is not { } all) return;
        // The window is only forced open on the frame a step starts, so the player can still collapse or move it.
        if (mainWindow.Collapsed is not null && ImGui.GetFrameCount() - stepStartFrame > 1) mainWindow.Collapsed = null;
        try
        {
            var frame = ImGui.GetFrameCount();
            var anchored = step.Anchor is not null && anchorFrame == frame;
            if (anchored) DrawOutline();
            var waiting = step.Anchor is not null && !anchored && frame - stepStartFrame < MissingAfterFrames;
            if (!waiting) DrawBubble(all, step, anchored);
        }
        catch (Exception e)
        {
            // A problem in the tour must never take the windows down with it.
            Plugin.Log.Warning(e, "The tour couldn't be drawn, so it ended.");
            steps = null;
        }
    }

    private void DrawOutline()
    {
        var pulse = 0.65f + 0.35f * MathF.Sin((float)ImGui.GetTime() * 5f);
        var pad = new Vector2(4f, 3f) * ImGuiHelpers.GlobalScale;
        ImGui.GetForegroundDrawList().AddRect(anchorMin - pad, anchorMax + pad, ImGui.GetColorU32(Theme.Alpha(Theme.Pink, pulse)),
            6f * ImGuiHelpers.GlobalScale, ImDrawFlags.RoundCornersAll, 3f * ImGuiHelpers.GlobalScale);
    }

    private void DrawBubble(IReadOnlyList<TourStep> all, TourStep step, bool anchored)
    {
        var width = BubbleWidth * ImGuiHelpers.GlobalScale;
        ImGui.SetNextWindowPos(BubblePosition(anchored, width), ImGuiCond.Always);
        ImGui.SetNextWindowSizeConstraints(new Vector2(width, 0), new Vector2(width, float.MaxValue));

        using var colors = ImRaii.PushColor(ImGuiCol.Border, Theme.Pink).Push(ImGuiCol.WindowBg, Theme.Card);
        using var style = ImRaii.PushStyle(ImGuiStyleVar.WindowBorderSize, 2f).Push(ImGuiStyleVar.WindowRounding, 8f * ImGuiHelpers.GlobalScale);
        const ImGuiWindowFlags flags = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoSavedSettings
            | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoMove;
        if (!ImGui.Begin("##corruptionTour", flags))
        {
            ImGui.End();
            return;
        }
        // Above the other windows, without taking focus from the control being explained.
        ImGuiP.BringWindowToDisplayFront(ImGuiP.GetCurrentWindow());

        ImGui.TextColored(Theme.PinkSoft, step.Title);
        ImGui.SameLine();
        var counter = $"{stepIndex + 1} / {all.Count}";
        ImGui.SetCursorPosX(ImGui.GetWindowContentRegionMax().X - ImGui.CalcTextSize(counter).X);
        ImGui.TextDisabled(counter);
        ImGui.Separator();

        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + width - 2 * ImGui.GetStyle().WindowPadding.X);
        ImGui.TextUnformatted(step.Text);
        if (step.Anchor is not null && !anchored)
        {
            ImGui.Spacing();
            ImGui.TextColored(Theme.Warning, step.MissingText ?? "This part isn't on screen right now. Next keeps going.");
        }
        ImGui.PopTextWrapPos();

        ImGui.Spacing();
        if (stepIndex > 0)
        {
            if (ImGui.Button("Back")) Move(-1);
            ImGui.SameLine();
        }
        var last = stepIndex + 1 >= all.Count;
        if (ImGui.Button(last ? "Finish" : "Next")) Move(1);
        if (!last)
        {
            ImGui.SameLine();
            if (ImGui.Button("Skip the tour")) End();
        }
        lastBubbleSize = ImGui.GetWindowSize();
        ImGui.End();
    }

    /// Right of the control, else left, else below it, and always on screen. In the middle of the main window when
    /// there's nothing to point at.
    private Vector2 BubblePosition(bool anchored, float width)
    {
        var viewport = ImGui.GetMainViewport();
        var screenMin = viewport.WorkPos;
        var screenMax = viewport.WorkPos + viewport.WorkSize;
        var gap = Gap * ImGuiHelpers.GlobalScale;
        Vector2 pos;
        if (!anchored)
        {
            var center = mainWindow.IsOpen && mainWindow.LastSize.X > 0
                ? mainWindow.LastPosition + mainWindow.LastSize / 2f
                : screenMin + viewport.WorkSize / 2f;
            pos = center - lastBubbleSize / 2f;
        }
        else if (anchorMax.X + gap + width <= screenMax.X) pos = new Vector2(anchorMax.X + gap, anchorMin.Y);
        else if (anchorMin.X - gap - width >= screenMin.X) pos = new Vector2(anchorMin.X - gap - width, anchorMin.Y);
        else pos = new Vector2(anchorMin.X, anchorMax.Y + gap);
        return Vector2.Clamp(pos, screenMin, Vector2.Max(screenMin, screenMax - lastBubbleSize));
    }

    public void Dispose()
    {
        if (Current == this) Current = null;
    }
}

/// What the tour says. Keep it in step with the windows: when a page's cards change, change its steps here.
public static class TourCatalog
{
    private const string Acts = "Acts", Profile = "Profile", Goals = "Goals", Shop = "Shop", Nearby = "Nearby", Nameplate = "Nameplate",
        Settings = "Settings";

    public static readonly IReadOnlyList<TourStep> Overview =
    [
        new("Welcome to Corruption",
            "This tour walks you through the main window, one part at a time. It only opens pages and points at things: nothing is changed for you.\n\nNext moves on, Back goes one step back, and you can skip it at any time."),
        new("You, at a glance",
            "Your tier and level, the XP to the next level, and your arousal. Scenes fill both: XP levels you up through the tiers of corruption, and arousal builds until you climax. If you climax by hand, holding at 90 or more builds an edge charge that makes the climax pay up to double.\n\nThe green pill is how many players have Corruption running right now. It's a nameless count, and you can leave it in Settings under Leaderboard.",
            TourAnchors.Header, Profile),
        new("Start here: Acts",
            "Before anything can count, tell Corruption which of your Penumbra animation mods are sex animations. That's this page, and it's the one thing you have to set up.",
            TourAnchors.Nav(Acts), Acts),
        new("Step 1: your folders",
            "Tick the Penumbra folders that hold your sex animations. Only mods in ticked folders are listed below, so a big library stays manageable.",
            TourAnchors.ActFolders, Acts, "Penumbra isn't available right now, so there's nothing to list. This is where you tick the Penumbra folders that hold your sex animations."),
        new("Step 2: the mods that count",
            "Tick each mod that should count, or use Tick all for a folder that holds nothing else. Every looping animation in a ticked mod counts. \"Counts alone\" lets a mod earn in a solo scene, at a lower rate.",
            TourAnchors.ActMods, Acts, "Penumbra isn't available right now. This is where you tick the mods that count."),
        new("Having a scene",
            "A scene runs while you play a ticked animation close to another player who is playing one of theirs. Your animations don't have to match. This card says whether you're in a scene, and if not, what's missing. The button is your safeword: it stops everything at once.",
            TourAnchors.Card("scene"), Profile),
        new("Your profile",
            "The choices you made at setup, such as your difficulty and how arousal decays. They're locked once chosen, so a level means the same thing for everyone on that difficulty.",
            TourAnchors.Card("profile"), Profile),
        new("Goals",
            "A few daily and weekly goals to work towards, each with a reward. Achievements below them are one-time, some are hidden, and many unlock a title you can wear.",
            TourAnchors.Card("daily"), Goals),
        new("Leaderboard",
            "Optional, and off until you join. Joining lists this character by name and world, or by an alias you pick, with its prestige and level. Levels ranks everyone by how far they've come. Ranked season starts everyone from nothing each month, counts XP without the prestige bonus so new players compete evenly, and unlocks a title for each tier you reach.\n\nYou join, change how you're shown and leave in Settings under Leaderboard.",
            TourAnchors.Nav("Leaderboard"), "Board"),
        new("Shop",
            "Your Sins, the shop's currency, and what they buy. Items you own and the ones working right now are further down the page.",
            TourAnchors.Card("wallet"), Shop),
        new("Nearby",
            "Players around you who have Corruption and are synced with you, and your bonds with regular partners. \"Hide me\" on top takes you off everyone else's list; scenes can't earn while you're hidden.",
            TourAnchors.Card("hide"), Nearby),
        new("Nameplate",
            "A line of text under your name that players with Corruption see, such as your tier or title. Choose what it says and whether you see other players' lines.",
            TourAnchors.Nav(Nameplate), Nameplate),
        new("Settings: your safeword",
            "Set a key for the safeword here. It stops scene XP and arousal at once and tells nearby players you've paused. /corr pause and /corr resume do the same from chat.",
            TourAnchors.Card("safeword"), Settings),
        new("Settings: integration",
            "Corruption shows your climaxes through one other plugin: Slappy & Grabby or Cummy. Pick the one you use here. The other tabs on the left have pregnancy, tier visuals, Moodles and toys, each off until you turn it on. With pregnancy on, your Profile shows the pregnancy's Nurture and what to do for it, and the birth is a short labour you push through.",
            TourAnchors.Card("climaxEffects"), Settings),
        new("The HUD",
            "A small window with your level, arousal and scene state, so you don't need the main window open. Drag it where you like, and lock or hide it in Settings. /corr hud toggles it.\n\nMore than two? Anyone with Corruption in an act right beside you makes it a group scene, which pays more. And if people are watching, \"Go on stage\" here lets them earn a little too.\n\nDuring a pregnancy the belly rub, and the Push button when labour comes, show up here as well.",
            TourAnchors.Hud, null, "The HUD is hidden right now. Turn it on with \"Show HUD\" in Settings, or type /corr hud."),
        new("What's connected",
            "The plugins Corruption works with and whether each one is there. Penumbra and SimpleHeels are needed; hover one for what it's used for. The buttons on the right go to the Discord and support links.",
            TourAnchors.Footer, Profile),
        new("That's it",
            "Pick your mods on the Acts page, find someone, and play. The ? button in the title bar starts this tour again and has the links for help, and /corr tour starts it from chat."),
    ];
}
