using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Buttplug.Client;
using Buttplug.Core.Messages;
using Corruption.Core;

namespace Corruption.Bridges;

/// Intiface Central over its WebSocket server, adapted from Oathbound. Intiface is a separate app, not a plugin. Every
/// call is fire-and-forget and fails closed: the UI polls the state rather than waiting.
public sealed class IntifaceService : IDisposable
{
    public const string DefaultAddress = "ws://127.0.0.1:12345";

    private readonly ButtplugClient client = new("Corruption");
    private CancellationTokenSource? connecting;

    public bool IsConnected => client.Connected;
    public bool IsConnecting { get; private set; }
    public string? LastError { get; private set; }

    /// Everything connected that can vibrate, each under a name of its own.
    public IReadOnlyList<(string Name, ButtplugClientDevice Device)> Toys
    {
        get
        {
            if (!IsConnected) return [];
            var devices = client.Devices.Where(d => d.GetFeaturesWithOutput(OutputType.Vibrate).Any()).OrderBy(d => d.Index).ToList();
            return ToyMapping.UniqueNames(devices.Select(d => d.Name)).Zip(devices).ToList();
        }
    }

    /// Goes up whenever everything is stopped, so a send that was on its way gives up instead of starting a toy again.
    private int stops;

    /// What each device still has to be told. Only the newest strength matters when a slow one falls behind.
    private readonly ConcurrentDictionary<uint, double> waiting = new();
    private readonly ConcurrentDictionary<uint, byte> sending = new();

    public void Connect(string address)
    {
        if (IsConnecting || IsConnected) return;
        IsConnecting = true;
        LastError = null;
        connecting = new CancellationTokenSource();
        _ = ConnectAsync(address, connecting.Token);
    }

    private async Task ConnectAsync(string address, CancellationToken token)
    {
        try
        {
            if (!Uri.TryCreate(address, UriKind.Absolute, out var uri))
            {
                LastError = "That isn't a valid address.";
                return;
            }
            await client.ConnectAsync(new ButtplugWebsocketConnector(uri), token);
            await client.StartScanningAsync(token);
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
            Plugin.Log.Warning($"Couldn't connect to Intiface Central: {ex.Message}");
        }
        finally
        {
            IsConnecting = false;
        }
    }

    public void Disconnect()
    {
        connecting?.Cancel();
        if (!IsConnected) return;
        StopAll();
        _ = DisconnectAsync();
    }

    private async Task DisconnectAsync()
    {
        try { await client.DisconnectAsync(); }
        catch (Exception ex) { Plugin.Log.Warning($"Error disconnecting from Intiface Central: {ex.Message}"); }
    }

    /// 0 to 1 on every vibrate feature of one device.
    public void Vibrate(ButtplugClientDevice device, double intensity)
    {
        if (!IsConnected) return;
        waiting[device.Index] = Math.Clamp(intensity, 0, 1);
        if (sending.TryAdd(device.Index, 0)) _ = SendAsync(device, Volatile.Read(ref stops));
    }

    private async Task SendAsync(ButtplugClientDevice device, int startedAt)
    {
        try
        {
            while (waiting.TryRemove(device.Index, out var intensity))
            {
                var command = new DeviceOutputCommand(OutputType.Vibrate, PercentOrSteps.FromPercent(intensity), null);
                foreach (var feature in device.GetFeaturesWithOutput(OutputType.Vibrate))
                {
                    if (Volatile.Read(ref stops) != startedAt) return;
                    await feature.RunOutputAsync(command, CancellationToken.None);
                }
            }
        }
        catch (Exception ex) { Plugin.Log.Warning($"Couldn't vibrate {device.Name}: {ex.Message}"); }
        finally
        {
            sending.TryRemove(device.Index, out _);
            // One that came in as the loop ended, which could be the one that stops the toy.
            if (waiting.TryGetValue(device.Index, out var left)) Vibrate(device, left);
        }
    }

    /// The protocol's own stop for every device.
    public void StopAll()
    {
        Interlocked.Increment(ref stops);
        waiting.Clear();
        if (!IsConnected) return;
        _ = StopAllAsync();
    }

    private async Task StopAllAsync()
    {
        try { await client.StopAllDevicesAsync(CancellationToken.None); }
        catch (Exception ex) { Plugin.Log.Warning($"Couldn't stop devices: {ex.Message}"); }
    }

    public void Dispose()
    {
        connecting?.Cancel();
        StopAll();
        client.Dispose();
    }
}
