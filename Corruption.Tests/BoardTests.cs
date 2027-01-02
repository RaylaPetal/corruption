using System.Net.Http;
using System.Text;
using System.Text.Json;
using Corruption.Core;

namespace Corruption.Tests;

/// The relay has its own copy of the level curve. These totals are pinned in relay/test/rules.test.ts too, so a change
/// to balance.json that the relay didn't get fails here.
public class BoardScoreTests
{
    private static Balance Shipped()
    {
        var root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "Corruption.slnx"))) root = Path.GetDirectoryName(root)!;
        var balance = Balance.Load(Path.Combine(root, "Corruption", "balance.json"), out var warning);
        Assert.Null(warning);
        return balance;
    }

    [Theory]
    [InlineData(1, 0, 0)]
    [InlineData(2, 0, 110)]
    [InlineData(50, 0, 73855)]
    [InlineData(100, 0, 404916)]
    [InlineData(1, 1, 404916)]
    [InlineData(50, 2, 2 * 404916 + 73855)]
    public void TheShippedCurveGivesTheTotalsTheRelayExpects(int level, int stars, double total)
        => Assert.Equal(total, LevelWatch.TotalXp(level, stars, Shipped()));

    [Fact]
    public void TheShippedCapIsTheRelaysCap() => Assert.Equal(100, Shipped().LevelCap);

    // The relay takes this bonus out of season XP with its own copy: relay/test/rules.test.ts pins the same numbers.
    [Theory]
    [InlineData(0, 1)]
    [InlineData(3, 1.15)]
    [InlineData(10, 1.5)]
    [InlineData(12, 1.5)]
    public void TheShippedPrestigeBonusIsTheOneTheRelayTakesOut(int stars, double factor)
        => Assert.Equal(factor, PrestigeRules.Factor(stars, Shipped()), 9);
}

public class BoardRankTests
{
    [Fact]
    public void EachTierAboveTheFirstHasATitleJustForShow()
    {
        Assert.Null(BoardRanks.TitleId(0));
        for (var tier = 1; tier <= BoardRanks.Sovereign; tier++)
        {
            var title = TitleCatalog.Find(BoardRanks.TitleId(tier))!;
            Assert.Equal((BoardRanks.Name(tier), TitleSource.Rank, true), (title.Name, title.Source, title.IsCosmetic));
            Assert.True(TitleCatalog.IsValidId(title.Id));
            Assert.Equal(tier, BoardRanks.TierOfTitle(title.Id));
        }
        Assert.Equal(0, BoardRanks.TierOfTitle("lv_10"));
    }

    [Fact]
    public void ReachingATierUnlocksItsTitleAndTheOnesBelow()
    {
        var r = new EngineRig();
        r.Engine.NoteBoardTiers(2, null);
        Assert.Equal(["rank_acolyte", "rank_devotee"], r.Save.Titles.Unlocked.Where(t => t.StartsWith("rank_")).Order());
        // Nothing is taken back when a new season starts at nothing.
        r.Engine.NoteBoardTiers(0, null);
        Assert.Contains("rank_devotee", r.Save.Titles.Unlocked);
    }

    [Fact]
    public void ASovereignThisSeasonIsPaidAsAnArchonUntilTheSeasonEnds()
    {
        var r = new EngineRig();
        r.Engine.NoteBoardTiers(BoardRanks.Sovereign, null);
        Assert.Contains("rank_archon", r.Save.Titles.Unlocked);
        Assert.DoesNotContain("rank_sovereign", r.Save.Titles.Unlocked);
        r.Engine.NoteBoardTiers(0, BoardRanks.Sovereign);
        Assert.Contains("rank_sovereign", r.Save.Titles.Unlocked);
    }

    [Fact]
    public void ARankTitleIsNeverEarnedWithoutTheLeaderboardSayingSo()
    {
        var r = new EngineRig();
        r.Save.Level = 100;
        r.Save.Prestige = 12;
        TitleBook.Sync(r.Save);
        TitleBook.Sync(r.Save);
        Assert.DoesNotContain(r.Save.Titles.Unlocked, t => t.StartsWith("rank_"));
    }

    [Fact]
    public void ASeasonIsACalendarMonth()
    {
        Assert.Equal(new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc), BoardRanks.MonthOf(2027 * 12));
        Assert.Equal(new DateTime(2027, 12, 1, 0, 0, 0, DateTimeKind.Utc), BoardRanks.MonthOf(2027 * 12 + 11));
    }
}

public class BoardNameTests
{
    [Theory]
    [InlineData("Nightbloom", null)]
    [InlineData("night_bloom-2", null)]
    [InlineData("", "Type an alias first.")]
    [InlineData("Rayla Velvet", null)]
    [InlineData("Y'shtola the Third", null)]
    [InlineData("Two  Spaces", "Use one space between words.")]
    [InlineData("ab", "An alias is 3 to 24 characters.")]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaa", "An alias is 3 to 24 characters.")]
    [InlineData("name@world", "An alias can only have letters, digits, spaces, hyphens, underscores and apostrophes.")]
    public void AnAliasIsWordsWithSingleSpaces(string alias, string? problem) => Assert.Equal(problem, BoardNames.AliasProblem(alias));

