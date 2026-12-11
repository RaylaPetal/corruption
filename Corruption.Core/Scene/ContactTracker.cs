namespace Corruption.Core;

/// Contact over time. Strokes is the rhythm in strokes a minute, Speed how fast the depth is changing in shaft lengths a
/// second. Readable is false when the bodies have no bones to see contact by, which isn't the same as there being none.
public readonly record struct ContactState(Contact? Contact, double Strokes, double Speed, bool Readable)
{
    public static readonly ContactState None = new(null, 0, 0, true);
    public static readonly ContactState Unreadable = new(null, 0, 0, false);
}

/// Turns a stream of depth readings into a rhythm. A turn is where the depth stops rising or falling, counted once it has
/// moved back by a real amount, so idle sway doesn't count. Times come in as arguments.
public sealed class ContactTracker
{
    /// How far the depth has to swing to count, as a fraction of the shaft.
    public const double MinSwing = 0.15;

    /// How far back the rhythm looks.
    public static readonly TimeSpan Window = TimeSpan.FromSeconds(5);

    /// Contact missing for less than this, such as a bone read that failed, changes nothing.
    public static readonly TimeSpan Gap = TimeSpan.FromSeconds(0.5);

    /// How quickly Speed follows the movement.
    private const double SpeedSeconds = 0.12;

    private readonly Queue<DateTime> turns = new();
    private (bool Entering, string Opening)? current;
    private DateTime lastSeen;
    private double lastDepth;
    private double speed;

    /// 1 while the depth rises, -1 while it falls, 0 before either is known.
    private int direction;
    private double low, high;
    private DateTime lowAt, highAt;

    public ContactState State { get; private set; } = ContactState.None;

    public void Reset()
    {
        turns.Clear();
        current = null;
        speed = 0;
        direction = 0;
        State = ContactState.None;
    }

    public ContactState Update(DateTime now, Contact? contact, bool readable = true)
    {
        if (contact is not { } c)
        {
            if (current is not null && now - lastSeen < Gap) return State;
            Reset();
            return State = readable ? ContactState.None : ContactState.Unreadable;
        }

        if (current != (c.Entering, c.Opening))
        {
            Reset();
            current = (c.Entering, c.Opening);
            (low, high, lowAt, highAt) = (c.Depth, c.Depth, now, now);
        }
        else
        {
            var seconds = (now - lastSeen).TotalSeconds;
            if (seconds > 0)
            {
                var moved = Math.Abs(c.Depth - lastDepth) / seconds;
                speed += (moved - speed) * (1 - Math.Exp(-seconds / SpeedSeconds));
            }
            NoteTurn(now, c.Depth);
        }
        lastSeen = now;
        lastDepth = c.Depth;
        return State = new ContactState(c, Strokes(now), speed, true);
    }

    private void NoteTurn(DateTime now, double depth)
    {
        if (depth <= low) (low, lowAt) = (depth, now);
        if (depth >= high) (high, highAt) = (depth, now);

        if (direction >= 0 && high - depth >= MinSwing)
        {
            if (direction > 0) turns.Enqueue(highAt);
            direction = -1;
            (low, lowAt) = (depth, now);
        }
        else if (direction <= 0 && depth - low >= MinSwing)
        {
            if (direction < 0) turns.Enqueue(lowAt);
            direction = 1;
            (high, highAt) = (depth, now);
        }
    }

    /// Two turns make a stroke, in and out. From the time between turns rather than their number, so the answer doesn't
    /// jump in steps. When the next turn is well overdue, the movement has slowed or stopped, so the wait counts too.
    private double Strokes(DateTime now)
    {
        // Two turns are always kept while the movement goes on, or a slow pace would have nothing to be measured from.
        while (turns.Count > 2 && now - turns.Peek() > Window) turns.Dequeue();
        if (turns.Count < 2) return 0;
        var first = turns.Peek();
        var last = turns.Last();
        if (now - last > Window) return 0;
        var between = (last - first).TotalSeconds / (turns.Count - 1);
        if (between <= 0) return 0;
        if ((now - last).TotalSeconds > between * 2) between = (now - first).TotalSeconds / (turns.Count - 1);
        return 30 / between;
    }
}
