namespace Corruption.Core;

/// Asking is waiting for the partner's answer; Asked is the partner waiting for this player's.
public enum FinishPhase { Idle, Asking, Asked, Counting }

/// Something the player should hear about, or the engine has to act on.
public enum FinishEvent { PartnerClose, PartnerAsked, Started, Refused, NoAnswer, CalledOff, Lost, Zero }

/// Agreeing with the scene partner to finish together, through both players' signal tags. Each side counts down from when it
/// knows both agreed, so the two are apart by the tag's delay: a few seconds, well inside what counts as together. Nothing
/// here climaxes; the engine does that, for its own character only.
public sealed class FinishPlan(Random? random = null)
{
    public static readonly IReadOnlyList<int> Lengths = [10, 20, 30];

    public static readonly TimeSpan AskFor = TimeSpan.FromSeconds(30);

    /// Shorter than the ask itself, so an answer at the last moment still finds the asker waiting.
    public static readonly TimeSpan AnswerWithin = TimeSpan.FromSeconds(20);
    public static readonly TimeSpan AfterRefusal = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan CloseFor = TimeSpan.FromSeconds(60);

    /// The partner can fail the scene check for a moment, such as in a redraw, without ending anything.
    public static readonly TimeSpan Grace = TimeSpan.FromSeconds(3);

    /// How long a "no" or a call-off stays up, so a slow sync still delivers it.
    private static readonly TimeSpan Linger = TimeSpan.FromSeconds(15);

    private readonly HashSet<(string Partner, int Ask)> handled = [];
    private readonly Dictionary<string, DateTime> refused = new(StringComparer.OrdinalIgnoreCase);

    /// Where this session's asks start, so an ask from before a relog can't have the same number.
    private int lastAsk = (random ?? Random.Shared).Next(1, 9000);
    private string? partner;
    private int number;
    private DateTime since;
    private DateTime endsAt;
    private DateTime? missingSince;
    private DateTime closeUntil = DateTime.MinValue;
    private (SignalState State, int Ask, int Seconds, DateTime Until)? lingering;

    /// An own ask that ended without a countdown. An answer to it that arrives anyway is called off.
    private int? expired;

    public FinishPhase Phase { get; private set; }

    /// The countdown's length, once there's an ask.
    public int Seconds { get; private set; }

    public bool PartnerIsClose { get; private set; }

    public bool IsClose(DateTime now) => now < closeUntil;

    public double SecondsLeft(DateTime now) => Phase == FinishPhase.Counting ? Math.Max(0, (endsAt - now).TotalSeconds) : 0;

    /// Once a second. <paramref name="with"/> is the partner of the verified scene, or null without one;
    /// <paramref name="theirs"/> is their signal tag when it names this character.
    public IReadOnlyList<FinishEvent> Update(DateTime now, string? with, SignalTag? theirs, bool partnerPaused = false, bool allowAsks = true)
    {
        var events = new List<FinishEvent>();
        if (partner is not null && !Same(partner, with))
        {
            missingSince ??= now;
            if (with is null && !partnerPaused && now - missingSince < Grace) return events;
            if (Phase == FinishPhase.Counting) events.Add(FinishEvent.Lost);
            Reset();
        }
        missingSince = null;
        if (with is null) return events;
        partner = with;
        if (lingering is { } old && now >= old.Until) lingering = null;

        var close = theirs?.Close == true;
        if (close && !PartnerIsClose) events.Add(FinishEvent.PartnerClose);
        PartnerIsClose = close;

        var (state, ask) = theirs is { } t ? (t.State, t.Ask) : (SignalState.None, 0);
        switch (Phase)
        {
            case FinishPhase.Idle:
                if (state == SignalState.Ask && handled.Add((with, ask)))
                {
                    if (!allowAsks) break;
                    Enter(FinishPhase.Asked, ask, theirs!.Value.Seconds, now);
                    events.Add(FinishEvent.PartnerAsked);
                }
                else if (state == SignalState.Run && ask == expired)
                {
                    expired = null;
                    Say(SignalState.Off, ask, theirs!.Value.Seconds, now);
                }
                break;

            case FinishPhase.Asking:
                if (state == SignalState.Run && ask == number) Start(now, events);
                else if (state == SignalState.No && ask == number)
                {
                    refused[with] = now;
                    Phase = FinishPhase.Idle;
                    events.Add(FinishEvent.Refused);
                }
                // Both asked at once, so both want it. The lower number is the one that counts, which each side can tell.
                else if (state == SignalState.Ask && handled.Add((with, ask)) && ask < number)
                {
                    Enter(FinishPhase.Asked, ask, theirs!.Value.Seconds, now);
                    Start(now, events);
                }
                else if (now - since >= AskFor)
                {
                    expired = number;
                    Phase = FinishPhase.Idle;
                    events.Add(FinishEvent.NoAnswer);
                }
                break;

            case FinishPhase.Asked:
                if (state != SignalState.Ask || ask != number || now - since >= AnswerWithin) Phase = FinishPhase.Idle;
                break;

            case FinishPhase.Counting:
                if (state == SignalState.Off && ask == number)
                {
                    Phase = FinishPhase.Idle;
                    events.Add(FinishEvent.CalledOff);
                }
                else if (now >= endsAt)
                {
                    Phase = FinishPhase.Idle;
                    events.Add(FinishEvent.Zero);
                }
                break;
        }
        return events;
    }

