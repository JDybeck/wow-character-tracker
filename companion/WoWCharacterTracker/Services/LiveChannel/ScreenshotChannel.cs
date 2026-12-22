using System.Collections.Concurrent;
using System.Globalization;
using System.IO.Enumeration;

namespace WoWCharacterTracker.Services.LiveChannel;

// Reads the addon's live events from the game's Screenshots folder. For each event the addon
// draws a black and white grid in a corner (Settings.lua gridCorner) and takes a screenshot (see
// the addon's "Live channel"). This finds those pictures, reads the grid, and deletes them.
// A folder watcher reacts the moment the game writes a picture (~40 ms); a poll is the safety net.
// The poll runs only while this game does (only it writes data shots; GameWatcher says when a game
// starts or ends), every 10 seconds, or every second for a few seconds after the watcher saw a
// picture, while one is still being written and while there's no watcher. Each poll lists the folder once and looks only at pictures
// written since the last one: it used to list it twice a second, every path of a folder that can hold
// thousands of screenshots. A picture still being written (locked, or too new to read whole) is
// tried again shortly after.
sealed class ScreenshotChannel(string flavorDir, Func<string> corner, Func<bool>? isRunning = null) : IDisposable
{
    readonly string dir = Path.Combine(flavorDir, "Screenshots");
    readonly Func<bool> gameRunning = isRunning ?? (() => Wow.IsRunning(flavorDir));
    readonly ConcurrentDictionary<string, bool> seen = new(StringComparer.OrdinalIgnoreCase);
    readonly object pollLock = new();
    readonly object timerLock = new();
    readonly object watchLock = new();
    volatile Timer? timer; // the safety poll: one run at a time, set again after each poll
    Timer? retry;
    volatile FileSystemWatcher? watcher;
    volatile bool watcherBroken; // it reported an error (folder gone, too many changes at once): made again
    volatile bool running; // this game runs, so the safety poll does too
    volatile bool waiting; // the last poll found a picture still being written
    long fastUntil; // UTC ticks: poll every second until then (the watcher just saw a picture)
    DateTime since = DateTime.MinValue; // under pollLock: pictures written before this were looked at

    // A picture the game may still be writing isn't given up on until it's this old.
    static readonly TimeSpan Settle = TimeSpan.FromSeconds(2);

    internal static readonly TimeSpan Fast = TimeSpan.FromSeconds(1);
    internal static readonly TimeSpan Slow = TimeSpan.FromSeconds(10);
    static readonly TimeSpan FastFor = TimeSpan.FromSeconds(5);

    // A picture can turn up with a write time a little before the last poll (written under another
    // name and then renamed, or its folder entry updated late), so each poll looks back this far.
    // seen skips the ones already looked at, so it costs a lookup per recent picture, nothing more.
    static readonly TimeSpan LookBack = TimeSpan.FromMinutes(1);

    // Pictures written this shortly before Start are still read: the app may have been starting (or
    // restarting after an update) while the game wrote a data shot, and its events would otherwise
    // only arrive with the next /reload or logout. Older ones aren't read, only removed (RemoveLeftovers):
    // their events come with the saved file. A data shot read twice is harmless (the tracker knows events by id).
    internal static readonly TimeSpan AtStart = TimeSpan.FromMinutes(5);

    // With when the game took the picture, and the character's portrait from a check-in or new-look shot (or null).
    public event Action<Entry, DateTime, byte[]?>? EntryReceived;
    public event Action<string>? Unreadable; // looked like a data grid but didn't check out

    // Tests turn it off to show the safety poll finds a picture alone.
    internal bool UseWatcher { get; init; } = true;

    // When the safety poll runs next (after each poll, and when a game starts or ends); null while stopped.
    internal TimeSpan? NextPoll { get; private set; }

    public void Start()
    {
        lock (pollLock)
        {
            // Anything already there is old, unless it's from the last few minutes (AtStart).
            var recent = DateTime.UtcNow - AtStart;
            if (Directory.Exists(dir))
                foreach (var (file, written) in Pictures(dir, DateTime.MinValue))
                    if (written < recent) seen[file] = true;
            since = recent;
        }
        if (LeftoversFile is not null)
        {
            var until = since;
            new Thread(() =>
            {
                Thread.Sleep(LeftoversAfter);
                RemoveLeftovers(until);
            }) { IsBackground = true, Priority = ThreadPriority.Lowest, Name = "Old data screenshots" }.Start();
        }
        retry = new Timer(_ => Poll());
        timer = new Timer(_ => { Watch(); Poll(); });
        running = gameRunning();
        Watch();
        Soon(); // one look now, for a picture written between the listing above and the watcher
    }

