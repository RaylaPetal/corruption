using System;
using Corruption.Core;
using Corruption.Scene;
using Dalamud.Game.Gui.Dtr;
using Dalamud.Plugin.Services;

namespace Corruption.Windows;

/// The optional entry in the server info bar. There's no entry at all while it's turned off.
public sealed class InfoBar : IDisposable
{
    private const string Title = "Corruption";

    private readonly Settings settings;
    private readonly SceneService scene;
    private readonly Action openMainWindow;
    private readonly Action toggleHud;
    private IDtrBarEntry? entry;
    private string? shown;

    public InfoBar(Settings settings, SceneService scene, Action openMainWindow, Action toggleHud)
    {
        this.settings = settings;
        this.scene = scene;
        this.openMainWindow = openMainWindow;
        this.toggleHud = toggleHud;
        Plugin.Framework.Update += OnUpdate;
    }

    public void Dispose()
    {
        Plugin.Framework.Update -= OnUpdate;
        Remove();
    }

    private void OnUpdate(IFramework framework)
    {
        if (!settings.ShowInfoBar)
        {
            Remove();
            return;
        }
        var text = scene.Engine is { IsExcluded: false } engine && !scene.ScreenCleared
            ? InfoBarText.Of(engine.Save.Arousal, engine.Status.State) : null;
        if (entry is null)
        {
            if (text is null) return;
            entry = Plugin.DtrBar.Get(Title);
            entry.Tooltip = "Corruption\nClick to open or close the window. Right-click for the HUD.";
            entry.OnClick = click => (click.ClickType == MouseClickType.Right ? toggleHud : openMainWindow)();
        }
        else if (text == shown) return;
        shown = text;
        entry.Shown = text is not null;
        if (text is not null) entry.Text = text;
    }

    private void Remove()
    {
        entry?.Remove();
        entry = null;
        shown = null;
    }
}