    [Theory]
    [InlineData("rayla", null)]
    [InlineData("Rayla Vel", null)]
    [InlineData("a", "Type at least 2 characters.")]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaa", "A search is at most 24 characters.")]
    [InlineData("50%", "A search can only have letters, digits, spaces, hyphens, underscores and apostrophes.")]
    public void ASearchIsTextANameCouldContain(string text, string? problem) => Assert.Equal(problem, BoardNames.SearchProblem(text));

    [Fact]
    public void ACharacterNameIsTwoWordsAndAWorldIsOne()
    {
        Assert.True(BoardNames.IsCharacterName("Rayla Petal"));
        Assert.True(BoardNames.IsCharacterName("Y'shtola Rhul"));
        Assert.False(BoardNames.IsCharacterName("Rayla"));
        Assert.False(BoardNames.IsCharacterName("Rayla Petal Extra"));
        Assert.True(BoardNames.IsWorld("Balmung"));
        Assert.False(BoardNames.IsWorld(""));
    }

    [Fact]
    public void TheCharacterIdIsAStableHashThatIsNotTheGamesId()
    {
        var id = BoardNames.CharacterId(18014398509481984UL);
        Assert.Equal(64, id.Length);
        Assert.Equal(id, BoardNames.CharacterId(18014398509481984UL));
        Assert.NotEqual(id, BoardNames.CharacterId(18014398509481985UL));
        Assert.DoesNotContain("18014398509481984", id);
        Assert.Equal(BoardRequest.Sha256Hex("corruption-board:v1:18014398509481984"), id);
    }
}

public class BoardRequestTests
{
    // Pinned in relay/test/rules.test.ts too.
    [Fact]
    public void TheSignedTextIsWhatTheRelayExpects()
    {
        Assert.Equal("015abd7f5cc57a2dd94b7590f04ad8084273905ee33ec5cebeae62276a97f862", BoardRequest.Sha256Hex("{\"a\":1}"));
        Assert.Equal("PUT\n/v1/entry\n015abd7f5cc57a2dd94b7590f04ad8084273905ee33ec5cebeae62276a97f862\n1700000000",
            BoardRequest.SignedText("put", BoardRequest.EntryPath, "{\"a\":1}", 1700000000));
        Assert.Equal(BoardRequest.Sha256Hex("P-256:xx:yy"), BoardRequest.KeyId("xx", "yy"));
    }

    [Fact]
    public void ARealNameEntryCarriesNameAndWorld()
    {
        var body = JsonDocument.Parse(BoardRequest.EntryBody("c", BoardIdentity.Real("Rayla Petal", "Balmung"), 2, 40, "x", "y")).RootElement;
        Assert.Equal("Rayla Petal", body.GetProperty("name").GetString());
        Assert.Equal("Balmung", body.GetProperty("world").GetString());
        Assert.False(body.TryGetProperty("alias", out _));
        Assert.Equal((2, 40), (body.GetProperty("prestige").GetInt32(), body.GetProperty("level").GetInt32()));
        Assert.Equal("x", body.GetProperty("publicKey").GetProperty("x").GetString());
    }

    [Fact]
    public void AnAliasEntryCarriesNoNameAndNoWorld()
    {
        var text = BoardRequest.EntryBody("c", BoardIdentity.Aliased("Nightbloom"), 0, 5, "x", "y");
        var body = JsonDocument.Parse(text).RootElement;
        Assert.Equal("Nightbloom", body.GetProperty("alias").GetString());
        Assert.False(body.TryGetProperty("name", out _));
        Assert.False(body.TryGetProperty("world", out _));
        // Only what the spec lists: the entry id, the shown name, the standing with its XP and difficulty, and the key.
        Assert.Equal(["character", "alias", "prestige", "level", "xp", "difficulty", "publicKey"], body.EnumerateObject().Select(p => p.Name));
    }

    [Fact]
    public void AKeySignsWhatItCanVerifyAndComesBackFromItsFile()
    {
        using var key = BoardKey.Create();
        Assert.Equal(43, key.X.Length);
        Assert.Equal(43, key.Y.Length);
        var signature = key.Sign("hello");
        Assert.Equal(86, signature.Length);
        Assert.True(key.Verify("hello", signature));
        Assert.False(key.Verify("hullo", signature));

        using var again = BoardKey.Import(key.Export())!;
        Assert.Equal(key.Id, again.Id);
        Assert.True(again.Verify("hello", signature));
        Assert.Null(BoardKey.Import(new BoardKeyFile()));
        Assert.Null(BoardKey.Import(new BoardKeyFile { D = "!!", X = "!!", Y = "!!" }));
    }