    // Data shots taken while the app was closed, which nothing would ever delete: their events come with
    // the saved file, so the pictures are only in the way (0.5 to 1 MB each, a character picture
    // 10 MB or more). Only a picture with the addon's grid in it goes, as when one is read live. The
    // addon hides the grid for event screenshots, so those have none, and neither have the player's own.
    // Each picture is looked at once ever: the first time all of them, oldest first, on a thread that gives
    // way to everything else, and then only those written since (LeftoversFile says until when).
    internal string? LeftoversFile { get; init; }
    internal TimeSpan LeftoversAfter { get; init; } = TimeSpan.FromSeconds(10); // not while the app starts

    void RemoveLeftovers(DateTime until)
    {
        try
        {
            if (disposed || !Directory.Exists(dir)) return;
            var from = ReadLeftoversDone();
            var old = Pictures(dir, from).Where(p => p.Written < until).OrderBy(p => p.Written).ToList();
            var (removed, bytes, done) = (0, 0L, from);
            foreach (var (file, written) in old)
            {
                if (disposed) break;
                if (TryRead(file, out var picture) && HasGrid(picture))
                {
                    Forget(file);
                    if (!File.Exists(file)) (removed, bytes) = (removed + 1, bytes + picture.Length);
                }
                done = written;
            }
            Files.WriteAtomic(LeftoversFile!, (disposed ? done : until).Ticks.ToString(CultureInfo.InvariantCulture));
            if (removed > 0) Log.Info($"Removed {Format.Count(removed, "data screenshot")} ({Format.Size(bytes)}) the addon took while the app was closed.");
            if (old.Count > 0) MemoryCleanup.Soon(MemoryCleanup.AfterHiding); // each was a full screen of pixels
        }
        catch (Exception ex) { Log.Warn("Couldn't check for old data screenshots: " + ex.Message); }
    }

    // Damaged is the addon's too (it has the grid's start), just unreadable.
    bool HasGrid(byte[] picture) => GridDecoder.Decode(picture, out _, out _, out _, corner()) is GridResult.Ok or GridResult.Damaged;

    DateTime ReadLeftoversDone()
    {
        try
        {
            return File.Exists(LeftoversFile) && long.TryParse(File.ReadAllText(LeftoversFile), NumberStyles.None, CultureInfo.InvariantCulture, out var ticks)
                && ticks <= DateTime.MaxValue.Ticks ? new DateTime(ticks, DateTimeKind.Utc) : DateTime.MinValue;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return DateTime.MinValue; }
    }

    // GameWatcher saw a game start or end (any game: Retail and Forever both run Wow.exe, so each
    // channel asks about its own folder). Before Start there's nothing to do: Start asks itself.
    public void GamesChanged()
    {
        if (disposed || timer is null) return;
        running = gameRunning();
        Watch();
        Arm();
    }

