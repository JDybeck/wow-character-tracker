namespace WoWCharacterTracker.Tests;

public class MomentRunsTests
{
    static long at = 1000;
    static Entry Bg(string guid, bool lost, string where = "Darkspear Islands") =>
        new() { Kind = "bg", Guid = guid, Instance = where, Lost = lost, At = at-- };
    static Entry Duel(string guid, bool lost, string opponent = "Grimtusk") =>
        new() { Kind = "duel", Guid = guid, Opponent = opponent, Lost = lost, At = at-- };
    static Entry Loot(string guid, string item) => new() { Kind = "loot", Guid = guid, Item = item, At = at-- };
    static Entry Level(string guid, int level) => new() { Kind = "level", Guid = guid, Level = level, At = at-- };

    static string Line(IReadOnlyList<Entry> run)
    {
        var (verb, subject, tail) = MomentRuns.Line(run);
        return verb + subject + tail;
    }

    [Fact]
    public void Wins_and_losses_in_one_battleground_are_one_row()
    {
        var runs = MomentRuns.Of([Bg("p", lost: true, "Arathi Basin"), Bg("p", false), Bg("p", false), Bg("p", false), Bg("p", true), Bg("p", true)]);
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
    public void Another_characters_moments_in_between_dont_break_a_run()
    {
        var runs = MomentRuns.Of([Bg("p", false), Loot("q", "Felvine Seed"), Bg("p", false)]);
        Assert.Equal(["p", "q"], runs.Select(r => r[0].Guid));
        Assert.Equal(2, runs[0].Count);
    }

    [Fact]
    public void The_same_characters_other_moment_in_between_does()
    {
        var runs = MomentRuns.Of([Bg("p", false), Loot("p", "Felvine Seed"), Bg("p", false)]);
        Assert.Equal([1, 1, 1], runs.Select(r => r.Count));
    }

    [Fact]
    public void Duels_group_by_opponent()
    {
        var runs = MomentRuns.Of([Duel("p", false), Duel("p", true), Duel("p", false), Duel("p", false, "Zug")]);
        Assert.Equal([3, 1], runs.Select(r => r.Count));
        Assert.Equal("won 2, lost 1 duels against Grimtusk", Line(runs[0]));
        Assert.Equal("won 2 duels against Grimtusk", Line([Duel("p", false), Duel("p", false)]));
        Assert.Equal("lost 2 duels to Grimtusk", Line([Duel("p", true), Duel("p", true)]));
    }

    [Fact]
    public void Same_loot_groups_other_loot_and_level_ups_dont()
    {
        Assert.Equal([2, 1], MomentRuns.Of([Loot("p", "Felvine Seed"), Loot("p", "Felvine Seed"), Loot("p", "Black Lotus")]).Select(r => r.Count));
        Assert.Equal("looted Felvine Seed 2 times", Line([Loot("p", "Felvine Seed"), Loot("p", "Felvine Seed")]));
        Assert.Equal([1, 1], MomentRuns.Of([Level("p", 11), Level("p", 10)]).Select(r => r.Count));
    }
}
