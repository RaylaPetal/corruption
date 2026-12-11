namespace Corruption.Core;

/// When to send one toy its next strength. Every toy has its own.
public sealed class ToyController
{
    public const double MinChange = 0.02;

    /// Between sends while a toy follows arousal.
    public const double MinGapSeconds = 1;

    /// Between sends while it follows movement, or pulses.
    public const double FastGapSeconds = 0.1;

    private double sent;
    private DateTime lastSent = DateTime.MinValue;

    /// What the toy was last told.
    public double Current => sent;

    /// The strength to send now, if any. Stopping always goes at once, and so does reaching <paramref name="top"/> on a
    /// slow toy, such as at the start of a burst. Anything else waits for a change of at least 2 points and its turn.
    public double? Update(DateTime now, double target, double top, bool fast = false)
    {
        if (target == sent) return null;
        var immediate = target == 0 || !fast && target >= top && target > sent;
        if (!immediate)
        {
            if (Math.Abs(target - sent) < MinChange) return null;
            if ((now - lastSent).TotalSeconds < (fast ? FastGapSeconds : MinGapSeconds)) return null;
        }
        sent = target;
        lastSent = now;
        return target;
    }

    /// The toy was stopped directly, such as by the safeword.
    public void Stopped() => sent = 0;
}
