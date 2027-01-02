using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Corruption.Core;
using Corruption.Scene;
using Dalamud.Plugin.Services;

namespace Corruption.Leaderboard;

/// One row of the list as the relay serves it.
public sealed record BoardRow(int Rank, string Name, string? World, int Prestige, int Level, bool Alias = false);

/// The top of the board, how many entries there are, and this character's own row when they've joined.
public sealed record BoardList(IReadOnlyList<BoardRow> Entries, int Total, BoardRow? You, string? Difficulty = null);

/// One row of the ranked season. <paramref name="Rank"/> is null for someone who hasn't earned anything in it yet.
public sealed record RankedRow(int? Rank, string Name, string? World, long Xp, int Tier, bool Alias = false);

/// How last season ended for this character.
public sealed record RankedLast(int Tier, int? Rank);

/// This season's board. <paramref name="Tiers"/>: the season XP each tier above the first needs.
/// <paramref name="Top"/>: how many of those past the last one hold the top tier.
public sealed record RankedList(int Season, long EndsAt, IReadOnlyList<long> Tiers, int Top, IReadOnlyList<RankedRow> Entries, int Total,
    RankedRow? You, RankedLast? Last, string? Difficulty = null);

/// Talks to the leaderboard relay: sends a joined character's standing when it changes, and loads the list for the
/// page. Nothing is requested before the page is opened or a character joins, and a failure never affects play.
public sealed class BoardService : IDisposable
{
    /// The relay's public address. An empty one leaves the page saying the leaderboard is off.
    public const string ProductionUrl = "https://corruption-board-production.oathbound.workers.dev";

    private static readonly TimeSpan SampleEvery = TimeSpan.FromSeconds(1);

    /// The list is loaded no more often than this.
    public static readonly TimeSpan ListGap = TimeSpan.FromSeconds(60);

    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    private readonly Settings settings;
    private readonly SceneService scene;
    private readonly string keyPath;
    private readonly string baseUrl;
    private readonly HttpClient http = new() { Timeout = TimeSpan.FromSeconds(10) };

    /// Answers from the network, handed back to the game's thread.
    private readonly ConcurrentQueue<Action> finished = new();

    private BoardKey? key;
    private BoardSync? sync;
    private ulong syncFor;
    private DateTime nextSample = DateTime.MinValue;
    private DateTime listAt = DateTime.MinValue;
    /// When the page last asked for each list. An accepted update reloads one only while the page is showing it.
    private DateTime listWantedAt = DateTime.MinValue;
    private DateTime rankedWantedAt = DateTime.MinValue;
    private static readonly TimeSpan Showing = TimeSpan.FromSeconds(5);
    private bool disposed;

    public BoardService(Settings settings, SceneService scene, string configDirectory)
    {
        this.settings = settings;
        this.scene = scene;
        keyPath = Path.Combine(configDirectory, "board-key.json");
        baseUrl = ResolveUrl();
        var version = typeof(BoardService).Assembly.GetName().Version?.ToString() ?? "0";
        http.DefaultRequestHeaders.UserAgent.ParseAdd($"Corruption/{version}");
        Plugin.Framework.Update += OnUpdate;
    }

    /// False in a build made before the relay had an address.
    public bool Available => baseUrl.Length > 0;

    /// The logged-in character's choice and what's been sent. Null while nobody is logged in.
    public BoardSync? Sync => sync;

    public BoardList? List { get; private set; }
    public bool ListLoading { get; private set; }

    /// Why the list couldn't be loaded. Null when it could, or hasn't been asked for.
    public string? ListError { get; private set; }

    /// The difficulty whose boards the page is showing. Null for the character's own.
    public string? ViewDifficulty { get; private set; }

    /// The logged-in character's difficulty, as the relay names it.
    public string OwnDifficulty => scene.Engine?.Save.Setup is { } setup ? BoardNames.DifficultyName(setup.Difficulty) : BoardNames.Normal;

