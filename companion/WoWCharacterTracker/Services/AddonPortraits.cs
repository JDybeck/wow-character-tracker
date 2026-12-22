using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WoWCharacterTracker.Services;

// The characters' pictures for the addon window (your characters and your friends'): the app can't
// send the game a picture, but an addon can show a texture file from its own folder. So the app
// keeps round 128x128 TGA files in the addon's Portraits folder and an index (Portraits.lua, by GUID)
// that the addon reads when it loads (ui.setPortrait in Ui.lua).
// The game only finds files that were there when it started: a file added while it runs stays
// blank until a restart, while a changed one loads on /reload. So the folder holds a fixed set of
// numbered slots, made once (blank when unused) and then only rewritten, and a character keeps its
// slot while it has a picture. New faces then only need a /reload.
static partial class AddonPortraits
{
    public const int Size = 128;     // a power of two, as the game wants; 128 for the addon's bigger pictures (Characters rows and details, 2026-12-21)
    public const int SlotCount = 128; // 64 KB each with a picture, 0.3 KB without
    public const string IndexFile = "Portraits.lua";

    public static string Dir(string flavorDir) => Path.Combine(AddonInstaller.TargetDir(flavorDir), "Portraits");
    static string SlotPath(string flavorDir, int slot) => Path.Combine(Dir(flavorDir), $"{slot}.tga");
    static string IndexPath(string flavorDir) => Path.Combine(AddonInstaller.TargetDir(flavorDir), IndexFile);

