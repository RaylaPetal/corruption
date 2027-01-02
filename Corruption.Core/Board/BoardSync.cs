namespace Corruption.Core;

/// What one character has chosen about the leaderboard, and what the relay last accepted. Saved with the settings.
public sealed class BoardCharacter
{
    /// The player ticked the consent box for this character. Off until they do.
    public bool Joined { get; set; }
    public bool UseAlias { get; set; }
    public string Alias { get; set; } = "";

    /// The standing and identity the relay last accepted. Prestige is -1 before anything was.
    public int SentPrestige { get; set; } = -1;
    public int SentLevel { get; set; }
    public string SentShown { get; set; } = "";

    /// The XP inside the level, and the difficulty, that went with it.
    public long SentXp { get; set; }
    public string SentDifficulty { get; set; } = BoardNames.Normal;
    public bool SentAlias { get; set; }

    /// The player left and the relay hasn't confirmed the delete yet.
    public bool DeletePending { get; set; }

    /// The maintainer removed this entry. It's asked about again once a day and each time the plugin loads.
    public bool Blocked { get; set; }

    public bool EverAccepted => SentPrestige >= 0;
}

public enum BoardAction { None, Put, Delete }

/// One request to make. <see cref="BoardSync.Done"/> has to be told how it went.
public readonly record struct BoardWork(BoardAction Action, int Prestige = 0, int Level = 0, BoardIdentity Identity = default,
    long Xp = 0, string Difficulty = BoardNames.Normal)
{
    public static readonly BoardWork Nothing = new(BoardAction.None);
}

public enum BoardResult { Ok, Unreachable, TooFast, Taken, NotAllowed, Blocked, Unauthorized, Invalid, TooMany }

/// Decides what to tell the relay about one character and when. It makes no request itself: it's asked once a second
/// what to do, and told the outcome.
public sealed class BoardSync(BoardCharacter state)
{
    /// At most one update in this long, and how long a changed standing settles before it's sent, so several levels
    /// in a row go out as one update.
    public static readonly TimeSpan Gap = TimeSpan.FromSeconds(60);

    /// While only the XP inside the level moves, as it does all through a scene, it's sent this often.
    public static readonly TimeSpan XpGap = TimeSpan.FromMinutes(5);

    /// The waits after a failure, in minutes. The last one repeats.
    private static readonly int[] RetryMinutes = [1, 5, 15, 60];

    private DateTime lastPut = DateTime.MinValue;
    private DateTime nextTry = DateTime.MinValue;
    private DateTime? changedSince;
    private int failures;

    public BoardCharacter State => state;

    /// A request is out and its answer hasn't come back.
    public bool Busy { get; private set; }

    /// One line for the page about how things stand. Null when there's nothing to say.
    public string? Notice { get; private set; }

    /// True when the notice is a problem the player should see, not just progress.
    public bool NoticeIsWarning { get; private set; }

    /// True once the relay has accepted exactly what the character is now.
    public bool InSync(int prestige, int level, BoardIdentity identity)
        => state.EverAccepted && state.SentPrestige == prestige && state.SentLevel == level && state.SentShown == identity.Shown;

    /// The player ticked the box. The entry goes out on the next <see cref="Next"/>.
    public void Join(bool useAlias, string alias)
    {
        state.Joined = true;
        state.UseAlias = useAlias;
        state.Alias = useAlias ? alias : "";
        state.DeletePending = false;
        nextTry = DateTime.MinValue;
        failures = 0;
        Say(null);
    }

    /// Something changed that could make a refused request work: a restored key. The next one goes out at once.
    public void TryNow()
    {
        nextTry = DateTime.MinValue;
        lastPut = DateTime.MinValue;
        failures = 0;
    }

    /// The player left. Nothing more is sent but the delete, which keeps being tried until the relay confirms it.
    public void Leave()
    {
        if (!state.Joined) return;
        state.Joined = false;
        state.DeletePending = true;
        state.SentPrestige = -1;
        state.SentLevel = 0;
        state.SentShown = "";
        nextTry = DateTime.MinValue;
        failures = 0;
        changedSince = null;
        Say("Removing your entry...");
    }

    /// What to send now, if anything. <paramref name="testRun"/>: the save is a Debug scratch copy.
    public BoardWork Next(DateTime now, int prestige, int level, string name, string world, bool testRun,
        long xp = 0, string difficulty = BoardNames.Normal)
    {
        if (Busy || testRun || now < nextTry) return BoardWork.Nothing;

        if (state.DeletePending)
        {
            Busy = true;
            return new BoardWork(BoardAction.Delete);
        }
        if (!state.Joined) return BoardWork.Nothing;

        var identity = state.UseAlias ? BoardIdentity.Aliased(state.Alias) : BoardIdentity.Real(name, world);
        if (state.UseAlias ? !BoardNames.IsAlias(state.Alias) : !BoardNames.IsCharacterName(name) || !BoardNames.IsWorld(world))
            return BoardWork.Nothing;
        if (InSync(prestige, level, identity) && state.SentDifficulty == difficulty)
        {
            changedSince = null;
            // Same level: the XP inside it goes out every few minutes while it moves, for the season.
            if (state.SentXp == xp || now - lastPut < XpGap) return BoardWork.Nothing;
            Busy = true;
            lastPut = now;
            return new BoardWork(BoardAction.Put, prestige, level, identity, xp, difficulty);
        }

        changedSince ??= now;
        // A join or a new name goes out at once. A new standing waits a moment, in case more levels follow.
        var identityChanged = !state.EverAccepted || state.SentShown != identity.Shown;
        if (now - lastPut < Gap) return BoardWork.Nothing;
        if (!identityChanged && now - changedSince.Value < Gap) return BoardWork.Nothing;

        Busy = true;
        lastPut = now;
        return new BoardWork(BoardAction.Put, prestige, level, identity, xp, difficulty);
    }

