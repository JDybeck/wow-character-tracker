using System.Collections.Concurrent;
using System.Text.Json;
using static WoWCharacterTracker.Services.Discord.DiscordWebhook;

namespace WoWCharacterTracker.Services;

// One per tab. Reads the addon's data for that game version from two places, the SavedVariables
// file (written on /reload and logout) and data screenshots (live), and posts what's new.
sealed class Tracker : IDisposable
{
    readonly Flavor flavor;
    readonly string flavorDir;
    readonly Func<List<WebhookInfo>> webhooks;
    readonly Func<Entry, List<WebhookInfo>> webhooksFor; // the tab's webhooks that take this event's character (Config.WebhooksFor)
    readonly Func<WebhookInfo, Entry, string?, Task<Result>> post; // sends one event (and screenshot) to one webhook
    readonly Func<FlavorSettings> settings;
    readonly bool backfill;
    readonly string statePath;
    bool firstRun; // no posted state yet (or it was unreadable, ReadPosted): what's there is marked as handled
    // gate: reading the saved files and showing them. postGate: posting, held apart so a slow webhook
    // (or waiting for a screenshot) never holds back what the app shows. posted is only touched under postGate.
    readonly SemaphoreSlim gate = new(1, 1);
    readonly SemaphoreSlim postGate = new(1, 1);
    volatile TrackerData? latest; // the last read, for the next posting run
    volatile bool postAgain; // a read came in while posting: post once more after
    readonly ConcurrentDictionary<string, Entry> live = new();
    readonly ScreenshotChannel shots;
    // Latest live state per character (from check-ins, tests and events), newer than the saved file.
    readonly ConcurrentDictionary<string, Entry> presence = new();
    // When each live event's data screenshot was taken, for the timing on its post line.
    readonly ConcurrentDictionary<string, DateTime> sentAt = new();
    readonly Dictionary<string, int> guildFails = []; // guild members' moments Discord turned down, and how often (PostForGuildAsync)
    // Event ids handled, "<id>@<webhook>" per webhook it went to, "<id>!<webhook>" per webhook whose
    // Discord won't take it, and "unread|<account>|<time>" (SkipOlderOfUnread). Changed through Mark.
    HashSet<string>? posted;
    bool postedChanged; // since posted was last written
    readonly Dictionary<string, int> turnedDown = []; // "<id>!<webhook>": how often Discord said no to that post
    const int MostTurnedDown = 3;
    FileSystemWatcher? watcher;
    CancellationTokenSource? debounce;
    Timer? safetyNet;
    bool initialDone;
    int lastWaiting; // posts waiting for a webhook, said once per change
    // When each character's saved file was last written (NoteSaves), and whether the first read is done.
    readonly Dictionary<string, long> savedAt = [];
    bool savesKnown;
    // Each account's saved file as last read, kept until the game writes it again (Read): parsing it
    // is the costly part of a sync, and most syncs (the safety net, live events) find it unchanged.
    readonly Dictionary<string, (DateTime WrittenAt, long Length, TrackerData Data)> parsed = [];
    // Bumped by every live event, so a sync knows there's something new without the saved file changing.
    int liveVersion;
    // What the last sync showed (saved files and live version); the same again means nothing to show.
    string? shownStamp;
    volatile bool disposed;
    // Event screenshots: events whose picture is kept (or was looked for and isn't there), and when
    // this tab started. Only events from then on are kept: older ones may have the addon's data grid
    // shots next to them (taken while the app was closed), which aren't moments to keep.
    // keptShots: where each kept event's picture went, for a post tried again later.
    readonly HashSet<string> shotsHandled = [];
    readonly Dictionary<string, string> keptShots = [];
    internal long KeepShotsSince { get; set; } = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 5;
    DateTime purgedAt = DateTime.MinValue;

    // Events that went to at least one webhook (Home marks them Posted). A new set after each sync, so
    // the UI thread reads it without the gate.
    volatile IReadOnlySet<string> sentIds = new HashSet<string>();
    public IReadOnlySet<string> SentIds => sentIds;
    internal static HashSet<string> SentIdsOf(IEnumerable<string> posted) =>
        [.. posted.Where(k => k.Contains('@')).Select(k => k[..k.IndexOf('@')])];

    // Raised on a background thread after every read.
    public event Action<TrackerData>? DataChanged;
    public event Action<Entry>? Posted;
    public event Action<Entry>? LiveTest;
    public event Action<Entry>? CheckedIn; // a character just logged in (live check-in)
    public event Action? GameClosed; // noticed by the minute check, so up to a minute late

