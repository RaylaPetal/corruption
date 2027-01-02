using System;
using System.IO;
using System.Linq;
using Corruption.Bridges;
using Corruption.Core;
using Corruption.Ipc;
using Corruption.Leaderboard;
using Corruption.Mods;
using Corruption.Plate;
using Corruption.Scene;
using Corruption.Windows;
using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;

namespace Corruption;

public sealed class Plugin : IDalamudPlugin
{
    [PluginService] internal static IDalamudPluginInterface PluginInterface { get; private set; } = null!;
    [PluginService] internal static ICommandManager CommandManager { get; private set; } = null!;
    [PluginService] internal static IClientState ClientState { get; private set; } = null!;
    [PluginService] internal static ICondition Condition { get; private set; } = null!;
    [PluginService] internal static IPlayerState PlayerState { get; private set; } = null!;
    [PluginService] internal static IObjectTable ObjectTable { get; private set; } = null!;
    [PluginService] internal static IDataManager DataManager { get; private set; } = null!;
    [PluginService] internal static IFramework Framework { get; private set; } = null!;
    [PluginService] internal static IChatGui ChatGui { get; private set; } = null!;
    [PluginService] internal static ITargetManager TargetManager { get; private set; } = null!;
    [PluginService] internal static IKeyState KeyState { get; private set; } = null!;
    [PluginService] internal static IDtrBar DtrBar { get; private set; } = null!;
    [PluginService] internal static IGameGui GameGui { get; private set; } = null!;
    [PluginService] internal static ITextureProvider TextureProvider { get; private set; } = null!;
    [PluginService] internal static IPluginLog Log { get; private set; } = null!;
    [PluginService] internal static IGameInteropProvider GameInterop { get; private set; } = null!;
    [PluginService] internal static ISigScanner SigScanner { get; private set; } = null!;
    [PluginService] internal static IContextMenu ContextMenu { get; private set; } = null!;

    private const string CommandName = "/corr";

    private const string Usage = "/corr, /corr hud, /corr climax, /corr close, /corr together, /corr stage, /corr milk, /corr labour, /corr push, /corr rub, /corr ping, /corr plate, /corr hide, /corr clear, /corr pause, /corr resume, /corr prestige, /corr changelog, /corr tour";

    private readonly WindowSystem windows = new("Corruption");
    private readonly Settings settings;
    private readonly PenumbraIpc penumbra;
    private readonly SimpleHeelsIpc heels;
    private readonly CummyBridge cummy;
    private readonly SlappyBridge slappy;
    private readonly TourService tour;
#if DEBUG
    /// A file named show-tour in the config folder starts the tour once, to look at it after its steps change.
    private string? tourMarker;
#endif
    private readonly BridgeHub bridges;
    private readonly PlateRenderer plateRenderer;
    private readonly SceneService scene;
    private readonly CorruptionApi api;
    private readonly MainWindow mainWindow;
    private readonly ChangelogWindow changelog;
    private readonly RewardPopup popup;
    private readonly InfoBar infoBar;
    private readonly PingMenu pingMenu;
    private readonly BoardService board;

    public Plugin()
    {
        var saved = PluginInterface.GetPluginConfig() as Settings;
        settings = saved ?? new Settings();
        if (settings.Migrate()) settings.Save();
        // A fresh install gets the welcome instead of notes about changes it never saw.
        if (saved is null)
        {
            settings.LastSeenChangelog = Changelog.Latest;
            settings.Save();
        }
        ApplyUiHide(settings);

        var configDirectory = PluginInterface.GetPluginConfigDirectory();
        Directory.CreateDirectory(configDirectory);

        var balance = Balance.Load(Path.Combine(PluginInterface.AssemblyLocation.DirectoryName!, "balance.json"), out var warning);
        if (warning is not null) Log.Warning(warning);

        penumbra = new PenumbraIpc();
        var emotes = new EmoteIndex();
        var acts = new ActsService(penumbra, new ModScanner(emotes), configDirectory);
        var detector = new ActDetector(penumbra, acts, emotes);
        heels = new SimpleHeelsIpc();
        cummy = new CummyBridge();
        slappy = new SlappyBridge();
        bridges = new BridgeHub(settings, penumbra);
        var plates = new PlateLabels();
        plateRenderer = new PlateRenderer(settings, plates);
        popup = new RewardPopup(settings);
        windows.AddWindow(popup);
        scene = new SceneService(settings, balance, penumbra, acts, detector, heels, cummy, slappy, plates, bridges, popup.Show, configDirectory);
        popup.IsCleared = () => scene.ScreenCleared;
        scene.KeyPressed += OnKey;
        api = new CorruptionApi(scene);

        mainWindow = new MainWindow(settings, balance, scene, acts, penumbra, heels, cummy, slappy, bridges, plateRenderer, detector, popup);
        windows.AddWindow(mainWindow);
        board = new BoardService(settings, scene, configDirectory);
#if DEBUG
        tourMarker = Path.Combine(configDirectory, "show-tour");
#endif
        mainWindow.Leaderboard = board;
        tour = new TourService(settings, mainWindow, () => scene.Engine is { IsExcluded: false, Save.Setup: not null });
        var welcome = new WelcomeWindow(settings, scene, balance, cummy, slappy, bridges, () =>
        {
            mainWindow.IsOpen = true;
            // Right after setup is when the window is new: the tour starts by itself, once.
            tour.StartIfUnseen();
        });
        windows.AddWindow(welcome);
        mainWindow.OpenWelcome = welcome.Show;
        changelog = new ChangelogWindow(settings, slappy);
        windows.AddWindow(changelog);
        mainWindow.OpenChangelog = changelog.ShowLatest;
        windows.AddWindow(new HudWindow(settings, scene, balance, mainWindow));
        windows.AddWindow(new ClimaxPickerWindow(scene, cummy));
        windows.AddWindow(new InterestPopup(settings, scene));
        pingMenu = new PingMenu(settings, scene);
        infoBar = new InfoBar(settings, scene, ToggleMainWindow, ToggleHud);

        CommandManager.AddHandler(CommandName, new CommandInfo(OnCommand) { HelpMessage = $"Corruption. {Usage}" });
        PluginInterface.UiBuilder.Draw += DrawUi;
        PluginInterface.UiBuilder.OpenMainUi += ToggleMainWindow;
        PluginInterface.UiBuilder.OpenConfigUi += ToggleMainWindow;
    }