    /// Against a real relay, when one is running: proves a signature made here passes the relay's check. Start it
    /// with `npm run dev` in relay/ and set CORRUPTION_BOARD_URL to http://127.0.0.1:8787. Does nothing otherwise.
    [Fact]
    public async Task ARunningRelayAcceptsASignedEntryAndDeletesIt()
    {
        if (Environment.GetEnvironmentVariable("CORRUPTION_BOARD_URL") is not { Length: > 0 } url) return;
        using var http = new HttpClient { BaseAddress = new Uri(url) };
        using var key = BoardKey.Create();
        var character = BoardNames.CharacterId((ulong)Random.Shared.NextInt64());
        var alias = "Test" + Random.Shared.Next(100000, 999999);

        async Task<(int Status, string Body)> Send(HttpMethod method, string body, bool tamper = false)
        {
            var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            using var request = new HttpRequestMessage(method, BoardRequest.EntryPath) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
            request.Headers.Add("x-board-key-id", key.Id);
            request.Headers.Add("x-board-timestamp", now.ToString());
            request.Headers.Add("x-board-signature", key.Sign(BoardRequest.SignedText(method.Method, BoardRequest.EntryPath, tamper ? body + " " : body, now)));
            using var response = await http.SendAsync(request, TestContext.Current.CancellationToken);
            return ((int)response.StatusCode, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        }

        // A list read: signed over an empty body, with the public key in headers.
        async Task<(int Status, string Body)> Get(string path, long skew = 0)
        {
            var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + skew;
            using var request = new HttpRequestMessage(HttpMethod.Get, path);
            request.Headers.Add("x-board-key-id", key.Id);
            request.Headers.Add("x-board-key-x", key.X);
            request.Headers.Add("x-board-key-y", key.Y);
            request.Headers.Add("x-board-timestamp", now.ToString());
            request.Headers.Add("x-board-signature", key.Sign(BoardRequest.SignedText("GET", new Uri(http.BaseAddress!, path).AbsolutePath, "", now)));
            using var response = await http.SendAsync(request, TestContext.Current.CancellationToken);
            return ((int)response.StatusCode, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        }

        var entry = BoardRequest.EntryBody(character, BoardIdentity.Aliased(alias), 0, 3, key.X, key.Y);
        Assert.Equal(401, (await Get(BoardRequest.BoardPath)).Status);
        Assert.Equal(401, (await Send(HttpMethod.Put, entry, tamper: true)).Status);
        Assert.Equal(200, (await Send(HttpMethod.Put, entry)).Status);
        var (status, board) = await Get($"{BoardRequest.BoardPath}?character={character}");
        Assert.Equal(200, status);
        Assert.Contains(alias, board);
        Assert.Contains("\"you\"", board);
        Assert.Equal(200, (await Get(BoardRequest.RankedPath)).Status);
        Assert.Contains("\"clock\"", (await Get(BoardRequest.BoardPath, skew: 3600)).Body);
        using var bare = await http.GetAsync(BoardRequest.BoardPath, TestContext.Current.CancellationToken);
        Assert.Equal(401, (int)bare.StatusCode);
        Assert.Equal(200, (await Send(HttpMethod.Delete, BoardRequest.DeleteBody(character, key.X, key.Y))).Status);
        // Off the board, the lists are closed again.
        Assert.Equal(401, (await Get(BoardRequest.BoardPath)).Status);

        // A backup: what's sealed here comes back from the relay and opens with its code, and only then.
        var code = BackupCode.New();
        var sealedText = BackupCode.Seal(code, new BackupContent("{\"test\":true}", key.Export(), new BoardCharacter { Joined = true, UseAlias = true, Alias = alias }));
        async Task<(int Status, string Body)> Backup(HttpMethod method, string? body = null)
        {
            using var request = new HttpRequestMessage(method, "/v1/backup");
            if (body is not null) request.Content = new StringContent(body, Encoding.UTF8, "text/plain");
            request.Headers.Add("x-backup-id", BackupCode.Id(code));
            using var response = await http.SendAsync(request, TestContext.Current.CancellationToken);
            return ((int)response.StatusCode, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        }
        Assert.Equal(404, (await Backup(HttpMethod.Get)).Status);
        Assert.Equal(200, (await Backup(HttpMethod.Put, sealedText)).Status);
        var stored = System.Text.Json.JsonDocument.Parse((await Backup(HttpMethod.Get)).Body).RootElement.GetProperty("data").GetString();
        var opened = BackupCode.Open(code, stored);
        Assert.NotNull(opened);
        Assert.Equal("{\"test\":true}", opened.Export);
        Assert.Equal(key.Id, BoardKey.Import(opened.Key)!.Id);
        Assert.Equal(alias, opened.Board!.Alias);
        Assert.Null(BackupCode.Open(BackupCode.New(), stored));
        Assert.Equal(200, (await Backup(HttpMethod.Delete)).Status);
        Assert.Equal(404, (await Backup(HttpMethod.Get)).Status);
    }
}

public class BoardSyncTests
{
    private static readonly DateTime T0 = new(2027, 1, 2, 12, 0, 0, DateTimeKind.Utc);
    private const string Name = "Rayla Petal";
    private const string World = "Balmung";

    private static DateTime At(double seconds) => T0.AddSeconds(seconds);

    private static (BoardSync Sync, BoardCharacter State) New()
    {
        var state = new BoardCharacter();
        return (new BoardSync(state), state);
    }

    [Fact]
    public void LeavingSendsWhatWasEarnedSinceTheLastUpdateAndNothingOtherwise()
    {
        var (sync, _) = New();
        Assert.Equal(BoardAction.None, sync.Flush(T0, 0, 12, Name, World, 5, "normal").Action);

        sync.Join(false, "");
        var joined = sync.Next(T0, 0, 12, Name, World, false, 5);
        sync.Done(T0, joined, BoardResult.Ok);

        Assert.Equal(BoardAction.None, sync.Flush(At(10), 0, 12, Name, World, 5, "normal").Action);
        var work = sync.Flush(At(10), 0, 12, Name, World, 40, "normal");
        Assert.Equal((BoardAction.Put, 12, 40L), (work.Action, work.Level, work.Xp));
        // One is out: not a second.
        Assert.Equal(BoardAction.None, sync.Flush(At(11), 0, 12, Name, World, 41, "normal").Action);
    }

    /// A character that has joined under their own name and had level 12 accepted at T0.
    private static (BoardSync Sync, BoardCharacter State) Joined(bool alias = false)
    {
        var (sync, state) = New();
        sync.Join(alias, alias ? "Nightbloom" : "");
        var work = sync.Next(T0, 0, 12, Name, World, false);
        Assert.Equal(BoardAction.Put, work.Action);
        sync.Done(T0, work, BoardResult.Ok);
        return (sync, state);
    }

    [Fact]
    public void XpInsideTheLevelGoesOutEveryFewMinutesWhileItMoves()
    {
        var (sync, state) = Joined();
        // It moved, but the last update was a moment ago.
        Assert.Equal(BoardAction.None, sync.Next(At(120), 0, 12, Name, World, false, xp: 40).Action);
        var work = sync.Next(At(300), 0, 12, Name, World, false, xp: 90);
        Assert.Equal((BoardAction.Put, 12, 90L), (work.Action, work.Level, work.Xp));
        sync.Done(At(300), work, BoardResult.Ok);
        Assert.Equal(90, state.SentXp);
        // Nothing moved: nothing is sent, however long it's been.
        Assert.Equal(BoardAction.None, sync.Next(At(9000), 0, 12, Name, World, false, xp: 90).Action);
        // A level still goes out after its minute, with the XP it has.
        Assert.Equal(BoardAction.None, sync.Next(At(9010), 0, 13, Name, World, false, xp: 5).Action);
        work = sync.Next(At(9070), 0, 13, Name, World, false, xp: 5);
        Assert.Equal((BoardAction.Put, 13, 5L), (work.Action, work.Level, work.Xp));
    }

    [Fact]
    public void ADifferentDifficultyIsSentAsAChange()
    {
        var (sync, state) = Joined();
        Assert.Equal(BoardNames.Normal, state.SentDifficulty);
        sync.Next(At(100), 0, 12, Name, World, false, 0, "hard");
        var work = sync.Next(At(160), 0, 12, Name, World, false, 0, "hard");
        Assert.Equal((BoardAction.Put, "hard"), (work.Action, work.Difficulty));
        sync.Done(At(160), work, BoardResult.Ok);
        Assert.Equal("hard", state.SentDifficulty);
        Assert.Equal("relaxed", BoardNames.DifficultyName(Difficulty.Relaxed));
        Assert.Contains("\"xp\":7,\"difficulty\":\"hard\"", BoardRequest.EntryBody("c", BoardIdentity.Aliased("Someone"), 0, 3, "x", "y", 7, "hard"));
    }

    [Fact]
    public void ARefusedRealNameIsNotSentAgainEveryMinute()
    {
        // The character was renamed to a name the relay won't take.
        var (sync, _) = Joined();
        var work = sync.Next(At(120), 0, 12, "Other Name", World, false);
        Assert.Equal(BoardAction.Put, work.Action);
        sync.Done(At(120), work, BoardResult.Taken);
        Assert.Equal(BoardAction.None, sync.Next(At(300), 0, 12, "Other Name", World, false).Action);
        Assert.Equal(BoardAction.Put, sync.Next(At(120 + 3700), 0, 12, "Other Name", World, false).Action);
    }

    [Fact]
    public void ACharacterThatNeverJoinedSendsNothing()
    {
        var (sync, state) = New();
        Assert.False(state.Joined);
        Assert.Equal(BoardAction.None, sync.Next(T0, 0, 12, Name, World, false).Action);
        Assert.Equal(BoardAction.None, sync.Next(At(3600), 1, 50, Name, World, false).Action);
    }

    [Fact]
    public void JoiningSendsTheEntryAtOnce()
    {
        var (sync, state) = New();
        sync.Join(false, "");
        var work = sync.Next(T0, 2, 40, Name, World, false);
        Assert.Equal(new BoardWork(BoardAction.Put, 2, 40, BoardIdentity.Real(Name, World)), work);
        Assert.True(sync.Busy);
        sync.Done(T0, work, BoardResult.Ok);
        Assert.True(sync.InSync(2, 40, BoardIdentity.Real(Name, World)));
        Assert.Equal((2, 40, "Rayla Petal@Balmung", false), (state.SentPrestige, state.SentLevel, state.SentShown, state.SentAlias));
        Assert.Null(sync.Notice);
    }

    [Fact]
    public void JoiningWithAnAliasSendsNoNameOrWorld()
    {
        var (sync, _) = New();
        sync.Join(true, "Nightbloom");
        var work = sync.Next(T0, 0, 5, Name, World, false);
        Assert.Equal(BoardIdentity.Aliased("Nightbloom"), work.Identity);
        Assert.Null(work.Identity.Name);
        Assert.Null(work.Identity.World);
    }

    [Fact]
    public void NothingIsSentWhileNothingChanged()
    {
        var (sync, _) = Joined();
        Assert.Equal(BoardAction.None, sync.Next(At(3600), 0, 12, Name, World, false).Action);
    }

    [Fact]
    public void ALevelUpIsSentWithinAboutAMinute()
    {
        var (sync, _) = Joined();
        Assert.Equal(BoardAction.None, sync.Next(At(100), 0, 13, Name, World, false).Action);
        Assert.Equal(BoardAction.None, sync.Next(At(159), 0, 13, Name, World, false).Action);
        Assert.Equal(new BoardWork(BoardAction.Put, 0, 13, BoardIdentity.Real(Name, World)), sync.Next(At(160), 0, 13, Name, World, false));
    }

    [Fact]
    public void SeveralLevelsInAMinuteGoOutAsOneUpdateWithTheLastLevel()
    {
        var (sync, _) = Joined();
        var sent = new List<BoardWork>();
        for (var second = 100; second <= 400; second++)
        {
            var level = second < 120 ? 13 : second < 150 ? 14 : 15;
            var work = sync.Next(At(second), 0, level, Name, World, false);
            if (work.Action == BoardAction.None) continue;
            sent.Add(work);
            sync.Done(At(second), work, BoardResult.Ok);
        }
        Assert.Equal([new BoardWork(BoardAction.Put, 0, 15, BoardIdentity.Real(Name, World))], sent);
    }

    [Fact]
    public void APrestigeIsSentWithLevelOne()
    {
        var (sync, _) = Joined();
        Assert.Equal((1, 1), Sent(sync, At(200), 1, 1));
    }

    [Fact]
    public void ALowerStandingIsSentToo()
    {
        var (sync, _) = Joined();
        Assert.Equal((0, 10), Sent(sync, At(200), 0, 10));
    }

    /// Lets the change settle, then gives what was sent.
    private static (int Prestige, int Level) Sent(BoardSync sync, DateTime from, int prestige, int level)
    {
        Assert.Equal(BoardAction.None, sync.Next(from, prestige, level, Name, World, false).Action);
        var work = sync.Next(from + BoardSync.Gap, prestige, level, Name, World, false);
        Assert.Equal(BoardAction.Put, work.Action);
        sync.Done(from + BoardSync.Gap, work, BoardResult.Ok);
        return (work.Prestige, work.Level);
    }

    [Fact]
    public void ARenamedCharacterSendsTheNewNameForTheSameEntry()
    {
        var (sync, state) = Joined();
        var work = sync.Next(At(3600), 0, 12, "Rayla Bloom", "Mateus", false);
        Assert.Equal(new BoardWork(BoardAction.Put, 0, 12, BoardIdentity.Real("Rayla Bloom", "Mateus")), work);
        sync.Done(At(3600), work, BoardResult.Ok);
        Assert.Equal("Rayla Bloom@Mateus", state.SentShown);
    }

    [Fact]
    public void AnAliasEntryIsNotResentWhenTheCharacterIsRenamed()
    {
        var (sync, _) = Joined(alias: true);
        Assert.Equal(BoardAction.None, sync.Next(At(3600), 0, 12, "Rayla Bloom", "Mateus", false).Action);
    }

    [Fact]
    public void OnlyOneRequestIsOutAtATime()
    {
        var (sync, _) = New();
        sync.Join(false, "");
        Assert.Equal(BoardAction.Put, sync.Next(T0, 0, 12, Name, World, false).Action);
        Assert.Equal(BoardAction.None, sync.Next(At(600), 0, 13, Name, World, false).Action);
    }

    [Fact]
    public void AnUnreachableRelayIsTriedAgainWithGrowingWaits()
    {
        var (sync, _) = New();
        sync.Join(false, "");
        var now = T0;
        foreach (var minutes in new[] { 1, 5, 15, 60, 60 })
        {
            var work = sync.Next(now, 0, 12, Name, World, false);
            Assert.Equal(BoardAction.Put, work.Action);
            sync.Done(now, work, BoardResult.Unreachable);
            Assert.True(sync.NoticeIsWarning);
            Assert.Equal(BoardAction.None, sync.Next(now.AddMinutes(minutes).AddSeconds(-1), 0, 12, Name, World, false).Action);
            now = now.AddMinutes(minutes);
        }
        var last = sync.Next(now, 0, 12, Name, World, false);
        sync.Done(now, last, BoardResult.Ok);
        Assert.Null(sync.Notice);
    }

    [Fact]
    public void ProgressRefusedAsTooFastWaitsAndIsSentAgainByItself()
    {
        var (sync, state) = Joined();
        var work = sync.Next(At(200), 0, 40, Name, World, false);
        work = sync.Next(At(260), 0, 40, Name, World, false);
        sync.Done(At(260), work, BoardResult.TooFast, retryAfterSeconds: 900);
        Assert.Contains("hasn't accepted your latest progress", sync.Notice);
        Assert.Equal(12, state.SentLevel);
        Assert.Equal(BoardAction.None, sync.Next(At(260 + 899), 0, 40, Name, World, false).Action);
        Assert.Equal(BoardAction.Put, sync.Next(At(260 + 900), 0, 40, Name, World, false).Action);
    }

    [Fact]
    public void ATakenAliasOnJoiningLeavesTheCharacterNotJoined()
    {
        var (sync, state) = New();
        sync.Join(true, "Nightbloom");
        var work = sync.Next(T0, 0, 5, Name, World, false);
        sync.Done(T0, work, BoardResult.Taken);
        Assert.False(state.Joined);
        Assert.Equal("That alias is already taken. You haven't been added.", sync.Notice);
        Assert.Equal(BoardAction.None, sync.Next(At(3600), 0, 5, Name, World, false).Action);
    }

    [Fact]
    public void ATakenAliasWhileChangingKeepsThePreviousIdentity()
    {
        var (sync, state) = Joined();
        sync.Join(true, "Nightbloom");
        var work = sync.Next(At(120), 0, 12, Name, World, false);
        Assert.Equal(BoardIdentity.Aliased("Nightbloom"), work.Identity);
        sync.Done(At(120), work, BoardResult.Taken);
        Assert.True(state.Joined);
        Assert.False(state.UseAlias);
        Assert.Equal("That alias is already taken. Your entry keeps its previous name.", sync.Notice);
        Assert.Equal(BoardAction.None, sync.Next(At(3600), 0, 12, Name, World, false).Action);
    }

    [Fact]
    public void SwitchingToAnAliasKeepsTheStanding()
    {
        var (sync, state) = Joined();
        sync.Join(true, "Nightbloom");
        var work = sync.Next(At(120), 0, 12, Name, World, false);
        Assert.Equal(new BoardWork(BoardAction.Put, 0, 12, BoardIdentity.Aliased("Nightbloom")), work);
        sync.Done(At(120), work, BoardResult.Ok);
        Assert.Equal(("Nightbloom", true), (state.SentShown, state.SentAlias));
    }

    [Fact]
    public void ABlockedInstallAsksAgainOnlyOnceADayAndComesBackWhenUnblocked()
    {
        var (sync, state) = Joined();
        var work = sync.Next(At(200), 0, 13, Name, World, false);
        work = sync.Next(At(260), 0, 13, Name, World, false);
        sync.Done(At(260), work, BoardResult.Blocked);
        Assert.True(state.Blocked);
        Assert.Equal(BoardSync.BlockedNotice, sync.Notice);
        Assert.Equal(BoardAction.None, sync.Next(At(260 + 80000), 0, 50, Name, World, false).Action);

        work = sync.Next(At(260 + 86400), 0, 50, Name, World, false);
        Assert.Equal(BoardAction.Put, work.Action);
        sync.Done(At(260 + 86400), work, BoardResult.Ok);
        Assert.False(state.Blocked);
        Assert.Null(sync.Notice);
    }

    [Fact]
    public void ABlockedInstallAsksOnceWhenThePluginLoadsAgain()
    {
        var state = new BoardCharacter { Joined = true, Blocked = true };
        var sync = new BoardSync(state);
        Assert.Equal(BoardAction.Put, sync.Next(T0, 0, 13, Name, World, false).Action);
    }

    [Fact]
    public void AnAliasTheRelayTookBackTakesTheEntryOffTheBoard()
    {
        var (sync, state) = Joined(alias: true);
        var work = sync.Next(At(200), 0, 13, Name, World, false);
        work = sync.Next(At(260), 0, 13, Name, World, false);
        Assert.Equal(BoardAction.Put, work.Action);
        sync.Done(At(260), work, BoardResult.Taken);
        Assert.False(state.Joined);
        Assert.False(state.EverAccepted);
        Assert.True(sync.NoticeIsWarning);
        Assert.Equal(BoardAction.None, sync.Next(At(99999), 0, 50, Name, World, false).Action);
    }

    [Fact]
    public void LeavingDeletesTheEntryAndStopsUpdates()
    {
        var (sync, state) = Joined();
        sync.Leave();
        Assert.False(state.Joined);
        var work = sync.Next(At(10), 0, 13, Name, World, false);
        Assert.Equal(BoardAction.Delete, work.Action);
        sync.Done(At(10), work, BoardResult.Ok);
        Assert.False(state.DeletePending);
        Assert.False(state.EverAccepted);
        Assert.Equal(BoardAction.None, sync.Next(At(3600), 0, 50, Name, World, false).Action);
    }

    [Fact]
    public void LeavingWhileOfflineKeepsTryingTheDeleteAndSendsNoUpdates()
    {
        var (sync, state) = Joined();
        sync.Leave();
        var work = sync.Next(At(10), 0, 13, Name, World, false);
        sync.Done(At(10), work, BoardResult.Unreachable);
        Assert.True(state.DeletePending);
        Assert.Contains("Removal is pending", sync.Notice);
        Assert.Equal(BoardAction.None, sync.Next(At(60), 0, 14, Name, World, false).Action);
        work = sync.Next(At(71), 0, 14, Name, World, false);
        Assert.Equal(BoardAction.Delete, work.Action);
        sync.Done(At(71), work, BoardResult.Ok);
        Assert.False(state.DeletePending);
    }

    [Fact]
    public void AnAnswerThatArrivesAfterLeavingChangesNothing()
    {
        var (sync, state) = New();
        sync.Join(false, "");
        var work = sync.Next(T0, 0, 12, Name, World, false);
        sync.Leave();
        sync.Done(At(1), work, BoardResult.Ok);
        Assert.False(state.EverAccepted);
        Assert.Equal(BoardAction.Delete, sync.Next(At(2), 0, 12, Name, World, false).Action);
    }

    [Fact]
    public void ATestRunSendsNothing()
    {
        var (sync, _) = Joined();
        Assert.Equal(BoardAction.None, sync.Next(At(100), 0, 30, Name, World, testRun: true).Action);
        Assert.Equal(BoardAction.None, sync.Next(At(9000), 0, 30, Name, World, testRun: true).Action);
    }

    [Fact]
    public void ANameTheRelayWouldRefuseIsNeverSent()
    {
        var (sync, _) = New();
        sync.Join(false, "");
        Assert.Equal(BoardAction.None, sync.Next(T0, 0, 12, "", "", false).Action);
        sync.Join(true, "two  spaces");
        Assert.Equal(BoardAction.None, sync.Next(T0, 0, 12, Name, World, false).Action);
    }
}

public class BackupCodeTests
{
    [Fact]
    public void ACodeIsSixGroupsOfFourAndNeverTheSameTwice()
    {
        var code = BackupCode.New();
        Assert.Matches("^([A-HJ-NP-Z2-9]{4}-){5}[A-HJ-NP-Z2-9]{4}$", code);
        Assert.NotEqual(code, BackupCode.New());
    }

    [Fact]
    public void APastedCodeIsTakenInAnyCaseWithOrWithoutDashes()
    {
        var code = BackupCode.New();
        Assert.Equal(code, BackupCode.Normalize("  " + code.ToLowerInvariant().Replace("-", " ") + "\n"));
        Assert.Equal(code, BackupCode.Normalize(code.Replace("-", "")));
        Assert.Null(BackupCode.Normalize(code[..^1]));
        Assert.Null(BackupCode.Normalize(code[..^1] + "0"));
        Assert.Null(BackupCode.Normalize(""));
        Assert.Null(BackupCode.Normalize(null));
    }

    [Fact]
    public void TheIdDoesNotHoldTheCode()
    {
        var code = BackupCode.New();
        Assert.Matches("^[0-9a-f]{64}$", BackupCode.Id(code));
        Assert.Equal(BackupCode.Id(code), BackupCode.Id(code));
        Assert.NotEqual(BackupCode.Id(code), BackupCode.Id(BackupCode.New()));
        Assert.DoesNotContain(code.Replace("-", ""), BackupCode.Id(code), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void OnlyTheCodeOpensWhatItSealed()
    {
        var code = BackupCode.New();
        using var key = BoardKey.Create();
        var export = "{\"Save\":{\"Level\":17},\"Character\":\"Rayla Petal@Balmung\"}";
        var sealedText = BackupCode.Seal(code, new BackupContent(export, key.Export()));

        Assert.Matches("^[A-Za-z0-9_-]+$", sealedText);
        Assert.DoesNotContain("Rayla", sealedText);
        Assert.NotEqual(sealedText, BackupCode.Seal(code, new BackupContent(export, key.Export())));

        var opened = BackupCode.Open(code, sealedText);
        Assert.NotNull(opened);
        Assert.Equal(export, opened.Export);
        Assert.Equal(key.Id, BoardKey.Import(opened.Key)!.Id);

        Assert.Null(BackupCode.Open(BackupCode.New(), sealedText));
        Assert.Null(BackupCode.Open(code, sealedText[..^4] + "AAAA"));
        Assert.Null(BackupCode.Open(code, "not a backup"));
        Assert.Null(BackupCode.Open(code, null));
    }

    [Fact]
    public void ABackupWithoutALeaderboardKeyOpensWithoutOne()
    {
        var code = BackupCode.New();
        var opened = BackupCode.Open(code, BackupCode.Seal(code, new BackupContent("{}", null)));
        Assert.NotNull(opened);
        Assert.Null(opened.Key);
    }

    [Fact]
    public void AnUnplayedCharacterIsStoredWeeklyAndAPlayedOneDaily()
    {
        var at = new DateTime(2027, 1, 2, 12, 0, 0, DateTimeKind.Utc);
        var save = new CharacterSave { Level = 17, Xp = 120.4 };
        var state = new BackupState { Code = BackupCode.New(), UploadedUtc = at, UploadedMark = BackupState.MarkOf(save) };

        Assert.False(state.IsDue(at.AddHours(23), save));
        Assert.False(state.IsDue(at.AddDays(3), save));
        Assert.True(state.IsDue(at.AddDays(7), save));

        save.Xp += 30;
        Assert.False(state.IsDue(at.AddHours(23), save));
        Assert.True(state.IsDue(at.AddHours(24), save));

        // A state from before the mark was kept is stored daily, as it was.
        Assert.True(new BackupState { Code = state.Code, UploadedUtc = at }.IsDue(at.AddHours(24), save));
    }

    [Fact]
    public void ARealSaveFitsWhatTheRelayTakes()
    {
        // Ten times the size of a real export, and hard to pack.
        var big = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(30000));
        Assert.True(BackupCode.Seal(BackupCode.New(), new BackupContent(big, null)).Length < BackupCode.MaxSealedChars);
    }
}

public class CreatorTitleTests
{
    [Fact]
    public void OnlyTheCreatorsCharacterGetsIt()
    {
        var save = new CharacterSave();
        Assert.Null(TitleBook.SyncCreator(save, isCreator: false));
        Assert.DoesNotContain(TitleCatalog.Creator, save.Titles.Unlocked);

        Assert.Equal("The First Sin", TitleBook.SyncCreator(save, isCreator: true)?.Name);
        Assert.Null(TitleBook.SyncCreator(save, isCreator: true));
        Assert.Contains(TitleCatalog.Creator, save.Titles.Unlocked);
        Assert.False(CreatorTitle.IsCreator(0));
        Assert.False(CreatorTitle.IsCreator(12345));
    }

    [Fact]
    public void ASaveThatCarriesItWithoutBeingTheCreatorLosesIt()
    {
        var save = new CharacterSave();
        save.Titles.Unlocked.Add(TitleCatalog.Creator);
        save.Titles.Equipped = TitleCatalog.Creator;
        TitleBook.SyncCreator(save, isCreator: false);
        Assert.DoesNotContain(TitleCatalog.Creator, save.Titles.Unlocked);
        Assert.Null(save.Titles.Equipped);
    }

    [Fact]
    public void AnotherPlayerSendingItIsShownWithoutATitle()
    {
        Assert.Null(CreatorTitle.Shown(TitleCatalog.Creator, "Someone Else@Balmung"));
        Assert.Null(CreatorTitle.Shown(TitleCatalog.Creator, null));
        Assert.Equal("lv_10", CreatorTitle.Shown("lv_10", "Someone Else@Balmung"));
        Assert.Null(CreatorTitle.Shown(null, "Someone Else@Balmung"));
        Assert.False(CreatorTitle.IsCreatorKey("Someone Else@Balmung"));
    }

    [Fact]
    public void ItIsForShowAndHasItsOwnColour()
    {
        var title = TitleCatalog.Find(TitleCatalog.Creator)!;
        Assert.True(title.IsCosmetic);
        Assert.DoesNotContain(TitleCatalog.All.Where(t => t.Id != title.Id), t => PlateComposer.TitleColor(t) == PlateComposer.TitleColor(title));
    }
}
