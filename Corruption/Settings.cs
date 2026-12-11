using System;
using Corruption.Core;
using Dalamud.Configuration;
using Dalamud.Game.ClientState.Keys;

namespace Corruption;

[Serializable]
public sealed class Settings : IPluginConfiguration
{
    public const int CurrentVersion = 4;

    public int Version { get; set; } = CurrentVersion;

    public bool PlateShowOwn { get; set; } = true;
    public bool PlateShowPartners { get; set; } = true;
    public string PlateTemplate { get; set; } = PlateComposer.DefaultTemplate;
    public string PlateActTemplate { get; set; } = PlateComposer.DefaultActTemplate;
    public string PlateClimaxTemplate { get; set; } = PlateComposer.DefaultClimaxTemplate;
    public float PlateCycleSeconds { get; set; } = 3f;
    public float PlateScale { get; set; } = 1f;
    public float PlateOffsetY { get; set; }

    /// Where the equipped title shows, for every plate this client draws.
    public TitlePosition TitlePosition { get; set; } = TitlePosition.Above;

    public bool ShowHud { get; set; } = true;

    /// Shows the HUD while a scene with a partner is running, even with ShowHud off.
    public bool HudDuringScenes { get; set; } = true;
    public bool HudLocked { get; set; }
    public float HudX { get; set; } = 300;
    public float HudY { get; set; } = 300;
    public int HudSize { get; set; } = 1;

    public bool ShowInCutscenesAndGpose { get; set; }

    /// What you and your partner are doing with each other, on the scene card. It's followed either way.
    public bool ShowContact { get; set; } = true;

    public VirtualKey SafewordKey { get; set; } = VirtualKey.END;
    public bool SafewordCtrl { get; set; } = true;
    public bool SafewordShift { get; set; } = true;
    public bool SafewordAlt { get; set; }

    /// The optional keys. An action that isn't here has none.
    public System.Collections.Generic.Dictionary<QuickAction, KeyCombo> Keys { get; set; } = [];

    /// Arousal and scene state in the server info bar.
    public bool ShowInfoBar { get; set; }

    public bool ShowRewardPopup { get; set; } = true;

    /// The summary popup when a scene of a minute or more ends.
    public bool ShowScenePopup { get; set; } = true;
    public bool PlayRewardSound { get; set; } = true;

    /// The game's chat sound, as in <se.1> to <se.16>.
    public int RewardSound { get; set; } = 6;

    /// A scene partner's counted climax layers you through your own Cummy. No pairing or tell is involved.
    public bool LayerOnPartnerClimax { get; set; } = true;

    /// A solo climax layers you through your own Cummy.
    public bool LayerSelfWhenAlone { get; set; } = true;

    /// Scene partners can ask to count down and finish together. Nothing ever starts without accepting.
    public bool AllowFinishAsks { get; set; } = true;

    /// The countdown `/corr together` asks for: 10, 20 or 30 seconds.
    public int FinishSeconds { get; set; } = 20;

    // Bridges: all off until the player turns them on.

    public bool TierVisualsEnabled { get; set; }
    public bool RemoveVisualWhilePaused { get; set; }

    public bool ToysEnabled { get; set; }
    public string IntifaceAddress { get; set; } = "ws://127.0.0.1:12345";

    /// 0 to 1: the strongest vibration, reached at 100 arousal and during a climax burst.
    public float ToyMaxIntensity { get; set; } = 1f;

    /// Each toy's own settings, by name. A toy that isn't here uses the defaults.
    public System.Collections.Generic.Dictionary<string, ToySettings> Toys { get; set; } = [];

    public ToyClimax ToyClimax { get; set; } = ToyClimax.Steady;
    public bool ToysPauseInCombat { get; set; } = true;

    public bool MoodlesEnabled { get; set; }

    /// The newest changelog release this player has seen. Null before the changelog existed.
    public string? LastSeenChangelog { get; set; }

    public KeyCombo SafewordCombo()
        => new() { Key = (int)SafewordKey, Ctrl = SafewordCtrl, Shift = SafewordShift, Alt = SafewordAlt };

    /// True when saved settings changed, so the caller can save them.
    public bool Migrate()
    {
        if (Version >= CurrentVersion) return false;
        PlateTemplate = PlateComposer.UpgradeTemplate(PlateTemplate);
        Version = CurrentVersion;
        return true;
    }

    public void Save() => Plugin.PluginInterface.SavePluginConfig(this);
}
