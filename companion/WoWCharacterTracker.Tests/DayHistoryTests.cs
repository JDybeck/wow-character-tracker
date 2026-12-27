namespace WoWCharacterTracker.Tests;

// DayHistory: the days kept for the Stats page's month and all time, after the addon has dropped them.
public sealed class DayHistoryTests : IDisposable
{
    readonly string dir = Path.Combine(Path.GetTempPath(), "wct-dayhistory-" + Guid.NewGuid().ToString("N"));
    string FilePath => Path.Combine(dir, "days-test.json");

    public DayHistoryTests() => Directory.CreateDirectory(dir);
    public void Dispose()
    {
        DayHistory.WaitForWrites(FilePath); // the file is written on a worker thread; Windows won't delete a folder mid-write
        Directory.Delete(dir, recursive: true);
    }

    static DayTotals OnDay(string guid, string day, int quests = 0, long money = 0) => new(guid, day, 0, 0, 0, money, quests, 0, 0, 0, 0);

    [Fact]
    public void Days_the_addon_dropped_are_kept_and_survive_a_restart()
    {
        new DayHistory(FilePath).Add([OnDay("y1", "2026-10-01", quests: 9), OnDay("y1", "2026-11-13", quests: 3)]);

        // Later the addon only has the newest day; the old one stays, also for a new app run.
        var days = new DayHistory(FilePath).Add([OnDay("y1", "2026-11-13", quests: 4)]);

        Assert.Equal([("2026-10-01", 9), ("2026-11-13", 4)], days.Select(d => (d.Day, d.Quests)));
    }

    // Another program has the file open: what's in it stays, and joins the days read meanwhile.
    [Fact]
    public void A_locked_file_isnt_overwritten()
    {
        new DayHistory(FilePath).Add([OnDay("y1", "2026-10-01", quests: 9)]);
        DayHistory.WaitForWrites(FilePath);

        var history = new DayHistory(FilePath);
        using (File.Open(FilePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            Assert.Single(history.Add([OnDay("y1", "2026-11-13", quests: 3)]));

        Assert.Equal(["2026-10-01", "2026-11-13"], history.Add([]).Select(d => d.Day));
        DayHistory.WaitForWrites(FilePath);
        Assert.Equal(["2026-10-01", "2026-11-13"], new DayHistory(FilePath).All.Select(d => d.Day));
    }

    [Fact]
    public void A_damaged_file_is_kept_beside_the_new_one()
    {
        File.WriteAllText(FilePath, "[{ damaged");
        new DayHistory(FilePath).Add([OnDay("y1", "2026-11-13", quests: 3)]);
        Assert.Equal("[{ damaged", File.ReadAllText(FilePath + ".broken"));
    }

    [Fact]
    public void One_per_character_and_day_the_busiest_and_of_equals_the_latest()
    {
        var days = DayHistory.OnePerDay(
        [
            OnDay("y1", "2026-11-14", quests: 5, money: 100),
            OnDay("y1", "2026-11-14", quests: 5, money: 300), // same counts, gold moved on
            OnDay("y1", "2026-11-14", quests: 2, money: 900), // an older copy with fewer quests
            OnDay("r1", "2026-11-14", quests: 1),
        ]);

        Assert.Equal(2, days.Count);
        var mine = Assert.Single(days, d => d.Guid == "y1");
        Assert.Equal(300, mine.Money);
    }

    [Fact]
    public void A_friends_moment_counts_round_trip()
    {
        var day = OnDay("r1", "2026-11-14", quests: 2) with { HasMoments = true, Bosses = 3, Deaths = 1 };

        Assert.Equal([day], DayHistory.Deserialize(DayHistory.Serialize([day])));
    }

    [Fact]
    public void Adding_picks_like_one_per_day_and_keeps_the_list_when_nothing_changed()
    {
        var history = new DayHistory(FilePath);
        var seen = new[]
        {
            OnDay("y1", "2026-11-14", quests: 5, money: 100),
            OnDay("r1", "2026-11-13", quests: 1),
            OnDay("y1", "2026-11-14", quests: 5, money: 300), // same counts, gold moved on
            OnDay("y1", "2026-11-14", quests: 2, money: 900), // an older copy with fewer quests
            OnDay("y1", "2026-11-12", quests: 7),
        };

        var days = history.Add(seen);

        Assert.Equal(DayHistory.OnePerDay(seen), days);
        Assert.Same(days, history.Add(seen)); // nothing new: the same list, no rebuild or write
        var later = history.Add([OnDay("y1", "2026-11-14", quests: 6)]);
        Assert.Equal(6, Assert.Single(later, d => d.Guid == "y1" && d.Day == "2026-11-14").Quests);
        Assert.Equal(DayHistory.OnePerDay(later), later);
        Assert.Equal(later, new DayHistory(FilePath).All); // written, and read back after the write
    }

    [Fact]
    public void A_broken_file_starts_over_instead_of_failing()
    {
        File.WriteAllText(FilePath, "{ not json");

        var days = new DayHistory(FilePath).Add([OnDay("y1", "2026-11-14", quests: 1)]);

        Assert.Single(days);
    }
}
