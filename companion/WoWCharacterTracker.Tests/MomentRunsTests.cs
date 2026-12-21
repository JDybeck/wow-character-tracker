namespace WoWCharacterTracker.Tests;

public class MomentRunsTests
{
    static long at = 105_000;
    // Days are 10 000 seconds long here, so a test can put moments on the same day or the one before.
    static DateTime Day(long t) => new DateTime(2026, 1, 1).AddDays(t / 10_000);
    static List<List<Entry>> Of(params Entry[] newestFirst) => MomentRuns.Of(newestFirst, Day);

    static Entry Bg(string guid, bool lost, string where = "Darkspear Islands") =>
        new() { Kind = "bg", Guid = guid, Instance = where, Lost = lost, At = at-- };
    static Entry Duel(string guid, bool lost, string opponent = "Grimtusk") =>
        new() { Kind = "duel", Guid = guid, Opponent = opponent, Lost = lost, At = at-- };
    static Entry Loot(string guid, string item) => new() { Kind = "loot", Guid = guid, Item = item, At = at-- };
    static Entry Level(string guid, int level) => new() { Kind = "level", Guid = guid, Level = level, At = at-- };
    static Entry Skill(string guid, int step, string profession = "Alchemy") =>
        new() { Kind = "profession", Guid = guid, Step = step, Profession = profession, At = at-- };
    static Entry Boss(string guid, string boss, string where = "Molten Core") =>
        new() { Kind = "boss", Guid = guid, Boss = boss, Instance = where, At = at-- };

    static string Line(IReadOnlyList<Entry> run)
    {
        var l = MomentRuns.Line(run);
        return l.Verb + l.Steps + l.Subject + l.Tail;
    }

    [Fact]
    public void Wins_and_losses_in_one_battleground_on_a_day_are_one_row()
    {
        var runs = Of(Bg("p", lost: true, "Arathi Basin"), Bg("p", false), Bg("p", false), Bg("p", false), Bg("p", true), Bg("p", true));
        Assert.Equal([1, 5], runs.Select(r => r.Count));
        Assert.Equal("lost Arathi Basin", Line(runs[0]));
        Assert.Equal("won 3, lost 2 in Darkspear Islands", Line(runs[1]));
    }

    [Fact]
    public void Only_wins_or_only_losses_say_how_many_times()
    {
        Assert.Equal("won Darkspear Islands 3 times", Line([Bg("p", false), Bg("p", false), Bg("p", false)]));
        Assert.Equal("lost Darkspear Islands 2 times", Line([Bg("p", true), Bg("p", true)]));
    }

    [Fact]
    public void A_single_moment_reads_as_always()
    {
        Assert.Equal("won Darkspear Islands", Line([Bg("p", false)]));
        Assert.Equal("looted Felvine Seed", Line([Loot("p", "Felvine Seed")]));
    }

    [Fact]
    public void Moments_in_between_dont_split_a_day()
    {
        var runs = Of(Bg("p", false), Loot("q", "Felvine Seed"), Bg("q", false), Level("p", 9), Bg("p", false));
        Assert.Equal([2, 1, 1, 1], runs.Select(r => r.Count));
        Assert.Equal("p", runs[0][0].Guid);
        Assert.Equal("q", runs[2][0].Guid); // another character's stays its own
    }

    [Fact]
    public void A_new_day_starts_a_new_row()
    {
        at = 30_005;
        var today = Bg("p", false);
        var alsoToday = Bg("p", false);
        at = 29_999;
        var yesterday = Bg("p", false);
        Assert.Equal([2, 1], Of(today, alsoToday, yesterday).Select(r => r.Count));
        at = 105_000;
    }

    [Fact]
    public void Profession_steps_go_lowest_to_highest_one_row_per_profession()
    {
        var runs = Of(Skill("p", 300), Skill("p", 225), Skill("p", 150), Skill("p", 75), Skill("p", 225, "Tailoring"), Skill("p", 150, "Tailoring"));
        Assert.Equal([4, 2], runs.Select(r => r.Count));
        var alchemy = MomentRuns.Line(runs[0]);
        Assert.Equal("reached ", alchemy.Verb);
        Assert.Equal("75, 150, 225, ", alchemy.Steps);
        Assert.Equal("300 Alchemy", alchemy.Subject); // the highest, shown in bold
        Assert.Equal("reached 150, 225 Tailoring", Line(runs[1]));
    }