    /// Switches the page to another difficulty's boards. What was loaded is for the old one, so it goes.
    public void View(string difficulty)
    {
        if ((ViewDifficulty ?? OwnDifficulty) == difficulty) return;
        ViewDifficulty = difficulty;
        List = null;
        Ranked = null;
        ListError = RankedError = null;
        listAt = rankedAt = DateTime.MinValue;
        ClearSearch();
    }

    /// What the last search found. Null when there is no search.
    public IReadOnlyList<BoardRow>? Found { get; private set; }

    /// The text the results in <see cref="Found"/> are for.
    public string FoundFor { get; private set; } = "";
    public bool Searching { get; private set; }
    public string? SearchError { get; private set; }

    /// Searches are at least this far apart.
    public static readonly TimeSpan SearchGap = TimeSpan.FromSeconds(5);
    private DateTime searchAt = DateTime.MinValue;

    public bool CanSearch => !Searching && DateTime.UtcNow - searchAt >= SearchGap;

    /// Back to the top of the board.
    public void ClearSearch()
    {
        Found = null;
        FoundFor = "";
        SearchError = null;
    }

    /// Looks for players by name anywhere on the board. Only for a character that has joined, like the list.
    public void Search(string text)
    {
        if (!Available || !CanSearch || sync is not { State: { Joined: true, EverAccepted: true } }) return;
        searchAt = DateTime.UtcNow;
        Searching = true;
        SearchError = null;
        var owner = sync;
        var url = baseUrl + BoardRequest.SearchPath + "?q=" + Uri.EscapeDataString(text) + "&difficulty=" + (ViewDifficulty ?? OwnDifficulty);
        var signer = key ??= LoadOrCreateKey();

        Task.Run(async () =>
        {
            IReadOnlyList<BoardRow>? found = null;
            string? error = "The leaderboard can't be reached right now.";
            try
            {
                var response = await Signed(signer, HttpMethod.Get, url, null).ConfigureAwait(false);
                var body = response.Text;
                if (response.IsSuccessStatusCode && JsonSerializer.Deserialize<BoardList>(body, Json) is { Entries: not null } loaded)
                    (found, error) = (loaded.Entries, null);
                else if ((int)response.StatusCode == 429) error = "Too many requests. Try again in a minute.";
                else if ((int)response.StatusCode == 401) error = MembersOnly;
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or JsonException or ObjectDisposedException)
            {
            }
            finished.Enqueue(() =>
            {
                Searching = false;
                if (owner != sync) return;
                SearchError = error;
                if (found is null) return;
                Found = found;
                FoundFor = text;
            });
        });
    }

    public RankedList? Ranked { get; private set; }
    public bool RankedLoading { get; private set; }
    public string? RankedError { get; private set; }
    private DateTime rankedAt = DateTime.MinValue;

    public TimeSpan RankedWait => rankedAt + ListGap > DateTime.UtcNow ? rankedAt + ListGap - DateTime.UtcNow : TimeSpan.Zero;

    /// Loads this season's board, on the same terms as the list: for a joined character, no more than once a minute.
    public void RequestRanked(bool force = false)
    {
        var now = DateTime.UtcNow;
        if (!force) rankedWantedAt = now;
        if (!Available || RankedLoading || sync is not { State: { Joined: true, EverAccepted: true } }) return;
        if (!force && now - rankedAt < ListGap) return;
        rankedAt = now;
        RankedLoading = true;

        var owner = sync;
        var signer = key ??= LoadOrCreateKey();
        var url = baseUrl + BoardRequest.RankedPath + "?difficulty=" + (ViewDifficulty ?? OwnDifficulty) + "&character=" + BoardNames.CharacterId(syncFor);

        Task.Run(async () =>
        {
            RankedList? list = null;
            string? error = "The leaderboard can't be reached right now.";
            try
            {
                var response = await Signed(signer, HttpMethod.Get, url, null).ConfigureAwait(false);
                var text = response.Text;
                if (response.IsSuccessStatusCode && JsonSerializer.Deserialize<RankedList>(text, Json) is { Entries: not null, Tiers: not null } loaded)
                    (list, error) = (loaded, null);
                else if ((int)response.StatusCode == 429) error = "Too many requests. Try again in a minute.";
                else if ((int)response.StatusCode == 401) error = MembersOnly;
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or JsonException or ObjectDisposedException)
            {
            }
            finished.Enqueue(() =>
            {
                RankedLoading = false;
                if (owner != sync) return;
                RankedError = error;
                if (list is null) return;
                Ranked = list;
                if (list.You is { } you) Reward(owner, you.Tier, list.Last?.Tier);
            });
        });
    }