    public Tracker(Flavor flavor, string flavorDir, Func<List<WebhookInfo>> webhooks, Func<FlavorSettings> settings,
        Func<Entry, List<WebhookInfo>> webhooksFor, Func<WebhookInfo, Entry, string?, Task<Result>> post, bool backfill)
    {
        this.flavor = flavor;
        this.flavorDir = flavorDir;
        this.webhooks = webhooks;
        this.webhooksFor = webhooksFor;
        this.post = post;
        this.settings = settings;
        this.backfill = backfill;

        statePath = Path.Combine(ConfigStore.Dir, $"posted-{flavor.Key}.json");
        firstRun = !File.Exists(statePath);

        EventShots.Register(flavorDir);
        shots = new ScreenshotChannel(flavorDir, () => settings().GridCorner)
        {
            LeftoversFile = Path.Combine(ConfigStore.Dir, $"old-shots-{flavor.Key}.txt"),
        };
        shots.EntryReceived += OnLiveEntry;
        shots.Unreadable += file => Log.Warn($"{Tag}A live event screenshot couldn't be read ({Path.GetFileName(file)}). It gets posted on your next /reload or logout instead.");
    }

    string Tag => $"[{flavor.Name}] ";

    public void Start()
    {
        // Watch the whole WTF folder so accounts (and the file itself) that appear later are picked up.
        var watchDir = Path.Combine(flavorDir, "WTF");
        if (!Directory.Exists(watchDir)) watchDir = flavorDir;
        watcher = new FileSystemWatcher(watchDir, Wow.SavedVarsName)
        {
            IncludeSubdirectories = true,
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName,
        };
        watcher.Changed += (_, _) => Schedule();
        watcher.Created += (_, _) => Schedule();
        watcher.Renamed += (_, _) => Schedule();
        watcher.EnableRaisingEvents = true;

        // A slow re-check in case a change notification gets lost. Only while the game runs (plus once
        // right after it closes, when it writes the saved file); with the game closed nothing changes,
        // and the list keeps showing the last known state.
        var wasRunning = true;
        safetyNet = new Timer(_ =>
        {
            var running = Wow.IsRunning(flavorDir);
            if (running || wasRunning) _ = SyncAsync();
            if (wasRunning && !running) GameClosed?.Invoke(); // even when it closed without writing anything
            wasRunning = running;
        }, null, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(1));

        // Live events only after old ones are handled (and not when the tab was turned off meanwhile).
        // Off the UI thread like every later sync: reading the saved files there held up the window at startup.
        _ = Task.Run(() => SyncAsync()).ContinueWith(_ => { if (!disposed) shots.Start(); });
    }

    // A game started or ended (GameWatcher): the Screenshots channel polls only while this one runs.
    public void GamesChanged() => shots.GamesChanged();

    void OnLiveEntry(Entry e, DateTime shotAt, byte[]? portrait)
    {
        // Your characters get their picture from the check-in shot (games with in-game portraits).
        // A see-through style whose models didn't load in time (or a fight started) sends the game's
        // round portrait instead: that one doesn't replace a see-through picture already kept, which
        // the author prefers (full size in Discord).
        if (portrait is not null && flavor.HasInGamePortraits && !CharacterArt.KeepSeeThrough(e.Guid, e.Picture, portrait))
            CharacterArt.SavePortrait(e.Guid, portrait);

        // Every live event carries the character's current state, so the list updates right away.
        presence[e.Guid] = e;

        if (e.Kind == "test")
        {
            Log.Success($"{Tag}Instant posting works: a test from {e.Char} arrived right away.");
            LiveTest?.Invoke(e);
        }
        else if (e.Kind == "snapshot")
        {
            Log.Info($"{Tag}{e.Char} logged in.");
            CheckedIn?.Invoke(e);
        }
        else if (e.Kind == "portrait") { } // a new look mid-session (the barbershop): only the picture and details above
        else
        {
            live[e.Id] = e;
            sentAt[e.Id] = shotAt;
        }
        Interlocked.Increment(ref liveVersion);
        _ = SyncAsync();
    }

