namespace Corruption.Core;

/// Roles, status tags and pings: what a character shows about what they're looking for, and telling one nearby player
/// so. Nothing here earns anything or is kept, apart from the choices themselves and the mute list.
public sealed partial class SceneEngine
{
    /// Between any two pings, and before pinging the same player again.
    public const double PingGapSeconds = 5;
    public const double PingAgainSeconds = 60;

    /// One sender's pings show at most this often.
    public const double PingShowSeconds = 60;

    /// How long after a ping its yes still counts.
    public const double PingAnswerSeconds = 120;

    private readonly Dictionary<string, InterestTag> interests = new(StringComparer.OrdinalIgnoreCase);
    private readonly SeenCounts pingsSeen = new();

    /// When this character last pinged each player, for the wait before pinging them again.
    private readonly Dictionary<string, DateTime> pingedAt = new(StringComparer.OrdinalIgnoreCase);

    /// The players a yes is still awaited from, and since when.
    private readonly Dictionary<string, DateTime> awaitingYes = new(StringComparer.OrdinalIgnoreCase);

    /// When each sender's ping last showed.
    private readonly Dictionary<string, DateTime> pingShownAt = new(StringComparer.OrdinalIgnoreCase);

    private string? lastInterest;
    private bool interestPublished;
    private int pings;
    private string? pingTarget;
    private string pingIntent = InterestCatalog.Yes;
    private DateTime lastPing = DateTime.MinValue;
    private DateTime lastAsk = DateTime.MinValue;
    private string? lastPingTag;
    private bool pingTagPublished;

    /// The pings waiting to be seen.
    public PingInbox Inbox { get; } = new();

    /// A nearby player's interest tag, or null when their client has none, which also means they can't be pinged.
    public InterestTag? InterestOf(PeerRecord player) => interests.TryGetValue(player.Key, out var tag) ? tag : null;

    /// The body label a nearby player chose to show. Empty when they chose none or their client sends none.
    public string BodyLabelOf(PeerRecord player) => InterestOf(player)?.BodyText ?? "";

    /// This character's own body label. Empty until one is chosen.
    public string OwnBodyLabel => InterestCatalog.BodyNames(InterestBook.BodiesOf(save));

    /// A nearby player's labels as one line: body, role and status tags.
    public string LabelsOf(PeerRecord player) => InterestOf(player)?.Line ?? "";

    public bool CanPing(PeerRecord player) => WhyNoPing(player) is null;

    /// Why this character can't ping that player now, apart from the waits. Null when they can.
    private string? WhyNoPing(PeerRecord player)
    {
        if (IsExcluded) return SceneCheck.Describe(SceneFailure.Lalafell) + ".";
        if (save.Setup is null) return "Finish setup first.";
        if (save.Paused) return "You're paused.";
        if (save.Hidden) return "You're hidden.";
        if (!interests.ContainsKey(player.Key)) return $"{player.Name} can't be pinged.";
        return null;
    }

    /// Pings a nearby player with a premade intent. Null when it went out, otherwise why not. Their own Corruption
    /// decides whether it shows, and this side is never told.
    public string? Ping(DateTime now, PeerRecord player, string intentId)
    {
        if (InterestCatalog.FindIntent(intentId) is not { } intent) return "That isn't something you can ping.";
        if (WhyNoPing(player) is { } why) return why;
        if ((now - lastAsk).TotalSeconds < PingGapSeconds) return "Give it a moment.";
        if (pingedAt.TryGetValue(player.Key, out var before) && (now - before).TotalSeconds < PingAgainSeconds)
            return $"Give it a moment before pinging {player.Name} again.";
        lastAsk = now;
        pingedAt[player.Key] = now;
        awaitingYes[player.Key] = now;
        Send(now, player, intent.Id);
        host.Notify($"You let {player.Name} know: {intent.Name.ToLowerInvariant()}.");
        return null;
    }

    private void Send(DateTime now, PeerRecord player, string intentId)
    {
        pings = pings % PingTag.MaxCount + 1;
        pingTarget = player.Key;
        pingIntent = intentId;
        lastPing = now;
    }

    /// "Interested too": a yes goes back to whoever sent the showing ping, whatever this character's own waits.
    public void AnswerPing(DateTime now)
    {
        if (Inbox.Showing is not { IsYes: false } ping) return;
        Inbox.Close(now);
        if (WhyNoPing(ping.From) is not null) return;
        Send(now, ping.From, InterestCatalog.Yes);
        host.Notify($"You let {ping.From.Name} know you're interested too.");
    }

    /// Closes the showing ping. Nothing is sent.
    public void DismissPing(DateTime now) => Inbox.Close(now);

