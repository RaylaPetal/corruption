using Corruption.Core;

namespace Corruption.Tests;

/// Rerolling a daily goal: the doubling price, what can replace it, and what can't be rerolled.
public class RerollTests
{
    private static readonly DateTime T0 = new(2026, 1, 7, 12, 0, 0, DateTimeKind.Utc);

    private static (CharacterSave Save, GoalBook Book) Rolled(long sins)
    {
        var save = new CharacterSave { Setup = new ProfileSetup(), Wallet = { Sins = sins } };
        var book = new GoalBook(save);
        book.Roll(T0);
        return (save, book);
    }

    [Fact]
    public void ThePriceDoublesThroughTheDay()
    {
        var (save, book) = Rolled(1000);
        Assert.Equal(40, book.RerollPrice(T0));
        Assert.Null(book.Reroll(0, T0));
        Assert.Equal(960, save.Wallet.Sins);
        Assert.Equal(80, book.RerollPrice(T0));
        Assert.Null(book.Reroll(1, T0));
        Assert.Equal(880, save.Wallet.Sins);
        Assert.Equal(160, book.RerollPrice(T0));
        Assert.Equal(120, save.Wallet.SpentTotal);
    }

    [Fact]
    public void ThePriceStartsOverTheNextDay()
    {
        var (_, book) = Rolled(1000);
        for (var i = 0; i < 3; i++) Assert.Null(book.Reroll(0, T0));
        Assert.Equal(320, book.RerollPrice(T0));
        var tomorrow = T0.AddDays(1);
        Assert.Equal(40, book.RerollPrice(tomorrow));
        Assert.Null(book.Reroll(0, tomorrow));
        Assert.Equal(80, book.RerollPrice(tomorrow));
    }

    [Fact]
    public void HereticHalvesIt()
    {
        var (save, book) = Rolled(1000);
        save.Titles.Unlocked.Add("shop_heretic");
        save.Titles.Equipped = "shop_heretic";
        Assert.Equal(20, book.RerollPrice(T0));
        Assert.Null(book.Reroll(0, T0));
        Assert.Equal(40, book.RerollPrice(T0));
    }

    [Fact]
    public void ADoneGoalCantBeRerolled()
    {
        var (save, book) = Rolled(1000);
        save.Goals.Daily[0].Done = true;
        var id = save.Goals.Daily[0].Id;
        Assert.Equal("Completed goals can't be rerolled.", book.Reroll(0, T0));
        Assert.Equal((id, 1000L), (save.Goals.Daily[0].Id, save.Wallet.Sins));
    }

    [Fact]
    public void TooFewSins()
    {
        var (save, book) = Rolled(10);
        var id = save.Goals.Daily[0].Id;
        Assert.Equal("You need 30 more Sins to reroll.", book.Reroll(0, T0));
        Assert.Equal((id, 10L), (save.Goals.Daily[0].Id, save.Wallet.Sins));
    }

    [Fact]
    public void NeedsSetup()
    {
        var (save, book) = Rolled(1000);
        save.Setup = null;
        Assert.NotNull(book.Reroll(0, T0));
        Assert.Equal(1000, save.Wallet.Sins);
    }

    [Fact]
    public void TheNewGoalStartsFromNothing()
    {
        var (save, book) = Rolled(1000);
        save.Goals.Daily[0].Progress = 5;
        var old = save.Goals.Daily[0].Id;
        Assert.Null(book.Reroll(0, T0));
        Assert.NotEqual(old, save.Goals.Daily[0].Id);
        Assert.Equal(0, save.Goals.Daily[0].Progress);
        Assert.False(save.Goals.Daily[0].Done);
    }

    [Fact]
    public void NoGoalComesBackOrRepeatsUntilThePoolRunsOut()
    {
        var (save, book) = Rolled(100_000);
        var seen = save.Goals.Daily.Select(g => g.Id).ToHashSet();
        var eligible = GoalCatalog.Daily.Count(g => g.Eligible?.Invoke(save) != false);
        for (var i = 0; i < eligible - GoalCatalog.DailyCount; i++)
        {
            Assert.Null(book.Reroll(0, T0));
            Assert.True(seen.Add(save.Goals.Daily[0].Id), "a goal came back");
            Assert.Equal(GoalCatalog.DailyCount, save.Goals.Daily.Select(g => g.Id).Distinct().Count());
        }
        var sins = save.Wallet.Sins;
        Assert.Equal("There's no other goal to pick today.", book.Reroll(0, T0));
        Assert.Equal(sins, save.Wallet.Sins);
    }

    [Fact]
    public void TheEngineSaysWhatChanged()
    {
        var r = new EngineRig();
        r.Run(1);
        // The rig starts its day with no goals, so a test's XP can't depend on a pick.
        r.Save.Goals.Daily.Add(new GoalState { Id = "d_climax1" });
        r.Save.Wallet.Sins = 100;
        Assert.Null(r.Engine.RerollGoal(0, r.Now));
        Assert.Contains(r.Host.Notes, n => n.StartsWith("Rerolled \""));
        Assert.Equal(60, r.Save.Wallet.Sins);
    }
}
