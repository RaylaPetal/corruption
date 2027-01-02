namespace Corruption.Core;

public sealed partial class SceneEngine
{
    /// Called when the character loads: gives the creator's title to the creator, and takes it from anyone else.
    public void NoteCreator(bool isCreator)
    {
        var had = save.Titles.Unlocked.Contains(TitleCatalog.Creator);
        var given = TitleBook.SyncCreator(save, isCreator);
        if (given is not null)
        {
            host.Notify($"Title unlocked: {given.Name}. {given.HowTo}.");
            host.Celebrate(new GoalReward(RewardKind.Title, given.Name, "", 0, "Creator"));
        }
        if (given is not null || had != save.Titles.Unlocked.Contains(TitleCatalog.Creator)) host.SaveProgress();
    }

    /// What the leaderboard says of this character's season: the tier reached so far, and last season's final tier
    /// when they took part in it. Unlocks the titles those have earned; titles already held are left alone.
    public void NoteBoardTiers(int seasonTier, int? lastSeasonTier)
    {
        if (save.Setup is null || IsExcluded) return;
        var unlocked = TitleBook.UnlockRanks(save, seasonTier, lastSeasonTier);
        foreach (var title in unlocked)
        {
            host.Notify($"Title unlocked: {title.Name}. {title.HowTo}.");
            host.Celebrate(new GoalReward(RewardKind.Title, title.Name, "", 0, "Leaderboard rank"));
        }
        if (unlocked.Count > 0) host.SaveProgress();
    }
}
