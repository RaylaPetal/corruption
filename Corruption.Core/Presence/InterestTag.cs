using System.Globalization;

namespace Corruption.Core;

/// What a character says they are in a scene. A choice with no effect on anything earned.
public enum Role { NotSet, Top, Bottom, Switch }

/// The body label a character chooses to show: F, F+ for a female body with a penis, or M. Nothing shows until one is chosen.
public enum BodyLabel { NotSet, Female, FemalePlus, Male }

/// Who may ping this character.
public enum PingConsent { Nobody, Bonded, Anyone }

/// A premade status tag: what a character is looking for, in a word or two.
public sealed record StatusTagDef(string Id, string Name, string Hint);

/// A premade intent for a ping. <see cref="Name"/> is what the sender picks; <see cref="Wants"/> finishes "X wants ...".
public sealed record IntentDef(string Id, string Name, string Wants);

/// The premade roles, status tags and intents. Nothing here is free text.
public static class InterestCatalog
{
    public const int MaxStatusTags = 2;

    /// The intent of an answer: "interested too".
    public const string Yes = "yes";

    public static readonly IReadOnlyList<StatusTagDef> StatusTags =
    [
        new("dtf", "DTF", "Up for it."),
        new("free", "Free Use", "Help yourself."),
        new("ask", "Ask First", "Ask before anything."),
        new("watch", "Just Watching", "Here to watch."),
    ];

    public static readonly IReadOnlyList<IntentDef> Intents =
    [
        new("play", "Play", "to play with you"),
        new("top", "Top you", "to top you"),
        new("bottom", "Bottom for you", "to bottom for you"),
        new("watch", "Watch you", "to watch you"),
        new("show", "Be watched by you", "you to watch them"),
        new("cuddle", "Cuddle", "to cuddle"),
    ];

    public static readonly IReadOnlyList<Role> Roles = [Role.NotSet, Role.Top, Role.Bottom, Role.Switch];

    public static readonly IReadOnlyList<BodyLabel> BodyLabels = [BodyLabel.NotSet, BodyLabel.Female, BodyLabel.FemalePlus, BodyLabel.Male];

    /// Empty for a body label that isn't set.
    public static string BodyName(BodyLabel body) => body switch
    {
        BodyLabel.Female => "F",
        BodyLabel.FemalePlus => "F+",
        BodyLabel.Male => "M",
        _ => "",
    };

    public static char BodyLetter(BodyLabel body) => body switch
    {
        BodyLabel.Female => 'f',
        BodyLabel.FemalePlus => 'p',
        BodyLabel.Male => 'm',
        _ => '-',
    };

    public static BodyLabel? BodyOf(string letter) => letter switch
    {
        "f" => BodyLabel.Female,
        "p" => BodyLabel.FemalePlus,
        "m" => BodyLabel.Male,
        "-" => BodyLabel.NotSet,
        _ => null,
    };

    public static StatusTagDef? FindStatusTag(string? id) => StatusTags.FirstOrDefault(t => t.Id == id);

    public static IntentDef? FindIntent(string? id) => Intents.FirstOrDefault(i => i.Id == id);

    /// The intent a player typed, by id or by its first word, whatever the case. Null for none.
    public static IntentDef? MatchIntent(string? text)
    {
        var wanted = text?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(wanted)) return null;
        return Intents.FirstOrDefault(i => i.Id == wanted) ?? Intents.FirstOrDefault(i => i.Name.ToLowerInvariant() == wanted);
    }

    /// Empty for a role that isn't set.
    public static string RoleName(Role role) => role == Role.NotSet ? "" : role.ToString();

    public static char RoleLetter(Role role) => role switch
    {
        Role.Top => 't',
        Role.Bottom => 'b',
        Role.Switch => 's',
        _ => '-',
    };

    public static Role? RoleOf(string letter) => letter switch
    {
        "t" => Role.Top,
        "b" => Role.Bottom,
        "s" => Role.Switch,
        "-" => Role.NotSet,
        _ => null,
    };

    /// What a popup says for a ping from that player. An intent this version doesn't know says only that they're interested.
    public static string Describe(string senderName, string intentId)
        => intentId == Yes ? $"{senderName} is interested too."
            : FindIntent(intentId) is { } intent ? $"{senderName} wants {intent.Wants}."
            : $"{senderName} is interested in you.";

    /// A short lowercase id, as tags and intents are sent.
    public static bool IsValidId(string text) => text.Length is >= 1 and <= 16 && text.All(c => c is >= 'a' and <= 'z');
}

