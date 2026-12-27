using System.Collections.Concurrent;
using System.Runtime.InteropServices;

namespace WoWCharacterTracker.Services;

// Keeps every event screenshot the addon takes, sorted by character:
// Screenshots\WoW Character Tracker\<character>\<date time> <what happened>.jpg (Forever: the
// character folder has the surname too, "Aldric Stonehand"). The picture is
// moved there from the game's Screenshots folder (so cleaning up the kept folder frees the space).
// Events that share one picture (a boss and its loot) each get a name for it: a hard link where the
// drive allows it (no extra space), else a copy. Sharing, Advanced: Keep event screenshots, and
// how long (and how much) to keep (Purge). Nothing else is ever deleted here.
static class EventShots
{
    public const string FolderName = "WoW Character Tracker";
    static readonly string[] PictureTypes = [".jpg", ".jpeg", ".png"];

    public static bool IsPicture(string file) => PictureTypes.Contains(Path.GetExtension(file).ToLowerInvariant());

    // Cleanup choices: days to keep (0 = forever) and the most to keep in GB (0 = no limit).
    public static readonly int[] DaysChoices = [0, 30, 90, 365];
    public static readonly int[] SizeChoices = [0, 1, 5, 20];

    // Each game's folder (a tracker registers its own) and where each event's picture was kept this
    // session, so the app can show an event's picture (Find).
    static readonly ConcurrentDictionary<string, bool> games = new(StringComparer.OrdinalIgnoreCase);
    static readonly ConcurrentDictionary<string, string> keptById = new();

    // Find's answer per event id (null: none). Every live event rebuilds Home's 60 feed rows and the
    // details' highlights on the UI thread, and each asked again: up to 2 games x 3 types of
    // File.Exists per row, some 360 disk probes per event. Keep sets the answer (on the pool, hence
    // concurrent), a cleanup that removed pictures forgets them all, and a new game folder forgets the
    // "none" answers (it can only add pictures).
    static readonly ConcurrentDictionary<string, string?> found = new();

    public static void Register(string flavorDir)
    {
        if (!games.TryAdd(flavorDir, true)) return;
        foreach (var none in found.Where(f => f.Value is null)) found.TryRemove(none);
    }

    // The kept picture of this event, or null: kept this session, else at the name it gets.
    // Looked up on disk once per event (see found). GetOrAdd: an answer Keep gave meanwhile wins.
    public static string? Find(Entry e) => e.Shot ? found.GetOrAdd(e.Id, _ => Look(e)) : null;

    static string? Look(Entry e)
    {
        if (keptById.TryGetValue(e.Id, out var kept) && File.Exists(kept)) return kept;
        foreach (var dir in games.Keys)
            foreach (var type in PictureTypes)
                foreach (var path in Paths(dir, e, type))
                    if (File.Exists(path)) return path;
        return null;
    }

    // The game's Screenshots folder, and the kept pictures inside it.
    public static string GameDir(string flavorDir) => Path.Combine(flavorDir, "Screenshots");
    public static string Dir(string flavorDir) => Path.Combine(GameDir(flavorDir), FolderName);

    // Where an event's picture is kept: "Aldric\2026-12-03 21.07.05 Aldric killed Ragnaros.jpg".
    // Forever: "Aldric Stonehand\2026-12-03 ...", the character's full name.
    public static string PathFor(string flavorDir, Entry e, string picture) =>
        Path.Combine(Dir(flavorDir), Folder(e), FileName(e, picture));

    static string FileName(Entry e, string picture)
    {
        var at = DateTimeOffset.FromUnixTimeSeconds(e.At).LocalDateTime;
        var what = Safe(Tracker.Describe(e), 120);
        return $"{at:yyyy-MM-dd HH.mm.ss}" + (what.Length > 0 ? " " + what : "") + Path.GetExtension(picture).ToLowerInvariant();
    }