    // Slots for the characters in order (the first ones when there are more than slots): one that had
    // a slot keeps it, the others take the free ones from the lowest.
    public static Dictionary<string, int> AssignSlots(IReadOnlyList<string> guids, IReadOnlyDictionary<string, int> previous, int slots = SlotCount)
    {
        var wanted = guids.Distinct(StringComparer.Ordinal).Take(slots).ToList();
        var result = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var guid in wanted)
            if (previous.TryGetValue(guid, out var s) && s >= 1 && s <= slots && !result.ContainsValue(s)) result[guid] = s;
        var free = Enumerable.Range(1, slots).Where(s => !result.ContainsValue(s)).GetEnumerator();
        foreach (var guid in wanted)
            if (!result.ContainsKey(guid) && free.MoveNext()) result[guid] = free.Current;
        return result;
    }

    // whole: the characters whose picture is see-through, shown whole without the ring (ns.portraitWhole).
    // crests: the races whose crest is in the Crests folder.
    public static string IndexLua(IReadOnlyDictionary<string, int> slots, IReadOnlySet<string>? whole = null, IEnumerable<string>? crests = null) =>
        "-- Written by the Character Tracker app: which picture in the Portraits folder is whose. Changes apply on /reload.\n"
        + "WoWCharacterTrackerPortraits = {\n"
        + string.Concat(slots.OrderBy(s => s.Value).Select(s => $"  [{AddonInstaller.LuaString(s.Key)}] = {s.Value},\n"))
        + "}\n"
        + "WoWCharacterTrackerPortraitsWhole = {\n"
        + string.Concat(slots.Where(s => whole?.Contains(s.Key) == true).OrderBy(s => s.Value).Select(s => $"  [{AddonInstaller.LuaString(s.Key)}] = true,\n"))
        + "}\n"
        + "WoWCharacterTrackerCrests = {\n"
        + string.Concat((crests ?? []).Order(StringComparer.Ordinal).Select(r => $"  {r} = true,\n"))
        + "}\n";

    public static Dictionary<string, int> ReadIndex(string lua) =>
        IndexLine().Matches(lua).ToDictionary(m => m.Groups[1].Value, m => int.Parse(m.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture), StringComparer.Ordinal);

    [GeneratedRegex(@"\[""(Player-[0-9A-Fa-f-]+)""\]\s*=\s*(\d+)")]
    private static partial Regex IndexLine();

    // Race crests (RaceCrests) for the addon's Class colors look, by race: Crests\NightElf.tga. Like the
    // slots they're all made once, blank until a character of that race (or side, for a race without its own) is shown, so a running game
    // finds a new one on /reload.
    public const int CrestSize = 256;
    public static string CrestsDir(string flavorDir) => Path.Combine(Dir(flavorDir), "Crests");

    // A crest as the addon's TGA: whole, in the middle of a clear square.
    public static byte[] FromCrest(BitmapSource picture)
    {
        var scale = (double)CrestSize / Math.Max(picture.PixelWidth, picture.PixelHeight);
        BitmapSource src = new FormatConvertedBitmap(new TransformedBitmap(picture, new ScaleTransform(scale, scale)), PixelFormats.Bgra32, null, 0);
        int w = Math.Min(CrestSize, src.PixelWidth), h = Math.Min(CrestSize, src.PixelHeight);
        var pixels = new byte[CrestSize * CrestSize * 4];
        src.CopyPixels(new Int32Rect(0, 0, w, h), pixels, CrestSize * 4, ((CrestSize - h) / 2 * CrestSize + (CrestSize - w) / 2) * 4);
        return Tga(pixels, CrestSize);
    }

    static readonly ConcurrentDictionary<string, byte[]> Crests = new(StringComparer.Ordinal);

    // The race's crest for the addon, or null when it has none or it can't be had now (offline).
    public static async Task<byte[]?> CrestAsync(string race)
    {
        if (Crests.TryGetValue(race, out var done)) return done;
        if (RaceCrests.Url(race) is not { } url || await ImageCache.LoadAsync(url).ConfigureAwait(false) is not { } picture) return null;
        try { return Crests[race] = FromCrest(picture); }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or NotSupportedException) { return null; }
    }

    // Every race's file, blank for the ones not in crests. True when it had to make one.
    static bool WriteCrests(string flavorDir, IReadOnlyDictionary<string, byte[]> crests)
    {
        var made = false;
        Directory.CreateDirectory(CrestsDir(flavorDir));
        foreach (var race in RaceCrests.All)
        {
            var file = new FileInfo(Path.Combine(CrestsDir(flavorDir), race + ".tga"));
            var bytes = crests.GetValueOrDefault(race) ?? Blank;
            made |= !file.Exists;
            // The size tells a crest from a blank; crests themselves never change.
            if (!file.Exists || file.Length != bytes.Length) Files.WriteAtomic(file.FullName, bytes);
        }
        return made;
    }

    // Uncompressed 32-bit TGA from top-down BGRA pixels, stored bottom-up (the plainest kind, which
    // every client reads).
    public static byte[] Tga(byte[] bgra, int size)
    {
        var stride = size * 4;
        var tga = new byte[18 + bgra.Length];
        tga[2] = 2; // uncompressed true color
        tga[12] = (byte)size; tga[13] = (byte)(size >> 8);
        tga[14] = (byte)size; tga[15] = (byte)(size >> 8);
        tga[16] = 32;
        tga[17] = 8; // 8 alpha bits, rows from the bottom
        for (var y = 0; y < size; y++)
            Buffer.BlockCopy(bgra, y * stride, tga, 18 + (size - 1 - y) * stride, stride);
        return tga;
    }

    // Cuts the square into a circle like the game's portraits, with a soft one-pixel edge, inset
    // pixels in from the square's sides.
    public static void RoundOff(byte[] bgra, int size, double inset = 0)
    {
        var c = size / 2.0;
        var r = c - inset;
        for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
            {
                var d = Math.Sqrt(Math.Pow(x + 0.5 - c, 2) + Math.Pow(y + 0.5 - c, 2));
                var cover = Math.Clamp(r - d, 0, 1);
                var i = (y * size + x) * 4 + 3;
                bgra[i] = (byte)Math.Round(bgra[i] * cover);
            }
    }

    public static bool OpaqueCorners(byte[] bgra, int size) =>
        new[] { 0, size - 1, size * (size - 1), size * size - 1 }.All(i => bgra[i * 4 + 3] == 255);

    // An unused slot: only there so the game knows the file, never shown, so as small as a texture gets
    // (128 full-size ones were 8 MB in each game's folder).
    const int BlankSize = 8;
    public static byte[] Blank { get; } = Tga(new byte[BlankSize * BlankSize * 4], BlankSize);

    // A picture as the addon's TGA: the middle square, scaled, and cut round like the game's
    // portraits. A see-through picture (the character alone, CharacterArt.IsSeeThrough) is shown
    // whole instead, like in the app: the square framed in game (CharacterArt.Framed), with slightly
    // rounded corners, and marked (IsWhole) so the addon draws it without its ring. An armory head shot
    // (headShot, BlizzardArmory.HeadUrl) is whole too, but already cut to its square: it has none of
    // the clear room Framed leaves out, so all of it is used.
    // Frozen pictures (ImageCache's) can be read on any thread.
    public static byte[] FromPicture(BitmapSource picture, bool headShot = false)
    {
        BitmapSource src = picture;
        if (src.Format != PixelFormats.Bgra32) src = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
        int w = src.PixelWidth, h = src.PixelHeight;
        var all = new byte[w * h * 4];
        src.CopyPixels(all, w * 4, 0);
        var whole = headShot || CharacterArt.IsSeeThrough(all, w, h);
        Int32Rect square;
        if (whole && !headShot)
        {
            var t = CharacterArt.Framed; // as framed in game, like the app shows it
            int side = Math.Max(1, (int)Math.Round(t.Width * Math.Min(w, h)));
            square = new Int32Rect(Math.Clamp((int)Math.Round(t.X * w), 0, w - side), Math.Clamp((int)Math.Round(t.Y * h), 0, h - side), side, side);
        }
        else
        {
            var side = Math.Min(w, h);
            square = new Int32Rect((w - side) / 2, (h - side) / 2, side, side);
        }
        BitmapSource cut = new CroppedBitmap(src, square);
        if (square.Width != Size) cut = new TransformedBitmap(cut, new ScaleTransform((double)Size / square.Width, (double)Size / square.Height));
        var pixels = new byte[Size * Size * 4];
        cut.CopyPixels(new Int32Rect(0, 0, Size, Size), pixels, Size * 4, 0);
        if (whole) RoundCorners(pixels, Size, Size / 16.0); else RoundOff(pixels, Size);
        var tga = Tga(pixels, Size);
        if (whole) Whole.AddOrUpdate(tga, true);
        return tga;
    }

    // The addon's pictures that are see-through, shown whole (by the TGA bytes Converted keeps).
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<byte[], object> Whole = new();
    public static bool IsWhole(byte[] tga) => Whole.TryGetValue(tga, out _);

    // Cuts the square's corners round, radius pixels, with a soft one-pixel edge.
    public static void RoundCorners(byte[] bgra, int size, double radius)
    {
        for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
            {
                double cx = Math.Clamp(x + 0.5, radius, size - radius), cy = Math.Clamp(y + 0.5, radius, size - radius);
                var d = Math.Sqrt(Math.Pow(x + 0.5 - cx, 2) + Math.Pow(y + 0.5 - cy, 2));
                var cover = Math.Clamp(radius - d + 0.5, 0, 1);
                var i = (y * size + x) * 4 + 3;
                bgra[i] = (byte)Math.Round(bgra[i] * cover);
            }
    }

    // Converted pictures by source (a file or an address), with the file's write time, so a sync that
    // changes nothing reads and converts nothing. One per source: a portrait file rewritten at every
    // check-in replaces its old conversion instead of adding one (64 KB each) for the whole session.
    static readonly ConcurrentDictionary<string, (long Stamp, byte[] Tga)> Converted = new();
    // Bumped by Sync now, so addresses are converted again (their pictures may be new).
    static long ArmoryStamp;
    public static void RefreshArmory() => Interlocked.Increment(ref ArmoryStamp);
    internal static int ConvertedCount => Converted.Count;

    // The source's version: a file's write time (null when it's gone), 0 for an address. One disk
    // stat, where converting reads and decodes the file.
    public static long? StampOf(string source)
    {
        if (source.StartsWith("http", StringComparison.OrdinalIgnoreCase)) return ArmoryStamp;
        var file = new FileInfo(source);
        return file.Exists ? file.LastWriteTimeUtc.Ticks : null;
    }

    public static async Task<byte[]?> ConvertAsync(string source)
    {
        if (StampOf(source) is not { } stamp) return null;
        if (Converted.TryGetValue(source, out var done) && done.Stamp == stamp) return done.Tga;
        if (await ImageCache.LoadAsync(source).ConfigureAwait(false) is not { } picture) return null;
        try
        {
            var tga = FromPicture(picture, BlizzardArmory.IsHeadShot(source));
            Converted[source] = (stamp, tga);
            return tga;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or NotSupportedException) { return null; }
    }

    // What the last run per game folder did. Input: who, in order, with each picture's source and
    // version; the same again means nothing to do at all (Unchanged), as long as the index the run
    // wrote is still there as it left it (not removed with the addon). Slots: the bytes each slot file
    // holds, so a run with a change writes only the slots that differ without reading all 128 files
    // to compare (some MB per sync before). They're the arrays Converted keeps anyway, and Blank,
    // so remembering them costs no extra memory. One run per game at a time (FlavorViewModel).
    sealed class LastRun
    {
        public string Input = "";
        public DateTime IndexWrittenAt;
        public readonly byte[]?[] Slots = new byte[]?[SlotCount + 1];
    }
    static readonly ConcurrentDictionary<string, LastRun> Runs = new(StringComparer.OrdinalIgnoreCase);

    public static string InputOf(IEnumerable<(string Guid, string Source, long Stamp)> pictures) =>
        string.Join("\n", pictures.Select(p => $"{p.Guid}|{p.Source}|{p.Stamp}"));

    public static bool Unchanged(string flavorDir, string input) =>
        Runs.TryGetValue(flavorDir, out var run) && run.Input.Length > 0 && run.Input == input
        && File.GetLastWriteTimeUtc(IndexPath(flavorDir)) == run.IndexWrittenAt;

    // Writes the pictures (in order of who matters most) into the addon folder, if the addon is
    // installed: every slot file (blank when unused, only rewritten when it changes) and the index.
    // True when it had to make slot files, which a running game only finds after a restart.
    // input: InputOf what the pictures came from, for the next run's Unchanged.
    // crests: the shown races' crests, by race (RaceCrests.Known).
    public static bool Write(string flavorDir, IReadOnlyList<(string Guid, byte[] Tga)> pictures, string input = "", IReadOnlyDictionary<string, byte[]>? crests = null)
    {
        if (!Directory.Exists(AddonInstaller.TargetDir(flavorDir))) return false;
        var run = Runs.GetOrAdd(flavorDir, _ => new LastRun());
        run.Input = ""; // until this run is through
        Directory.CreateDirectory(Dir(flavorDir));
        var indexPath = IndexPath(flavorDir);
        var oldIndex = File.Exists(indexPath) ? File.ReadAllText(indexPath) : "";
        var slots = AssignSlots([.. pictures.Select(p => p.Guid)], ReadIndex(oldIndex));
        var made = false;
        var bySlot = new Dictionary<int, byte[]>();
        foreach (var (guid, tga) in pictures)
            if (slots.TryGetValue(guid, out var s)) bySlot[s] = tga;
        for (var s = 1; s <= SlotCount; s++)
        {
            var bytes = bySlot.TryGetValue(s, out var tga) ? tga : Blank;
            var path = SlotPath(flavorDir, s);
            var exists = File.Exists(path);
            made |= !exists;
            var known = run.Slots[s] ?? (exists ? File.ReadAllBytes(path) : null); // read only on the first run
            if (!exists || known is null || !ReferenceEquals(known, bytes) && !known.AsSpan().SequenceEqual(bytes)) Files.WriteAtomic(path, bytes);
            run.Slots[s] = bytes;
        }
        crests ??= new Dictionary<string, byte[]>();
        made |= WriteCrests(flavorDir, crests);
        var index = IndexLua(slots, pictures.Where(p => IsWhole(p.Tga)).Select(p => p.Guid).ToHashSet(StringComparer.Ordinal), crests.Keys);
        if (oldIndex != index) Files.WriteAtomic(indexPath, index);
        run.IndexWrittenAt = File.GetLastWriteTimeUtc(indexPath);
        run.Input = input;
        return made;
    }
}