    [Fact]
    public void Duels_group_by_opponent()
    {
        var runs = Of(Duel("p", false), Duel("p", true), Duel("p", false), Duel("p", false, "Zug"));
        Assert.Equal([3, 1], runs.Select(r => r.Count));
        Assert.Equal("won 2, lost 1 duels against Grimtusk", Line(runs[0]));
        Assert.Equal("won 2 duels against Grimtusk", Line([Duel("p", false), Duel("p", false)]));
        Assert.Equal("lost 2 duels to Grimtusk", Line([Duel("p", true), Duel("p", true)]));
    }

    [Fact]
    public void Items_always_stand_on_their_own()
    {
        Assert.Equal([1, 1, 1], Of(Loot("p", "Felvine Seed"), Loot("p", "Felvine Seed"), Loot("p", "Black Lotus")).Select(r => r.Count));
    }

    [Fact]
    public void Bosses_of_one_instance_name_up_to_three_else_count()
    {
        Assert.Equal("killed Lucifron, Magmadar and Gehennas in Molten Core",
            Line([Boss("p", "Gehennas"), Boss("p", "Magmadar"), Boss("p", "Lucifron")]));
        Assert.Equal("killed Garr in Molten Core 3 times", Line([Boss("p", "Garr"), Boss("p", "Garr"), Boss("p", "Garr")]));
        Assert.Equal("killed 4 bosses in Molten Core",
            Line([Boss("p", "Garr"), Boss("p", "Gehennas"), Boss("p", "Magmadar"), Boss("p", "Lucifron")]));
        Assert.Equal([2, 1], Of(Boss("p", "Garr"), Boss("p", "Hakkar", "Zul'Gurub"), Boss("p", "Gehennas")).Select(r => r.Count));
    }

    [Fact]
    public void Level_ups_of_a_day_are_one_row()
    {
        var runs = Of(Level("p", 6), Level("p", 5), Loot("p", "Felvine Seed"), Level("p", 4));
        Assert.Equal([3, 1], runs.Select(r => r.Count));
        Assert.Equal("reached levels 4 to 6", Line(runs[0]));
        Assert.Equal("reached levels 2, 4, 6", Line([Level("p", 6), Level("p", 4), Level("p", 2)])); // a gap lists them
    }

    [Fact]
    public void Max_level_and_deaths_stand_on_their_own()
    {
        var max = new Entry { Kind = "level", Guid = "p", Level = 60, MaxLevel = true, At = at-- };
        Assert.Equal([1, 1], Of(max, Level("p", 59)).Select(r => r.Count));
        var death = new Entry { Kind = "death", Guid = "p", Level = 20, At = at-- };
        var death2 = new Entry { Kind = "death", Guid = "p", Level = 20, At = at-- };
        Assert.Equal([1, 1], Of(death, death2).Select(r => r.Count));
    }

    [Fact]
    public void Each_moment_of_a_run_says_when_and_a_level_how_long_it_took()
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var timed = new Entry { Kind = "level", Guid = "p", Level = 5, Seconds = 2280, At = now - 3600 };
        var untimed = new Entry { Kind = "level", Guid = "p", Level = 4, At = now - 7200 };
        var lines = MomentRuns.Lines([timed, untimed]).ToList();
        Assert.Equal($"Level 5  ·  took {Format.Duration(2280)}  ·  {Format.Ago(timed.At)}", lines[0]);
        Assert.Equal($"Level 4  ·  {Format.Ago(untimed.At)}", lines[1]);
        var skill = new Entry { Kind = "profession", Guid = "p", Step = 225, Profession = "Alchemy", At = now - 3600 };
        Assert.Equal($"Reached 225 Alchemy  ·  {Format.Ago(skill.At)}", MomentRuns.Lines([skill]).Single());
    }
}