    /// Dismisses the showing ping and never shows that player's pings again, until they're unmuted.
    public void MutePing(DateTime now)
    {
        if (Inbox.Showing is not { } ping) return;
        Inbox.Close(now);
        if (IsMuted(ping.From.Key)) return;
        save.MutedPings.Add(ping.From.Key);
        host.Notify($"{ping.From.Name}'s pings are muted. You can undo this in Settings.");
        host.SaveProgress();
    }

    public bool IsMuted(string playerKey) => save.MutedPings.Any(k => string.Equals(k, playerKey, StringComparison.OrdinalIgnoreCase));

    public void Unmute(string playerKey)
    {
        if (save.MutedPings.RemoveWhere(k => string.Equals(k, playerKey, StringComparison.OrdinalIgnoreCase)) > 0) host.SaveProgress();
    }

    public void SetPingsFrom(PingConsent who)
    {
        if (save.PingsFrom == who) return;
        save.PingsFrom = who;
        host.SaveProgress();
    }

    /// Shows or stops showing one body label. A character can show several.
    public void SetBodyLabel(BodyLabel body, bool on)
    {
        if (InterestBook.SetBody(save, body, on)) host.SaveProgress();
    }

    public void SetRole(Role role)
    {
        if (save.Role == role) return;
        save.Role = role;
        host.SaveProgress();
    }

    /// Adds or removes a status tag. Null when it was done, otherwise why not.
    public string? SetStatusTag(string id, bool on)
    {
        if (on)
        {
            if (save.StatusTags.Contains(id)) return null;
            if (InterestBook.Add(save, id) is { } refusal) return refusal;
        }
        else if (!InterestBook.Remove(save, id))
        {
            return null;
        }
        host.SaveProgress();
        return null;
    }

    /// Other players' interest tags and pings. A ping has to appear while its sender is in view, so one
    /// that was already up when they walked in is never taken for news.
    private void ReadInterest(DateTime now, IReadOnlyList<VisiblePlayer> visible)
    {
        interests.Clear();
        var mine = selfKey is null ? null : BondHashes.Of(selfKey);
        foreach (var player in visible)
        {
            var key = player.Player.Key;
            if (player.Interest is { } interest) interests[key] = interest;
            var count = player.Ping?.Count ?? 0;
            if (pingsSeen.Changed(key, count) && count > 0 && player.Ping!.Value.Target == mine) Receive(now, player, player.Ping.Value.Intent);
        }
        pingsSeen.End();
        Inbox.Update(now);
    }

    /// A ping naming this character has just appeared. A yes shows only when it was asked for; anything else shows
    /// when this character lets that player ping them, and nothing tells the sender either way.
    private void Receive(DateTime now, VisiblePlayer player, string intentId)
    {
        if (save.Setup is null || save.Paused || save.Hidden || IsExcluded) return;
        var key = player.Player.Key;
        var ping = new IncomingPing(player.Player, intentId, LabelsOf(player.Player));
        if (intentId == InterestCatalog.Yes)
        {
            if (!awaitingYes.Remove(key, out var asked) || (now - asked).TotalSeconds > PingAnswerSeconds) return;
            Inbox.Add(now, ping);
            return;
        }
        if (IsMuted(key)) return;
        var allowed = save.PingsFrom switch
        {
            PingConsent.Anyone => true,
            PingConsent.Bonded => Bonds.IsBondedWith(key),
            _ => false,
        };
        if (!allowed) return;
        if (pingShownAt.TryGetValue(key, out var shown) && (now - shown).TotalSeconds < PingShowSeconds) return;
        pingShownAt[key] = now;
        Inbox.Add(now, ping);
    }

    /// The interest tag goes out once setup is done, and again only when the role, body label or status tags change. The ping tag
    /// stays up for half a minute, then goes.
    private void PublishInterest(DateTime now)
    {
        var showing = save.Setup is not null && !save.Hidden && !IsExcluded;
        if (save.Setup is not null && InterestBook.Clean(save)) host.SaveProgress();
        var interest = showing ? InterestBook.TagOf(save).Format() : null;
        if ((interest != lastInterest || interestPublished != interest is not null) && (interest is not null || interestPublished)
            && host.PublishInterestTag(interest))
        {
            lastInterest = interest;
            interestPublished = interest is not null;
        }

        // A ping taken down by a pause or by hiding doesn't come back afterwards.
        if (!showing || save.Paused || (now - lastPing).TotalSeconds >= PingTag.Seconds) pingTarget = null;
        var asking = pingTarget is not null;
        var tag = asking ? new PingTag(BondHashes.Of(pingTarget!), pings, pingIntent).Format() : null;
        if (tag == lastPingTag && pingTagPublished == tag is not null) return;
        if (tag is null && !pingTagPublished) return;
        if (!host.PublishPingTag(tag)) return;
        lastPingTag = tag;
        pingTagPublished = tag is not null;
    }
}
