using System.Collections.Concurrent;
using static WoWCharacterTracker.Services.Discord.DiscordWebhook;

namespace WoWCharacterTracker.Tests;

// Tracker: posting runs apart from reading, so a slow webhook never holds back what the app shows.
[Collection("Tracker state")]
public sealed class TrackerPostingTests : IDisposable
{
    readonly string dir = Path.Combine(Path.GetTempPath(), "wct-tracker-" + Guid.NewGuid().ToString("N"));
    readonly Flavor flavor = Flavors.Forever;
    string SavedFile => Wow.SavedVarsFile(dir, "ACCOUNT");

    string PostedFile => Path.Combine(ConfigStore.Dir, $"posted-{flavor.Key}.json");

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
            async (_, e, _) => { await release.Task; lock (postedIds) postedIds.Add(e.Id); return Result.Sent; }, backfill: true);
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

    // Sync now and Add webhook call this from the UI thread. The saved file's parse (raised as
    // DataChanged right after it) must not run there: it froze the window and the Sync now spinner.
    // What the caller does after the await (the spinner off) is back on its own thread.
    [Fact]
    public async Task Sync_now_reads_the_saved_file_off_the_ui_thread()
    {
        using var ui = new UiThread();
        int? readOn = null, afterOn = null;
        using var tracker = new Tracker(flavor, dir, () => [], () => new FlavorSettings(), _ => [],
            (_, _, _) => Task.FromResult(Result.Sent), backfill: false);
        tracker.DataChanged += _ => readOn = Environment.CurrentManagedThreadId;
        Save("a");

        await ui.RunAsync(async () =>
        {
            await tracker.SyncAsync(report: true);
            afterOn = Environment.CurrentManagedThreadId;
        });

        Assert.NotNull(readOn);
        Assert.NotEqual(ui.ThreadId, readOn);
        Assert.Equal(ui.ThreadId, afterOn);
    }

    // The app is quit or updated halfway through a batch: what went out isn't posted again.
    [Fact]
    public async Task What_was_posted_is_saved_before_the_next_post()
    {
        var hook = new WebhookInfo { Id = "h", Name = "hook", Url = "https://example.invalid" };
        Save("a", "b");
        var second = new TaskCompletionSource<Result>();
        using var quit = new Tracker(flavor, dir, () => [hook], () => new FlavorSettings(), _ => [hook],
            (_, e, _) => e.Id == "a" ? Task.FromResult(Result.Sent) : second.Task, backfill: true);
        var running = quit.SyncAsync();
        await WaitFor(() => File.Exists(PostedFile) && File.ReadAllText(PostedFile).Contains("a@h"));

        var again = new List<string>();
        using (var next = new Tracker(flavor, dir, () => [hook], () => new FlavorSettings(), _ => [hook],
            (_, e, _) => { again.Add(e.Id); return Task.FromResult(Result.Sent); }, backfill: true))
            await next.SyncAsync();
        Assert.Equal(["b"], again);

        second.SetResult(Result.Failed);
        await running;
    }

    // A post Discord won't take for what's in it doesn't hold up the ones after it, and is left out after
    // three tries.
    [Fact]
    public async Task A_rejected_post_doesnt_block_the_others()
    {
        var hook = new WebhookInfo { Id = "h", Name = "hook", Url = "https://example.invalid" };
        var tried = new List<string>();
        using var tracker = new Tracker(flavor, dir, () => [hook], () => new FlavorSettings(), _ => [hook],
            (_, e, _) => { tried.Add(e.Id); return Task.FromResult(e.Id == "a" ? Result.Rejected : Result.Sent); }, backfill: true);
        Save("a", "b");
        for (var i = 0; i < 5; i++) await tracker.SyncAsync();
        Assert.Equal(["a", "b", "a", "a"], tried);
    }

    // The game is writing one account's file on the very first run: its old moments aren't posted once it
    // can be read, what happened since is.
    [Fact]
    public async Task An_account_that_couldnt_be_read_on_the_first_run_doesnt_flood_the_channel()
    {
        var hook = new WebhookInfo { Id = "h", Name = "hook", Url = "https://example.invalid" };
        var tried = new List<string>();
        using var tracker = new Tracker(flavor, dir, () => [hook], () => new FlavorSettings(), _ => [hook],
            (_, e, _) => { tried.Add(e.Id); return Task.FromResult(Result.Sent); }, backfill: false);
        File.WriteAllText(SavedFile, "WoWCharacterTrackerDB = { events = { { id = 'a', ");
        await tracker.SyncAsync();

        var later = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 60;
        Save("a", "b");
        File.WriteAllText(SavedFile, File.ReadAllText(SavedFile).Replace("events = {", $"events = {{ {{ id = 'new', kind = 'ask', askedKind = 'level', guid = 'Player-1-0000000A', char = 'Zeb', level = 11, at = {later} }},"));
        File.SetLastWriteTimeUtc(SavedFile, DateTime.UtcNow.AddSeconds(5));
        await tracker.SyncAsync();
        Assert.Equal(["new"], tried);
        Assert.DoesNotContain("unread|", File.ReadAllText(PostedFile));
    }

    static async Task WaitFor(Func<bool> done)
    {
        for (var i = 0; i < 200 && !done(); i++) await Task.Delay(10);
        Assert.True(done());
    }
}

// A stand-in for the app's UI thread: one thread that runs everything posted to its context, in order,
// like the dispatcher does.
sealed class UiThread : SynchronizationContext, IDisposable
{
    readonly BlockingCollection<Action> work = [];
    readonly Thread thread;

    public UiThread()
    {
        thread = new Thread(() =>
        {
            SetSynchronizationContext(this);
            foreach (var a in work.GetConsumingEnumerable()) a();
        }) { IsBackground = true };
        thread.Start();
    }

    public int ThreadId => thread.ManagedThreadId;

    public override void Post(SendOrPostCallback d, object? state) => work.Add(() => d(state));
    public override void Send(SendOrPostCallback d, object? state) => throw new NotSupportedException();

    // Starts f on this thread (as a click handler would) and completes when it has.
    public Task RunAsync(Func<Task> f)
    {
        var done = new TaskCompletionSource();
        work.Add(() => _ = Run());
        return done.Task;

        async Task Run()
        {
            try { await f(); done.SetResult(); }
            catch (Exception ex) { done.SetException(ex); }
        }
    }

    public void Dispose() => work.CompleteAdding();
}
