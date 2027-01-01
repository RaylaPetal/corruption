using System;
using System.Linq;
using Corruption.Core;

namespace Corruption.Bridges;

/// Keeps the Customize+ profile of the current trimester switched on, and switches it off again when the trimester
/// or the pregnancy ends. Only a profile Corruption switched on is ever switched off: one the player already had on
/// is left as it was. What was switched on is kept in the save, so it is still taken off after a reload.
public sealed class BellyProfileService(CustomizePlusIpc customize)
{
    private static readonly TimeSpan RetryEvery = TimeSpan.FromSeconds(5);

    private DateTime nextTry = DateTime.MinValue;

    /// The profile last dealt with, so nothing is asked of Customize+ until what's wanted changes.
    private string? settled;
    private bool settledOnce;

    /// The profile on now because of Corruption, for Settings. Null for none.
    public string? AppliedName { get; private set; }

    /// Why the last change didn't go through, or null.
    public string? Problem { get; private set; }

    /// A profile is wanted now and Customize+ shows it, so the belly isn't also drawn on the bones. One that is gone
    /// or wouldn't switch on shows nothing, and the growing belly stands in.
    public bool Shows(BellyProfile? wanted) => wanted is not null && Problem is null && customize.IsAvailable;

    /// Each sample. True when the save changed and should be written.
    public bool Update(DateTime now, PregnancyState p, BellyProfile? wanted)
    {
        var want = wanted?.Id;
        if (settledOnce && want == settled && (want is null ? p.AppliedBellyProfile is null : true)) return false;
        if (now < nextTry) return false;
        nextTry = now + RetryEvery;
        if (!customize.IsAvailable)
        {
            Problem = want is null && p.AppliedBellyProfile is null ? null : customize.Problem;
            return false;
        }

        var changed = false;
        // The profile of the trimester before, or of a pregnancy that ended.
        if (p.AppliedBellyProfile is { } old && old != want)
        {
            if (Guid.TryParse(old, out var oldId) && !customize.Disable(oldId) && customize.Profiles().Any(x => x.Id == oldId))
            {
                Problem = "Customize+ didn't switch the last trimester's profile off.";
                return false;
            }
            p.AppliedBellyProfile = null;
            AppliedName = null;
            changed = true;
        }
        if (wanted is not null && p.AppliedBellyProfile != want)
        {
            if (!Guid.TryParse(want, out var id) || customize.Profiles().FirstOrDefault(x => x.Id == id) is not { Name: not null } profile)
            {
                Problem = $"The Customize+ profile \"{wanted.Name}\" is gone. Choose another in Settings > Pregnancy.";
                return changed;
            }
            // Already on by the player's own hand: it shows, and stays theirs to switch off.
            if (!profile.Enabled)
            {
                if (!customize.Enable(id))
                {
                    Problem = $"Customize+ didn't switch \"{profile.Name}\" on.";
                    return changed;
                }
                p.AppliedBellyProfile = want;
                changed = true;
                Plugin.Log.Debug($"Customize+: switched on \"{profile.Name}\" for this trimester.");
            }
        }
        AppliedName = wanted?.Name;
        Problem = null;
        settled = want;
        settledOnce = true;
        return changed;
    }
}