    /// Hands the tiers the relay reports to the engine, which unlocks the titles they've earned.
    private void Reward(BoardSync owner, int tier, int? lastTier)
    {
        if (owner == sync && scene.CharacterId == syncFor) scene.Engine?.NoteBoardTiers(tier, lastTier);
    }

    /// How long until the list can be loaded again. Zero when it can be now.
    public TimeSpan RefreshWait => listAt + ListGap > DateTime.UtcNow ? listAt + ListGap - DateTime.UtcNow : TimeSpan.Zero;

    private static string ResolveUrl()
    {
#if DEBUG
        // A local relay, for testing: `npm run dev` in relay/.
        if (Environment.GetEnvironmentVariable("CORRUPTION_BOARD_URL") is { Length: > 0 } local) return local.TrimEnd('/');
#endif
        return ProductionUrl;
    }

    public void Dispose()
    {
        disposed = true;
        Plugin.Framework.Update -= OnUpdate;
        SayGoodbye();
        // The key is left to the runtime when a last update is still being signed with it.
        var flushing = SendLast(Goodbye);
        http.Dispose();
        if (!flushing) key?.Dispose();
    }

    /// A ping is sent this often while a character is logged in. The relay counts a session for 15 minutes.
    private static readonly TimeSpan PresenceEvery = TimeSpan.FromMinutes(10);