    private static bool Same(string a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private void Enter(FinishPhase phase, int ask, int seconds, DateTime now)
    {
        Phase = phase;
        number = ask;
        Seconds = seconds;
        since = now;
        lingering = null;
    }

    private void Start(DateTime now, List<FinishEvent>? events = null)
    {
        Phase = FinishPhase.Counting;
        endsAt = now.AddSeconds(Seconds);
        events?.Add(FinishEvent.Started);
    }

    private void Say(SignalState state, int ask, int seconds, DateTime now) => lingering = (state, ask, seconds, now + Linger);

    // ── The player's own presses ───────────────────────────────────────────────

    /// Asks the current partner. Null when the ask is out, otherwise why not.
    public string? Ask(DateTime now, int seconds)
    {
        if (partner is null) return "There's nobody in a scene with you right now.";
        if (!Lengths.Contains(seconds)) return "Choose 10, 20 or 30 seconds.";
        if (Phase != FinishPhase.Idle) return "There's already one going.";
        if (refused.TryGetValue(partner, out var at) && now - at < AfterRefusal)
            return $"They just said no. You can ask again in {Math.Ceiling((AfterRefusal - (now - at)).TotalSeconds):0} seconds.";
        lastAsk = lastAsk % SignalTag.MaxAsk + 1;
        expired = null;
        Enter(FinishPhase.Asking, lastAsk, seconds, now);
        return null;
    }

    public bool Accept(DateTime now)
    {
        if (Phase != FinishPhase.Asked) return false;
        Start(now);
        return true;
    }

    public bool Refuse(DateTime now)
    {
        if (Phase != FinishPhase.Asked) return false;
        Phase = FinishPhase.Idle;
        Say(SignalState.No, number, Seconds, now);
        return true;
    }

    /// Ends a countdown for both, or takes an ask back.
    public bool CallOff(DateTime now)
    {
        if (Phase is not (FinishPhase.Counting or FinishPhase.Asking)) return false;
        if (Phase == FinishPhase.Asking) expired = number;
        else Say(SignalState.Off, number, Seconds, now);
        Phase = FinishPhase.Idle;
        return true;
    }

    /// Tells the partner this player is close, or takes it back. False without a partner to tell.
    public bool SetClose(DateTime now, bool close)
    {
        if (close && partner is null) return false;
        closeUntil = close ? now + CloseFor : DateTime.MinValue;
        return true;
    }

    /// This player climaxed. Doing it early is the end of a countdown for both.
    public void Climaxed(DateTime now)
    {
        SetClose(now, false);
        if (Phase == FinishPhase.Counting) CallOff(now);
    }

    /// Drops everything, saying nothing: the safeword, hiding, and the scene ending all show in other ways.
    public void Reset()
    {
        Phase = FinishPhase.Idle;
        partner = null;
        missingSince = null;
        lingering = null;
        expired = null;
        closeUntil = DateTime.MinValue;
        PartnerIsClose = false;
    }

    /// What this character's signal tag should say now, or null for no tag.
    public SignalTag? Tag(DateTime now)
    {
        if (partner is null) return null;
        var (state, ask, seconds) = Phase switch
        {
            FinishPhase.Asking => (SignalState.Ask, number, Seconds),
            FinishPhase.Counting => (SignalState.Run, number, Seconds),
            _ when lingering is { } said && now < said.Until => (said.State, said.Ask, said.Seconds),
            _ => (SignalState.None, 0, 0),
        };
        return state == SignalState.None && !IsClose(now) ? null : new SignalTag(BondHashes.Of(partner), IsClose(now), state, ask, seconds);
    }
}
