using System.Windows;
using System.Collections.Concurrent;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WoWCharacterTracker.Services.LiveChannel;

namespace WoWCharacterTracker.Services;

// The pictures that stand for a character: the race portrait, with the class icon as the fallback.
// Both come from Wowhead's icon CDN. (Class colors are in Models/GameColors.)
static class CharacterArt
{
    const string IconBase = "https://wow.zamimg.com/images/wow/icons/large/";

    // Remembers which portrait URLs exist so a new race we don't know falls back to the class icon.
    static readonly ConcurrentDictionary<string, bool> UrlExists = new();

    public static string? ClassIconUrl(string classFile) =>
        classFile.Length > 0 ? $"{IconBase}classicon_{classFile.ToLowerInvariant()}.jpg" : null;

    // The race portrait matches the character best; the class icon is the fallback. Which picture a
    // character gets overall is CharacterPicture's call.
    public static async Task<string?> PictureUrlAsync(string raceFile, string sex, string classFile)
    {
        if (raceFile.Length > 0)
        {
            var portrait = $"{IconBase}race_{raceFile.ToLowerInvariant()}_{sex}.jpg";
            if (await ExistsAsync(portrait)) return portrait;
        }
        return ClassIconUrl(classFile);
    }

    // On Forever the addon shows your character's own portrait in its check-in shot after login, and
    // the app keeps it here (<data dir>\portraits\<guid>.png). Only used in the app: Discord needs a
    // web address for pictures.
    internal static string PortraitPath(string guid) => Path.Combine(ConfigStore.Dir, "portraits", string.Concat(guid.Split(Path.GetInvalidFileNameChars())) + ".png");

    public static string? LocalPortrait(string guid) => File.Exists(PortraitPath(guid)) ? PortraitPath(guid) : null;

    // One file per character, replaced by each new check-in (Files.WriteAtomic, so the app never reads
    // half a picture and no older copies pile up). The only writer of portrait files, so it tells
    // ImageCache, which then reads the new one instead of checking every file's date per binding.
    public static void SavePortrait(string guid, byte[] png)
    {
        var path = PortraitPath(guid);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            Files.WriteAtomic(path, png);
            ImageCache.Replace(path, png);
            return;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        ImageCache.Forget(path);
    }

