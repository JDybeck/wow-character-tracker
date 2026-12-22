namespace WoWCharacterTracker.Tests;

// Sorting the event screenshots from before the app kept them (the Data page's Old screenshots).
public sealed class OldShotsTests : IDisposable
{
    readonly string dir = Path.Combine(Path.GetTempPath(), "wct-oldshots-" + Guid.NewGuid().ToString("N"));
    string ShotsDir => Path.Combine(dir, "Screenshots");
    readonly long at = DateTimeOffset.UtcNow.AddDays(-20).ToUnixTimeSeconds();

    public OldShotsTests()
    {
        Directory.CreateDirectory(ShotsDir);
        EventShots.Register(dir);
    }

    public void Dispose() => Directory.Delete(dir, recursive: true);

    static Entry Level(long at, int level = 12) => new()
    {
        Id = Guid.NewGuid().ToString("N"), Kind = "level", Char = "Aldric", Surname = "Stonehand", Level = level, At = at, Shot = true,
    };

    string Picture(string name, long writtenAt, byte b = 1)
    {
        var path = Path.Combine(ShotsDir, name);
        File.WriteAllBytes(path, [b]);
        File.SetLastWriteTimeUtc(path, DateTimeOffset.FromUnixTimeSeconds(writtenAt).UtcDateTime);
        return path;
    }

    List<OldShots.Match> Find(params Entry[] events) => OldShots.Find(dir, events, file => File.ReadAllBytes(file)[0] == 9);

    [Fact]
    public void A_picture_taken_right_after_a_moment_is_found_and_the_players_own_are_not()
    {
        Picture("own-before.jpg", at - 30);
        var shot = Picture("shot.jpg", at + 2);
        Picture("own-after.jpg", at + 40);
        var e = Level(at);

        var match = Assert.Single(Find(e));
        Assert.Equal(shot, match.Picture);
        Assert.Equal([e], match.Events);
    }

    [Fact]
    public void A_later_picture_isnt_taken_for_a_moment_whose_own_is_gone()
    {
        Picture("own.jpg", at + 40);
        Assert.Empty(Find(Level(at)));
    }

    [Fact]
    public void A_moment_without_a_shot_an_ask_and_a_recent_one_are_left_out()
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        Picture("a.jpg", at + 1);
        Picture("b.jpg", now - 60);
        Assert.Empty(Find(Level(at) with { Shot = false }, Level(at) with { Kind = "ask", AskedKind = "level" }, Level(now - 61)));
    }

    // The addon can take a data shot in the same second; the event's own picture comes next.
    [Fact]
    public void A_data_shot_is_skipped_for_the_picture_after_it()
    {
        var data = Picture("data.jpg", at, 9);
        var shot = Picture("shot.jpg", at + 2);
        Assert.Equal(shot, Assert.Single(Find(Level(at))).Picture);

        File.Delete(shot);
        Assert.Empty(Find(Level(at)));
        Assert.True(File.Exists(data));
    }

    [Fact]
    public void A_moment_with_a_kept_picture_doesnt_get_another()
    {
        var e = Level(at);
        EventShots.Keep(dir, Picture("shot.jpg", at + 1), [e]);
        Picture("own.jpg", at + 5);
        Assert.Empty(Find(e));
    }

    [Fact]
    public void Sorted_pictures_go_where_new_ones_do_and_undo_puts_them_back()
    {
        var level = Level(at);
        var boss = new Entry { Id = Guid.NewGuid().ToString("N"), Kind = "boss", Char = "Aldric", Surname = "Stonehand", Boss = "Hogger", At = at + 1, Shot = true };
        var shared = Picture("shared.jpg", at + 2, 5);
        var other = Picture("other.jpg", at + 60, 6);
        var later = Level(at + 59, 13);
        var own = Picture("own.jpg", at + 300);
        var written = File.GetLastWriteTimeUtc(shared);

        var sorted = OldShots.Sort(dir, Find(level, boss, later));

        Assert.Equal(2, sorted.Count);
        Assert.False(File.Exists(shared) || File.Exists(other));
        Assert.True(File.Exists(own));
        Assert.All(new[] { level, boss, later }, e => Assert.Equal(EventShots.PathFor(dir, e, "x.jpg"), EventShots.Find(e)));
        Assert.Equal(written, File.GetLastWriteTimeUtc(EventShots.Find(level)!)); // the cleanup goes by it
        Assert.Empty(Find(level, boss, later));

        Assert.Empty(OldShots.Undo(sorted));

        Assert.Equal([5], File.ReadAllBytes(shared));
        Assert.Equal([6], File.ReadAllBytes(other));
        Assert.False(Directory.Exists(Path.GetDirectoryName(EventShots.PathFor(dir, level, "x.jpg"))));
        Assert.Null(EventShots.Find(boss));
        Assert.Equal(2, Find(level, boss, later).Count); // offered again
    }

    [Fact]
    public void Undo_never_overwrites_a_picture()
    {
        var e = Level(at);
        var shot = Picture("shot.jpg", at + 1, 5);
        var sorted = OldShots.Sort(dir, Find(e));
        Picture("shot.jpg", at + 1, 7);

        Assert.Single(OldShots.Undo(sorted));
        Assert.Equal([7], File.ReadAllBytes(shot));
        Assert.Equal([5], File.ReadAllBytes(EventShots.Find(e)!));
    }

    [Fact]
    public void A_missing_screenshots_folder_has_nothing_to_sort() =>
        Assert.Empty(OldShots.Find(Path.Combine(dir, "nowhere"), [Level(at)]));

    // The real check, with a picture that has the addon's grid and one that doesn't.
    [WindowsFact]
    public void The_addons_grid_tells_a_data_shot()
    {
        var data = Path.Combine(ShotsDir, "data.jpg");
        var own = Path.Combine(ShotsDir, "own.jpg");
        const string Payload = "id=a\nkind=level";
        File.WriteAllBytes(data, LiveGridTests.Shot(Payload, "TOPLEFT"));
        File.WriteAllBytes(own, LiveGridTests.Shot(Payload, "TOPLEFT", draw: (px, _, _) => Array.Fill(px, (byte)90)));
        File.SetLastWriteTimeUtc(data, DateTimeOffset.FromUnixTimeSeconds(at + 1).UtcDateTime);
        File.SetLastWriteTimeUtc(own, DateTimeOffset.FromUnixTimeSeconds(at + 2).UtcDateTime);

        Assert.Equal(own, Assert.Single(OldShots.Find(dir, [Level(at)])).Picture);
    }

    [Fact]
    public void The_warning_only_shows_when_the_cleanup_could_take_them()
    {
        var now = new DateTime(2026, 12, 22, 0, 0, 0, DateTimeKind.Utc);
        DateTime[] written = [now.AddDays(-40), now.AddDays(-10)];
        Assert.Equal("", DataViewModel.CleanupWarning(written, 0, 0, now));
        Assert.Equal("", DataViewModel.CleanupWarning(written, 90, 0, now));
        Assert.Contains("after 30 days, so 1 of these", DataViewModel.CleanupWarning(written, 30, 5, now), StringComparison.Ordinal);
        Assert.Contains("at most 5 GB", DataViewModel.CleanupWarning(written, 0, 5, now), StringComparison.Ordinal);
    }
}