/// The interest tag: the role, the body label and the status tags by id, in the order chosen. Every set-up client publishes it, even
/// with nothing chosen, because having it also says "this client can be pinged". Unknown ids are kept, so a newer
/// client's additions don't break the tag; what shows them leaves out the ones it doesn't know.
public readonly record struct InterestTag(Role Role, BodyLabel Body, IReadOnlyList<string> StatusTags)
{
    public const string Key = "CorruptionLooking";

    private const string Version = "L1";
    private const string None = "-";

    /// More than a character can choose now, so a later version can raise the limit.
    private const int MaxSent = 8;

    public static readonly InterestTag Empty = new(Role.NotSet, BodyLabel.NotSet, []);

    /// Like `L1|t|p|dtf,free` for a Top showing F+, or `L1|-|-|-` with nothing chosen.
    public string Format()
        => $"{Version}|{InterestCatalog.RoleLetter(Role)}|{InterestCatalog.BodyLetter(Body)}|{(StatusTags.Count == 0 ? None : string.Join(',', StatusTags))}";

    /// Null for anything that isn't a well-formed tag of this version.
    public static InterestTag? Parse(string? text)
    {
        if (text?.Split('|') is not [Version, var letter, var bodyLetter, var list]) return null;
        if (InterestCatalog.RoleOf(letter) is not { } role || InterestCatalog.BodyOf(bodyLetter) is not { } body) return null;
        if (list == None) return new InterestTag(role, body, []);
        var ids = list.Split(',');
        if (ids.Length > MaxSent || !ids.All(InterestCatalog.IsValidId)) return null;
        return new InterestTag(role, body, ids);
    }

    /// The status tags this version knows, at most as many as a character can choose.
    public IEnumerable<StatusTagDef> KnownStatusTags
        => StatusTags.Select(InterestCatalog.FindStatusTag).OfType<StatusTagDef>().Take(InterestCatalog.MaxStatusTags);

    /// The known status tags' names, joined as the nameplate shows them. Empty for none.
    public string StatusText => string.Join(InterestBook.Separator, KnownStatusTags.Select(t => t.Name));

    // Records compare lists by reference; a tag compares by what it says.
    public bool Equals(InterestTag other) => Role == other.Role && Body == other.Body && StatusTags.SequenceEqual(other.StatusTags);

    public override int GetHashCode() => HashCode.Combine(Role, Body, string.Join(',', StatusTags));

    /// Everything it says as one line, as the nameplate shows it. Empty with nothing chosen.
    public string Line => InterestBook.Line(InterestCatalog.BodyName(Body), InterestCatalog.RoleName(Role), StatusText);
}

/// The ping tag: this player has just pinged someone, or answered a ping with a yes. It names them only by the hash of
/// their name, with a count that goes up with each one, and it's gone again half a minute later. Whether anything
/// shows is up to the one named.
public readonly record struct PingTag(string Target, int Count, string Intent)
{
    public const string Key = "CorruptionPing";
    private const string Version = "I1";

    public const int MaxCount = 9999;

    /// How long a ping stays up.
    public const double Seconds = 30;

    /// Like `I1|0a1b2c3d|4|top`.
    public string Format() => string.Create(CultureInfo.InvariantCulture, $"{Version}|{Target}|{Count}|{Intent}");

    /// Null for anything that isn't well formed for this version. An intent this version doesn't know still parses.
    public static PingTag? Parse(string? text)
    {
        if (text?.Split('|') is not [Version, var target, var count, var intent]) return null;
        if (!BondHashes.IsHash(target) || !InterestCatalog.IsValidId(intent)) return null;
        if (!int.TryParse(count, NumberStyles.None, CultureInfo.InvariantCulture, out var n) || n is < 1 or > MaxCount) return null;
        return new PingTag(target, n, intent);
    }
}

