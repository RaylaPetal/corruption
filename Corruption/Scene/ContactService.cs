using System;
using System.Diagnostics;
using Corruption.Core;
using Corruption.Game;
using Dalamud.Game.ClientState.Objects.SubKinds;

namespace Corruption.Scene;

/// Follows contact with the scene partner from both skeletons, 20 times a second during a verified duo scene and never
/// otherwise. Only read here: nothing about it leaves this client.
public sealed class ContactService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(50);

    private readonly ContactTracker tracker = new();
    private readonly LiveBones own = new();
    private readonly LiveBones theirs = new();
    private DateTime next = DateTime.MinValue;
    private uint partnerId;

    /// The scene partner's entity id, from the last sample, or 0 when there's no verified scene with one.
    public uint PartnerId
    {
        get => partnerId;
        set
        {
            if (partnerId == value) return;
            partnerId = value;
            tracker.Reset();
        }
    }

    public ContactState State => tracker.State;

    /// What one reading costs, averaged, for the Debug page.
    public double AverageMilliseconds { get; private set; }

    public void Update(DateTime now, SceneEngine engine)
    {
        if (partnerId == 0 || !engine.IsVerified || engine.IsSolo)
        {
            if (tracker.State != ContactState.None) tracker.Reset();
            return;
        }
        if (now < next) return;
        next = now + Interval;

        var started = Stopwatch.GetTimestamp();
        if (Plugin.ObjectTable.LocalPlayer is { } me && Plugin.ObjectTable.SearchByEntityId(partnerId) is IPlayerCharacter partner
            && engine.Status.Partner is { } record && own.Read(me, now) && theirs.Read(partner, now))
        {
            var (contact, readable) = ContactAim.Between(own.Lookup, engine.Save.OwnAnatomy, theirs.Lookup, engine.BodyOf(record)?.Anatomy ?? Anatomy.NotSet);
            // A Slappy link says who is in whom, and Slappy bends the shaft there: measured its way, ahead of the bones' own
            // test. Where these bodies have no bones to measure by, the link's word still stands, with no depth.
            if (ContactAim.LinkedOrKnown(own.Lookup, theirs.Lookup, engine.LinkedOpenings(record)) is { } linked) (contact, readable) = (linked, true);
            tracker.Update(now, contact, readable);
        }
        // Not drawn right now. A link still says who is in whom; otherwise no contact, but the bodies may well be
        // readable again in a moment.
        else tracker.Update(now, engine.Status.Partner is { } linkedTo ? ContactAim.LinkedOrKnown(null, null, engine.LinkedOpenings(linkedTo)) : null);
        AverageMilliseconds += (Stopwatch.GetElapsedTime(started).TotalMilliseconds - AverageMilliseconds) * 0.05;
    }
}