    /// Made new each time the plugin loads, so it names no install, character or player.
    private readonly string presenceId = Convert.ToHexStringLower(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16));
    private DateTime presenceAt = DateTime.MinValue;

    /// How many players have Corruption running. Null when not known, or when being counted is switched off.
    public int? Online { get; private set; }

    /// Outlives the service, for the one request made as it goes.
    private static readonly HttpClient Goodbye = new() { Timeout = TimeSpan.FromSeconds(5) };

    /// Tells the relay this session is over, so it stops being counted at once. Not waited for: if the game is
    /// closing and it never arrives, the session just runs out by itself.
    private void SayGoodbye()
    {
        if (!Available || presenceAt == DateTime.MinValue) return;
        var url = baseUrl + "/v1/presence";
        var body = $"{{\"id\":\"{presenceId}\"}}";
        Task.Run(async () =>
        {
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Delete, url) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
                using var response = await Goodbye.SendAsync(request).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException)
            {
            }
        });
    }

    private void StepPresence(DateTime now, bool loggedIn)
    {
        if (!settings.CountOnline || !loggedIn)
        {
            if (!settings.CountOnline) Online = null;
            return;
        }
        if (now - presenceAt < PresenceEvery) return;
        presenceAt = now;
        var url = baseUrl + "/v1/presence";
        var body = $"{{\"id\":\"{presenceId}\"}}";

        Task.Run(async () =>
        {
            int? online = null;
            try
            {
                using var content = new StringContent(body, Encoding.UTF8, "application/json");
                using var response = await http.PutAsync(url, content).ConfigureAwait(false);
                var text = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (response.IsSuccessStatusCode)
                {
                    using var doc = JsonDocument.Parse(text);
                    if (doc.RootElement.TryGetProperty("online", out var n) && n.TryGetInt32(out var count)) online = count;
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or JsonException or ObjectDisposedException)
            {
            }
            // A failed ping keeps the last number and is tried again in a minute.
            finished.Enqueue(() =>
            {
                if (online is null) presenceAt = DateTime.UtcNow - PresenceEvery + TimeSpan.FromMinutes(1);
                else if (settings.CountOnline) Online = online;
            });
        });
    }

    private void OnUpdate(IFramework framework)
    {
        while (finished.TryDequeue(out var apply)) apply();
        if (!Available) return;

        var now = DateTime.UtcNow;
        if (now < nextSample) return;
        nextSample = now + SampleEvery;

        // Not before setup: that's where the player is told about the count and can turn it off.
        StepPresence(now, scene.Engine is { IsExcluded: false, Save.Setup: not null });

        StepBackup(now);

        var id = scene.CharacterId;
        if (id == 0 || scene.Engine is not { } engine)
        {
            SendLast(http);
            last = null;
            sync = null;
            syncFor = 0;
            return;
        }
        if (syncFor != id)
        {
            sync = new BoardSync(settings.Leaderboard.GetValueOrDefault(Key(id)) ?? new BoardCharacter());
            syncFor = id;
            last = null;
            List = null;
            listAt = DateTime.MinValue;
            Ranked = null;
            rankedAt = DateTime.MinValue;
            ClearSearch();
            ViewDifficulty = null;
        }
        if (engine.IsExcluded || engine.Save.Setup is null || Plugin.ObjectTable.LocalPlayer is not { } me) return;

#if DEBUG
        var testRun = scene.DebugSandbox;
#else
        const bool testRun = false;
#endif
        // The XP inside the level, whole, and never the whole level: that would be the next one.
        var xp = Math.Clamp((long)Math.Floor(engine.Save.Xp), 0, Math.Max(0, Progression.XpToNext(engine.Save.Level, scene.Balance) - 1));
        var (name, world) = (me.Name.TextValue, me.HomeWorld.Value.Name.ExtractText());
        last = testRun ? null : (engine.Save.Prestige, engine.Save.Level, name, world, xp, OwnDifficulty);
        var work = sync!.Next(now, engine.Save.Prestige, engine.Save.Level, name, world, testRun, xp, OwnDifficulty);
        if (work.Action != BoardAction.None) Send(sync, id, work);
    }

    /// What the logged-in character stood at the last time it was looked at, for the update sent as they leave.
    private (int Prestige, int Level, string Name, string World, long Xp, string Difficulty)? last;

    /// Sends what's been earned since the last update, as the character logs out or the plugin closes. True when
    /// something went out.
    private bool SendLast(HttpClient client)
    {
        if (sync is not { } owner || syncFor == 0 || last is not { } at) return false;
        last = null;
        var work = owner.Flush(DateTime.UtcNow, at.Prestige, at.Level, at.Name, at.World, at.Xp, at.Difficulty);
        if (work.Action != BoardAction.Put) return false;
        Send(owner, syncFor, work, client);
        return true;
    }

    private static string Key(ulong id) => id.ToString(CultureInfo.InvariantCulture);

    /// The player ticked the box, or changed how they're shown. The entry goes out within a second.
    public void Join(bool useAlias, string alias)
    {
        if (sync is null) return;
        settings.Leaderboard[Key(syncFor)] = sync.State;
        sync.Join(useAlias, alias);
        settings.Save();
    }

    /// The player left. The relay is asked to delete the entry, again and again until it confirms.
    public void Leave()
    {
        if (sync is null) return;
        sync.Leave();
        settings.Save();
    }

    private void Send(BoardSync owner, ulong id, BoardWork work, HttpClient? client = null)
    {
        // A delete with no key on this install has nothing it could delete.
        if (work.Action == BoardAction.Delete && key is null && !File.Exists(keyPath))
        {
            Finish(owner, work, BoardResult.Ok, 0);
            return;
        }
        var signer = key ??= LoadOrCreateKey();
        var character = BoardNames.CharacterId(id);
        var method = work.Action == BoardAction.Put ? HttpMethod.Put : HttpMethod.Delete;
        var body = work.Action == BoardAction.Put
            ? BoardRequest.EntryBody(character, work.Identity, work.Prestige, work.Level, signer.X, signer.Y, work.Xp, work.Difficulty)
            : BoardRequest.DeleteBody(character, signer.X, signer.Y);

        Task.Run(async () =>
        {
            var result = BoardResult.Unreachable;
            var retryAfter = 0;
            int? tier = null, lastTier = null;
            try
            {
                var response = await Signed(signer, method, baseUrl + BoardRequest.EntryPath, body, client).ConfigureAwait(false);
                var text = response.Text;
                (result, retryAfter) = Read(response.IsSuccessStatusCode, text);
                if (result == BoardResult.Ok) (tier, lastTier) = ReadTiers(text);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or ObjectDisposedException or System.Security.Cryptography.CryptographicException)
            {
                // Offline, timed out or shutting down: tried again later.
            }
            finished.Enqueue(() =>
            {
                Finish(owner, work, result, retryAfter);
                if (tier is { } reached && work.Action == BoardAction.Put) Reward(owner, reached, lastTier);
            });
        });
    }

    private void Finish(BoardSync owner, BoardWork work, BoardResult result, int retryAfter)
    {
        if (disposed) return;
        owner.Done(DateTime.UtcNow, work, result, retryAfter);
        settings.Save();
        // The page shows the own rank, which just changed.
        var now = DateTime.UtcNow;
        if (result != BoardResult.Ok || owner != sync) return;
        if (now - listWantedAt < Showing) RequestList(force: true);
        if (now - rankedWantedAt < Showing) RequestRanked(force: true);
    }

    private const string MembersOnly = "The leaderboard is only shown to players who are on it. On a new PC, restore your backup code in Settings.";

    /// What the relay answered.
    private readonly record struct Reply(int StatusCode, string Text)
    {
        public bool IsSuccessStatusCode => StatusCode is >= 200 and < 300;
    }

    /// How far the relay's clock is from this PC's, in seconds. Learned when the relay says the time sent was wrong.
    private long clockOffset;

    /// One signed request. A write carries the public key in its body; a read has no body and carries it in headers.
    /// When the relay says this PC's clock is off, the time is corrected by the relay's and the request sent once more.
    private async Task<Reply> Signed(BoardKey signer, HttpMethod method, string url, string? body, HttpClient? client = null)
    {
        var path = new Uri(url).AbsolutePath;
        for (var attempt = 0; ; attempt++)
        {
            var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + Interlocked.Read(ref clockOffset);
            string signature;
            lock (signer) signature = signer.Sign(BoardRequest.SignedText(method.Method, path, body ?? "", timestamp));

            using var request = new HttpRequestMessage(method, url);
            if (body is not null) request.Content = new StringContent(body, Encoding.UTF8, "application/json");
            else
            {
                request.Headers.Add("x-board-key-x", signer.X);
                request.Headers.Add("x-board-key-y", signer.Y);
            }
            request.Headers.Add("x-board-key-id", signer.Id);
            request.Headers.Add("x-board-timestamp", timestamp.ToString(CultureInfo.InvariantCulture));
            request.Headers.Add("x-board-signature", signature);
            using var response = await (client ?? http).SendAsync(request).ConfigureAwait(false);
            var text = await response.Content.ReadAsStringAsync().ConfigureAwait(false);

            if (attempt == 0 && (int)response.StatusCode == 401 && RelayTime(text) is { } relayNow)
            {
                Interlocked.Exchange(ref clockOffset, relayNow - DateTimeOffset.UtcNow.ToUnixTimeSeconds());
                continue;
            }
            return new Reply((int)response.StatusCode, text);
        }
    }

    /// The relay's time, when its answer is that the time sent was too far from it.
    private static long? RelayTime(string text)
    {
        try
        {
            using var doc = JsonDocument.Parse(text);
            return doc.RootElement.TryGetProperty("error", out var error) && error.GetString() == "clock"
                && doc.RootElement.TryGetProperty("now", out var now) && now.TryGetInt64(out var seconds) ? seconds : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // ── Backup ───────────────────────────────────────────────────────────────

    private const string BackupPath = "/v1/backup";
    private DateTime backupRetryAt = DateTime.MinValue;
    private RestoredBackup? restored;

    /// A backup that was fetched and opened, waiting for the player to confirm the import.
    public sealed record RestoredBackup(ProgressExport Export, BackupContent Content, string Code);

    public bool BackupBusy { get; private set; }

    /// One line for the backup card about the last thing asked of it. Null when there's nothing to say.
    public string? BackupNotice { get; private set; }
    public bool BackupNoticeOk { get; private set; }

    /// The logged-in character's backup code and when it was last stored. Null when they have none.
    public BackupState? Backup => scene.CharacterId is var id and not 0 ? settings.Backups.GetValueOrDefault(Key(id)) : null;

    /// Handed over once: the page asks the player to confirm before anything is replaced.
    public RestoredBackup? TakeRestored()
    {
        var found = restored;
        restored = null;
        return found;
    }

    private void SayBackup(string? notice, bool ok = false) => (BackupNotice, BackupNoticeOk) = (notice, ok);

    /// Makes this character a backup code and stores their progress under it.
    public void CreateBackup()
    {
        if (!Available || scene.CharacterId is var id && id == 0 || Backup is not null) return;
        settings.Backups[Key(id)] = new BackupState { Code = BackupCode.New() };
        settings.Save();
        BackupNow();
    }

    /// Stores the character's progress, with the leaderboard key and choice, under their code. <paramref name="manual"/>:
    /// the player pressed the button, so they're told how it went and a save that's behind is stored anyway.
    public void BackupNow(bool manual = true)
    {
        if (!Available || BackupBusy || scene.CharacterId is var id && id == 0 || Backup is not { } state) return;
        if (scene.Engine is not { } engine || scene.ExportText(DateTime.UtcNow) is not { } export)
        {
            if (manual) SayBackup("There's nothing to back up yet: finish Corruption's setup first.");
            return;
        }
        var (prestige, level, mark) = (engine.Save.Prestige, engine.Save.Level, BackupState.MarkOf(engine.Save));
        var keyFile = key is not null || File.Exists(keyPath) ? (key ??= LoadOrCreateKey()).Export() : null;
        var content = new BackupContent(export, keyFile, settings.Leaderboard.GetValueOrDefault(Key(id)));
        var code = state.Code;
        BackupBusy = true;
        if (manual) SayBackup(null);

        Task.Run(async () =>
        {
            var error = "The backup couldn't be stored: the server can't be reached. It will be tried again.";
            try
            {
                var sealedText = BackupCode.Seal(code, content);
                if (sealedText.Length > BackupCode.MaxSealedChars) error = "This character's progress is too big to back up.";
                else
                {
                    using var request = new HttpRequestMessage(HttpMethod.Put, baseUrl + BackupPath)
                    {
                        Content = new StringContent(sealedText, Encoding.UTF8, "text/plain"),
                    };
                    request.Headers.Add("x-backup-id", BackupCode.Id(code));
                    using var response = await http.SendAsync(request).ConfigureAwait(false);
                    error = response.IsSuccessStatusCode ? null
                        : (int)response.StatusCode == 429 ? "Too many backups from here today. It will be tried again tomorrow."
                        : (int)response.StatusCode == 507 ? "The server isn't taking new backups right now. Use Export progress to keep a file instead."
                        : error;
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or ObjectDisposedException or System.Security.Cryptography.CryptographicException)
            {
            }
            finished.Enqueue(() =>
            {
                BackupBusy = false;
                if (error is not null)
                {
                    backupRetryAt = DateTime.UtcNow + TimeSpan.FromHours(1);
                    if (manual) SayBackup(error);
                    return;
                }
                (state.UploadedUtc, state.UploadedPrestige, state.UploadedLevel, state.UploadedMark) = (DateTime.UtcNow, prestige, level, mark);
                settings.Save();
                if (manual) SayBackup("Backed up. Keep your code somewhere only you can read.", ok: true);
            });
        });
    }

    /// Once a day, by itself, for a character that has a code. A save that's behind the stored one is left for the
    /// player to decide about.
    private void StepBackup(DateTime now)
    {
        if (BackupBusy || now < backupRetryAt || Backup is not { } state || now - state.UploadedUtc < BackupState.Every) return;
        if (scene.Engine is not { IsExcluded: false, Save.Setup: not null } engine || state.IsBehind(engine.Save.Prestige, engine.Save.Level)) return;
        // Not played since the last one: once a week is enough to keep it from expiring.
        if (!state.IsDue(now, engine.Save)) return;
        BackupNow(manual: false);
    }

    /// Fetches and opens the backup a code belongs to. What comes back waits in <see cref="TakeRestored"/>.
    public void FetchBackup(string text)
    {
        if (!Available || BackupBusy) return;
        if (BackupCode.Normalize(text) is not { } code)
        {
            SayBackup("That isn't a backup code. It's six groups of four letters and numbers.");
            return;
        }
        if (scene.ImportRefusal() is { } refusal)
        {
            SayBackup(refusal);
            return;
        }
        BackupBusy = true;
        SayBackup(null);

        Task.Run(async () =>
        {
            RestoredBackup? found = null;
            var error = "The backup couldn't be fetched: the server can't be reached.";
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, baseUrl + BackupPath);
                request.Headers.Add("x-backup-id", BackupCode.Id(code));
                using var response = await http.SendAsync(request).ConfigureAwait(false);
                var text = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                if ((int)response.StatusCode == 404) error = "There's no backup for that code.";
                else if ((int)response.StatusCode == 429) error = "Too many requests. Try again in a minute.";
                else if (response.IsSuccessStatusCode)
                {
                    using var doc = JsonDocument.Parse(text);
                    var data = doc.RootElement.TryGetProperty("data", out var value) ? value.GetString() : null;
                    if (BackupCode.Open(code, data) is not { } content) error = "That backup couldn't be opened.";
                    else if (ProgressExport.Parse(content.Export, DateTime.UtcNow, out var why) is { } export) found = new RestoredBackup(export, content, code);
                    else error = why ?? "That backup couldn't be read.";
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or JsonException or ObjectDisposedException)
            {
            }
            finished.Enqueue(() =>
            {
                BackupBusy = false;
                if (found is null) SayBackup(error);
                else restored = found;
            });
        });
    }

    /// After the progress from a backup was imported into character <paramref name="id"/>: the leaderboard key and
    /// the character's choice come back too, and the code becomes this character's.
    public void FinishRestore(RestoredBackup backup, ulong id)
    {
        if (id == 0) return;
        if (backup.Content.Key is { } file && BoardKey.Import(file) is { } restoredKey)
        {
            try
            {
                File.WriteAllText(keyPath, JsonSerializer.Serialize(restoredKey.Export()));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Plugin.Log.Warning($"Couldn't save the leaderboard key ({ex.Message}).");
            }
            // The old one is left to the runtime: a request may still be signing with it.
            key = restoredKey;
        }
        if (backup.Content.Board is { Joined: true, DeletePending: false, Blocked: false } choice)
        {
            // Sent again from scratch: this PC hasn't had anything accepted yet.
            (choice.SentPrestige, choice.SentLevel, choice.SentShown) = (-1, 0, "");
            settings.Leaderboard[Key(id)] = choice;
        }
        var save = backup.Export.Save!;
        settings.Backups[Key(id)] = new BackupState
        {
            Code = backup.Code, UploadedUtc = DateTime.UtcNow, UploadedPrestige = save.Prestige, UploadedLevel = save.Level,
            UploadedMark = BackupState.MarkOf(save),
        };
        settings.Save();
        // The character is loaded again next frame, and picks these up then.
        sync = null;
        syncFor = 0;
        SayBackup("Restored. This code keeps backing this character up from here.", ok: true);
    }

    /// Deletes the stored backup and forgets the code. Kept when the server can't be reached, so it isn't left behind.
    public void DeleteBackup()
    {
        if (!Available || BackupBusy || scene.CharacterId is var id && id == 0 || Backup is not { } state) return;
        var code = state.Code;
        BackupBusy = true;
        SayBackup(null);

        Task.Run(async () =>
        {
            var ok = false;
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Delete, baseUrl + BackupPath);
                request.Headers.Add("x-backup-id", BackupCode.Id(code));
                using var response = await http.SendAsync(request).ConfigureAwait(false);
                ok = response.IsSuccessStatusCode;
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or ObjectDisposedException)
            {
            }
            finished.Enqueue(() =>
            {
                BackupBusy = false;
                if (!ok)
                {
                    SayBackup("The backup couldn't be deleted: the server can't be reached. Try again.");
                    return;
                }
                if (settings.Backups.GetValueOrDefault(Key(id)) == state) settings.Backups.Remove(Key(id));
                settings.Save();
                SayBackup("Your backup was deleted and the code no longer works.", ok: true);
            });
        });
    }

    /// The season tier an accepted update reports, and last season's final tier when there was one.
    private static (int? Tier, int? LastTier) ReadTiers(string text)
    {
        try
        {
            using var doc = JsonDocument.Parse(text);
            int? Number(string name) => doc.RootElement.TryGetProperty(name, out var value) && value.TryGetInt32(out var number) ? number : null;
            return (Number("tier"), Number("lastTier"));
        }
        catch (JsonException)
        {
            return (null, null);
        }
    }

    /// What the relay's answer means.
    private static (BoardResult Result, int RetryAfter) Read(bool ok, string text)
    {
        if (ok) return (BoardResult.Ok, 0);
        try
        {
            using var doc = JsonDocument.Parse(text);
            var code = doc.RootElement.TryGetProperty("error", out var error) ? error.GetString() : null;
            var retry = doc.RootElement.TryGetProperty("retryAfter", out var after) && after.TryGetInt32(out var seconds) ? seconds : 0;
            return code switch
            {
                "too_fast" => (BoardResult.TooFast, retry),
                "taken" => (BoardResult.Taken, 0),
                "not_allowed" => (BoardResult.NotAllowed, 0),
                "blocked" => (BoardResult.Blocked, 0),
                "unauthorized" => (BoardResult.Unauthorized, 0),
                "invalid" => (BoardResult.Invalid, 0),
                "too_many" => (BoardResult.TooMany, 0),
                _ => (BoardResult.Unreachable, 0),
            };
        }
        catch (JsonException)
        {
            return (BoardResult.Unreachable, 0);
        }
    }

    /// This install's key, made the first time a character joins.
    private BoardKey LoadOrCreateKey()
    {
        try
        {
            if (File.Exists(keyPath) && BoardKey.Import(JsonSerializer.Deserialize<BoardKeyFile>(File.ReadAllText(keyPath), Json)) is { } loaded)
                return loaded;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Plugin.Log.Warning($"Couldn't read the leaderboard key ({ex.Message}); making a new one.");
        }

        var made = BoardKey.Create();
        try
        {
            File.WriteAllText(keyPath, JsonSerializer.Serialize(made.Export()));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Plugin.Log.Warning($"Couldn't save the leaderboard key ({ex.Message}).");
        }
        return made;
    }

    /// Loads the list for the page: when it's opened and on its refresh button, and no more than once a minute.
    /// Only for a character that has joined: the list isn't shown to anyone else, so it isn't asked for either.
    public void RequestList(bool force = false)
    {
        var now = DateTime.UtcNow;
        if (!force) listWantedAt = now;
        if (!Available || ListLoading || sync is not { State: { Joined: true, EverAccepted: true } }) return;
        if (!force && now - listAt < ListGap) return;
        listAt = now;
        ListLoading = true;

        var owner = sync;
        var signer = key ??= LoadOrCreateKey();
        var url = baseUrl + BoardRequest.BoardPath + "?difficulty=" + (ViewDifficulty ?? OwnDifficulty) + "&character=" + BoardNames.CharacterId(syncFor);

        Task.Run(async () =>
        {
            BoardList? list = null;
            string? error = "The leaderboard can't be reached right now.";
            try
            {
                var response = await Signed(signer, HttpMethod.Get, url, null).ConfigureAwait(false);
                var text = response.Text;
                if (response.IsSuccessStatusCode && JsonSerializer.Deserialize<BoardList>(text, Json) is { Entries: not null } loaded)
                    (list, error) = (loaded, null);
                else if ((int)response.StatusCode == 429) error = "Too many requests. Try again in a minute.";
                else if ((int)response.StatusCode == 401) error = MembersOnly;
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or JsonException or ObjectDisposedException)
            {
            }
            finished.Enqueue(() =>
            {
                ListLoading = false;
                // A different character logged in while this was out.
                if (owner != sync) return;
                ListError = error;
                if (list is not null) List = list;
            });
        });
    }
}
