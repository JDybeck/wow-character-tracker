using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WoWCharacterTracker.Services;

// Every character day a game tab has seen, yours and friends', kept in days-<game>.json in the data folder.
// The addon only keeps the newest 8 days, so the Stats page's month and all time come from here,
// counted from when the app started keeping them.
sealed class DayHistory(string filePath)
{
    static readonly JsonSerializerOptions Json = new() { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault };
    List<DayTotals>? days;
    Dictionary<(string Guid, string Day), int>? index; // where each character day is in days
    // Writes in order, off the UI thread; a read of the same file waits for them.
    static readonly ConcurrentDictionary<string, Task> Writes = new(StringComparer.OrdinalIgnoreCase);
    // The file is there but couldn't be read (another program has it open): days is only what came since,
    // nothing is written over the file, and each use tries again.
    bool unread;
    readonly List<Func<DayTotals, bool>> removedMeanwhile = [];

    // Adds the days just read and returns all of them, one per character and day. Runs on every
    // sync, so it only looks at the days just read (the same pick as OnePerDay: the busiest, of equals
    // the later one) and keeps the list as it was when nothing changed.
    public IReadOnlyList<DayTotals> Add(IEnumerable<DayTotals> seen)
    {
        Load();
        index ??= Index(days);
        List<DayTotals>? next = null;
        var added = false;
        foreach (var d in seen)
        {
            if (index.TryGetValue((d.Guid, d.Day), out var i))
            {
                var had = (next ?? days)[i];
                if (Activity(d) < Activity(had) || d == had) continue;
                next ??= [.. days];
                next[i] = d;
            }
            else
            {
                next ??= [.. days];
                index[(d.Guid, d.Day)] = next.Count;
                next.Add(d);
                added = true;
            }
        }
        if (next is null || !added && next.SequenceEqual(days)) return days; // copies that changed back
        if (added)
        {
            next = [.. next.OrderBy(d => d.Guid, StringComparer.Ordinal).ThenBy(d => d.Day, StringComparer.Ordinal)];
            index = Index(next);
        }
        Save(next);
        return next;
    }

    static Dictionary<(string, string), int> Index(List<DayTotals> days)
    {
        var index = new Dictionary<(string, string), int>(days.Count);
        for (var i = 0; i < days.Count; i++) index[(days[i].Guid, days[i].Day)] = i;
        return index;
    }

    // Every day kept, one per character and day.
    public IReadOnlyList<DayTotals> All { get { Load(); return days; } }

    // Drops the days a Data page cleanup removes.
    public void Remove(Func<DayTotals, bool> gone)
    {
        Load();
        if (unread) removedMeanwhile.Add(gone);
        var kept = days.Where(d => !gone(d)).ToList();
        if (kept.Count < days.Count) { Save(kept); index = null; }
    }

    // The list is never changed after this (Add and Remove make new ones), so it's written as it is.
    void Save(List<DayTotals> next)
    {
        days = next;
        if (unread) return;
        void Write()
        {
            try { Files.WriteAtomic(filePath, Serialize(next)); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } // kept in memory, saved next time
        }
        Writes.AddOrUpdate(filePath, _ => Task.Run(Write), (_, before) => before.ContinueWith(_ => Write(), TaskScheduler.Default));
    }

    // One per character and day, by character and date: the busiest, and of equals the later one (a day
    // still going changes its gold and item level before its counts).
    public static List<DayTotals> OnePerDay(IEnumerable<DayTotals> days) =>
        [.. days.GroupBy(d => (d.Guid, d.Day))
            .Select(g => g.Aggregate((best, d) => Activity(d) >= Activity(best) ? d : best))
            .OrderBy(d => d.Guid, StringComparer.Ordinal).ThenBy(d => d.Day, StringComparer.Ordinal)];

    static int Activity(DayTotals d) => d.Quests + d.Herbs + d.Ore + d.Skins + d.Fish
        + d.Bosses + d.Epics + d.Mounts + d.Duels + d.Battlegrounds + d.Deaths;

    // The file's text, and back (public for the tests).
    public static string Serialize(IReadOnlyList<DayTotals> days) => JsonSerializer.Serialize(days, Json);
    public static List<DayTotals> Deserialize(string text) => JsonSerializer.Deserialize<List<DayTotals>>(text, Json) ?? [];

    // Until every write of this file started so far is done (a read, and the tests before they clean up).
    public static void WaitForWrites(string filePath)
    {
        if (Writes.TryGetValue(filePath, out var writing)) writing.Wait();
    }

    // Every write of every game's file so far (quitting the app).
    public static void WaitForAllWrites() => Task.WaitAll([.. Writes.Values], TimeSpan.FromSeconds(5));

    [MemberNotNull(nameof(days))]
    void Load()
    {
        if (days is not null && !unread) return;
        if (Read() is not { } read)
        {
            unread = true;
            days ??= [];
            return;
        }
        if (days is null) { days = read; return; }
        unread = false; // readable again: the file's days and what came meanwhile
        index = null;
        var all = OnePerDay([.. read.Where(d => !removedMeanwhile.Any(gone => gone(d))), .. days]);
        removedMeanwhile.Clear();
        if (all.SequenceEqual(read)) days = read; else Save(all);
    }

    // Null when the file can't be read just now. A damaged one is kept as days-<game>.json.broken.
    List<DayTotals>? Read()
    {
        WaitForWrites(filePath);
        try { return File.Exists(filePath) ? OnePerDay(Deserialize(File.ReadAllText(filePath))) : []; }
        catch (JsonException)
        {
            try { File.Move(filePath, filePath + ".broken", overwrite: true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
            Log.Warn($"The kept day history couldn't be read, so it starts over. The old file is saved as {filePath}.broken.");
            return [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }
}
