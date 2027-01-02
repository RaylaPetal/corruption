namespace Corruption.Core;

/// The last level this client believed of a player, and when it saw them at it.
public sealed class SeenLevel
{
    public int Level { get; set; }
    public int Stars { get; set; }
    public DateTime AtUtc { get; set; }
}

/// seen.json: what this client has seen of other players' levels, by `Name@World`.
public sealed class SeenFile
{
    public Dictionary<string, SeenLevel> Players { get; set; } = [];
}

/// Remembers the level each player showed, and doubts one that rose faster than anyone can earn. A level is only what
/// a player's own client says, so this is the one check a viewer can make alone: nobody gains forty levels in an hour.
/// It can't doubt a stranger, who has nothing to be compared with.
public static class LevelWatch
{
    /// How many times the plain tick a scene can pay with every bonus at its cap, with room on top for climaxes and
    /// other one-off XP. Generous on purpose: doubting a level that was really earned is worse than missing a small jump.
    public const double FastestFactor = 15;

    /// Past this many players, the ones seen longest ago are forgotten.
    public const int Kept = 5000;

    public static double FastestXpPerSecond(Balance b) => b.TickXp / b.TickSeconds * FastestFactor;

    /// XP from level 1 to <paramref name="level"/>.
    public static double XpTo(int level, Balance b)
    {
        double total = 0;
        var curved = Math.Min(level, b.LevelCap);
        for (var l = 1; l < curved; l++) total += Progression.XpToNext(l, b);
        // Past the level prestige opens at, every level costs the same.
        total += (double)Math.Max(0, level - b.LevelCap) * Progression.XpToNext(b.LevelCap, b);
        return total;
    }

    /// Everything a level and its stars stand for: each star is one full climb to the cap.
    public static double TotalXp(int level, int stars, Balance b) => Math.Max(0, stars) * XpTo(b.LevelCap, b) + XpTo(level, b);

    /// Whether the level a player shows now can be believed, going by what <paramref name="file"/> remembers of them.
    /// A believed level becomes what's remembered. A doubted one doesn't, so it stays doubted until enough time has
    /// passed to have earned it, however often it's seen.
    public static bool Believe(SeenFile file, string player, int level, int stars, DateTime now, Balance b)
    {
        if (file.Players.TryGetValue(player, out var seen))
        {
            // They may have been a hair short of the next level when last seen, so that level is never counted.
            var gained = TotalXp(level, stars, b) - TotalXp(seen.Level, seen.Stars, b) - Progression.XpToNext(seen.Level, b);
            var seconds = Math.Max(0, (now - seen.AtUtc).TotalSeconds);
            if (gained > 0 && gained > seconds * FastestXpPerSecond(b)) return false;
        }
        else
            file.Players[player] = seen = new SeenLevel();

        seen.Level = level;
        seen.Stars = stars;
        seen.AtUtc = now;
        return true;
    }

    /// Forgets the players seen longest ago, down to <see cref="Kept"/>.
    public static void Prune(SeenFile file)
    {
        if (file.Players.Count <= Kept) return;
        foreach (var key in file.Players.OrderByDescending(p => p.Value.AtUtc).Skip(Kept).Select(p => p.Key).ToList())
            file.Players.Remove(key);
    }
}
