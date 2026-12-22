using WoWCharacterTracker.Services.LiveChannel;

namespace WoWCharacterTracker.Services;

// Event screenshots from before the app kept them (EventShots, 0.46.0) are still loose in the game's
// Screenshots folder. The Data page offers to sort them once: each picture taken right after a recorded
// moment goes where a new one would. Everything else stays where it is, the player's own screenshots too.
static class OldShots
{
    // One loose picture and the moments it shows (a boss and its loot can share one).
    public sealed record Match(string Picture, DateTime Written, IReadOnlyList<Entry> Events);

    // A sorted picture: where it was, and the names it has now.
    public sealed record Sorted(string From, IReadOnlyDictionary<string, string> Kept);

    // The addon takes the picture a second or two after the moment. The tracker waits 90 seconds for a live
    // one (the game can refuse a shot in a fight), but here the player's own screenshots are among
    // them, so only a picture taken right away counts.
    static readonly TimeSpan Before = TimeSpan.FromSeconds(2), After = TimeSpan.FromSeconds(10);

    // Newer moments are the tracker's: it keeps their pictures itself.
    static readonly TimeSpan Recent = TimeSpan.FromMinutes(10);

    // The loose pictures that belong to a moment without a kept one, oldest first. Reads each candidate
    // (not the whole folder) to leave out the addon's data shots, so not for the UI thread.
    public static List<Match> Find(string flavorDir, IEnumerable<Entry> events) => Find(flavorDir, events, IsDataShot);

    internal static List<Match> Find(string flavorDir, IEnumerable<Entry> events, Func<string, bool> isDataShot)
    {
        var dir = EventShots.GameDir(flavorDir);
        if (!Directory.Exists(dir)) return [];
        var pictures = ScreenshotChannel.Pictures(dir, DateTime.MinValue)
            .Where(p => EventShots.IsPicture(p.File)).OrderBy(p => p.Written).ToList();
        var written = pictures.ConvertAll(p => p.Written);
        var dataShots = new Dictionary<string, bool>(); // moments seconds apart look at the same picture
        var until = DateTimeOffset.UtcNow - Recent;
        var found = new SortedDictionary<int, List<Entry>>(); // by the picture's place in the list
        foreach (var e in events.Where(e => e.Shot && !e.IsAsk).OrderBy(e => e.At))
        {
            var at = DateTimeOffset.FromUnixTimeSeconds(e.At);
            if (at > until) break;
            var i = written.BinarySearch((at - Before).UtcDateTime);
            if (i < 0) i = ~i;
            while (i > 0 && written[i - 1] >= (at - Before).UtcDateTime) i--; // several written at the same time
            for (; i < pictures.Count && written[i] <= (at + After).UtcDateTime; i++)
            {
                var file = pictures[i].File;
                if (!dataShots.TryGetValue(file, out var data)) dataShots[file] = data = isDataShot(file);
                if (data) continue;
                if (EventShots.Find(e) is null)
                {
                    if (!found.TryGetValue(i, out var list)) found[i] = list = [];
                    list.Add(e);
                }
                break;
            }
        }
        return [.. found.Select(f => new Match(pictures[f.Key].File, pictures[f.Key].Written, f.Value))];
    }

    // Unreadable counts as one too: it isn't touched then.
    static bool IsDataShot(string file)
    {
        try { return GridDecoder.Decode(File.ReadAllBytes(file), out _) != GridResult.NotAGrid; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return true; }
    }

    // Moves them. One that can't be moved (or is gone since) stays out of the answer.
    public static List<Sorted> Sort(string flavorDir, IEnumerable<Match> matches)
    {
        var sorted = new List<Sorted>();
        foreach (var m in matches.Where(m => File.Exists(m.Picture)))
            if (EventShots.Keep(flavorDir, m.Picture, m.Events) is { Count: > 0 } kept)
                sorted.Add(new Sorted(m.Picture, kept));
        return sorted;
    }

    // Puts them back under their old names. Returns the ones it couldn't.
    public static List<Sorted> Undo(IEnumerable<Sorted> sorted) => [.. sorted.Where(s => !EventShots.PutBack(s.From, s.Kept))];
}
