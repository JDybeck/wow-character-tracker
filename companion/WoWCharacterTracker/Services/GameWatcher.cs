using System.Runtime.InteropServices;

namespace WoWCharacterTracker.Services;

// Notices when WoW clients (GameProcesses.Clients) start or stop: started when the first one opens,
// stopped when the last one closes, and changed on every start or end, a second game's too (each
// tab's Screenshots channel polls only while its own game runs).
sealed class GameWatcher : IDisposable
{
    readonly Timer timer;
    readonly object gate = new();
    List<int> last = [], now = []; // the running clients' process ids, sorted

    public GameWatcher(Action started, Action stopped, Action changed)
    {
        GameProcesses.ClientIds(last); // a game that's already open when the app starts doesn't count as a start
        timer = new Timer(_ =>
        {
            if (!Monitor.TryEnter(gate)) return;
            try
            {
                GameProcesses.ClientIds(now);
                if (CollectionsMarshal.AsSpan(now).SequenceEqual(CollectionsMarshal.AsSpan(last))) return;
                var was = last.Count > 0;
                (last, now) = (now, last);
                changed();
                var any = last.Count > 0;
                if (any && !was) started();
                else if (was && !any) stopped();
            }
            finally { Monitor.Exit(gate); }
        }, null, TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(3));
    }

    public void Dispose() => timer.Dispose();
}
