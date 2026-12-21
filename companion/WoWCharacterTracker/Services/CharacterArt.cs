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
    // Remembers which portrait URLs exist so a new race we don't know falls back to the class icon.
    static readonly ConcurrentDictionary<string, bool> UrlExists = new();

    // The class's own icon (the one character creation shows), Wowhead's "large" size by default.
    public static string? ClassIconUrl(string classFile, string size = "large") =>
        classFile.Length > 0 ? Wowhead.IconUrl($"classicon_{classFile.ToLowerInvariant()}", size) : null;

    // The race portrait matches the character best; the class icon is the fallback. Which picture a
    // character gets overall is CharacterPicture's call.
    public static async Task<string?> PictureUrlAsync(string raceFile, string sex, string classFile)
    {
        if (raceFile.Length > 0)
        {
            var portrait = Wowhead.IconUrl($"race_{raceFile.ToLowerInvariant()}_{sex}", "large");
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

    // The head and shoulders of a whole-body render with a see-through background (the armory's
    // "main-raw"), as a square PNG of at most HeadPixels: share of the body's height
    // (BlizzardArmory.HeadShare, by race), widened to HeadWidths times the skull's width for a big
    // head or helmet but never past MostWider times the race's share, centered across on the skull
    // (found from the crown of the head), its top a little above it. Null when no character is drawn.
    internal const int HeadPixels = 256;
    const double CrownBand = 0.03, SkullBand = 0.08, HeadAbove = 0.06, HeadWidths = 1.8, MostWider = 1.25;
    internal static byte[]? HeadShot(byte[] png, double share, double drop = 0)
    {
        var (px, w, h) = Pixels(png);
        var rows = new int[h];
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
                if (px[(y * w + x) * 4 + 3] > 128) rows[y]++;
        var least = Math.Max(2, w / 400);
        int top = Array.FindIndex(rows, r => r >= least), bottom = Array.FindLastIndex(rows, r => r >= least);
        if (top < 0 || bottom - top < 16) return null;
        var body = bottom - top + 1;
        // The crown: the middle of what's drawn in the top CrownBand of the body, the top of the head or
        // helm. The skull is found around it, and the square centered on the skull, so neither a shoulder
        // pad or wing beside the head (a dwarf's pauldrons reach up to its ears) nor one long ear (night
        // elves) pulls the face off to one side.
        double sumX = 0; var n = 0;
        for (var y = top; y <= top + (int)(body * CrownBand) && y < h; y++)
            for (var x = 0; x < w; x++)
                if (px[(y * w + x) * 4 + 3] > 128) { sumX += x; n++; }
        if (n == 0) return null;
        var crown = (int)Math.Round(sumX / n);
        // The skull's width: in the top SkullBand, the run of columns around the crown that are at least
        // half as full as the crown's column. Gear beside the head only reaches into that band a little,
        // so it doesn't widen the square.
        var cols = new int[w];
        for (var y = top; y <= top + (int)(body * SkullBand) && y < h; y++)
            for (var x = 0; x < w; x++)
                if (px[(y * w + x) * 4 + 3] > 128) cols[x]++;
        var peak = crown;
        for (var x = Math.Max(0, crown - 3); x <= Math.Min(w - 1, crown + 3); x++) if (cols[x] > cols[peak]) peak = x;
        if (cols[peak] == 0) return null;
        int left = peak, right = peak;
        while (left > 0 && cols[left - 1] * 2 >= cols[peak]) left--;
        while (right < w - 1 && cols[right + 1] * 2 >= cols[peak]) right++;
        var byRace = body * share;
        var side = Math.Clamp((int)Math.Round(Math.Clamp((right - left + 1) * HeadWidths, byRace, byRace * MostWider)), 16, Math.Min(w, h));
        var x0 = Math.Clamp((left + right + 1) / 2 - side / 2, 0, w - side);
        var y0 = Math.Clamp(top + (int)Math.Round(body * drop) - (int)Math.Round(side * HeadAbove), 0, h - side);
        var cut = new byte[side * side * 4];
        for (var y = 0; y < side; y++) Array.Copy(px, ((y0 + y) * w + x0) * 4, cut, y * side * 4, side * 4);
        BitmapSource square = BitmapSource.Create(side, side, 96, 96, PixelFormats.Bgra32, null, cut, side * 4);
        if (side > HeadPixels) square = new TransformedBitmap(square, new ScaleTransform((double)HeadPixels / side, (double)HeadPixels / side));
        return ImageRender.Png(square);
    }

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
            return ImageRender.Png(BitmapSource.Create(side, side, 96, 96, PixelFormats.Bgra32, null, cut, side * 4));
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
