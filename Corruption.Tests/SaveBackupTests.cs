using Corruption.Core;

namespace Corruption.Tests;

public sealed class SaveBackupTests : IDisposable
{
    private readonly string dir = Path.Combine(Path.GetTempPath(), $"corruption-tests-{Guid.NewGuid():N}");
    private string SavePath => Path.Combine(dir, "progress.json");
    private string BackupDir => Path.Combine(dir, "backups");

    public SaveBackupTests() => Directory.CreateDirectory(dir);

    public void Dispose() => Directory.Delete(dir, recursive: true);

    private static ProgressFile WithLevel(int level)
    {
        var file = new ProgressFile();
        file.Characters["1"] = new CharacterSave { Level = level };
        return file;
    }

    [Fact]
    public void SavingOverAFileLeavesValidJsonAndNoTemp()
    {
        JsonStore.Save(SavePath, WithLevel(3));
        JsonStore.Save(SavePath, WithLevel(27));

        Assert.False(File.Exists($"{SavePath}.tmp"));
        var loaded = JsonStore.Load<ProgressFile>(SavePath, out var error);
        Assert.Null(error);
        Assert.Equal(27, loaded.Characters["1"].Level);
    }

    private static readonly DateTime Day1 = new(2026, 12, 1, 15, 0, 0, DateTimeKind.Utc);

    private string Backup(string name) => Path.Combine(BackupDir, name);

    private string[] BackupNames()
        => Directory.Exists(BackupDir) ? Directory.GetFiles(BackupDir).Select(Path.GetFileName).Order().ToArray()! : [];

    [Fact]
    public void FirstSaveOfTheDayIsBackedUp()
    {
        JsonStore.Save(SavePath, WithLevel(5));
        Assert.Null(SaveBackups.TryDaily(SavePath, BackupDir, Day1));
        Assert.Equal(["progress-20261201.json"], BackupNames());
        Assert.Equal(5, JsonStore.Load<ProgressFile>(Backup("progress-20261201.json"), out _).Characters["1"].Level);
    }

    [Fact]
    public void LaterSavesTheSameDayDontRewriteIt()
    {
        JsonStore.Save(SavePath, WithLevel(5));
        SaveBackups.TryDaily(SavePath, BackupDir, Day1);
        JsonStore.Save(SavePath, WithLevel(6));
        SaveBackups.TryDaily(SavePath, BackupDir, Day1.AddHours(5));
        Assert.Equal(5, JsonStore.Load<ProgressFile>(Backup("progress-20261201.json"), out _).Characters["1"].Level);
    }

    [Fact]
    public void OnlyTheNewestSevenDailyBackupsAreKept()
    {
        JsonStore.Save(SavePath, WithLevel(5));
        for (var i = 0; i < 8; i++) SaveBackups.TryDaily(SavePath, BackupDir, Day1.AddDays(i));
        var names = BackupNames();
        Assert.Equal(SaveBackups.DailyKept, names.Length);
        Assert.DoesNotContain("progress-20261201.json", names);
        Assert.Contains("progress-20261208.json", names);
    }

    [Fact]
    public void AFailedBackupReturnsAnErrorInsteadOfThrowing()
    {
        // The source doesn't exist, so the copy fails.
        var error = SaveBackups.TryDaily(SavePath, BackupDir, Day1);
        Assert.NotNull(error);
    }

    [Fact]
    public void SafetyCopiesAndDailyCopiesRotateApart()
    {
        JsonStore.Save(SavePath, WithLevel(5));
        for (var i = 0; i < 7; i++) SaveBackups.Safety(SavePath, BackupDir, Day1.AddMinutes(i));
        for (var i = 0; i < 9; i++) SaveBackups.TryDaily(SavePath, BackupDir, Day1.AddDays(i));
        var names = BackupNames();
        Assert.Equal(SaveBackups.SafetyKept, names.Count(n => n.StartsWith("pre-import-")));
        Assert.Equal(SaveBackups.DailyKept, names.Count(n => n.StartsWith("progress-")));
        Assert.DoesNotContain("pre-import-20261201150000.json", names);
        Assert.Contains("pre-import-20261201150600.json", names);
    }

    private void Damage(string path) => File.WriteAllText(path, "{ not json");

    [Fact]
    public void ADamagedSaveRecoversFromTheNewestBackup()
    {
        JsonStore.Save(SavePath, WithLevel(20));
        SaveBackups.TryDaily(SavePath, BackupDir, Day1);
        JsonStore.Save(SavePath, WithLevel(27));
        SaveBackups.TryDaily(SavePath, BackupDir, Day1.AddDays(1));
        Damage(SavePath);

        var loaded = SaveBackups.LoadWithRecovery<ProgressFile>(SavePath, BackupDir, out var message);
        Assert.Equal(27, loaded.Characters["1"].Level);
        Assert.Contains("couldn't be read", message);
        Assert.Contains("2026", message);
        Assert.Contains(Directory.GetFiles(dir), f => Path.GetFileName(f).StartsWith("progress.json.bak-"));
    }

    [Fact]
    public void ADamagedNewestBackupFallsBackToAnOlderOne()
    {
        JsonStore.Save(SavePath, WithLevel(20));
        SaveBackups.TryDaily(SavePath, BackupDir, Day1);
        SaveBackups.TryDaily(SavePath, BackupDir, Day1.AddDays(1));
        Damage(Backup("progress-20261202.json"));
        Damage(SavePath);

        var loaded = SaveBackups.LoadWithRecovery<ProgressFile>(SavePath, BackupDir, out _);
        Assert.Equal(20, loaded.Characters["1"].Level);
        // A backup that won't read is left alone, not renamed.
        Assert.True(File.Exists(Backup("progress-20261202.json")));
    }

