namespace Corruption.Core;

/// Whether a character may take part. Unreadable is kept apart from Lalafell because it's usually a redraw lasting a
/// moment: nothing earns, but nothing is taken down either.
public enum Exclusion { None, Unreadable, Lalafell }

/// Corruption is an adult plugin, so Lalafells are left out of all of it, as the local character or anyone nearby.
public static class BodyExclusion
{
    public const byte LalafellRace = 3;

    /// Both the drawn body and the character's own race count, so a glamour can't turn the rule off either way. 0 is the
    /// game's "no race", read before a character has loaded.
    public static Exclusion Of(byte? drawnRace, byte? ownRace)
        => drawnRace == LalafellRace || ownRace == LalafellRace ? Exclusion.Lalafell
            : drawnRace is null or 0 || ownRace is null or 0 ? Exclusion.Unreadable
            : Exclusion.None;
}
