using System.Globalization;

namespace Corruption.Core;

/// What a player is saying to their scene partner about finishing together. Run means a countdown is on, which is also how
/// an ask is accepted.
public enum SignalState { None, Ask, Run, No, Off }

/// The sixth tag: signals for one scene partner, named only by a hash. Ask numbers each countdown, so an old tag seen again
/// isn't taken for a new one.
public readonly record struct SignalTag(string TargetHash, bool Close, SignalState State, int Ask, int Seconds)
{
    public const string Key = "CorruptionSignal";
    private const string Version = "F1";
    public const int MaxAsk = 9999;

    public string Format()
        => string.Create(CultureInfo.InvariantCulture, $"{Version}|{TargetHash}|{(Close ? 1 : 0)}|{Letter(State)}|{Ask}|{Seconds}");

    /// Null for anything that isn't well formed for this version, or says something this version doesn't know.
    public static SignalTag? Parse(string? text)
    {
        if (text?.Split('|') is not [Version, var hash, var close, var letter, var number, var length]) return null;
        if (close is not ("0" or "1") || !BondHashes.IsHash(hash) || StateOf(letter) is not { } state) return null;
        if (!int.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out var ask) || ask > MaxAsk) return null;
        if (!int.TryParse(length, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds) || seconds > 60) return null;
        if (state != SignalState.None && !FinishPlan.Lengths.Contains(seconds)) return null;
        return new SignalTag(hash, close == "1", state, ask, seconds);
    }

    private static string Letter(SignalState state) => state switch
    {
        SignalState.Ask => "a",
        SignalState.Run => "r",
        SignalState.No => "n",
        SignalState.Off => "o",
        _ => "-",
    };

    private static SignalState? StateOf(string letter) => letter switch
    {
        "-" => SignalState.None,
        "a" => SignalState.Ask,
        "r" => SignalState.Run,
        "n" => SignalState.No,
        "o" => SignalState.Off,
        _ => null,
    };
}
