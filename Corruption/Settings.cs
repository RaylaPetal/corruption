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

    /// progress.json has been written with a seal on this install, so from now on it has to carry a good one.
    public bool ProgressSealed { get; set; }
    public string PlateActTemplate { get; set; } = PlateComposer.DefaultActTemplate;
    public string PlateClimaxTemplate { get; set; } = PlateComposer.DefaultClimaxTemplate;
    public float PlateCycleSeconds { get; set; } = 3f;
    public float PlateScale { get; set; } = 1f;
    public float PlateOffsetY { get; set; }

    /// Where the equipped title shows, for every plate this client draws.
    public TitlePosition TitlePosition { get; set; } = TitlePosition.Above;

    /// The line with the body label, role and status tags, for every plate this client draws.
    public bool ShowInterestLine { get; set; } = true;

    /// "Corruption: Show interest" in the game's right-click menu on a player.
    public bool PingContextMenu { get; set; } = true;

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

    /// The plugin Corruption works with for climaxes: Slappy & Grabby, Cummy, or both. A value that isn't one of the
    /// three counts as Slappy.
    public Corruption.Core.ClimaxEffect ClimaxEffect
    {
        get;
        set => field = value is Corruption.Core.ClimaxEffect.Cummy or Corruption.Core.ClimaxEffect.Both ? value : Corruption.Core.ClimaxEffect.Slappy;
    } = Corruption.Core.ClimaxEffect.Slappy;

    /// In a scene, ask Slappy for a link from you into the partner you're inside. Slappy asks them by its own rules.
    public bool StartSlappyLinks { get; set; } = true;

    /// A running Slappy link with another player counts as a scene, with any emote and whether or not they have Corruption.
    public bool CountSlappyLinks { get; set; } = true;

    /// Corruption's climax presses Slappy's plain Cum button and never its heart climax, which has a wait after it
    /// that also holds back Slappy's own cum command.
    public bool SlappyPlainCum { get; set; }

    /// A confirmed pregnancy draws a belly that grows a little every day, and how big it is at full term (1 is normal).
    public bool GrowBelly { get; set; } = true;
    public float BellySize { get; set; } = 1f;

    /// How much of a growing belly is drawn through the spine, which clothes follow, from 0 to 1.
    public float BellyClothes { get; set; } = 0.35f;

    /// Draw the growing bellies of other players with Corruption, as their own client draws them.
    public bool ShowOthersBellies { get; set; } = true;

    /// In labour, lie on the back with the knees up, and draw other players with Corruption who do.
    public bool LieInLabour { get; set; } = true;
    public bool ShowOthersLabour { get; set; } = true;

    /// Labour is heard: panting with each contraction, a gasp with each push, and the birth. Only on this client.
    public bool LabourSounds { get; set; } = true;
    public float LabourSoundVolume { get; set; } = 0.6f;

    /// Rubbing your own belly lays a hand on it for a few seconds.
    public bool ShowBellyRub { get; set; } = true;

    /// In labour, a newborn slides out with the pushes, drawn as a minion's model on this client only: which minion
    /// by its English name (empty: the default), and how big.
    public bool ShowNewborn { get; set; } = true;
    public string NewbornMinion { get; set; } = "";
    public float NewbornSize { get; set; } = 1f;

    /// With Slappy & Grabby, Corruption judges creampies itself: whether each hole takes them.
    public bool TakePussyCreampies { get; set; } = true;
    public bool TakeAssCreampies { get; set; } = true;

    /// After your climax, a picker for where it lands on your partner, or with Cummy on you alone.
    public bool ChooseClimaxLanding { get; set; } = true;

    /// With Cummy, a solo climax layers you through your own Cummy.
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

    /// Each character's backup code and when it was last stored, by content id. A character that isn't here has none.
    public System.Collections.Generic.Dictionary<string, BackupState> Backups { get; set; } = [];

    /// Whether this plugin is counted in the number of players online, and shown that number. Sends a nameless ping.
    public bool CountOnline { get; set; } = true;

    /// Each character's leaderboard choice, by content id. A character that isn't here, or hasn't joined, sends nothing.
    public System.Collections.Generic.Dictionary<string, BoardCharacter> Leaderboard { get; set; } = [];

    /// The newest changelog release this player has seen. Null before the changelog existed.
    public string? LastSeenChangelog { get; set; }

    /// The guided tour has been started once, so it doesn't start by itself again.
    public bool HasSeenTour { get; set; }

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