    [Fact]
    public void AMissingSaveRecoversFromABackup()
    {
        JsonStore.Save(SavePath, WithLevel(12));
        SaveBackups.TryDaily(SavePath, BackupDir, Day1);
        File.Delete(SavePath);

        var loaded = SaveBackups.LoadWithRecovery<ProgressFile>(SavePath, BackupDir, out var message);
        Assert.Equal(12, loaded.Characters["1"].Level);
        Assert.Contains("missing", message);
    }

    [Fact]
    public void AFreshInstallLoadsEmptyWithNoMessage()
    {
        var loaded = SaveBackups.LoadWithRecovery<ProgressFile>(SavePath, BackupDir, out var message);
        Assert.Empty(loaded.Characters);
        Assert.Null(message);
    }

    [Fact]
    public void ANormalLoadIgnoresBackups()
    {
        JsonStore.Save(SavePath, WithLevel(3));
        SaveBackups.TryDaily(SavePath, BackupDir, Day1);
        JsonStore.Save(SavePath, WithLevel(4));

        var loaded = SaveBackups.LoadWithRecovery<ProgressFile>(SavePath, BackupDir, out var message);
        Assert.Equal(4, loaded.Characters["1"].Level);
        Assert.Null(message);
    }

    [Fact]
    public void NoUsableBackupStartsFreshAndSaysSo()
    {
        JsonStore.Save(SavePath, WithLevel(3));
        SaveBackups.TryDaily(SavePath, BackupDir, Day1);
        Damage(Backup("progress-20261201.json"));
        Damage(SavePath);

        var loaded = SaveBackups.LoadWithRecovery<ProgressFile>(SavePath, BackupDir, out var message);
        Assert.Empty(loaded.Characters);
        Assert.Contains("starts fresh", message);
    }

    [Fact]
    public void AZeroFilledSaveLikeTheReportedOneIsRecovered()
    {
        JsonStore.Save(SavePath, WithLevel(27));
        SaveBackups.TryDaily(SavePath, BackupDir, Day1);
        // What a crash mid-save left behind: the first 24 KB zeroed, the tail still JSON.
        var tail = System.Text.Encoding.UTF8.GetBytes(JsonStore.Serialize(WithLevel(1)));
        File.WriteAllBytes(SavePath, [.. new byte[24576], .. tail]);

        var loaded = SaveBackups.LoadWithRecovery<ProgressFile>(SavePath, BackupDir, out var message);
        Assert.Equal(27, loaded.Characters["1"].Level);
        Assert.NotNull(message);
    }
    private static CharacterSave Rich() => new()
    {
        Level = 27,
        Xp = 40,
        Setup = new ProfileSetup { Decay = DecayMode.Harsh },
        Titles = new TitleSave { Unlocked = ["crowd_pleaser"], Equipped = "crowd_pleaser", Initialized = true },
        Goals = new GoalSave { Achievements = ["first_taste"] },
        Wallet = new Wallet { Sins = 1234 },
    };

    [Fact]
    public void AnExportRoundTrips()
    {
        var text = ProgressExport.Create(Rich(), "Someone@World", "0.3.9.0", Day1).Serialize();
        var export = ProgressExport.Parse(text, out var error);

        Assert.Null(error);
        Assert.NotNull(export);
        Assert.Equal("Someone@World", export.Character);
        Assert.Equal(Day1, export.ExportedUtc);
        var save = export.Save!;
        Assert.Equal(27, save.Level);
        Assert.Equal(40, save.Xp);
        Assert.Equal("crowd_pleaser", save.Titles.Equipped);
        Assert.Contains("first_taste", save.Goals.Achievements);
        Assert.Equal(1234, save.Wallet.Sins);
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("[1, 2]")]
    [InlineData("{\"Characters\": {}}")]
    [InlineData("{\"Format\": 1}")]
    public void ANonExportIsRefused(string text)
    {
        Assert.Null(ProgressExport.Parse(text, out var error));
        Assert.Contains("isn't a Corruption progress export", error);
    }

    [Fact]
    public void ANewerFormatIsRefused()
    {
        var export = ProgressExport.Create(Rich(), "Someone@World", "9.0.0.0", Day1);
        export.Format = ProgressExport.CurrentFormat + 1;
        Assert.Null(ProgressExport.Parse(export.Serialize(), out var error));
        Assert.Contains("Update the plugin", error);
    }

    [Fact]
    public void AnOlderExportMissingNewFieldsTakesDefaults()
    {
        var export = ProgressExport.Parse("{\"Format\": 1, \"Save\": {\"Level\": 9}}", out var error);
        Assert.Null(error);
        Assert.Equal(9, export!.Save!.Level);
        Assert.NotNull(export.Save.Titles);
        Assert.Equal(long.MinValue, export.Save.LastFullMoonCycle);
    }

    [Fact]
    public void AnOldImportDoesntFade()
    {
        var save = Rich();
        save.LastVerifiedUtc = Day1;
        save.FadedThroughUtc = Day1;
        var importedAt = Day1.AddDays(30);

        ProgressExport.PrepareForImport(save, importedAt);
        Assert.False(Progression.ApplyFading(save, importedAt.AddMinutes(1), TestBalance.Classic()));
        Assert.Equal(27, save.Level);
    }
}
