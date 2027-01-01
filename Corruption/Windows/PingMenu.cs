using System;
using System.Collections.Generic;
using System.Linq;
using Corruption.Core;
using Corruption.Scene;
using Dalamud.Game.Gui.ContextMenu;

namespace Corruption.Windows;

/// "Corruption: Show interest" in the game's right-click menu on a player, with the intents under it. It's only there
/// for a nearby player who can be pinged, so nobody without Corruption ever gets the entry.
public sealed class PingMenu : IDisposable
{
    private readonly Settings settings;
    private readonly SceneService scene;

    public PingMenu(Settings settings, SceneService scene)
    {
        this.settings = settings;
        this.scene = scene;
        Plugin.ContextMenu.OnMenuOpened += OnMenuOpened;
    }

    public void Dispose() => Plugin.ContextMenu.OnMenuOpened -= OnMenuOpened;

    private void OnMenuOpened(IMenuOpenedArgs args)
    {
        if (!settings.PingContextMenu || args.MenuType != ContextMenuType.Default || args.Target is not MenuTargetDefault target) return;
        if (scene.Engine is not { } engine || scene.ScreenCleared) return;
        var name = target.TargetName;
        var world = target.TargetHomeWorld.ValueNullable?.Name.ExtractText();
        if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(world)) return;
        if (scene.Nearby.Select(n => n.Player).FirstOrDefault(p => p.Matches(name, world)) is not { } player || !engine.CanPing(player)) return;

        args.AddMenuItem(new MenuItem
        {
            Name = "Corruption: Show interest",
            PrefixChar = 'C',
            IsSubmenu = true,
            OnClicked = clicked => clicked.OpenSubmenu(InterestCatalog.Intents.Select(intent => new MenuItem
            {
                Name = intent.Name,
                PrefixChar = 'C',
                OnClicked = _ => Send(player, intent),
            }).ToList()),
        });
    }

    private void Send(PeerRecord player, IntentDef intent)
    {
        if (scene.Engine?.Ping(DateTime.UtcNow, player, intent.Id) is { } refusal) Notifier.Info(refusal);
    }
}