    public void Dispose()
    {
        PluginInterface.UiBuilder.Draw -= DrawUi;
        PluginInterface.UiBuilder.OpenMainUi -= ToggleMainWindow;
        PluginInterface.UiBuilder.OpenConfigUi -= ToggleMainWindow;
        CommandManager.RemoveHandler(CommandName);
        windows.RemoveAllWindows();
#if DEBUG
        mainWindow.DisposeDebug();
#endif

        infoBar.Dispose();
        pingMenu.Dispose();
        board.Dispose();
        scene.KeyPressed -= OnKey;
        api.Dispose();
        scene.Dispose();
        bridges.Dispose();
        plateRenderer.Dispose();
        tour.Dispose();
        cummy.Dispose();
        slappy.Dispose();
        heels.Dispose();
        penumbra.Dispose();
    }

    /// The theme goes around everything at once, so its pushes and pops always match.
    private void DrawUi()
    {
        if (scene.ScreenCleared)
        {
            popup.DropAll();
            scene.Engine?.Inbox.Clear();
            return;
        }
        using var theme = Theme.Push();
        windows.Draw();
#if DEBUG
        if (tourMarker is { } marker && scene.Engine is { IsExcluded: false, Save.Setup: not null })
        {
            tourMarker = null;
            if (File.Exists(marker))
            {
                File.Delete(marker);
                tour.Start();
            }
            // The same for the first-time setup window.
            var welcomeMarker = Path.Combine(Path.GetDirectoryName(marker)!, "show-welcome");
            if (File.Exists(welcomeMarker))
            {
                File.Delete(welcomeMarker);
                mainWindow.OpenWelcome?.Invoke();
            }
        }
#endif
        tour.Draw();
    }

    internal static void ApplyUiHide(Settings settings)
    {
        PluginInterface.UiBuilder.DisableCutsceneUiHide = settings.ShowInCutscenesAndGpose;
        PluginInterface.UiBuilder.DisableGposeUiHide = settings.ShowInCutscenesAndGpose;
    }

    /// Asks first: `/corr prestige` says what will happen, and `/corr prestige confirm` does it.
    private void Prestige(string rest)
    {
        if (scene.Engine is not { } engine) return;
        if (engine.IsExcluded)
        {
            Notifier.Info(SceneCheck.Describe(SceneFailure.Lalafell) + ".");
            return;
        }
        if (PrestigeRules.Refusal(engine.Save, engine.Balance) is { } refusal)
        {
            Notifier.Info(refusal);
            return;
        }
        if (!rest.Equals("confirm", StringComparison.OrdinalIgnoreCase))
        {
            Notifier.Info("Prestige takes you back to level 1 with no XP or arousal, for a star and +5% XP for good. Everything else stays. Type /corr prestige confirm to go ahead.");
            return;
        }
        if (engine.Prestige(DateTime.UtcNow) is { } failed) Notifier.Info(failed);
    }

    private void OnKey(QuickAction action)
    {
        switch (action)
        {
            case QuickAction.Climax: Climax(); break;
            case QuickAction.Close: ToggleClose(); break;
            case QuickAction.Hud: ToggleHud(); break;
            case QuickAction.MainWindow: ToggleMainWindow(); break;
            case QuickAction.ClearScreen: scene.ScreenCleared = !scene.ScreenCleared; break;
        }
    }

    private void ToggleMainWindow()
    {
        if (!SaysCleared()) mainWindow.Toggle();
    }

    private void ToggleHud()
    {
        if (SaysCleared()) return;
        settings.ShowHud = !settings.ShowHud;
        settings.Save();
    }

