namespace Corruption.Core;

/// Contact over one scene tick. Counted is false when there was none for at least half of it.
/// <param name="Opening">The one used for most of it.</param>
public readonly record struct ContactTick(bool Counted, string? Opening, double Strokes, double Depth)
{
    /// An average rhythm this high is fast, and an average depth this high is deep, for goals.
    public const double FastStrokes = 60;
    public const double DeepDepth = 0.8;

    /// An average of equal values can come out a hair under them.
    private const double Rounding = 1e-6;

    public bool IsFast => Counted && Strokes >= FastStrokes - Rounding;
    public bool IsDeep => Counted && Depth >= DeepDepth - Rounding;
}

/// Adds up the once-a-second contact samples of a tick, so one quick second can't decide the other nine.
public sealed class ContactTally
{
    private readonly Dictionary<string, int> openings = [];
    private int samples;
    private int touching;
    private double strokes;
    private double depth;

    public void Add(in ContactState state)
    {
        samples++;
        if (state.Contact is not { } contact) return;
        touching++;
        strokes += state.Strokes;
        depth += contact.Depth;
        openings[contact.Opening] = openings.GetValueOrDefault(contact.Opening) + 1;
    }

    public void Reset()
    {
        openings.Clear();
        samples = touching = 0;
        strokes = depth = 0;
    }

    /// The tick so far, starting the next one.
    public ContactTick Take()
    {
        var tick = touching > 0 && touching * 2 >= samples
            ? new ContactTick(true, openings.MaxBy(o => o.Value).Key, strokes / touching, depth / touching)
            : default;
        Reset();
        return tick;
    }
}

public static class Rhythm
{
    /// What a tick's rhythm does to arousal: never less than 1, so a slow scene loses nothing.
    public static double ArousalFactor(in ContactTick tick, Balance b)
    {
        if (!tick.Counted || b.RhythmFull <= b.RhythmFrom) return 1;
        var share = Math.Clamp((tick.Strokes - b.RhythmFrom) / (b.RhythmFull - b.RhythmFrom), 0, 1);
        return 1 + (Math.Max(1, b.RhythmArousalFactor) - 1) * share;
    }
}
