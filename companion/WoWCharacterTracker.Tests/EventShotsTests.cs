using static WoWCharacterTracker.Services.Discord.DiscordWebhook;

namespace WoWCharacterTracker.Tests;

// Every event screenshot is kept, a folder per character, named by date and what happened.
public sealed class EventShotsTests : IDisposable
{
    readonly string dir = Path.Combine(Path.GetTempPath(), "wct-shots-" + Guid.NewGuid().ToString("N"));
    readonly Flavor flavor = Flavors.Retail; // TrackerPostingTests uses Forever's posted file at the same time
    string SavedFile => Wow.SavedVarsFile(dir, "ACCOUNT");
    string ShotsDir => Path.Combine(dir, "Screenshots");

    public EventShotsTests()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SavedFile)!);
        Directory.CreateDirectory(ShotsDir);
        Directory.CreateDirectory(ConfigStore.Dir);
        File.Delete(Path.Combine(ConfigStore.Dir, $"posted-{flavor.Key}.json"));
    }

    public void Dispose()
    {
        Directory.Delete(dir, recursive: true);
        File.Delete(Path.Combine(ConfigStore.Dir, $"posted-{flavor.Key}.json"));
    }

    static Entry Level(string name, long at) => new() { Id = "x", Kind = "level", Char = name, Level = 12, At = at, Shot = true };

    [Fact]
    public void A_picture_is_kept_in_its_characters_folder_named_by_date_and_what_happened()
    {
        var at = new DateTimeOffset(2026, 12, 3, 21, 7, 5, TimeSpan.Zero).ToUnixTimeSeconds();
        var path = EventShots.PathFor(dir, Level("Aldric", at), "WoWScrnShot_120326_210707.JPG");
        var local = DateTimeOffset.FromUnixTimeSeconds(at).LocalDateTime;

        Assert.Equal(Path.Combine(ShotsDir, "WoW Character Tracker", "Aldric"), Path.GetDirectoryName(path));
        Assert.Equal($"{local:yyyy-MM-dd HH.mm.ss} Aldric dinged level 12.jpg", Path.GetFileName(path));
    }

    // Forever has surnames: the character's folder is the full name.
    [Fact]
    public void A_forever_characters_folder_has_the_surname()
    {
        var path = EventShots.PathFor(dir, Level("Aldric", 1_700_000_000) with { Surname = "Stonehand" }, "a.jpg");
        Assert.Equal(Path.Combine(ShotsDir, "WoW Character Tracker", "Aldric Stonehand"), Path.GetDirectoryName(path));
    }

    // A folder from before surnames is renamed to the full name the next time a picture is kept,
    // and its pictures are still found.
    [Fact]
    public void An_old_first_name_folder_becomes_the_full_name_folder()
    {
        EventShots.Register(dir);
        var at = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var earlier = Level("Aldric", at - 60) with { Id = "old", Surname = "Stonehand" };
        var oldPath = Path.Combine(EventShots.Dir(dir), "Aldric", Path.GetFileName(EventShots.PathFor(dir, earlier, "x.jpg")));
        Directory.CreateDirectory(Path.GetDirectoryName(oldPath)!);
        File.WriteAllBytes(oldPath, [1]);
        Assert.Equal(oldPath, EventShots.Find(earlier));

        var e = Level("Aldric", at) with { Id = "new", Surname = "Stonehand" };
        var kept = EventShots.Keep(dir, Picture("n.jpg", DateTime.Now), [e])[e.Id];

        var fullDir = Path.Combine(EventShots.Dir(dir), "Aldric Stonehand");
        Assert.Equal(fullDir, Path.GetDirectoryName(kept));
        Assert.False(Directory.Exists(Path.Combine(EventShots.Dir(dir), "Aldric")));
        Assert.Equal(EventShots.PathFor(dir, earlier, "x.jpg"), EventShots.Find(earlier));
    }

    [Fact]
    public void Names_lose_what_Windows_doesnt_allow_in_a_file_name() =>
        Assert.Equal("Aldric killed Onyxia Big one", EventShots.Safe("Aldric killed \"Onyxia\": Big one?..", 120));

    string Picture(string name, DateTime writtenAt, byte b = 1)
    {
        var path = Path.Combine(ShotsDir, name);
        File.WriteAllBytes(path, [b]);
        File.SetLastWriteTime(path, writtenAt);
        return path;
    }

    // The game's picture moves to the kept folder (so a cleanup frees the space), and a boss and the
    // loot that shared its picture each get a name for it.
    [Fact]
    public void A_shared_picture_is_kept_under_each_events_name()
    {
        var at = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var picture = Picture("WoWScrnShot_1.jpg", DateTime.Now);
        var boss = new Entry { Id = "b", Kind = "boss", Char = "Aldric", Boss = "Hogger", At = at, Shot = true };
        var loot = Level("Aldric", at + 1) with { Id = "l" };

        var kept = EventShots.Keep(dir, picture, [boss, loot]);

        Assert.False(File.Exists(picture));
        Assert.Equal(2, kept.Count);
        Assert.All(kept.Values, p => Assert.Equal([1], File.ReadAllBytes(p)));
        Assert.NotEqual(kept["b"], kept["l"]);
    }

    // The app's Show screenshot finds an event's kept picture, also one kept before this session.
    [Fact]
    public void An_events_kept_picture_is_found_for_show_screenshot()
    {
        EventShots.Register(dir);
        var at = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var e = Level("Aldric", at) with { Id = "find-" + Guid.NewGuid().ToString("N") };
        Assert.Null(EventShots.Find(e));

        var kept = EventShots.Keep(dir, Picture("c.jpg", DateTime.Now), [e])[e.Id];
        Assert.Equal(kept, EventShots.Find(e));
        Assert.Equal(kept, EventShots.Find(e with { Id = "another-session" })); // found by its name
        Assert.Null(EventShots.Find(e with { Shot = false }));
    }

    // Show screenshot asks for every bound row on each live event (Home alone has up to 60), so an
    // event's answer is remembered: Keep tells it at once, a second lookup is a dictionary hit (it
    // still answers after the file went behind the app's back, which proves no disk probe), and a
    // cleanup that removed pictures makes the next lookup look again.
    [Fact]
    public void A_lookup_is_remembered_until_a_cleanup_removes_pictures()
    {
        EventShots.Register(dir);
        var e = Level("Character A", DateTimeOffset.UtcNow.ToUnixTimeSeconds()) with { Id = "remember-" + Guid.NewGuid().ToString("N") };
        var byName = EventShots.PathFor(dir, e, "x.jpg");
        Directory.CreateDirectory(Path.GetDirectoryName(byName)!);
        File.WriteAllBytes(byName, [1]);

        var kept = EventShots.Keep(dir, Picture("k.jpg", DateTime.Now), [e])[e.Id]; // " (2).jpg": the name is taken
        Assert.Equal(kept, EventShots.Find(e));
        File.Delete(kept);
        Assert.Equal(kept, EventShots.Find(e));

        var old = Path.Combine(EventShots.Dir(dir), "Character A", "old.jpg");
        File.WriteAllBytes(old, [1]);
        File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddDays(-40));
        Assert.Equal(1, EventShots.Purge(dir, days: 30, maxGb: 0));
        Assert.Equal(byName, EventShots.Find(e)); // looked again: found by its name
    }

    [Fact]
    public void Two_moments_with_the_same_name_dont_overwrite_each_other()
    {
        var e = Level("Aldric", DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        var first = EventShots.Keep(dir, Picture("a.jpg", DateTime.Now, 1), [e])["x"];
        var second = EventShots.Keep(dir, Picture("b.jpg", DateTime.Now, 2), [e])["x"];

        Assert.NotEqual(first, second);
        Assert.EndsWith(" (2).jpg", second, StringComparison.Ordinal);
        Assert.Equal([1], File.ReadAllBytes(first));
    }

    // The cleanup: older than the days picked go, then the oldest until it's under the size. Only
    // in the kept folder: the game's own pictures stay.
    [Fact]
    public void The_cleanup_removes_old_kept_pictures_and_never_the_games()
    {
        var keptDir = Path.Combine(EventShots.Dir(dir), "Aldric");
        Directory.CreateDirectory(keptDir);
        void Kept(string name, int daysOld)
        {
            var path = Path.Combine(keptDir, name);
            File.WriteAllBytes(path, [1]);
            File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddDays(-daysOld));
        }
        Kept("old.jpg", 40);
        Kept("new.jpg", 2);
        var own = Picture("own.jpg", DateTime.Now.AddDays(-400));

        Assert.Equal(0, EventShots.Purge(dir, days: 0, maxGb: 0));
        Assert.Equal(1, EventShots.Purge(dir, days: 30, maxGb: 0));
        Assert.Equal(["new.jpg"], Directory.GetFiles(keptDir).Select(Path.GetFileName));
        Assert.True(File.Exists(own));

        File.Delete(Path.Combine(keptDir, "new.jpg"));
        Assert.Equal(0, EventShots.Purge(dir, days: 30, maxGb: 0));
        Assert.False(Directory.Exists(keptDir)); // an emptied character folder goes too
    }

    // Every event's picture is kept once nothing else can claim it, posted or not; with keeping
    // off it stays where the game put it.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Event_screenshots_are_kept_after_their_window(bool keep)
    {
        var at = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 200;
        var picture = Picture("WoWScrnShot_old.jpg", DateTimeOffset.FromUnixTimeSeconds(at).LocalDateTime.AddSeconds(1));
        File.WriteAllText(SavedFile, "WoWCharacterTrackerDB = { events = { " +
            $"{{ id = 'a', kind = 'level', guid = 'Player-1-0000000A', char = 'Aldric', level = 20, at = {at}, shot = true }}" + " } }");

        var settings = new FlavorSettings { KeepShots = keep };
        using var tracker = new Tracker(flavor, dir, () => [], () => settings, _ => [], (_, _, _) => Task.FromResult(Result.Sent), backfill: true)
        {
            KeepShotsSince = at - 10,
        };
        await tracker.SyncAsync(report: true);

        Assert.Equal(!keep, File.Exists(picture));
        var kept = Directory.Exists(EventShots.Dir(dir)) ? Directory.GetFiles(EventShots.Dir(dir), "*", SearchOption.AllDirectories) : [];
        Assert.Equal(keep ? 1 : 0, kept.Length);
        if (keep) Assert.EndsWith(" Aldric dinged level 20.jpg", kept[0], StringComparison.Ordinal);
    }
    // A run's post has no screenshot of its own. With First kill only holding back an end boss killed
    // before, the run's post carries that boss's picture, so a farmed run isn't posted bare. It isn't
    // deleted as an unposted boss's picture before the run gets it (keeping off).
    [Fact]
    public async Task A_run_post_gets_its_held_back_end_boss_picture()
    {
        var at = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 200;
        var picture = Picture("WoWScrnShot_boss.jpg", DateTimeOffset.FromUnixTimeSeconds(at).LocalDateTime.AddSeconds(1));
        string Boss(string id, long when, string run) =>
            $"{{ id = '{id}', kind = 'boss', boss = 'Hogger', guid = 'Player-1-0000000A', char = 'Aldric', level = 60, at = {when}, shot = true{run} }}";
        File.WriteAllText(SavedFile, "WoWCharacterTrackerDB = { events = { "
            + Boss("first", at - 86_400, "") + ", " + Boss("again", at, ", run = 1000")
            + $", {{ id = 'Player-1-0000000A:run:1000', kind = 'run', guid = 'Player-1-0000000A', char = 'Aldric', level = 60, instance = 'Elwynn Keep', bosses = 'Hogger', cleared = true, at = {at + 70} }}"
            + " } }");

        var settings = new FlavorSettings { PostBosses = true, PostRuns = true, FirstBossKillOnly = true, KeepShots = false };
        settings.SetShot("boss", true);
        var hook = new WebhookInfo { Name = "hook", Url = "https://example.invalid" };
        var sent = new List<(string Id, string? Shot)>();
        using var tracker = new Tracker(flavor, dir, () => [hook], () => settings, _ => [hook],
            (_, e, shot) => { lock (sent) sent.Add((e.Id, shot)); return Task.FromResult(Result.Sent); }, backfill: true)
        {
            KeepShotsSince = at + 1_000, // nothing kept: the picture stays where the game put it
        };
        await tracker.SyncAsync(report: true);

        var run = Assert.Single(sent, p => p.Id.EndsWith(":run:1000", StringComparison.Ordinal));
        Assert.Equal(picture, run.Shot);
        Assert.DoesNotContain(sent, p => p.Id == "again"); // killed before: its own post stays back
        Assert.True(File.Exists(picture));
    }
    // With "End boss in the dungeon run's post" on (the default), the end boss isn't posted on its
    // own, a first kill too: the run's post comes with its picture.
    [Fact]
    public async Task A_run_post_takes_the_place_of_its_end_boss()
    {
        var at = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 200;
        var picture = Picture("WoWScrnShot_boss.jpg", DateTimeOffset.FromUnixTimeSeconds(at).LocalDateTime.AddSeconds(1));
        File.WriteAllText(SavedFile, "WoWCharacterTrackerDB = { events = { "
            + $"{{ id = 'kill', kind = 'boss', boss = 'Hogger', guid = 'Player-1-0000000A', char = 'Aldric', level = 20, at = {at}, shot = true, run = 1000 }}"
            + $", {{ id = 'Player-1-0000000A:run:1000', kind = 'run', guid = 'Player-1-0000000A', char = 'Aldric', level = 20, instance = 'Elwynn Keep', bosses = 'Hogger', cleared = true, at = {at + 70} }}"
            + " } }");

        var settings = new FlavorSettings { PostBosses = true, PostRuns = true, FirstBossKillOnly = false, KeepShots = false };
        settings.SetShot("boss", true);
        var hook = new WebhookInfo { Name = "hook", Url = "https://example.invalid" };
        var sent = new List<(string Id, string? Shot)>();
        using var tracker = new Tracker(flavor, dir, () => [hook], () => settings, _ => [hook],
            (_, e, shot) => { lock (sent) sent.Add((e.Id, shot)); return Task.FromResult(Result.Sent); }, backfill: true)
        {
            KeepShotsSince = at + 1_000,
        };
        await tracker.SyncAsync(report: true);

        var run = Assert.Single(sent);
        Assert.EndsWith(":run:1000", run.Id, StringComparison.Ordinal);
        Assert.Equal(picture, run.Shot);
    }
}