    /// Opening something on a cleared screen would look broken, so it says why nothing shows instead.
    private bool SaysCleared()
    {
        if (scene.ScreenCleared) Notifier.Info("Your screen is cleared. /corr clear brings everything back.");
        return scene.ScreenCleared;
    }

    private void Climax()
    {
        if (scene.Engine?.TryManualClimax(DateTime.UtcNow) is { } refusal) Notifier.Info(refusal);
    }

    private void ToggleClose()
    {
        if (scene.Engine is not { } engine) return;
        var now = DateTime.UtcNow;
        Notifier.Info(engine.ToggleClose(now) ?? (engine.Finish.IsClose(now) ? "Your partner can see you're close." : "You're not showing as close any more."));
    }

    /// `/corr together`, with 10, 20 or 30 after it for another length than the usual one.
    private void Together(string rest)
    {
        if (scene.Engine is not { } engine) return;
        var seconds = rest.Length == 0 ? settings.FinishSeconds : int.TryParse(rest, out var chosen) ? chosen : 0;
        var refusal = engine.Together(DateTime.UtcNow, seconds);
        Notifier.Info(refusal ?? engine.Finish.Phase switch
        {
            FinishPhase.Asking => $"Asked to finish together in {seconds} seconds. /corr together takes it back.",
            FinishPhase.Counting => $"{engine.Finish.Seconds} seconds. /corr together calls it off.",
            _ => "Called off.",
        });
    }

    /// `/corr ping <intent>` on the player targeted: play, top, bottom, watch, show or cuddle.
    private void Ping(string rest)
    {
        if (scene.Engine is not { } engine) return;
        var choices = string.Join(", ", InterestCatalog.Intents.Select(i => i.Id));
        if (scene.TargetPeer() is not { } target)
        {
            Notifier.Info("Target a player first, then /corr ping with one of: " + choices + ".");
            return;
        }
        if (InterestCatalog.MatchIntent(rest) is not { } intent)
        {
            Notifier.Info(rest.Length == 0 ? $"Say what you'd like: /corr ping with one of: {choices}." : $"'{rest}' isn't one of: {choices}.");
            return;
        }
        if (engine.Ping(DateTime.UtcNow, target, intent.Id) is { } refusal) Notifier.Info(refusal);
    }

    private void OnCommand(string command, string args)
    {
        var words = args.Trim();
        var space = words.IndexOf(' ');
        var verb = (space < 0 ? words : words[..space]).ToLowerInvariant();

        switch (verb)
        {
            case "":
                ToggleMainWindow();
                break;
            case "hud":
                ToggleHud();
                break;
            case "climax":
                Climax();
                break;
            case "close":
                ToggleClose();
                break;
            case "together":
                Together(space < 0 ? "" : words[(space + 1)..].Trim());
                break;
            case "stage":
                if (scene.Engine is { } onStage) Notifier.Info(onStage.ToggleStage());
                break;
            case "milk":
                // With a player targeted who has milk it's them; otherwise your own.
                if (scene.Engine is { } milked
                    && (scene.TargetPeer() is { } other && milked.KinOf(other) is { Milk: > KinTag.MilkNone }
                        ? milked.MilkOther(DateTime.UtcNow, other)
                        : milked.MilkByHand(DateTime.UtcNow)) is { } why)
                    Notifier.Info(why);
                break;
            case "labour":
            case "labor":
                if (scene.Engine is { } due && due.StartLabour(DateTime.UtcNow) is { } notDue) Notifier.Info(notDue);
                break;
            case "push":
                if (scene.Engine is { } labouring && labouring.Push(DateTime.UtcNow) is { } notYet) Notifier.Info(notYet);
                break;
            case "rub":
                // With a confirmed carrier targeted it's their belly; otherwise your own.
                if (scene.Engine is { } rubbing
                    && (scene.TargetPeer() is { } carrier && rubbing.BumpOf(carrier) is not null
                        ? rubbing.RubOther(DateTime.UtcNow, carrier)
                        : rubbing.RubOwnBelly(DateTime.UtcNow)) is { } whyNot)
                    Notifier.Info(whyNot);
                break;
            case "ping":
                Ping(space < 0 ? "" : words[(space + 1)..].Trim());
                break;
            case "clear":
                scene.ScreenCleared = !scene.ScreenCleared;
                break;
            case "plate":
                settings.PlateShowOwn = !settings.PlateShowOwn;
                settings.Save();
                Notifier.Info(settings.PlateShowOwn ? "Your nameplate text is on." : "Your nameplate text is off.");
                break;
            case "hide":
                if (scene.Engine is { } engine) scene.SetHidden(!engine.Save.Hidden);
                break;
            case "pause":
                scene.Pause();
                break;
            case "prestige":
                Prestige(space < 0 ? "" : words[(space + 1)..].Trim());
                break;
            case "resume":
                scene.Engine?.Resume();
                break;
            case "tour":
                tour.Start();
                break;
            case "changelog":
                changelog.ShowLatest();
                break;
            default:
                Notifier.Error($"Unknown command '{verb}'. Try: {Usage}");
                break;
        }
    }

}