    // The game makes the Screenshots folder on its first screenshot, so the watcher starts once it's there.
    void Watch()
    {
        if (!UseWatcher) return;
        lock (watchLock)
        {
            if (watcherBroken)
            {
                watcher?.Dispose();
                watcher = null;
                watcherBroken = false;
            }
            if (disposed || watcher is not null || !Directory.Exists(dir)) return;
            FileSystemWatcher? w = null;
            try
            {
                w = new FileSystemWatcher(dir) { NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size };
                w.Created += (_, _) => SawPicture();
                w.Changed += (_, _) => SawPicture();
                w.Renamed += (_, _) => SawPicture();
                // Missed changes or a folder that went away: look now, and make a new watcher on the next poll.
                w.Error += (_, _) => { watcherBroken = true; SawPicture(); };
                w.EnableRaisingEvents = true;
                watcher = w;
            }
            catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException) { w?.Dispose(); }
        }
    }

    // The watcher saw something: read it in a moment. The game is writing pictures right now, so for
    // a few seconds the safety poll runs every second, in case the watcher misses the next one.
    void SawPicture()
    {
        Volatile.Write(ref fastUntil, (DateTime.UtcNow + FastFor).Ticks);
        Soon();
    }

    // From the watcher's own thread, where an exception would end the app: a timer that went with
    // Dispose (the tab turned off mid-shot) is simply done.
    void Soon(int ms = 40)
    {
        if (disposed) return;
        try { retry?.Change(ms, Timeout.Infinite); }
        catch (ObjectDisposedException) { }
    }

    // Sets the safety poll after each poll and when a game starts or ends. Stopped while the game is
    // closed: only the game writes data shots, and the app sits in the tray all day.
    void Arm()
    {
        lock (timerLock)
        {
            if (disposed || timer is null) return;
            TimeSpan? next = running
                ? PollEvery(watching: watcher is not null && !watcherBroken, waiting, justSaw: DateTime.UtcNow.Ticks < Volatile.Read(ref fastUntil))
                : null;
            try
            {
                timer.Change(next ?? Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
                NextPoll = next;
            }
            catch (ObjectDisposedException) { }
        }
    }

    // Every second while the watcher can't be trusted to see a picture (none yet, a picture still
    // being written, or it just saw one), otherwise every 10 seconds.
    internal static TimeSpan PollEvery(bool watching, bool waiting, bool justSaw) =>
        watching && !waiting && !justSaw ? Slow : Fast;

    volatile bool disposed;

    // A data shot is deleted once read; gone, it needn't stay in seen (which otherwise grows all session).
    void Forget(string file)
    {
        Files.TryDelete(file);
        if (!File.Exists(file)) seen.TryRemove(file, out _);
    }

    void Poll()
    {
        if (!Monitor.TryEnter(pollLock)) return; // the running poll sets the timer again
        var wait = false;
        try
        {
            if (Directory.Exists(dir))
            {
                var startedAt = DateTime.UtcNow;
                var oldestWaiting = startedAt;
                // Never later than a minute ago: after the clock was set back (a time sync after sleep),
                // new pictures carry times from before the last poll.
                var from = since < startedAt - LookBack ? since : startedAt - LookBack;
                foreach (var (file, written) in Pictures(dir, from))
                {
                    if (seen.ContainsKey(file) || Read(file)) continue;
                    // Still being written: once more in a moment, and in the next listing whatever its time.
                    wait = true;
                    if (written < oldestWaiting) oldestWaiting = written;
                }
                since = oldestWaiting - LookBack;
            }
        }
        catch (Exception ex) { Log.Warn("Couldn't check the Screenshots folder: " + ex.Message); }
        finally { Monitor.Exit(pollLock); }
        waiting = wait;
        if (wait) Soon(100);
        Arm();
    }

    // One new picture: a data shot gives its entries and is deleted, any other picture is only marked
    // seen. False while the game may still be writing it. (Apart from Poll, so the listing and timer
    // code doesn't load the imaging code, which only Windows has, until a picture turns up.)
    bool Read(string file)
    {
        var age = DateTime.Now - SafeWriteTime(file);
        // Still being written: locked, or empty so far.
        if (!TryRead(file, out var bytes)) return false;

        var preferred = corner();
        var frame = ScreenPicture.Open(bytes);
        string? payload = null;
        double cellSize = 0;
        var where = preferred;
        var result = frame is null ? GridResult.NotAGrid : GridDecoder.Decode(frame, out payload, out cellSize, out where, preferred);
        switch (result)
        {
            case GridResult.Ok:
                seen[file] = true;
                var shotAt = File.GetCreationTime(file);
                Forget(file);
                foreach (var entry in Payload.ParseAll(payload!))
                    EntryReceived?.Invoke(entry, shotAt, entry.Kind is "snapshot" or "portrait" && entry.CarriesPicture ? GridDecoder.CropPortrait(frame!, cellSize, where, entry.Crop) : null);
                return true;
            case GridResult.Damaged when age < Settle:
                return false; // maybe read half-written: once more in a moment
            case GridResult.Damaged:
                seen[file] = true;
                // The addon's own shot (it has the grid's start), just unreadable: the event
                // comes with the next save anyway, so it doesn't stay in the Screenshots folder.
                Forget(file);
                Unreadable?.Invoke(file);
                return true;
            default:
                // Not ours (a normal screenshot), unless it was cut short while being written.
                if (age < Settle) return false;
                seen[file] = true;
                return true;
        }
    }

    static readonly EnumerationOptions AllFiles = new() { AttributesToSkip = 0 }; // hidden ones too, as before

    // The folder's pictures (.jpg, .jpeg, .png, .tga) written at or after since, with their write time, from
    // one listing. Name and time come with the listing itself (no call per file) and are compared
    // in place, so only the few matches become strings.
    internal static IEnumerable<(string File, DateTime Written)> Pictures(string dir, DateTime since) =>
        new FileSystemEnumerable<(string, DateTime)>(dir, (ref FileSystemEntry e) => (e.ToFullPath(), e.LastWriteTimeUtc.UtcDateTime), AllFiles)
        {
            ShouldIncludePredicate = (ref FileSystemEntry e) => !e.IsDirectory && e.LastWriteTimeUtc.UtcDateTime >= since && IsPicture(e.FileName),
        };

    static bool IsPicture(ReadOnlySpan<char> name) =>
        name.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase)
        || name.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase)
        || name.EndsWith(".png", StringComparison.OrdinalIgnoreCase)
        || name.EndsWith(".tga", StringComparison.OrdinalIgnoreCase);

    static DateTime SafeWriteTime(string file)
    {
        try { return File.GetLastWriteTime(file); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return DateTime.Now; }
    }

    // False while the game still has the file open for writing (it doesn't share it for reading then).
    static bool TryRead(string file, out byte[] bytes)
    {
        bytes = [];
        try
        {
            using var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
            bytes = new byte[fs.Length];
            fs.ReadExactly(bytes);
            return bytes.Length > 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    public void Dispose()
    {
        disposed = true;
        lock (watchLock) watcher?.Dispose(); // first, so no new event reaches the timers below
        lock (timerLock) timer?.Dispose();
        retry?.Dispose();
    }
}
