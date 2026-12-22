namespace WoWCharacterTracker.Infrastructure;

// Gives memory the app no longer uses back to Windows. .NET keeps what a busy moment took (the start,
// with its saved files, pictures and Wowhead's cache) until it needs a collection, which an app that then
// sits still for hours may never do. So one full collection runs once the start has settled and
// when the window goes to the tray. It pauses the app for about 0.1 s, hence not more often.
static class MemoryCleanup
{
    public static readonly TimeSpan AfterStart = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan AfterHiding = TimeSpan.FromSeconds(5);

    static int version;

    // Asked again before it ran: only the last one runs.
    public static async void Soon(TimeSpan wait)
    {
        var mine = Interlocked.Increment(ref version);
        await Task.Delay(wait).ConfigureAwait(false);
        if (mine == Volatile.Read(ref version)) GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
    }
}
