using System.Collections.ObjectModel;

namespace WoWCharacterTracker.Tests;

// A sync brings the rows up to date instead of making them anew (CharacterRows, ListSync).
public class CharacterRowsTests
{
    const string A = "Player-1-0000000A", B = "Player-1-0000000B";
    readonly GameLookup lookup = new(Flavors.Forever, () => { });
    readonly CharacterRows kept = new();

    static Snapshot Snap(string guid, string name, int level, long seen) => new(guid, name, "Realm", level, "Mage", "MAGE",
        "Gnome", "Gnome", "male", "Fire", "", 20, 1000, "Zone", "Mining 10", "5/0/0", seen, false, "Normal", Money: 100);
    static Entry Level(string guid, int level, long at) => new() { Id = $"{guid}:level:{at}", Kind = "level", Guid = guid, Char = "Character", Level = level, At = at, Seconds = 60, Played = at };
    // Read again from the file: the same in it, none of it the same object.
    static TrackerData Read(int levelOfA, long seenA) => new(
        [.. Enumerable.Range(2, levelOfA - 1).Select(l => Level(A, l, l * 100)), Level(B, 2, 150)],
        [Snap(A, "Character A", levelOfA, seenA), Snap(B, "Character B", 2, 50)])
    {
        Inventories = [Inventory.Parse(B, k => k == "bags" ? "0~1~100~2" : "", _ => 5)],
        XpTable = new() { [1] = 400 },
    };
    List<CharacterRow> Build(TrackerData data) => CharacterRow.Build(data, Flavors.Forever, lookup, kept);

    [Fact]
    public void Only_the_character_that_did_something_changes()
    {
        var before = Build(Read(5, 1000));
        var (a, b) = (before.Single(r => r.Guid == A), before.Single(r => r.Guid == B));
        a.NewTag = "ty";
        var saved = "";
        a.SetNote("A note", text => saved = text);
        var raised = new List<string?>();
        a.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        var after = Build(Read(6, 2000));

        Assert.Same(a, after.Single(r => r.Guid == A));
        Assert.Same(b, after.Single(r => r.Guid == B));
        Assert.Equal((1, 0), (a.Version, b.Version));
        Assert.Contains("", raised); // every binding reads the row again
        Assert.Equal((6, 2000), (a.Level, a.LastSeen));
        Assert.Equal(5, a.Levels.Count);
        Assert.Equal(5, a.Timed.Count);
        Assert.Equal(("ty", "A note", ""), (a.NewTag, a.Note, saved));
    }

    // What a kept row shows is what a new one would: a property Build fills in can't be forgotten.
    [Fact]
    public void A_row_brought_up_to_date_is_like_a_new_one()
    {
        var row = Build(Read(5, 1000)).Single(r => r.Guid == A);
        _ = (row.StatList, row.BestRating, row.RecipeProfessions, row.ReputationList, row.Timed);
        var other = Snap(A, "Character A", 7, 3000) with
        {
            Professions = "Alchemy 20", Stats = "Strength~5", Region = "eu", MplusScore = 12, Recipes = "Alchemy~2329", Zone = "Elsewhere", Surname = "Sur",
            OtherSpec = new SpecBuild(2, "0/5/0", "Frost", "", "1"),
        };
        var data = new TrackerData([Level(A, 7, 900)], [other]) { Inventories = [Inventory.Parse(A, k => k == "gear" ? "1~200" : "", _ => 7)] };
        var fresh = CharacterRow.Build(data, Flavors.Forever, lookup).Single();
        Assert.Same(row, Build(data).Single());
        foreach (var p in typeof(CharacterRow).GetProperties().Where(p => p.PropertyType == typeof(string) || p.PropertyType.IsValueType).Where(p => p.Name != nameof(CharacterRow.Version) && p.CanRead
            && !p.PropertyType.FullName!.StartsWith("System.Windows", StringComparison.Ordinal)))
            Assert.True(Equals(p.GetValue(fresh), p.GetValue(row)), p.Name);
        Assert.Equal(fresh.Highlights.Count, row.Highlights.Count);
        Assert.Equal(fresh.StatList, row.StatList);
        Assert.Same(data.Inventories[0], row.Inventory);
        Assert.Same(row, row.OtherSpec!.Owner);
        Assert.Equal("Alchemy", Assert.Single(row.RecipeProfessions).Profession);
    }

    [Fact]
    public void A_character_gone_and_back_gets_a_new_row()
    {
        var a = Build(Read(5, 1000)).Single(r => r.Guid == A);
        Build(TrackerData.Empty);
        Assert.NotSame(a, Build(Read(5, 1000)).Single(r => r.Guid == A));
        kept.Forget();
        Assert.NotSame(a, Build(Read(5, 1000)).Single(r => r.Guid == A));
    }

    // The others' times on a level don't pile up in the tooltip sync after sync.
    [Fact]
    public void The_level_board_replaces_the_last_one()
    {
        var row = Build(Read(3, 1000)).Single(r => r.Guid == A);
        Dictionary<int, List<LevelRace.Time>> Board(long seconds) => new() { [2] = [new(B, "Character B", seconds)] };
        var board = Board(30);
        row.Leveling.AddOthers(A, board);
        row.Leveling.AddOthers(A, board);
        row.Leveling.AddOthers(A, Board(45));
        Assert.Equal(2, row.Leveling.Bars[0].Tooltip.Split('\n').Length);
        Assert.Contains("45", row.Leveling.Bars[0].Tooltip);
    }

    [Theory]
    [InlineData("abcd", "abcd", 0)]
    [InlineData("abcd", "dabc", 1)] // the one just played moves to the top
    [InlineData("abcd", "eabcd", 1)] // a new moment
    [InlineData("abcd", "eabc", 2)] // and the oldest leaves
    [InlineData("abcd", "acd", 1)]
    [InlineData("abcd", "", 1)]
    [InlineData("", "ab", 3)]
    [InlineData("abcd", "dcxba", -1)]
    public void A_list_changes_only_where_it_differs(string before, string after, int changes)
    {
        var list = new ObservableCollection<string>(before.Select(c => c.ToString()));
        var count = 0;
        list.CollectionChanged += (_, _) => count++;
        list.Become([.. after.Select(c => c.ToString())]);
        Assert.Equal(after, string.Concat(list));
        if (changes >= 0) Assert.Equal(changes, count);
    }
}