    /// The character is logging out or the plugin is closing: what's been earned since the last update goes out now,
    /// so it's counted when it was earned and not at the next login. Nothing when there's nothing new.
    public BoardWork Flush(DateTime now, int prestige, int level, string name, string world, long xp, string difficulty)
    {
        if (Busy || now < nextTry || !state.Joined || state.DeletePending || !state.EverAccepted) return BoardWork.Nothing;
        var identity = state.UseAlias ? BoardIdentity.Aliased(state.Alias) : BoardIdentity.Real(name, world);
        if (state.UseAlias ? !BoardNames.IsAlias(state.Alias) : !BoardNames.IsCharacterName(name) || !BoardNames.IsWorld(world))
            return BoardWork.Nothing;
        if (InSync(prestige, level, identity) && state.SentDifficulty == difficulty && state.SentXp == xp) return BoardWork.Nothing;
        Busy = true;
        lastPut = now;
        return new BoardWork(BoardAction.Put, prestige, level, identity, xp, difficulty);
    }

    /// How the request from <see cref="Next"/> went. <paramref name="retryAfterSeconds"/> comes with TooFast.
    public void Done(DateTime now, BoardWork work, BoardResult result, int retryAfterSeconds = 0)
    {
        Busy = false;
        if (work.Action == BoardAction.Delete) DeleteDone(now, result);
        else if (work.Action == BoardAction.Put) PutDone(now, work, result, retryAfterSeconds);
    }

    private void DeleteDone(DateTime now, BoardResult result)
    {
        switch (result)
        {
            // Gone, or not this install's to remove: either way there's nothing left to ask for.
            case BoardResult.Ok:
            case BoardResult.Blocked:
            case BoardResult.Unauthorized:
                state.DeletePending = false;
                failures = 0;
                Say(result == BoardResult.Ok ? "You've been removed from the leaderboard." : null);
                break;
            default:
                Retry(now);
                Say("Removal is pending: the leaderboard can't be reached. It will be tried again.", warning: true);
                break;
        }
    }

    private void PutDone(DateTime now, BoardWork work, BoardResult result, int retryAfterSeconds)
    {
        // The player left while this was out: the delete that follows settles it.
        if (!state.Joined) return;

        switch (result)
        {
            case BoardResult.Ok:
                state.SentPrestige = work.Prestige;
                state.SentLevel = work.Level;
                state.SentShown = work.Identity.Shown;
                state.SentAlias = work.Identity.IsAlias;
                state.SentXp = work.Xp;
                state.SentDifficulty = work.Difficulty;
                state.Blocked = false;
                failures = 0;
                changedSince = null;
                Say(null);
                break;

            case BoardResult.TooFast:
                nextTry = now + TimeSpan.FromSeconds(Math.Clamp(retryAfterSeconds, 60, 3600));
                Say("The leaderboard hasn't accepted your latest progress yet. It will be sent again later.", warning: true);
                break;

            case BoardResult.Taken:
            case BoardResult.NotAllowed:
                var what = work.Identity.IsAlias ? "alias" : "name";
                var why = result == BoardResult.Taken ? $"That {what} is already taken." : $"That {what} isn't allowed.";
                if (state.EverAccepted && work.Identity.Shown == state.SentShown)
                {
                    // The name the entry already had is refused now: a player with that name joined, or it was
                    // blocked. The entry is off the board until they join again under another.
                    state.Joined = false;
                    state.SentPrestige = -1;
                    state.SentLevel = 0;
                    state.SentShown = "";
                    Say($"Your {what} can't be used any more, so your entry was taken off the leaderboard. Join again with another one.", warning: true);
                }
                else if (state.EverAccepted)
                {
                    // Back to the identity the relay has, so the entry keeps showing as it did.
                    state.UseAlias = state.SentAlias;
                    state.Alias = state.SentAlias ? state.SentShown : "";
                    Say(why + " Your entry keeps its previous name.", warning: true);
                    // A character's own name can't be put back to anything, so it would be sent again every minute.
                    if (!work.Identity.IsAlias)
                    {
                        failures = RetryMinutes.Length - 1;
                        Retry(now);
                    }
                }
                else
                {
                    state.Joined = false;
                    Say(why + " You haven't been added.", warning: true);
                }
                break;

            case BoardResult.Blocked:
                // Asked again tomorrow and when the plugin next loads, in case the maintainer lifted it.
                state.Blocked = true;
                state.SentPrestige = -1;
                state.SentLevel = 0;
                state.SentShown = "";
                nextTry = now + TimeSpan.FromDays(1);
                Say(BlockedNotice, warning: true);
                break;

            case BoardResult.Unauthorized:
                failures = RetryMinutes.Length - 1;
                Retry(now);
                Say("This character's entry belongs to another install of the plugin. Restore your backup code in Settings, or take it over after 30 days without updates.", warning: true);
                break;

            default:
                Retry(now);
                Say("The leaderboard can't be reached. Your progress will be sent later.", warning: true);
                break;
        }
    }

    public const string BlockedNotice = "Your entry was removed by the maintainer.";

    private void Retry(DateTime now)
    {
        nextTry = now + TimeSpan.FromMinutes(RetryMinutes[Math.Min(failures, RetryMinutes.Length - 1)]);
        failures++;
    }

    private void Say(string? notice, bool warning = false)
    {
        Notice = notice;
        NoticeIsWarning = warning;
    }
}