    // True when a fallback round portrait came in for a see-through style ("clearhd", "uhd", "maxhd") and the
    // character's kept picture is already see-through: that one stays.
    public static bool KeepSeeThrough(string guid, string style, byte[] png)
    {
        if (!FlavorSettings.IsSeeThroughStyle(style) || IsSeeThrough(png) != false) return false;
        try { return LocalPortrait(guid) is { } path && IsSeeThrough(File.ReadAllBytes(path)) == true; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    // IsSeeThrough for a kept portrait file, remembered by its write time (the app's views ask on every
    // refresh), with where the character is drawn in it (Trim) for one that is.
    static readonly ConcurrentDictionary<string, (DateTime Stamp, bool SeeThrough, Rect Trim)> SeeThroughFiles = new();
    public static bool IsSeeThroughFile(string path) => SeeThroughFile(path).SeeThrough;

    public static (bool SeeThrough, Rect Trim) SeeThroughFile(string path)
    {
        try
        {
            var stamp = File.GetLastWriteTimeUtc(path);
            if (SeeThroughFiles.TryGetValue(path, out var known) && known.Stamp == stamp) return (known.SeeThrough, known.Trim);
            var png = File.ReadAllBytes(path);
            var seeThrough = IsSeeThrough(png) == true;
            var trim = seeThrough ? Framed : Whole;
            SeeThroughFiles[path] = (stamp, seeThrough, trim);
            return (seeThrough, trim);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return (false, Whole); }
    }

    static readonly Rect Whole = new(0, 0, 1, 1);

    // The square the player framed in game, inside the clear room GridDecoder leaves around it: a
    // see-through picture is shown as that square, as the addon's preview shows it, not cut down
    // to the character (a whole body came out as a thin strip at the spot's side).
    internal static readonly Rect Framed = new(
        GridDecoder.FrameRoom / 2 / (1 + GridDecoder.FrameRoom), GridDecoder.FrameRoom / 2 / (1 + GridDecoder.FrameRoom),
        1 / (1 + GridDecoder.FrameRoom), 1 / (1 + GridDecoder.FrameRoom));

    // A PNG's pixels as top-down BGRA.
    static (byte[] Px, int W, int H) Pixels(byte[] png)
    {
        using var ms = new MemoryStream(png);
        BitmapSource src = BitmapDecoder.Create(ms, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
        if (src.Format != PixelFormats.Bgra32) src = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
        int w = src.PixelWidth, h = src.PixelHeight;
        var px = new byte[w * h * 4];
        src.CopyPixels(px, w * 4, 0);
        return (px, w, h);
    }

    // A see-through picture (the character alone) has see-through spots inside its circle; the game's
    // round portrait is solid there (its corners only are cut off). And the app frames a see-through
    // character with clear room above its head (GridDecoder.Frame), so its top band is nearly all clear:
    // a round crop of the game world with a few stray clear specks in it isn't see-through, and so
    // never blocks a new picture (KeepSeeThrough). Null when it can't be read.
    internal static bool? IsSeeThrough(byte[] png)
    {
        try
        {
            var (px, w, h) = Pixels(png);
            return IsSeeThrough(px, w, h);
        }
        catch (Exception ex) when (ex is NotSupportedException or ArgumentException or InvalidOperationException or FileFormatException or IOException) { return null; }
    }

    internal static bool IsSeeThrough(byte[] px, int w, int h)
    {
        double cx = w / 2.0, cy = h / 2.0, r = Math.Min(w, h) / 2.0 * 0.85;
        var clear = 0;
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
                if (Math.Pow(x + 0.5 - cx, 2) + Math.Pow(y + 0.5 - cy, 2) <= r * r && px[(y * w + x) * 4 + 3] < 128) clear++;
        // 2% of the picture or less (a close-up has about 30%; a light box cut filled to its edges by the
        // character still has about 4% from the clear room around it, GridDecoder.Cut). The specks of a
        // round crop of the game world get past this, the top band below stops them.
        if (clear <= w * h / 50) return false;
        // And a character drawn in it: a picture with only a sliver of one (a model that didn't
        // draw) isn't kept over a new one.
        var solid = 0;
        for (var i = 3; i < px.Length; i += 4) if (px[i] >= 128) solid++;
        if (solid < w * h * 0.02) return false;
        // The top band (6% of the rows, the middle half across): at least 90% clear.
        int band = Math.Max(1, (int)(h * 0.06)), x0 = w / 4, x1 = w - w / 4, bandClear = 0;
        for (var y = 0; y < band; y++)
            for (var x = x0; x < x1; x++)
                if (px[(y * w + x) * 4 + 3] < 128) bandClear++;
        return bandClear * 10 >= band * (x1 - x0) * 9;
    }

    // A Discord post's thumbnail is a small box (80 px at most), so a see-through picture is sent cut
    // to the character: a square around what's drawn, with a little room (ThumbnailRoom), instead of
    // the whole file with the clear room GridDecoder leaves around it. Thin bits sticking out at the
    // sides or bottom (a weapon's tip, a cloak's edge: ThumbnailTrim of what's drawn on each of those
    // sides) are cut off so the character itself is bigger; the top (the head) never is. Other
    // pictures go as they are, and so does any picture that can't be read.
    internal const double ThumbnailRoom = 0.02, ThumbnailTrim = 0.03;
    public static byte[] ForThumbnail(byte[] png)
    {
        try
        {
            var (px, w, h) = Pixels(png);
            if (!IsSeeThrough(px, w, h) || ThumbnailSquare(px, w, h) is not var (x, y, side) || side >= Math.Min(w, h)) return png;
            var cut = new byte[side * side * 4];
            for (var row = 0; row < side; row++)
            {
                var sy = y + row;
                if (sy < 0 || sy >= h) continue;
                for (var col = 0; col < side; col++)
                {
                    var sx = x + col;
                    if (sx >= 0 && sx < w) Array.Copy(px, (sy * w + sx) * 4, cut, (row * side + col) * 4, 4);
                }
            }
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(BitmapSource.Create(side, side, 96, 96, PixelFormats.Bgra32, null, cut, side * 4)));
            using var ms = new MemoryStream();
            enc.Save(ms);
            return ms.ToArray();
        }
        catch (Exception ex) when (ex is NotSupportedException or ArgumentException or InvalidOperationException or FileFormatException or IOException) { return png; }
    }

    // The square ForThumbnail cuts: as wide as the character's wider side (less ThumbnailTrim) plus
    // ThumbnailRoom, centered on it. It may reach past the picture's edge (clear there). Null when
    // nothing is drawn.
    internal static (int X, int Y, int Side)? ThumbnailSquare(byte[] px, int w, int h)
    {
        var rows = new int[h];
        var cols = new int[w];
        var drawn = 0;
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
                if (px[(y * w + x) * 4 + 3] > 40) { rows[y]++; cols[x]++; drawn++; }
        if (drawn == 0) return null;
        // The first line from one end that keeps the cut at most ThumbnailTrim of what's drawn.
        var most = drawn * ThumbnailTrim;
        int Edge(int[] counts, bool fromEnd, double limit)
        {
            var cut = 0;
            for (var i = 0; i < counts.Length; i++)
            {
                var k = fromEnd ? counts.Length - 1 - i : i;
                if (counts[k] > 0 && cut + counts[k] > limit) return k;
                cut += counts[k];
            }
            return fromEnd ? 0 : counts.Length - 1;
        }
        int left = Edge(cols, false, most), right = Edge(cols, true, most);
        int top = Edge(rows, false, 0), bottom = Edge(rows, true, most);
        int bw = right - left + 1, bh = bottom - top + 1;
        var side = (int)Math.Round(Math.Max(bw, bh) * (1 + ThumbnailRoom * 2));
        return (left + bw / 2 - side / 2, top + bh / 2 - side / 2, side);
    }

    // Portraits from before the app rounded them off (0.47.1 and older) are square, with the game world
    // in the corners, which shows wherever a picture isn't cut round (a Discord post's thumbnail).
    // Rounds those off once, in place; a rounded one has see-through corners and is left alone.
    public static void RoundOffOldPortraits()
    {
        var dir = Path.GetDirectoryName(PortraitPath("x"))!;
        if (!Directory.Exists(dir)) return;
        foreach (var path in Directory.EnumerateFiles(dir, "*.png"))
        {
            try
            {
                BitmapSource src;
                using (var fs = File.OpenRead(path))
                    src = BitmapDecoder.Create(fs, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
                if (src.PixelWidth != src.PixelHeight || src.PixelWidth < 16) continue;
                if (src.Format != PixelFormats.Bgra32) src = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
                var size = src.PixelWidth;
                var px = new byte[size * size * 4];
                src.CopyPixels(px, size * 4, 0);
                if (px[3] < 255) continue; // already round
                AddonPortraits.RoundOff(px, size, inset: Math.Max(1, size / 40.0));
                var png = new PngBitmapEncoder();
                png.Frames.Add(BitmapFrame.Create(BitmapSource.Create(size, size, 96, 96, PixelFormats.Bgra32, null, px, size * 4)));
                using var ms = new MemoryStream();
                png.Save(ms);
                Files.WriteAtomic(path, ms.ToArray());
                ImageCache.Forget(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException or InvalidOperationException or FileFormatException) { }
        }
    }

    // A character the app forgets (Data page cleanup, stress test characters): its picture goes too.
    public static void DeletePortrait(string guid)
    {
        var path = PortraitPath(guid);
        Files.TryDelete(path);
        ImageCache.Forget(path);
    }

    // Sync now: whether each one is there is asked again too.
    public static void ForgetArmory()
    {
        foreach (var url in UrlExists.Keys.Where(u => u.Contains("render.worldofwarcraft.com", StringComparison.OrdinalIgnoreCase)).ToList())
            UrlExists.TryRemove(url, out _);
    }

    internal static async Task<bool> ExistsAsync(string url)
    {
        if (UrlExists.TryGetValue(url, out var known)) return known;
        if (ImageCache.HasFresh(url)) return UrlExists[url] = true; // an armory picture kept on disk (two days)
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Head, url);
            using var res = await Web.SendAsync(req, TimeSpan.FromSeconds(15));
            return UrlExists[url] = res.IsSuccessStatusCode;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return false; // don't cache, it may just be a hiccup
        }
    }
}