    // The character's folder: the full name (Forever surnames), else the name.
    static string Folder(Entry e) => FolderOf(Format.Name(e.Char, e.Surname, "full"));
    static string FolderOf(string name) => Safe(name, 40) is { Length: > 0 } who ? who : "Unknown";

    // Older versions gave a Forever character's folder only the first name ("Aldric").
    static string? OldFolder(Entry e) => e.Surname.Length > 0 ? FolderOf(e.Char) : null;

    // Where an event's picture may be: its folder, then the first-name folder it had before.
    static IEnumerable<string> Paths(string flavorDir, Entry e, string picture)
    {
        yield return PathFor(flavorDir, e, picture);
        if (OldFolder(e) is { } old) yield return Path.Combine(Dir(flavorDir), old, FileName(e, picture));
    }

    // A Forever character's first-name folder from before becomes its full-name folder, once: the
    // first time a picture is kept for it and the full-name folder isn't there yet.
    static void RenameOldFolder(string flavorDir, Entry e)
    {
        if (OldFolder(e) is not { } old) return;
        var from = Path.Combine(Dir(flavorDir), old);
        var to = Path.Combine(Dir(flavorDir), Folder(e));
        if (!Directory.Exists(from) || Directory.Exists(to) || string.Equals(from, to, StringComparison.OrdinalIgnoreCase)) return;
        try
        {
            Directory.Move(from, to);
            found.Clear(); // pictures Find answered with moved
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"Couldn't rename the screenshot folder {old} to {Folder(e)}: {ex.Message}");
        }
    }

    // Keeps one picture for the events that share it: moved under the first one's name, linked (or
    // copied) under the others'. Returns each kept event's path; none when the move failed (the
    // game still has it open, say), so it's tried again later.
    public static Dictionary<string, string> Keep(string flavorDir, string picture, IReadOnlyList<Entry> events)
    {
        var kept = new Dictionary<string, string>();
        if (events.Count == 0) return kept;
        foreach (var e in events) RenameOldFolder(flavorDir, e);
        try
        {
            // A TGA (an event in a fight that began right after a character picture) is kept as a JPEG:
            // Windows has nothing to show a TGA with.
            var source = picture;
            var jpeg = Path.GetExtension(picture).Equals(".tga", StringComparison.OrdinalIgnoreCase) ? LiveChannel.Tga.Open(File.ReadAllBytes(picture))?.ToJpeg() : null;
            if (jpeg is not null) picture = Path.ChangeExtension(picture, ".jpg");
            var first = Unique(PathFor(flavorDir, events[0], picture));
            Directory.CreateDirectory(Path.GetDirectoryName(first)!);
            if (jpeg is null) File.Move(picture, first);
            else
            {
                File.WriteAllBytes(first, jpeg);
                File.SetLastWriteTimeUtc(first, File.GetLastWriteTimeUtc(source)); // the cleanup goes by age
                Files.TryDelete(source);
            }
            kept[events[0].Id] = first;
            foreach (var e in events.Skip(1))
            {
                var target = Unique(PathFor(flavorDir, e, picture));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                if (!Link(first, target)) File.Copy(first, target);
                kept[e.Id] = target;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            foreach (var (id, path) in kept) keptById[id] = path;
            if (kept.Count == 0) return kept;
            Log.Warn($"Couldn't keep all of the screenshot {Path.GetFileName(picture)} in {FolderName}: {ex.Message}");
        }
        foreach (var (id, path) in kept) keptById[id] = found[id] = path;
        return kept;
    }

    // Undoes Keep: the picture goes back to where it was, and the extra names it got go. False (and
    // nothing changed) when it's gone or something else has its old name now.
    public static bool PutBack(string picture, IReadOnlyDictionary<string, string> kept)
    {
        var here = kept.Values.Where(File.Exists).ToList();
        if (here.Count == 0 || File.Exists(picture)) return false;
        try { File.Move(here[0], picture); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
        foreach (var extra in here.Skip(1)) Files.TryDelete(extra);
        foreach (var id in kept.Keys)
        {
            keptById.TryRemove(id, out _);
            found.TryRemove(id, out _);
        }
        foreach (var dir in here.Select(p => Path.GetDirectoryName(p)!).Distinct())
            try { if (!Directory.EnumerateFileSystemEntries(dir).Any()) Directory.Delete(dir); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return true;
    }

    // Two moments with the same name (the same second, the same words): "... (2).jpg".
    static string Unique(string path)
    {
        if (!File.Exists(path)) return path;
        var stem = Path.Combine(Path.GetDirectoryName(path)!, Path.GetFileNameWithoutExtension(path));
        for (var n = 2; ; n++)
            if ($"{stem} ({n}){Path.GetExtension(path)}" is var next && !File.Exists(next)) return next;
    }

    // The kept pictures, oldest first.
    static List<FileInfo> Pictures(string flavorDir)
    {
        var dir = new DirectoryInfo(Dir(flavorDir));
        if (!dir.Exists) return [];
        return [.. dir.EnumerateFiles("*", SearchOption.AllDirectories)
            .Where(f => IsPicture(f.Name))
            .OrderBy(f => f.LastWriteTimeUtc)];
    }

    // "1.2 GB in 340 screenshots", or "" with none.
    public static string Summary(string flavorDir)
    {
        try
        {
            var all = Pictures(flavorDir);
            return all.Count == 0 ? "" : $"{Format.Size(all.Sum(f => f.Length))} in {Format.Count(all.Count, "screenshot")}";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return ""; }
    }

    // Removes kept pictures older than days (0: never), then the oldest until the folder is under
    // maxGb (0: no limit). Only ever in the kept folder. Returns how many went.
    public static int Purge(string flavorDir, int days, int maxGb, DateTime? now = null)
    {
        if (days <= 0 && maxGb <= 0) return 0;
        try
        {
            var all = Pictures(flavorDir);
            var removed = 0;
            void Remove(FileInfo f)
            {
                Files.TryDelete(f.FullName);
                if (!File.Exists(f.FullName)) removed++;
            }
            if (days > 0)
            {
                var before = (now ?? DateTime.UtcNow).AddDays(-days);
                foreach (var f in all.Where(f => f.LastWriteTimeUtc < before).ToList())
                {
                    Remove(f);
                    all.Remove(f);
                }
            }
            if (maxGb > 0)
            {
                var size = all.Sum(f => f.Length);
                var limit = maxGb * 1_000_000_000L;
                foreach (var f in all)
                {
                    if (size <= limit) break;
                    Remove(f);
                    size -= f.Length;
                }
            }
            if (removed > 0) found.Clear(); // a picture Find answered with may be gone
            // Character folders left empty.
            foreach (var sub in new DirectoryInfo(Dir(flavorDir)).EnumerateDirectories().ToList())
                if (!sub.EnumerateFileSystemInfos().Any())
                    try { sub.Delete(); } catch (IOException) { }
            return removed;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return 0; }
    }

    // A file name from free text: Windows' forbidden characters out, no trailing dots or spaces.
    internal static string Safe(string text, int max)
    {
        var bad = Path.GetInvalidFileNameChars().Concat("<>:\"/\\|?*").ToHashSet();
        var s = new string([.. text.Where(c => !bad.Contains(c) && !char.IsControl(c))]).Trim();
        if (s.Length > max) s = s[..max];
        return s.TrimEnd('.', ' ');
    }

    static bool Link(string existing, string newFile)
    {
        if (!OperatingSystem.IsWindows()) return false;
        try { return CreateHardLink(newFile, existing, IntPtr.Zero); }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { return false; }
    }

    [DllImport("kernel32.dll", EntryPoint = "CreateHardLinkW", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool CreateHardLink(string newFile, string existingFile, IntPtr securityAttributes);
}
