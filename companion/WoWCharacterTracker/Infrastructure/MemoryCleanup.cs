namespace WoWCharacterTracker.Infrastructure;

// Gives memory the app no longer uses back to Windows. .NET keeps what a busy moment took (the start,
// a look through the pages, an event in game) until it needs a collection, which an app that then
// sits still for hours may never do. So the app looks every half minute, and runs one full collection
// when a busy moment is over, or now and then when it never is. Also when the window goes to the tray.
// It pauses the app for about 0.1 s, hence not more often than every few minutes.
static class MemoryCleanup
{
    public static readonly TimeSpan AfterHiding = TimeSpan.FromSeconds(5);

    static readonly TimeSpan Every = TimeSpan.FromSeconds(30);
    static readonly TimeSpan Apart = TimeSpan.FromMinutes(3);
    static readonly TimeSpan ApartWhenBusy = TimeSpan.FromMinutes(15);
    const long Worth = 30_000_000; // bytes taken since the last cleanup that make a new one worth it
    const long Quiet = 2_000_000;  // bytes taken in one look that still count as sitting still

    static int version;
    static long allocatedAtCleanup; // 0 = none yet
    static long cleanedAt; // Environment.TickCount64, or the start until the first cleanup
    static Timer? timer;

    public static void Watch()
    {
        var before = GC.GetTotalAllocatedBytes();
        cleanedAt = Environment.TickCount64;
        timer ??= new Timer(_ =>
        {
            var now = GC.GetTotalAllocatedBytes();
            var last = Interlocked.Exchange(ref before, now);
            var atCleanup = Volatile.Read(ref allocatedAtCleanup);
            var ago = TimeSpan.FromMilliseconds(Environment.TickCount64 - Volatile.Read(ref cleanedAt));
            if (IsDue(now - atCleanup, now - last, ago, first: atCleanup == 0)) Run();
        }, null, Every, Every);
    }

    // Enough was taken since the last cleanup, and either almost nothing since the last look or a long wait.
    // The first one runs as soon as the start has settled.
    internal static bool IsDue(long sinceCleanup, long sinceLook, TimeSpan ago, bool first) =>
        sinceCleanup >= Worth && (sinceLook <= Quiet ? first || ago >= Apart : ago >= ApartWhenBusy);

    // Asked again before it ran: only the last one runs.
    public static async void Soon(TimeSpan wait)
    {
        var mine = Interlocked.Increment(ref version);
        await Task.Delay(wait).ConfigureAwait(false);
        if (mine == Volatile.Read(ref version)) Run();
    }

    static void Run()
    {
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        Volatile.Write(ref allocatedAtCleanup, GC.GetTotalAllocatedBytes());
        Volatile.Write(ref cleanedAt, Environment.TickCount64);
    }
}
