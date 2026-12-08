namespace WoWCharacterTracker.Tests;

// Tracker: posting runs apart from reading, so a slow webhook never holds back what the app shows.
public sealed class TrackerPostingTests : IDisposable
{
    readonly string dir = Path.Combine(Path.GetTempPath(), "wct-tracker-" + Guid.NewGuid().ToString("N"));
    readonly Flavor flavor = Flavors.Forever;
    string SavedFile => Wow.SavedVarsFile(dir, "ACCOUNT");

    public TrackerPostingTests()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SavedFile)!);
        Directory.CreateDirectory(ConfigStore.Dir); // a fresh machine has none yet
        File.Delete(Path.Combine(ConfigStore.Dir, $"posted-{flavor.Key}.json"));
    }

    public void Dispose()
    {
        Directory.Delete(dir, recursive: true);
        File.Delete(Path.Combine(ConfigStore.Dir, $"posted-{flavor.Key}.json"));
    }

    void Save(params string[] ids) => File.WriteAllText(SavedFile,
        "WoWCharacterTrackerDB = { events = { " + string.Join(", ", ids.Select((id, i) =>
            $"{{ id = '{id}', kind = 'ask', askedKind = 'level', guid = 'Player-1-0000000A', char = 'Zeb', level = 10, at = {1_700_000_000 + i} }}")) + " } }");

    [Fact]
    public async Task A_slow_webhook_doesnt_hold_back_new_data_and_posts_stay_in_order()
    {
        var hook = new WebhookInfo { Name = "hook", Url = "https://example.invalid" };
        var release = new TaskCompletionSource();
        var postedIds = new List<string>();
        var shown = new List<int>();
        using var tracker = new Tracker(flavor, dir, () => [hook], () => new FlavorSettings(), _ => [hook],
            async (_, e, _) => { await release.Task; lock (postedIds) postedIds.Add(e.Id); return true; }, backfill: true);
        tracker.DataChanged += d => { lock (shown) shown.Add(d.Events.Count); };

        Save("a");
        var first = tracker.SyncAsync(); // posts "a" and waits on the slow webhook
        await WaitFor(() => shown.Count == 1);

        Save("a", "b");
        File.SetLastWriteTimeUtc(SavedFile, DateTime.UtcNow.AddSeconds(5)); // a new write, whatever the clock's resolution
        var second = tracker.SyncAsync();
        // The second read reaches the app while the first post still hangs.
        await WaitFor(() => shown.Count == 2);
        Assert.True(second.IsCompleted, "a read that finds posting busy returns at once");
        Assert.Empty(postedIds);

        release.SetResult();
        await first;
        Assert.Equal(["a", "b"], postedIds); // the running poster picked up the newer read too
    }

    static async Task WaitFor(Func<bool> done)
    {
        for (var i = 0; i < 200 && !done(); i++) await Task.Delay(10);
        Assert.True(done());
    }
}
