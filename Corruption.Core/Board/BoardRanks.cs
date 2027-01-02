using System.Numerics;

namespace Corruption.Core;

/// The tiers of a ranked season on the leaderboard. A season is a calendar month: everyone starts at nothing, and the
/// tier comes from what was earned in it, counted without the prestige bonus.
public static class BoardRanks
{
    public const int Initiate = 0;
    public const int Archon = 4;

    /// Only the first few of those past the last threshold, so it's settled when the season ends.
    public const int Sovereign = 5;

    private static readonly string[] Names = ["Initiate", "Acolyte", "Devotee", "Zealot", "Archon", "Sovereign"];

    private static readonly Vector3[] Colors =
    [
        new(0.66f, 0.58f, 0.74f),
        new(0.90f, 0.58f, 0.36f),
        new(0.85f, 0.88f, 0.94f),
        new(1.00f, 0.37f, 0.66f),
        new(0.65f, 0.42f, 1.00f),
        new(1.00f, 0.84f, 0.30f),
    ];

    public static int Clamp(int tier) => Math.Clamp(tier, Initiate, Sovereign);
    public static string Name(int tier) => Names[Clamp(tier)];
    public static Vector3 Color(int tier) => Colors[Clamp(tier)];

    /// The title a tier unlocks. Initiate has none: it's where everyone starts.
    public static string? TitleId(int tier) => tier is >= 1 and <= Sovereign ? "rank_" + Names[tier].ToLowerInvariant() : null;

    /// The tier a rank title stands for. 0 for any other title.
    public static int TierOfTitle(string titleId)
    {
        for (var tier = 1; tier <= Sovereign; tier++)
            if (TitleId(tier) == titleId) return tier;
        return 0;
    }

    /// The month a season number stands for: the relay counts them as year * 12 + month - 1.
    public static DateTime MonthOf(int season) => new(Math.Clamp(season / 12, 1, 9998), season % 12 + 1, 1, 0, 0, 0, DateTimeKind.Utc);

    /// The titles earned by the tier reached so far this season and by last season's final tier. A Sovereign this
    /// season isn't one yet: the place can still be lost, so it pays as an Archon until the season ends.
    public static IEnumerable<string> TitlesFor(int seasonTier, int? lastSeasonTier)
    {
        var reached = Math.Max(Math.Min(Clamp(seasonTier), Archon), Clamp(lastSeasonTier ?? 0));
        for (var tier = 1; tier <= reached; tier++) yield return TitleId(tier)!;
    }
}
