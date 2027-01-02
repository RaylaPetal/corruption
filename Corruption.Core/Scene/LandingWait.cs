namespace Corruption.Core;

/// Where a partner's climax would land without a choice, measured when it was credited. Hole is null for outside; Parts
/// is null when the bones couldn't be read. Body is the giver's body tag then, null for a client without one.
public sealed record Landing(string? Hole, IReadOnlyList<string>? Parts, bool FullBody, BodyTag? Body = null);

/// A partner's climax ready to land. Spot is their chosen place, or null for the fallback.
public sealed record LandingDue(PeerRecord Giver, Landing Fallback, string? Spot);

/// The receiver's side: a partner's credited climax waits here for its landing tag, then lands once.
public sealed class LandingWait
{
    /// No landing tag in this long means a client without the picker.
    public static readonly TimeSpan TagWithin = TimeSpan.FromSeconds(5);

    /// The picker's 10 seconds, and room for both tags to travel.
    public static readonly TimeSpan ChoiceWithin = TimeSpan.FromSeconds(20);

    private sealed record Waiting(PeerRecord Giver, int Count, Landing Fallback, DateTime Since);

    private readonly Dictionary<string, Waiting> waiting = new(StringComparer.OrdinalIgnoreCase);

    public int Count => waiting.Count;

    /// A credited climax. One still waiting from the same partner lands by itself first, so none is lost.
    public LandingDue? Expect(DateTime now, PeerRecord giver, int count, Landing fallback)
    {
        var older = waiting.Remove(giver.Key, out var old) ? new LandingDue(old.Giver, old.Fallback, null) : null;
        waiting[giver.Key] = new Waiting(giver, count, fallback, now);
        return older;
    }

    /// Once a sample, after climaxes are credited. <paramref name="tagOf"/> gives a giver's landing tag when it names this
    /// character, otherwise null.
    public IReadOnlyList<LandingDue> Update(DateTime now, Func<string, LandingTag?> tagOf)
    {
        List<LandingDue>? due = null;
        foreach (var (key, wait) in waiting.ToList())
        {
            var tag = tagOf(key);
            var current = tag is { } t && t.Count == wait.Count ? t : (LandingTag?)null;
            string? spot = null;
            var lands = false;
            if (current is { Spot: var chosen } && chosen != LandingTag.Choosing)
            {
                lands = true;
                spot = chosen == LandingTag.ByItself ? null : chosen;
            }
            // A newer climax's tag means this one's choice isn't coming.
            else if (tag is { } newer && newer.Count > wait.Count) lands = true;
            else if (current is null && now - wait.Since >= TagWithin) lands = true;
            else if (now - wait.Since >= ChoiceWithin) lands = true;
            if (!lands) continue;
            waiting.Remove(key);
            (due ??= []).Add(new LandingDue(wait.Giver, wait.Fallback, spot));
        }
        return due ?? (IReadOnlyList<LandingDue>)[];
    }

    /// That partner's climax has landed another way, so it waits for nothing more.
    public void Forget(string giverKey) => waiting.Remove(giverKey);

    public void Clear() => waiting.Clear();
}
