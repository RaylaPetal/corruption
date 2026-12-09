namespace Corruption.Core;

/// One release's notes, as players read them.
public sealed record ChangelogEntry(string Version, IReadOnlyList<string> Notes);

/// What changed in each release, shown once after an update. Add the new release at the top of Entries, with the
/// version it ships as in Corruption.csproj.
public static class Changelog
{
    public static readonly IReadOnlyList<ChangelogEntry> Entries =
    [
        new("0.3.9.0",
        [
            "Safer saves: progress is now written fully to disk before it replaces the old file, so a crash or power cut mid-save can't wipe it.",
            "Daily backups: a copy of your progress is kept each day for the last 7 days. If your save is ever damaged or missing, the newest good backup loads by itself and you're told which day it's from.",
            "Export and import: Settings has a new Backup card. Export saves this character's progress to a file you choose; import loads one back, after showing you what changes. Your current progress is backed up first. A new character can import straight from the setup screen.",
        ]),
        new("0.3.8.0",
        [
            "Sins: there's more to spend them on, and things cost more. Items cost about a quarter more, and level-ups, goals and climaxing together pay a little less. The daily check-in and scene time pay the same as before.",
            "Shop titles: ten now, from 400 to 10,000 Sins. New: Sinner, Heretic (half-price rerolls), Courtesan (scene time pays ×1.4 Sins), Profane (items last longer) and Fallen Angel (cheaper Indulgences, needs a star). Unholy is the top title at 10,000. Titles you already bought are yours to keep.",
            "Indulgences: buy ranks in the shop for +2% scene XP each. Every rank costs more than the last, and prestige starts them over.",
            "Goals: reroll an unfinished daily goal from the Goals page. The first reroll each day costs 40 Sins, and each one after that costs twice as much.",
            "Absolution: going away? Buy 3 days with nothing fading for 200 Sins, up to 14 days, and decay still waits its usual time after. Only with decay on.",
            "Big Spender now needs 3,000 Sins spent. Anyone who already has it keeps it.",
        ]),
        new("0.3.7.0",
        [
            "Cummy: a partner's climax now lands on the right side of a body that's lying down or bent over, not just a standing one, so lying on your back takes it on the front.",
            "Cummy: a climax right by your mouth lands on your mouth first, so a 69 ends on the face instead of the back.",
            "Cummy: a partner whose anatomy is Not set and whose penis is hidden now aims from their vagina.",
        ]),
        new("0.3.6.9",
        [
            "Welcome: closing the welcome window with the X or Later now works. It stays closed until your next login, and \"Finish setup\" opens it again.",
        ]),
        new("0.3.6.8",
        [
            "Pregnancy: \"I can breed\" can be changed in Settings > Pregnancy while you're pregnant. \"I can carry\" shows too but stays locked until the pregnancy ends.",
        ]),
        new("0.3.6.7",
        [
            "Acts: a partner playing an act through BypassEmote now shows up as playing it, so the scene earns on your side too. Both of you need this version.",
        ]),
        new("0.3.6.6",
        [
            "Acts: BypassEmote copies are also recognised when they're on the base files other races fall back to, such as through /mandervilledance.",
        ]),
        new("0.3.6.5",
        [
            "Acts: animations played through BypassEmote now count. A picked mod's animation copied into another emote, such as /lean, is recognised as the original.",
        ]),
        new("0.3.6.4",
        [
            "Acts: \"Copy details\" is on the scene card whenever no scene is earning, so you can always send what Corruption sees, even when it finds no reason.",
        ]),
        new("0.3.6.3",
        [
            "Acts: when a picked mod's animation plays but doesn't count, the scene card now says why, and \"Copy details\" copies what to send with a bug report.",
            "The changelog now shows after an update even if a test build had marked a newer one as seen.",
        ]),
        new("0.3.6.2",
        [
            "Moodles: Corruption's statuses come back by themselves within a few seconds after a duty, or anything else that clears them. Inside a duty they stay off.",
        ]),
        new("0.3.6.1",
        [
            "Moodles: the Pregnant status now names the father, as in \"Carrying Bob Smith's child.\" Anyone who can see your Moodles can read it.",
            "Pregnancy belly: carriers can pick a Glamourer design or a Penumbra mod in Settings > Pregnancy. It goes on for the whole pregnancy once it's confirmed, and comes off at the birth. Tier visuals don't need to be on.",
            "A trimester's own visual under Tier visuals still goes on instead of the belly during that trimester, while tier visuals are on.",
            "This changelog: it shows once after each update, and /corr changelog opens it any time.",
        ]),
    ];

    /// The newest release with notes.
    public static string Latest => Entries[0].Version;

    /// The releases newer than the last one seen, newest first. With nothing seen yet, or a seen release newer than any
    /// here (left by a test build), just the newest.
    public static IReadOnlyList<ChangelogEntry> Unseen(string? lastSeen)
    {
        if (!System.Version.TryParse(lastSeen, out var seen) || seen > System.Version.Parse(Latest)) return [Entries[0]];
        return Entries.Where(e => System.Version.Parse(e.Version) > seen).ToList();
    }
}
