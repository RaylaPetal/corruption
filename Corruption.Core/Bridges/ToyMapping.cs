namespace Corruption.Core;

/// What a toy follows. Both takes whichever is stronger: adding them up would sit at the limit for most of a scene.
public enum ToySource { Arousal, Movement, Both }

/// Whose side of a movement a toy follows.
public enum ToyDirection { Either, BeingEntered, Entering }

public enum ToyCurve { Gentle, Even, Strong }

public enum ToyClimax { Steady, Pulses }

/// One toy's settings, kept by its name. The defaults do what every toy did before there were any.
public sealed class ToySettings
{
    public bool Enabled { get; set; } = true;
    public ToySource Source { get; set; } = ToySource.Arousal;
    public ToyDirection Direction { get; set; } = ToyDirection.Either;
    public ToyCurve Curve { get; set; } = ToyCurve.Even;

    /// 0 to 1, under the overall maximum.
    public float Min { get; set; }
    public float Max { get; set; } = 1;
}

/// The scene as toys see it. Live is a verified scene that isn't paused or hidden.
public readonly record struct ToyInput(bool Live, double Arousal, ContactState Contact, DateTime? LastClimaxUtc, double Maximum,
    ToyClimax Climax = ToyClimax.Steady, bool Held = false);

/// How strong a toy should be, from 0 to 1. The movement and curve values are Entwine's, which were tuned on real toys.
public static class ToyMapping
{
    public const double BurstSeconds = 3;

    /// Strength of holding still, all the way in.
    public const double HoldStrength = 0.4;

    /// The speed that adds full strength, in shaft lengths a second.
    public const double FullSpeed = 1.5;

    /// Movement weaker than this is nothing.
    public const double Threshold = 0.02;

    private const double PulseSeconds = 0.6;
    private const double PulseLow = 0.2;

    /// The most this toy may ever run at.
    public static double Top(ToySettings toy, double maximum) => Math.Clamp(maximum, 0, 1) * Math.Clamp(toy.Max, 0f, 1f);

    public static double Target(DateTime now, in ToyInput input, ToySettings toy)
    {
        if (!toy.Enabled || input.Held) return 0;
        var top = Top(toy, input.Maximum);
        if (SinceClimax(now, input) is { } since)
            return input.Climax == ToyClimax.Steady ? top
                : top * (PulseLow + (1 - PulseLow) * (1 - Math.Cos(since / PulseSeconds * 2 * Math.PI)) / 2);
        if (!input.Live) return 0;

        var strength = Strength(input, toy);
        if (strength <= 0) return 0;
        var low = Math.Min(Math.Clamp(toy.Min, 0f, 1f) * Math.Clamp(input.Maximum, 0, 1), top);
        return low + (top - low) * Shape(strength, toy.Curve);
    }

    /// Whether this toy follows something quick right now, so it needs more than one update a second.
    public static bool IsFast(DateTime now, in ToyInput input, ToySettings toy)
        => SinceClimax(now, input) is not null ? input.Climax == ToyClimax.Pulses : toy.Source != ToySource.Arousal && input.Contact.Readable;

    /// A toy set to follow movement is using arousal instead, because these bodies have no bones to see movement by.
    /// That's different from no contact, which is meant to stop it.
    public static bool FallsBack(in ToyInput input, ToySettings toy) => toy.Source != ToySource.Arousal && !input.Contact.Readable;

    private static double? SinceClimax(DateTime now, in ToyInput input)
        => input.LastClimaxUtc is { } at && now >= at && (now - at).TotalSeconds is < BurstSeconds and var since ? since : null;

    private static double Strength(in ToyInput input, ToySettings toy)
    {
        var arousal = Math.Clamp(input.Arousal / 100, 0, 1);
        if (toy.Source == ToySource.Arousal || FallsBack(input, toy)) return arousal;
        var movement = Movement(input.Contact, toy.Direction);
        return toy.Source == ToySource.Both ? Math.Max(arousal, movement) : movement;
    }

    /// Deeper is stronger, and moving is stronger than holding still.
    public static double Movement(in ContactState state, ToyDirection direction)
    {
        if (state.Contact is not { } contact) return 0;
        if (direction == ToyDirection.BeingEntered && contact.Entering || direction == ToyDirection.Entering && !contact.Entering) return 0;
        var strength = Math.Min(1, Math.Clamp(contact.Depth, 0, 1) * HoldStrength + state.Speed / FullSpeed);
        return strength < Threshold ? 0 : strength;
    }

    private static double Shape(double value, ToyCurve curve) => curve switch
    {
        ToyCurve.Gentle => value * value,
        ToyCurve.Strong => Math.Sqrt(value),
        _ => value,
    };

    /// Names for devices in the order they connected: a second toy of the same name becomes "Name 2", so each keeps its
    /// own settings.
    public static IReadOnlyList<string> UniqueNames(IEnumerable<string> names)
    {
        var seen = new Dictionary<string, int>(StringComparer.Ordinal);
        var result = new List<string>();
        foreach (var name in names)
        {
            var count = seen[name] = seen.GetValueOrDefault(name) + 1;
            result.Add(count == 1 ? name : $"{name} {count}");
        }
        return result;
    }
}
