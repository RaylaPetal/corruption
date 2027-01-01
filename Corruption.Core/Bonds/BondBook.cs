namespace Corruption.Core;

/// One bond or bond request. Seconds is verified scene time together since the bond formed, which sets its level.
public sealed class BondEntry
{
    public string Key { get; set; } = "";
    public bool Formed { get; set; }
    public double Seconds { get; set; }

    public int Level => Formed ? BondLevels.LevelOf(Seconds) : 0;
}

/// Requests, forms and ends this character's bonds from what nearby tags say. The save holds the requests and bonds; who
/// wants to bond with this character is only known while they're nearby. Each bond levels on its own, and its quirks only
/// apply with that partner.
public sealed class BondBook
{
    /// Bonds and requests together.
    public const int MaxBonds = 5;

    private readonly CharacterSave save;
    private readonly HashSet<string> wantsToBond = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> namesMe = new(StringComparer.OrdinalIgnoreCase);

    public BondBook(CharacterSave save)
    {
        this.save = save;
        Migrate(save);
    }

    /// A save from before several bonds holds one bond or request in its own fields: it becomes the first entry.
    public static void Migrate(CharacterSave save)
    {
        if (save.BondWith is { } key && Find(save, key) is null)
            save.Bonds.Insert(0, new BondEntry { Key = key, Formed = save.BondFormed, Seconds = save.BondSeconds });
        save.BondWith = null;
        save.BondFormed = false;
        save.BondSeconds = 0;
    }

    private static BondEntry? Find(CharacterSave save, string key)
        => save.Bonds.FirstOrDefault(b => string.Equals(b.Key, key, StringComparison.OrdinalIgnoreCase));

    /// The highest level of any bond, 0 with none formed.
    public static int HighestLevel(CharacterSave save)
    {
        Migrate(save);
        return save.Bonds.Count == 0 ? 0 : save.Bonds.Max(b => b.Level);
    }

    public static bool HasFormed(CharacterSave save)
    {
        Migrate(save);
        return save.Bonds.Any(b => b.Formed);
    }

    /// Bonds and requests, oldest first.
    public IReadOnlyList<BondEntry> Entries
    {
        get
        {
            Migrate(save);
            return save.Bonds;
        }
    }

    public bool IsFull => Entries.Count >= MaxBonds;

    public BondEntry? EntryFor(string playerKey)
    {
        Migrate(save);
        return Find(save, playerKey);
    }

    /// Nearby players whose tags name this character while this character hasn't asked them.
    public IReadOnlySet<string> WantsToBond => wantsToBond;

    public bool IsBondedWith(string playerKey) => EntryFor(playerKey)?.Formed == true;

    public bool IsRequesting(string playerKey) => EntryFor(playerKey) is { Formed: false };

    public bool HasFormedBond => HasFormed(save);

    /// The bonded factor applies: the bond with them is formed, and their tags, seen this second, still name this player.
    public bool PaysWith(string playerKey) => IsBondedWith(playerKey) && namesMe.Contains(playerKey);

    /// The highest bond level, 0 with no formed bond.
    public int Level => HighestLevel(save);

    /// This bond's level when ticking with this player, or 0 when it doesn't pay with them right now.
    public int LevelWith(string playerKey) => PaysWith(playerKey) ? EntryFor(playerKey)!.Level : 0;

    /// The one hash the extra tag carries for clients from before several bonds: the oldest bond or request.
    public string? OwnTagHash => Entries.Count > 0 ? BondHashes.Of(Entries[0].Key) : null;

    /// Everyone this character names, for the bonds tag.
    public BondsTag OwnBondsTag => new(Entries.Select(b => BondHashes.Of(b.Key)).ToList());

    /// Asks a player to bond, or bonds back. Null on success, otherwise why not.
    public string? Request(string playerKey)
    {
        if (EntryFor(playerKey) is not null) return null;
        if (IsFull) return $"You can have up to {MaxBonds} bonds and requests. Unbond or withdraw one first.";
        save.Bonds.Add(new BondEntry { Key = playerKey });
        return null;
    }

    /// Ends the bond with this player, or withdraws the request to them.
    public bool Unbond(string playerKey) => EntryFor(playerKey) is { } entry && save.Bonds.Remove(entry);

    public void UnbondAll()
    {
        Migrate(save);
        save.Bonds.Clear();
    }

    /// Adds time to the bond with this player. The levels before and after, or null without a formed bond with them.
    public (int Before, int After)? AddSeconds(string playerKey, double seconds)
    {
        if (EntryFor(playerKey) is not { Formed: true } entry) return null;
        var before = entry.Level;
        entry.Seconds += seconds;
        return (before, entry.Level);
    }

    /// Who a nearby player names: their bonds tag when they have one, otherwise the extra tag's one hash. Null for a
    /// client without bond support.
    public static IReadOnlyCollection<string>? NamedBy(ExtraTag? extra, BondsTag? bonds)
        => bonds is { } list ? list.Hashes : extra is { } tag ? tag.BondHash is { } hash ? [hash] : [] : null;

    /// Reads nearby tags. Returns sentences to tell the player when bonds formed or ended. Players without bond support
    /// change nothing.
    public IReadOnlyList<string> Observe(string? ownKey, IEnumerable<(PeerRecord Player, ExtraTag? Extra, BondsTag? Bonds)> nearby)
    {
        wantsToBond.Clear();
        namesMe.Clear();
        if (ownKey is null) return [];
        Migrate(save);
        var myHash = BondHashes.Of(ownKey);
        var news = new List<string>();

        foreach (var (player, extra, bonds) in nearby)
        {
            if (NamedBy(extra, bonds) is not { } named) continue;
            var theyNameMe = named.Contains(myHash);
            if (theyNameMe) namesMe.Add(player.Key);

            if (Find(save, player.Key) is not { } entry)
            {
                if (theyNameMe) wantsToBond.Add(player.Key);
                continue;
            }

            if (!entry.Formed && theyNameMe)
            {
                entry.Formed = true;
                entry.Seconds = 0;
                news.Add($"You're bonded with {player.Name}.");
            }
            else if (entry.Formed && !theyNameMe)
            {
                save.Bonds.Remove(entry);
                news.Add($"{player.Name} ended your bond.");
            }
        }
        return news;
    }
}
