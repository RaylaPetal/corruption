namespace Corruption.Core;

/// What an optional key can do. Each does exactly what its command does.
public enum QuickAction { Climax, Close, Hud, MainWindow, ClearScreen }

/// A key with any of the modifiers. Key is a Windows virtual key code, 0 for none.
public sealed record KeyCombo
{
    public int Key { get; init; }
    public bool Ctrl { get; init; }
    public bool Shift { get; init; }
    public bool Alt { get; init; }

    public bool IsSet => Key != 0;

    /// Held with at least its modifiers. The safeword works this way, so an extra finger on Shift can't stop it working.
    public bool IsHeld(KeysDown keys) => IsSet && keys.IsDown(Key) && (!Ctrl || keys.Ctrl) && (!Shift || keys.Shift) && (!Alt || keys.Alt);

    /// Held with its modifiers and no others, so F8 doesn't also answer to Ctrl+F8.
    public bool IsHeldExactly(KeysDown keys) => IsHeld(keys) && Ctrl == keys.Ctrl && Shift == keys.Shift && Alt == keys.Alt;

    /// Whether pressing <paramref name="other"/> would press this one as well, by IsHeld's rule.
    public bool IsPressedBy(KeyCombo other)
        => IsSet && Key == other.Key && (!Ctrl || other.Ctrl) && (!Shift || other.Shift) && (!Alt || other.Alt);
}

/// The keyboard at one moment.
public readonly record struct KeysDown(bool Ctrl, bool Shift, bool Alt, Func<int, bool> IsDown);

/// Turns held keys into single presses.
public sealed class KeyWatcher
{
    private bool safewordHeld;
    private readonly HashSet<QuickAction> held = [];

    /// Once a frame. <paramref name="typing"/> blocks every action but the safeword, which always has to work. A key
    /// that went down while typing doesn't count afterward either, until it's let go.
    public (bool Safeword, IReadOnlyList<QuickAction> Actions) Update(KeysDown keys, KeyCombo safeword,
        IReadOnlyDictionary<QuickAction, KeyCombo> actions, bool typing)
    {
        var stop = safeword.IsHeld(keys);
        var stopPressed = stop && !safewordHeld;
        safewordHeld = stop;

        List<QuickAction>? pressed = null;
        foreach (var (action, combo) in actions)
        {
            if (!combo.IsHeldExactly(keys)) held.Remove(action);
            else if (held.Add(action) && !typing) (pressed ??= []).Add(action);
        }
        return (stopPressed, pressed ?? (IReadOnlyList<QuickAction>)[]);
    }
}

/// Keeps the optional keys out of the safeword's way.
public static class QuickKeys
{
    /// Sets an action's key, or takes it off when it has none. Null when done, otherwise why not.
    public static string? Set(Dictionary<QuickAction, KeyCombo> keys, KeyCombo safeword, QuickAction action, KeyCombo combo)
    {
        if (safeword.IsPressedBy(combo)) return "That's your safeword. Pick another key, or change the safeword first.";
        keys[action] = combo;
        return null;
    }

    /// After the safeword changed: takes the key off every action that would press it, and returns those actions.
    public static IReadOnlyList<QuickAction> MakeRoom(Dictionary<QuickAction, KeyCombo> keys, KeyCombo safeword)
    {
        var taken = keys.Where(k => safeword.IsPressedBy(k.Value)).Select(k => k.Key).ToList();
        foreach (var action in taken) keys.Remove(action);
        return taken;
    }
}