/// A character's role and status tags, and the rules for choosing them.
public static class InterestBook
{
    public const string Separator = " · ";

    /// Adds a status tag at the end. Null when it was added, otherwise why not.
    public static string? Add(CharacterSave save, string id)
    {
        if (InterestCatalog.FindStatusTag(id) is not { } tag) return "That isn't a status tag.";
        if (save.StatusTags.Contains(id)) return null;
        if (save.StatusTags.Count >= InterestCatalog.MaxStatusTags)
            return $"You can have {InterestCatalog.MaxStatusTags} status tags. Remove one first.";
        save.StatusTags.Add(tag.Id);
        return null;
    }

    public static bool Remove(CharacterSave save, string id) => save.StatusTags.Remove(id);

    /// Drops what the character can't have: ids this version doesn't know, repeats, and anything past the limit. True
    /// when something went.
    public static bool Clean(CharacterSave save)
    {
        var kept = save.StatusTags.Distinct()
            .Where(id => InterestCatalog.FindStatusTag(id) is not null)
            .Take(InterestCatalog.MaxStatusTags).ToList();
        if (kept.Count == save.StatusTags.Count) return false;
        save.StatusTags = kept;
        return true;
    }

    public static InterestTag TagOf(CharacterSave save) => new(save.Role, save.BodyLabel, save.StatusTags.ToList());

    /// The interest line: the body label, the role and the status tags, leaving out what's empty.
    public static string Line(string body, string role, string statusTags)
        => string.Join(Separator, new[] { body, role, statusTags }.Where(s => s.Length > 0));
}

/// A ping to show: who it's from, what it says and the sender's labels as they were when it came.
public sealed record IncomingPing(PeerRecord From, string Intent, string Labels)
{
    public bool IsYes => Intent == InterestCatalog.Yes;

    public string Text => InterestCatalog.Describe(From.Name, Intent);
}

/// The pings waiting to be seen: one showing, a few behind it. One left alone goes by itself.
public sealed class PingInbox
{
    public const int MaxWaiting = 3;
    public const double ShowSeconds = 20;

    private readonly Queue<IncomingPing> waiting = new();
    private DateTime shownAt;

    /// The ping showing now, or null.
    public IncomingPing? Showing { get; private set; }

    public int Waiting => waiting.Count;

    /// How much of the showing ping's time is left, 1 to 0.
    public double Left(DateTime now) => Showing is null ? 0 : Math.Clamp(1 - (now - shownAt).TotalSeconds / ShowSeconds, 0, 1);

    /// False when it was dropped because too many are waiting.
    public bool Add(DateTime now, IncomingPing ping)
    {
        if (Showing is null)
        {
            Showing = ping;
            shownAt = now;
            return true;
        }
        if (waiting.Count >= MaxWaiting) return false;
        waiting.Enqueue(ping);
        return true;
    }

    /// Closes a ping left alone too long, as if dismissed.
    public void Update(DateTime now)
    {
        if (Showing is not null && (now - shownAt).TotalSeconds >= ShowSeconds) Close(now);
    }

    /// The showing ping is done with, and the next one shows.
    public void Close(DateTime now)
    {
        Showing = waiting.Count > 0 ? waiting.Dequeue() : null;
        shownAt = now;
    }

    public void Clear()
    {
        waiting.Clear();
        Showing = null;
    }
}
