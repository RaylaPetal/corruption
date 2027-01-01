using System;
using System.Collections.Generic;
using System.Linq;
using Dalamud.Plugin.Ipc;

namespace Corruption.Bridges;

/// One of the player's Customize+ profiles, as Customize+ lists it.
public readonly record struct CustomizeProfile(Guid Id, string Name, string Path, bool Enabled);

/// The Customize+ call gates the pregnancy belly uses (github.com/Aether-Tools/CustomizePlus, plugin API 6): listing
/// the player's profiles and switching one on or off by its id. Written from the gates' names and shapes. While
/// Customize+ isn't loaded, or has another API, every call returns its safe value instead of throwing.
public sealed class CustomizePlusIpc
{
    /// The API these shapes belong to. A breaking change bumps it, and then nothing here is called.
    private const int ApiBreaking = 6;

    /// Customize+'s answer for "done".
    private const int Success = 0;

    private readonly ICallGateSubscriber<(int, int)> apiVersion;
    private readonly ICallGateSubscriber<bool> isValid;
    private readonly ICallGateSubscriber<IList<(Guid, string, string, List<(string, ushort, byte, ushort)>, int, bool)>> getList;
    private readonly ICallGateSubscriber<Guid, int> enable;
    private readonly ICallGateSubscriber<Guid, int> disable;

    public CustomizePlusIpc()
    {
        var pi = Plugin.PluginInterface;
        apiVersion = pi.GetIpcSubscriber<(int, int)>("CustomizePlus.General.GetApiVersion");
        isValid = pi.GetIpcSubscriber<bool>("CustomizePlus.General.IsValid");
        getList = pi.GetIpcSubscriber<IList<(Guid, string, string, List<(string, ushort, byte, ushort)>, int, bool)>>("CustomizePlus.Profile.GetList");
        enable = pi.GetIpcSubscriber<Guid, int>("CustomizePlus.Profile.EnableByUniqueId");
        disable = pi.GetIpcSubscriber<Guid, int>("CustomizePlus.Profile.DisableByUniqueId");
    }

    private static T Call<T>(Func<T> call, T unavailable)
    {
        try { return call(); }
        catch (Exception) { return unavailable; }
    }

    /// Customize+ is loaded, working, and speaks the API this was written for.
    public bool IsAvailable => Call(() => apiVersion.InvokeFunc().Item1 == ApiBreaking && isValid.InvokeFunc(), false);

    /// What's wrong, for Settings. Null when it's available.
    public string? Problem
    {
        get
        {
            var version = Call(() => apiVersion.InvokeFunc(), (0, 0));
            if (version.Item1 == 0) return "Customize+ isn't installed or loaded.";
            if (version.Item1 != ApiBreaking) return $"This Customize+ has plugin API {version.Item1}, and Corruption knows {ApiBreaking}.";
            return Call(() => isValid.InvokeFunc(), false) ? null : "Customize+ reports that it isn't working.";
        }
    }

    /// The player's own profiles, by name. Empty while Customize+ isn't available.
    public List<CustomizeProfile> Profiles()
        => Call(() => getList.InvokeFunc().Select(p => new CustomizeProfile(p.Item1, p.Item2, p.Item3, p.Item6))
            .OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList(), []);

    /// Switches a profile on. True when Customize+ said it did.
    public bool Enable(Guid id) => Call(() => enable.InvokeFunc(id), -1) == Success;

    /// Switches a profile off. True when Customize+ said it did.
    public bool Disable(Guid id) => Call(() => disable.InvokeFunc(id), -1) == Success;
}
