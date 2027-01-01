using System;
using System.Collections.Generic;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using Dalamud.Plugin.Ipc.Exceptions;

namespace Corruption.Ipc;

/// Typed access to the Slappy & Grabby call gates Corruption uses (github.com/CandyAppleUwU/SlappyGrabby, plugin API 2).
/// Written from the gates' names and shapes; nothing is copied from Slappy. While Slappy isn't loaded, or a gate has
/// another shape, every call returns its safe value instead of throwing. Slappy answers other threads than the
/// framework's with those same safe values, so call from the framework thread.
public sealed class SlappyIpc : IDisposable
{
    /// What <see cref="HeartState"/> says the heart can do now.
    public const int CanClimax = 1;
    public const int CanCum = 2;
    /// Clean up is offered: there's fluid on the player.
    public const int Dirty = 4;
    /// Push out is offered: one of the player's holes is filled.
    public const int Filled = 8;

    /// Slappy's link spots.
    public const int SpotPussy = 0;
    public const int SpotAnus = 1;
    public const int SpotOral = 2;

    /// <see cref="StartLink"/>'s answer while Slappy isn't loaded.
    public const string Unavailable = "Slappy & Grabby isn't loaded.";

    private const string Prefix = "GrabbySlappy.";

    private readonly ICallGateSubscriber<int> apiVersion;
    private readonly ICallGateSubscriber<bool> isEnabled;
    private readonly ICallGateSubscriber<bool> dpsIsOn;
    private readonly ICallGateSubscriber<int> heartState;
    private readonly ICallGateSubscriber<int, bool> heartPress;
    private readonly ICallGateSubscriber<int, int, bool, bool, string> liveStart;
    private readonly ICallGateSubscriber<int, int, bool, bool> liveEnd;
    private readonly ICallGateSubscriber<List<(int, int, int, bool)>> livePairs;
    private readonly ICallGateSubscriber<int, int, int, object> liveCame;
    private Action<int, int, int>? onCame;

    public SlappyIpc(IDalamudPluginInterface pi)
    {
        apiVersion = pi.GetIpcSubscriber<int>(Prefix + "Api.Version");
        isEnabled = pi.GetIpcSubscriber<bool>(Prefix + "IsEnabled");
        dpsIsOn = pi.GetIpcSubscriber<bool>(Prefix + "Dps.IsOn");
        heartState = pi.GetIpcSubscriber<int>(Prefix + "Heart.State");
        heartPress = pi.GetIpcSubscriber<int, bool>(Prefix + "Heart.Press");
        liveStart = pi.GetIpcSubscriber<int, int, bool, bool, string>(Prefix + "Dps.Live.Start");
        liveEnd = pi.GetIpcSubscriber<int, int, bool, bool>(Prefix + "Dps.Live.End");
        livePairs = pi.GetIpcSubscriber<List<(int, int, int, bool)>>(Prefix + "Dps.Live.Pairs");
        liveCame = pi.GetIpcSubscriber<int, int, int, object>(Prefix + "Dps.Live.Came");
    }

    private static T Call<T>(Func<T> call, T unavailable)
    {
        try { return call(); }
        catch (IpcNotReadyError) { return unavailable; }
        catch (IpcTypeMismatchError) { return unavailable; }
    }

    /// From Slappy 0.2.83: hears each time somebody comes inside, as who came, in whom and at which spot, by object
    /// table index. An older Slappy never says anything, and listening to it does no harm. One listener; it is let go
    /// in <see cref="Dispose"/>. Slappy may call from any thread.
    public void ListenForCame(Action<int, int, int> heard)
    {
        if (onCame is not null) return;
        onCame = heard;
        liveCame.Subscribe(onCame);
    }

    public void Dispose()
    {
        if (onCame is null) return;
        liveCame.Unsubscribe(onCame);
        onCame = null;
    }

    /// Slappy's plugin API version, or 0 while it isn't loaded.
    public int ApiVersion() => Call(() => apiVersion.InvokeFunc(), 0);

    /// Slappy is switched on for the player.
    public bool IsEnabled() => Call(() => isEnabled.InvokeFunc(), false);

    /// Slappy's links ("DPS") are switched on for the player.
    public bool LinksOn() => Call(() => dpsIsOn.InvokeFunc(), false);

    /// What the player's heart can do now, as bits (<see cref="CanClimax"/> and the others). Slappy only works it out
    /// while it's asked every few seconds, so the first answer after a pause is 0. Always 0 in GPose.
    public int HeartState() => Call(() => heartState.InvokeFunc(), 0);

    /// Presses the player's climax heart, as a click would on Slappy's next frame. True only means it was queued.
    public bool PressClimax() => Call(() => heartPress.InvokeFunc(0), false);

    /// Presses the heart's Cum button, which is Squirt for a pussy. True only means it was queued.
    public bool PressCum() => Call(() => heartPress.InvokeFunc(1), false);

    /// Starts a link between the player and the Slappy pair at that object table index: the player's into theirs, or
    /// theirs into the player's with <paramref name="receive"/>. The partner is asked by their own Slappy permission;
    /// with <paramref name="ask"/> the player is asked too. Empty when it started or was asked for, otherwise why not.
    public string StartLink(int partner, int spot, bool receive, bool ask)
        => Call(() => liveStart.InvokeFunc(partner, spot, receive, ask), Unavailable);

    /// Ends that one link. False when it wasn't going.
    public bool EndLink(int partner, int spot, bool receive) => Call(() => liveEnd.InvokeFunc(partner, spot, receive), false);

    /// Every link going with the player in it, by object table index. Mine: started here, by hand or by a plugin.
    public List<(int Giver, int Receiver, int Spot, bool Mine)> Links()
        => Call(() => livePairs.InvokeFunc(), []).ConvertAll(p => (p.Item1, p.Item2, p.Item3, p.Item4));
}