    void Schedule()
    {
        debounce?.Cancel();
        var cts = debounce = new CancellationTokenSource();
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(1000, cts.Token); // let the game finish writing
                await SyncAsync();
            }
            catch (TaskCanceledException) { }
        });
    }

    // report: say in the console what was read and posted (Sync now).
    // Always runs off the caller's thread. Sync now and Add webhook call this from the UI thread, and
    // gate.WaitAsync() finishes at once when free, so the parse of the saved file (and the start of the
    // posting run) used to run right there: the window and the Sync now spinner froze until it was done.
    // Callers on the pool (live events, the watcher, the minute check) need no extra hop.
    public Task SyncAsync(bool report = false) =>
        SynchronizationContext.Current is null ? SyncCoreAsync(report) : Task.Run(() => SyncCoreAsync(report));

    async Task SyncCoreAsync(bool report)
    {
        await gate.WaitAsync();
        TrackerData? data = null;
        try
        {
            if (disposed) return; // a sync scheduled just before the tab was turned off

            // Nothing new since the last sync: the app already shows it, only posts that failed are tried again.
            (data, var stamp) = ReadAll();
            if (stamp != shownStamp || report)
            {
                shownStamp = stamp;
                NoteSaves(data);
                DataChanged?.Invoke(data with { Events = [.. data.Events.Where(e => !e.IsAsk)] }); // a request to post, not a moment of its own
            }
            latest = data;
        }
        catch (Exception ex)
        {
            Log.Error($"{Tag}Sync failed: {ex.Message}");
            return;
        }
        finally
        {
            gate.Release();
        }

        if (report)
        {
            // Sync now waits for its own posting run, so it can say what went out.
            await postGate.WaitAsync();
            try { await PostLatestAsync(report: true); }
            finally { postGate.Release(); }
        }
        else postAgain = true;

        // One posting run at a time. A read that comes in meanwhile only asks for another run, which
        // the running one does when it's done (with the newest data), so posts stay in order.
        while (postAgain && await postGate.WaitAsync(0))
        {
            try
            {
                postAgain = false;
                await PostLatestAsync(report: false);
            }
            finally
            {
                postGate.Release();
            }
        }
    }

    // Posts what's new in the last read. Only under postGate.
    async Task PostLatestAsync(bool report)
    {
        if (disposed || latest is not { } data) return;
        var sent = 0;
        try
        {
            posted ??= ReadPosted();

            // On the very first run, mark old entries as posted instead of flooding the channel.
            var skipPosting = !initialDone && firstRun && !backfill;
            initialDone = true;
            SkipOlderOfUnread(data);

            var pending = data.Events
                .Where(e => !posted.Contains(e.Id))
                .OrderBy(e => e.At).ThenBy(e => e.Level)
                .ToList();

            if (skipPosting)
            {
                foreach (var e in pending.Concat(data.GuildPosts)) Mark(e.Id);
                foreach (var account in data.UnreadAccounts) Mark($"{Unread}{account}|{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}");
                if (pending.Count > 0)
                    Log.Info($"{Tag}Skipped {Format.Count(pending.Count, "older event")} so the channel isn't flooded.");
            }
            else if (pending.Count > 0)
            {
                // Incognito in game: what happened then is never posted, also not later.
                var hidden = pending.Where(e => IncognitoWindow.Any(data.Incognito, e.At)).ToList();
                foreach (var e in hidden) Mark(e.Id);
                if (hidden.Count > 0)
                {
                    Log.Info($"{Tag}Not posting {Format.Count(hidden.Count, "moment")} from while you were incognito.");
                    pending = [.. pending.Except(hidden)];
                }
                // From before this player had the app: a guild member's app has them or may still get them.
                var relayed = pending.Where(e => e.Relay.Length > 0).ToList();
                foreach (var e in relayed) Mark(e.Id);
                if (relayed.Count > 0)
                {
                    Log.Info($"{Tag}Not posting {Format.Count(relayed.Count, "moment")} that a guild member's app posts for you.");
                    pending = [.. pending.Except(relayed)];
                }
                sent = await PostPendingAsync(pending, data.Events, settings());
            }
            if (!skipPosting) sent += await PostForGuildAsync(data.GuildPosts, settings());

            KeepShots(data.Events, settings());

            // Shot times of live events handled without a post (Timing removes the posted ones).
            foreach (var id in sentAt.Keys.Where(posted.Contains).ToList()) sentAt.TryRemove(id, out _);

            if (postedChanged || firstRun && !File.Exists(statePath)) SavePosted();
            if (report)
            {
                var chars = data.Characters.Select(c => c.Guid).Concat(data.Events.Select(e => e.Guid)).Distinct().Count();
                Log.Info($"{Tag}Synced: {Format.Count(chars, "character")}, {Format.Count(data.Events.Count, "event")}. " +
                         (sent > 0 ? $"Posted {sent}." : "Nothing new to post. (The game saves its data on /reload or logout; instant posts arrive by themselves.)"));
            }
        }
        catch (Exception ex)
        {
            Log.Error($"{Tag}Sync failed: {ex.Message}");
        }
    }

    void Mark(string key)
    {
        if (posted!.Add(key)) postedChanged = true;
    }

    // After every post that went out, not only when the run is done: quitting or updating the app
    // halfway mustn't post any of them again.
    void SavePosted()
    {
        postedChanged = true; // until it's written
        Files.WriteAtomic(statePath, JsonSerializer.Serialize(posted));
        postedChanged = false;
        sentIds = SentIdsOf(posted!);
    }

    // An account whose file couldn't be read on the very first run (the game was writing it): what it had
    // then is marked as handled once it's read, also after a restart, instead of flooding the channel.
    const string Unread = "unread|";
    void SkipOlderOfUnread(TrackerData data)
    {
        foreach (var key in posted!.Where(k => k.StartsWith(Unread, StringComparison.Ordinal)).ToList())
        {
            var parts = key.Split('|');
            if (parts.Length != 3 || !long.TryParse(parts[2], out var firstRunAt)) { posted!.Remove(key); continue; }
            if (!data.ByAccount.TryGetValue(parts[1], out var had)) continue;
            foreach (var e in had.Where(e => e.At <= firstRunAt)) Mark(e.Id);
            posted!.Remove(key);
            postedChanged = true;
        }
    }

    // What was handled before. A file that can't be read (damaged, edited by hand) is kept as
    // posted-<key>.json.broken and this counts as a first run: what's there now is marked as handled
    // instead of posted again, and the tab keeps working. (Before, every sync failed from then on.)
    HashSet<string> ReadPosted()
    {
        if (firstRun) return [];
        try { return JsonSerializer.Deserialize<HashSet<string>>(File.ReadAllText(statePath)) ?? []; }
        catch (JsonException)
        {
            File.Move(statePath, statePath + ".broken", overwrite: true);
            firstRun = true;
            Log.Warn($"{Tag}The list of what was already posted couldn't be read, so it starts over (the old file is {Path.GetFileName(statePath)}.broken). Nothing from before is posted again.");
            return [];
        }
    }

    // The addon notes when and where each character's saved file was written (/reload or logout; the
    // game doesn't say which). A newer note than last time goes in the console. The first read only
    // learns what's there.
    void NoteSaves(TrackerData data)
    {
        foreach (var inv in data.Inventories.Where(i => i.SavedAt > 0))
        {
            var before = savedAt.GetValueOrDefault(inv.Guid);
            savedAt[inv.Guid] = Math.Max(before, inv.SavedAt);
            if (!savesKnown || inv.SavedAt <= before) continue;
            var name = data.Characters.Where(c => c.Guid == inv.Guid).MaxBy(c => c.LastSeen)?.Char ?? "A character";
            Log.Info($"{Tag}{name} logged out or reloaded" + (inv.SavedZone.Length > 0 ? $" in {inv.SavedZone}" : "") + ". Gear and bags are up to date as of now.");
        }
        savesKnown = true;
    }

    // Posts what this tab wants, in order. Things it isn't set to post are marked as handled, so
    // turning a toggle on later doesn't dump old events into the channel. Returns how many posts went out.
    async Task<int> PostPendingAsync(List<Entry> pending, List<Entry> history, FlavorSettings s)
    {
        foreach (var e in pending.Where(e => !s.Wants(e, history)))
        {
            if (e.Kind == "boss" && s.PostBosses && s.SkipBossBecause(e) is { } who)
                Log.Info($"{Tag}Not posting {e.Boss}: {who.Name} is in the group (they post it).");
            else if (e.Kind == "boss" && s.PostBosses && s.HeldForRun(e))
                Log.Info($"{Tag}Not posting {e.Boss} on its own: it goes into the dungeon run's post.");
            else if (e.Kind == "boss" && s.PostBosses && s.IsRepeatKill(e, history))
                Log.Info($"{Tag}Not posting {e.Boss}: {e.Char} has killed it before (only first kills are posted).");
            Mark(e.Id);
            // Without keeping, only posted highlights keep their screenshot. (The addon normally doesn't
            // take one for these, unless the settings changed since the game last loaded them.)
            // A boss in a run keeps its picture for the run's post (RunShot).
            if (!s.KeepShots && e.Shot && !NearWantedShot(e, history, s) && !(e.Kind == "boss" && e.Run != 0)
                && AddonShotFileFor(e) is { } unwantedShot)
                Files.TryDelete(unwantedShot);
        }

        var toPost = pending.Where(e => s.Wants(e, history)).ToList();
        if (toPost.Count == 0) return 0;
        var hooks = webhooks();
        if (hooks.Count == 0)
        {
            if (toPost.Count != lastWaiting)
                Log.Warn($"{Tag}{toPost.Count} post{(toPost.Count == 1 ? " is" : "s are")} waiting. Turn on a Discord webhook for this tab to send {(toPost.Count == 1 ? "it" : "them")}.");
            lastWaiting = toPost.Count;
            return 0;
        }

        // Each webhook is tracked on its own ("<id>@<webhook>"), so one that fails gets the post
        // later without the others getting it twice. A failed webhook gets nothing more this sync (its
        // posts stay in order for the next one), while the others go on: a deleted webhook mustn't
        // hold back the ones that work. A post that Discord turns down for what's in it (Rejected) holds
        // up nothing either: it's tried a few times, then left out for that webhook.
        var sent = 0;
        var failed = new HashSet<string>();
        foreach (var e in toPost)
        {
            if (disposed) break; // the tab was turned off mid-batch: the rest waits for it to come back
            // Marked followed before the webhooks are picked: a webhook can take only followed items.
            var followed = s.PostsAsFollowed(e) ? e with { Followed = true } : null;
            var forThis = webhooksFor(followed ?? e).Where(w => s.WantsFor(w, e, history)).ToList();
            var due = forThis.Where(w => !posted!.Contains($"{e.Id}@{w.Id}") && !posted.Contains($"{e.Id}!{w.Id}")).ToList();
            // The app shows it as posted once any webhook has it, not only when all have.
            var shown = forThis.Any(w => posted!.Contains($"{e.Id}@{w.Id}"));
            var waiting = due.Where(w => failed.Contains(w.Id)).ToList();
            due = [.. due.Except(waiting)];
            var shot = due.Count > 0 && e.Shot && s.PostsShot(Moments.ShotOf(e)) ? await FindScreenshotAsync(e)
                : due.Count > 0 && e.Kind == "run" ? RunShot(e, history, s) : null;
            // The game only reads its screenshot settings on /reload or login, so a box ticked
            // since then posts without a picture. Say so, instead of leaving it a mystery.
            if (due.Count > 0 && !e.Shot && s.PostsShot(Moments.ShotOf(e)))
                Log.Warn($"{Tag}No screenshot for {Describe(e)}: the game didn't take one. Screenshot settings reach the game on your next /reload.");
            var allSent = waiting.Count == 0;
            foreach (var w in due)
            {
                var result = await post(w, followed ?? e.Moment, shot);
                if (result == Result.Sent)
                {
                    Mark($"{e.Id}@{w.Id}");
                    SavePosted();
                    sent++;
                    Log.Success($"{Tag}Posted to \"{w.Name}\": {Describe(e.Moment)}.{Timing(e)}");
                    if (!shown) Posted?.Invoke(e.Moment);
                    shown = true;
                }
                else if (result == Result.Rejected && (turnedDown[$"{e.Id}!{w.Id}"] = turnedDown.GetValueOrDefault($"{e.Id}!{w.Id}") + 1) >= MostTurnedDown)
                {
                    Mark($"{e.Id}!{w.Id}");
                    Log.Warn($"{Tag}Discord won't take this post for \"{w.Name}\", so it's left out: {Describe(e.Moment)}.");
                }
                else
                {
                    allSent = false;
                    if (result != Result.Rejected) failed.Add(w.Id);
                }
            }
            if (!allSent) continue; // tried again on the next sync, for the webhooks that didn't get it
            Mark(e.Id);
            if (!shown && !forThis.Any(w => posted!.Contains($"{e.Id}!{w.Id}"))) Posted?.Invoke(e.Moment); // no webhook takes it: handled all the same
        }
        return sent;
    }

    // Moments of guild members without the app (GuildPosts), each at most once per webhook. The list of what
    // was posted is saved after every one: closing the app halfway mustn't post any of them again.
    // One that fails doesn't hold up the others, since Discord may turn down just that one: it goes last
    // from then on. After a few fails in a row Discord is taken to be down, until the next sync.
    async Task<int> PostForGuildAsync(List<Entry> all, FlavorSettings s)
    {
        var sent = 0;
        var fails = new Dictionary<string, int>(); // by webhook, since the last one that got through
        foreach (var e in all.Where(e => !posted!.Contains(e.Id)).OrderBy(e => guildFails.GetValueOrDefault(e.Id)).ThenBy(e => e.At).ToList())
        {
            if (disposed) break;
            if (GuildPosts.TooOld(e)) { Mark(e.Id); continue; }
            var active = webhooks();
            if (GuildPosts.Waits(active, flavor, s, e)) continue;
            var allSent = true;
            foreach (var w in active.Where(w => GuildPosts.Takes(w, flavor, s, e, all) && !posted!.Contains($"{e.Id}@{w.Id}")))
            {
                if (fails.GetValueOrDefault(w.Id) >= 3) { allSent = false; continue; }
                if (await post(w, e, null) != Result.Sent)
                {
                    allSent = false;
                    fails[w.Id] = fails.GetValueOrDefault(w.Id) + 1;
                    guildFails[e.Id] = guildFails.GetValueOrDefault(e.Id) + 1;
                    continue;
                }
                Mark($"{e.Id}@{w.Id}");
                fails[w.Id] = 0;
                SavePosted();
                sent++;
                Log.Success($"{Tag}Posted to \"{w.Name}\" for a guild member: {Describe(e)}.");
            }
            if (allSent) Mark(e.Id);
        }
        return sent;
    }

    // A run's post (a dungeon run or a raid's summary) takes no screenshot of its own: it's saved
    // minutes later, often on a loading screen. It gets the picture of its last boss kill whose own
    // post didn't go out (First kill only keeps a boss killed before back), so a farmed run isn't
    // posted without a picture. A boss that did post keeps its picture to itself.
    string? RunShot(Entry run, List<Entry> history, FlavorSettings s)
    {
        if (!s.PostsShot("boss") || RunNumber(run) is not { } number) return null;
        var boss = history
            .Where(b => b.Kind == "boss" && b.Shot && b.Guid == run.Guid && b.Run == number && !s.Wants(b, history))
            .MaxBy(b => b.At);
        if (boss is null) return null;
        if (keptShots.TryGetValue(boss.Id, out var kept) && File.Exists(kept)) return kept;
        return ScreenshotFileFor(boss) ?? EventShots.Find(boss); // still where the game put it, or kept
    }

    // The id its events carry (their "run"), from the run's own id "<guid>:run:<number>".
    static long? RunNumber(Entry run)
    {
        var at = run.Id.LastIndexOf(":run:", StringComparison.Ordinal);
        return at >= 0 && long.TryParse(run.Id.AsSpan(at + 5), out var n) ? n : null;
    }

    // A wanted event with a screenshot close to this one (in this batch or posted before): the
    // picture in this one's window may be that event's, so it isn't deleted. Covers the 90 s a
    // posted event's own picture can come late (ScreenshotFileFor).
    static bool NearWantedShot(Entry e, List<Entry> history, FlavorSettings s) =>
        history.Any(w => w.Id != e.Id && w.Shot && Math.Abs(w.At - e.At) <= 92 && s.Wants(w, history));

    // Keeps the picture of every event that has one, posted or not (EventShots), once nothing can
    // still claim it: the event's 90 s window has passed and the picture is older than any window it
    // could fall in, so a boss and the loot sharing its picture are kept together. Posting found
    // its picture long before. Each event is looked at once. Then the cleanup, at most hourly.
    void KeepShots(List<Entry> events, FlavorSettings s)
    {
        if (s.KeepShots) KeepNewShots(events);
        if (DateTime.UtcNow - purgedAt < TimeSpan.FromHours(1)) return;
        purgedAt = DateTime.UtcNow;
        if (EventShots.Purge(flavorDir, s.KeepShotsDays, s.KeepShotsGb) is var gone and > 0)
            Log.Info($"{Tag}Removed {Format.Count(gone, "old screenshot")} from Screenshots\\{EventShots.FolderName}, as set under Sharing, Advanced.");
    }

    void KeepNewShots(List<Entry> events)
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var due = events.Where(e => e.Shot && !e.IsAsk && e.At >= KeepShotsSince && now - e.At > 92 && !shotsHandled.Contains(e.Id)).OrderBy(e => e.At).ToList();
        if (due.Count == 0) return;
        var byPicture = new Dictionary<string, List<Entry>>(StringComparer.OrdinalIgnoreCase);
        foreach (var e in due)
        {
            if (ScreenshotFileFor(e) is not { } picture) { shotsHandled.Add(e.Id); continue; } // none taken, or already gone
            if (DateTime.Now - File.GetLastWriteTime(picture) < TimeSpan.FromSeconds(95)) continue; // a later event may share it
            if (!byPicture.TryGetValue(picture, out var list)) byPicture[picture] = list = [];
            list.Add(e);
        }
        var kept = 0;
        foreach (var (picture, list) in byPicture)
        {
            var paths = EventShots.Keep(flavorDir, picture, list);
            if (paths.Count == 0) continue; // couldn't move it now: next time
            foreach (var e in list) shotsHandled.Add(e.Id);
            foreach (var (id, path) in paths) keptShots[id] = path;
            kept++;
        }
        if (kept > 0) Log.Info($"{Tag}Kept {Format.Count(kept, "screenshot")} in Screenshots\\{EventShots.FolderName}.");
    }

    // The addon takes the screenshot a second or two after the event. The game names it by time,
    // so the newest picture written just after the event is the one. For a live event the file may
    // not be there yet, so wait a little.
    async Task<string?> FindScreenshotAsync(Entry e)
    {
        if (keptShots.TryGetValue(e.Id, out var kept) && File.Exists(kept)) return kept; // a post tried again after it was kept
        var at = DateTimeOffset.FromUnixTimeSeconds(e.At).LocalDateTime;
        var fresh = DateTime.Now - at < TimeSpan.FromSeconds(30);

        for (var i = 0; i < (fresh ? 15 : 1); i++)
        {
            if (ScreenshotFileFor(e) is { } match)
            {
                if (fresh) await Task.Delay(500); // let the game finish writing it
                return match;
            }
            await Task.Delay(1000);
        }

        Log.Warn($"{Tag}No screenshot found for {Describe(e)}, posting without one.");
        return null;
    }

    // The first picture written from just before the event to 90 seconds after (a shot the game
    // refused mid-fight is taken again when combat ends, so it can come late). Data grid
    // screenshots are deleted as soon as they're read, so they don't get picked here. Kept
    // pictures are in a folder below, so they aren't either.
    string? ScreenshotFileFor(Entry e) => PicturesIn(e, 90).FirstOrDefault();

    // The picture the addon surely took for this event, to delete it: written within seconds, and the only
    // one around. Any other could be a screenshot the player took, and those are never deleted.
    string? AddonShotFileFor(Entry e) =>
        PicturesIn(e, 20).ToList() is [var only] && File.GetLastWriteTime(only) <= DateTimeOffset.FromUnixTimeSeconds(e.At).LocalDateTime.AddSeconds(6) ? only : null;

    // The pictures written from just before the event to so many seconds after, oldest first.
    IEnumerable<string> PicturesIn(Entry e, int within)
    {
        var pictures = Pictures();
        var at = DateTimeOffset.FromUnixTimeSeconds(e.At).LocalDateTime;
        var from = at.AddSeconds(-2);
        // The first picture written at or after "from": a binary search on the sorted list.
        int lo = 0, hi = pictures.Count;
        while (lo < hi)
        {
            var mid = (lo + hi) / 2;
            if (pictures[mid].Written < from) lo = mid + 1; else hi = mid;
        }
        for (; lo < pictures.Count && pictures[lo].Written <= at.AddSeconds(within); lo++)
            if (File.Exists(pictures[lo].Path)) yield return pictures[lo].Path; // not moved or deleted since the listing
    }

    // The game's Screenshots folder (pictures only, oldest first), listed at most once a second
    // instead of once per event: a big folder took a while for every post and every kept picture.
    // A live event's picture that isn't in the listing yet is found on the next one, a second later.
    (DateTime At, List<(DateTime Written, string Path)> Pictures) pictureList = (DateTime.MinValue, []);
    List<(DateTime Written, string Path)> Pictures()
    {
        if (DateTime.UtcNow - pictureList.At < TimeSpan.FromSeconds(1)) return pictureList.Pictures;
        var dir = EventShots.GameDir(flavorDir);
        List<(DateTime, string)> list = [];
        try
        {
            if (Directory.Exists(dir))
                list = [.. new DirectoryInfo(dir).EnumerateFiles()
                    .Where(f => f.Extension.ToLowerInvariant() is ".jpg" or ".jpeg" or ".png" or ".tga") // .tga: an event in a fight that began right after a character picture
                    .Select(f => (f.LastWriteTime, f.FullName))
                    .OrderBy(f => f.LastWriteTime)];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        pictureList = (DateTime.UtcNow, list);
        return list;
    }

    // For instant posts: how long from the moment to Discord, and where that time went.
    // " In Discord 4s after it happened: the game sent it after 1s, then 3s for the screenshot and upload."
    string Timing(Entry e)
    {
        if (!sentAt.TryRemove(e.Id, out var shot)) return ""; // from the saved file, not instant
        var happened = DateTimeOffset.FromUnixTimeSeconds(e.At).LocalDateTime;
        var total = Math.Max(0, (int)Math.Round((DateTime.Now - happened).TotalSeconds));
        var inGame = Math.Clamp((int)Math.Round((shot - happened).TotalSeconds), 0, total);
        var here = total - inGame;
        return $" In Discord {total}s after it happened: the game sent it after {inGame}s, then {here}s for the screenshot and upload.";
    }

    // "Zeb killed Edwin VanCleef (The Deadmines)": the highlight line (HighlightText) with the name in front.
    public static string Describe(Entry e)
    {
        if (e.Kind == "level")
            return e.Seconds > 0 ? $"{e.Char} dinged level {e.Level} in {Format.Duration(e.Seconds)}" : $"{e.Char} dinged level {e.Level}";
        var text = HighlightText.Text(e);
        return text.Length == 0 ? $"{e.Char}: {e.Kind}" : $"{e.Char} {char.ToLowerInvariant(text[0])}{text[1..]}";
    }

    // Merges every account's file plus anything that came in live. A character only lives on one
    // account, and a live event later shows up in the file with the same id. Stamp: which file
    // versions and live events went into it.
    (TrackerData Data, string Stamp) ReadAll()
    {
        var events = new Dictionary<string, Entry>();
        var chars = new List<Snapshot>();
        var inventories = new List<Inventory>();
        var xpTable = new Dictionary<int, long>();
        var itemClasses = new Dictionary<int, int>();
        var notes = new Dictionary<string, GameNote>();
        var nicknames = new Dictionary<string, GameNickname>();
        GameFriendOrder? friendOrder = null;
        GameOwnPicks? ownPicks = null;
        GameGroupCode? groupCode = null;
        var guildPosts = new Dictionary<string, Entry>();
        InGameSettings? inGame = null;
        var friends = new List<List<FriendContact>>();
        ShareSettings? share = null;
        var incognito = new List<IncognitoWindow>();
        var today = new List<DayTotals>();
        var days = new List<DayTotals>();
        var calendar = new List<CalendarEvent>();
        long? cleanedAt = null;
        var byAccount = new Dictionary<string, IEnumerable<Entry>>();
        var unread = new List<string>();
        var stamp = new System.Text.StringBuilder().Append(Volatile.Read(ref liveVersion));
        foreach (var account in Wow.Accounts(flavorDir))
        {
            var file = Wow.SavedVarsFile(flavorDir, account);
            var info = new FileInfo(file);
            if (!info.Exists) continue;
            try
            {
                var d = Read(info);
                stamp.Append('|').Append(file).Append(info.LastWriteTimeUtc.Ticks).Append(':').Append(info.Length);
                foreach (var e in d.Events) events[e.Id] = e;
                byAccount[account] = d.Events.Concat(d.GuildPosts);
                chars.AddRange(d.Characters);
                inventories.AddRange(d.Inventories);
                foreach (var (level, xp) in d.XpTable) xpTable[level] = xp;
                foreach (var (id, c) in d.ItemClasses) itemClasses[id] = c;
                foreach (var n in d.Notes)
                    if (!notes.TryGetValue(n.Guid, out var had) || n.At > had.At) notes[n.Guid] = n;
                foreach (var n in d.Nicknames)
                    if (!nicknames.TryGetValue(n.Tag, out var had) || n.At > had.At) nicknames[n.Tag] = n;
                if (d.FriendOrder is { } o && o.At > (friendOrder?.At ?? 0)) friendOrder = o;
                if (d.OwnPicks is { } picks && picks.At > (ownPicks?.At ?? 0)) ownPicks = picks;
                if (d.GroupCode is { } sent && sent.At > (groupCode?.At ?? 0)) groupCode = sent;
                foreach (var e in d.GuildPosts) guildPosts[e.Id] = e;
                if (d.InGame is { } g && g.At > (inGame?.At ?? 0)) inGame = g;
                friends.Add(d.Friends);
                if (d.Share is { } sh && sh.At > (share?.At ?? 0)) share = sh;
                incognito.AddRange(d.Incognito);
                today.AddRange(d.Today);
                days.AddRange(d.Days);
                calendar.AddRange(d.Calendar);
                cleanedAt = Math.Min(cleanedAt ?? long.MaxValue, d.CleanedAt);
            }
            catch (Exception ex)
            {
                parsed.Remove(file);
                unread.Add(account);
                cleanedAt = 0; // unknown for this account, so no Data page cleanup counts as done everywhere
                Log.Warn($"{Tag}Couldn't read the data for account {account} ({ex.Message}). Will try again on the next change.");
            }
        }
        // A live event the saved file has now isn't needed any more: kept, it would come back after a
        // Data page cleanup removed it from the file.
        foreach (var id in live.Keys.Where(events.ContainsKey).ToList()) live.TryRemove(id, out _);
        foreach (var e in live.Values) events.TryAdd(e.Id, e);
        // A live check-in newer than the saved snapshot wins (CharacterRow picks the latest per character).
        chars.AddRange(presence.Values.Select(Snapshot.Of));
        return (new TrackerData(events.Values.ToList(), chars) { Inventories = inventories, XpTable = xpTable, ItemClasses = itemClasses, Notes = [.. notes.Values], Nicknames = [.. nicknames.Values], FriendOrder = friendOrder, OwnPicks = ownPicks, GroupCode = groupCode, GuildPosts = [.. guildPosts.Values], InGame = inGame,
            Friends = FriendData.Merge(friends), Share = share, Incognito = incognito, Today = today, Days = days, Calendar = calendar, CleanedAt = cleanedAt ?? 0,
            ByAccount = byAccount, UnreadAccounts = unread },
            stamp.ToString());
    }

    // One account's saved file, parsed again only when the game has written it since.
    TrackerData Read(FileInfo file)
    {
        if (parsed.TryGetValue(file.FullName, out var known) && known.WrittenAt == file.LastWriteTimeUtc && known.Length == file.Length)
            return known.Data;
        var data = SavedVariables.Read(file.FullName);
        parsed[file.FullName] = (file.LastWriteTimeUtc, file.Length, data);
        return data;
    }

    public void Dispose()
    {
        disposed = true;
        debounce?.Cancel();
        watcher?.Dispose();
        safetyNet?.Dispose();
        shots.Dispose();
    }
}
