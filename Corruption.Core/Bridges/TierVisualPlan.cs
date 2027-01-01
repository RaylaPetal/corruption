namespace Corruption.Core;

public enum VisualKind { Glamourer, Penumbra }

/// A look chosen for a tier or a pregnancy: a Glamourer design, or a Penumbra mod with one option per group. A slot
/// can hold several at once, one design and any number of mods: the first is this one and the rest are in More.
public sealed class TierVisual
{
    public VisualKind Kind { get; set; }

    public Guid DesignId { get; set; }

    public string ModDirectory { get; set; } = "";

    /// What to show for the choice.
    public string Name { get; set; } = "";

    /// Group name to option name.
    public Dictionary<string, string> Options { get; set; } = [];

    /// The others applied with this one. Only the first of a slot has any; empty in saves from before sets.
    public List<TierVisual> More { get; set; } = [];

    /// Two choices that apply the same look: the same parts in the same order.
    public bool SameAs(TierVisual? other)
    {
        if (other is null) return false;
        var (mine, theirs) = (VisualSet.Parts(this), VisualSet.Parts(other));
        return mine.Count == theirs.Count && mine.Zip(theirs).All(p => p.First.SamePart(p.Second));
    }

    /// This one alone, whatever else is with it.
    public bool SamePart(TierVisual other)
        => other.Kind == Kind && other.DesignId == DesignId
        && string.Equals(other.ModDirectory, ModDirectory, StringComparison.Ordinal)
        && other.Options.Count == Options.Count && other.Options.All(kv => Options.TryGetValue(kv.Key, out var v) && v == kv.Value);
}

/// A slot's visuals as a set: at most one Glamourer design, and any number of Penumbra mods, each once.
public static class VisualSet
{
    /// Every part of a slot's choice, the design first. Empty for none.
    public static IReadOnlyList<TierVisual> Parts(TierVisual? first)
    {
        if (first is null) return [];
        var all = new List<TierVisual> { first };
        all.AddRange(first.More);
        return [.. all.Where(p => p.Kind == VisualKind.Glamourer).Take(1), .. all.Where(p => p.Kind == VisualKind.Penumbra).DistinctBy(p => p.ModDirectory, StringComparer.Ordinal)];
    }

    /// The parts as one choice to store, or null for none. The parts are copied, so the stored set is a new object.
    public static TierVisual? Of(IEnumerable<TierVisual> parts)
    {
        var copies = parts.Select(Alone).ToList();
        if (copies.Count == 0) return null;
        copies[0].More = copies.Skip(1).ToList();
        return copies[0];
    }

    /// A copy of one part, without the others.
    public static TierVisual Alone(TierVisual part) => new()
    {
        Kind = part.Kind, DesignId = part.DesignId, ModDirectory = part.ModDirectory, Name = part.Name,
        Options = new Dictionary<string, string>(part.Options),
    };

    public static TierVisual? Design(TierVisual? set) => Parts(set).FirstOrDefault(p => p.Kind == VisualKind.Glamourer);

    public static IReadOnlyList<TierVisual> Mods(TierVisual? set) => [.. Parts(set).Where(p => p.Kind == VisualKind.Penumbra)];

    /// The set with this design in place of any it had, or with none for null. The mods stay.
    public static TierVisual? WithDesign(TierVisual? set, TierVisual? design)
        => Of(design is null ? Mods(set) : [design, .. Mods(set)]);

    /// The set with this mod added, or put in place of the same mod with other options.
    public static TierVisual? WithMod(TierVisual? set, TierVisual mod)
    {
        var parts = Parts(set).ToList();
        var at = parts.FindIndex(p => p.Kind == VisualKind.Penumbra && string.Equals(p.ModDirectory, mod.ModDirectory, StringComparison.Ordinal));
        if (at >= 0) parts[at] = mod;
        else parts.Add(mod);
        return Of(parts);
    }

    public static TierVisual? WithoutMod(TierVisual? set, string directory)
        => Of(Parts(set).Where(p => p.Kind != VisualKind.Penumbra || !string.Equals(p.ModDirectory, directory, StringComparison.Ordinal)));

    /// What a slot holds, for showing: "Design: A + Mod: B (Large) + Mod: C".
    public static string Describe(TierVisual? set)
    {
        var parts = Parts(set);
        return parts.Count == 0 ? "Nothing" : string.Join(" + ", parts.Select(p =>
            $"{(p.Kind == VisualKind.Glamourer ? "Design" : "Mod")}: {p.Name}{(p.Options.Count == 0 ? "" : $" ({string.Join(", ", p.Options.Values)})")}"));
    }
}

public static class TierVisualPlan
{
    /// The visual that should be on the character now, or null for none: the current tier's choice, unless there's no
    /// setup, the tier is Pure, or the player is paused with removal on.
    public static TierVisual? Wanted(CharacterSave save, bool removeWhilePaused)
    {
        if (save.Setup is null || (save.Paused && removeWhilePaused)) return null;
        var tier = Progression.TierOf(save.Level);
        if (tier == Tier.Pure) return null;
        return save.TierVisuals.TryGetValue(tier.ToString(), out var visual) ? visual : null;
    }
}

public static class PregnancyVisualPlan
{
    /// The trimesters, as keys: what a Customize+ profile is chosen for. A look per trimester used to be stored under
    /// these beside the belly; one still in a save is left there and no longer applied.
    public static readonly IReadOnlyList<string> Keys = ["First", "Second", "Third"];

    /// Where the whole-pregnancy belly from the Pregnancy settings is stored.
    public const string BellyKey = "Belly";

    /// The belly, while pregnant and confirmed, unless paused with removal on. Null when it doesn't apply.
    public static TierVisual? Wanted(CharacterSave save, DateTime now, bool removeWhilePaused)
    {
        if (TrimesterOf(save, now, removeWhilePaused) is null) return null;
        return save.Pregnancy.Visuals.TryGetValue(BellyKey, out var belly) ? belly : null;
    }

    /// The trimester a look is shown for now, 1 to 3: confirmed and pregnant, and not paused with removal on.
    public static int? TrimesterOf(CharacterSave save, DateTime now, bool removeWhilePaused)
    {
        if (save.Setup is null || (save.Paused && removeWhilePaused)) return null;
        var stage = PregnancyBook.ShownStage(save.Pregnancy, now);
        return stage is PregnancyStage.First or PregnancyStage.Second or PregnancyStage.Third ? (int)stage : null;
    }
}

/// A Customize+ profile chosen for a trimester: its id there, and its name as it was when chosen.
public sealed record BellyProfile(string Id, string Name);

public static class BellyProfilePlan
{
    /// The Customize+ profile to have switched on now: the current trimester's. Null for none, which is also what a
    /// trimester with no profile chosen gives.
    public static BellyProfile? Wanted(CharacterSave save, DateTime now, bool removeWhilePaused)
    {
        if (PregnancyVisualPlan.TrimesterOf(save, now, removeWhilePaused) is not { } trimester) return null;
        return save.Pregnancy.BellyProfiles.TryGetValue(PregnancyVisualPlan.Keys[trimester - 1], out var profile) ? profile : null;
    }
}
