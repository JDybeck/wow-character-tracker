using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using WoWCharacterTracker.Services;

namespace WoWCharacterTracker.Ui;

// Every picture the app shows or draws: Wowhead icons, Raider.IO renders, class icons, tab logos and
// portrait files, each decoded once and shared. Binding a URL straight to Image.Source makes WPF
// download and decode it again for every Image, which is hundreds of icons each time a page is built
// (a tab switch, opening a character's gear).
// Icons from Wowhead's CDN and the tab logos never change at their address, so they're also kept on
// disk (<data dir>\images) and the next start doesn't download them again. Raider.IO renders do
// change (same address, new gear), so those stay in memory only.
static class ImageCache
{
    static readonly Dictionary<string, ImageSource> Shown = []; // Get's web pictures, UI thread only
    static readonly ConcurrentDictionary<string, Task<BitmapSource?>> Loads = new(); // LoadAsync's
    // Get's portrait files by path, read and decoded off the UI thread. Rows are rebuilt on every live
    // event, so a known one costs no disk access at all: no stat for its write time per binding.
    // CharacterArt drops one when it rewrites or deletes the file (Forget), which is the only way a
    // portrait changes.
    static readonly ConcurrentDictionary<string, Task<BitmapSource?>> Portraits = new(StringComparer.OrdinalIgnoreCase);
    static readonly string[] KeptHosts = ["wow.zamimg.com", "warcraft.wiki.gg"];
    // When an armory picture was loaded into memory (Get drops it again after RefreshAfter).
    static readonly ConcurrentDictionary<string, DateTime> LoadedAt = new();

    static void Drop(string url)
    {
        Shown.Remove(url);
        Loads.TryRemove(url, out _);
        LoadedAt.TryRemove(url, out _);
    }

    // Sync now: every kept armory picture is dropped, from disk and memory,
    // so the next look downloads it again. UI thread (Shown).
    public static void RefreshArmory()
    {
        foreach (var url in Shown.Keys.Concat(Loads.Keys).Where(IsRefreshed).Distinct().ToList()) Drop(url);
        try { if (Directory.Exists(ArmoryDir)) Directory.Delete(ArmoryDir, recursive: true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } // a file in use stays
    }

    // Armory pictures change at their address when Blizzard renders the character again (a friend's,
    // or yours without an in-game one): kept on disk too, so an app start doesn't download them all,
    // and fetched again once they're RefreshAfter old (the author's pick: every two days).
    static readonly string[] RefreshedHosts = ["render.worldofwarcraft.com"];
    static readonly TimeSpan RefreshAfter = TimeSpan.FromDays(2);
    static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);
    // Portraits are shown 240 px wide at most (your own see-through picture on the Home card), and that
    // is only the framed part of the file (CharacterArt.Framed, about three quarters across): decoded
    // at most this wide, enough for that at 150% display scaling, so a big one doesn't sit in memory at
    // full size. The full picture opens in Windows' viewer.
    const int PortraitPixels = 480;

    static bool IsWeb(string source) => source.StartsWith("http", StringComparison.OrdinalIgnoreCase);

    // For bindings (WebImage): the picture now, or one that fills in when it's read or downloaded.
    // Never touches the disk: this runs on the UI thread for every picture in every rebuilt row.
    public static ImageSource? Get(string? source)
    {
        if (string.IsNullOrEmpty(source)) return null;
        // A file is read and decoded by us, never through UriSource: WPF keeps its own cache of
        // pictures by address, so a rewritten portrait would keep showing the old face until restart.
        if (!IsWeb(source)) return Show(Portrait(source));
        // An armory picture in memory goes stale like its file: the app can run for days in the tray.
        if (LoadedAt.TryGetValue(source, out var at) && DateTime.UtcNow - at >= RefreshAfter) Drop(source);
        if (Shown.TryGetValue(source, out var cached)) return cached;
        if (Loads.TryGetValue(source, out var loaded) && loaded.IsCompletedSuccessfully && loaded.Result is { } done)
            return Shown[source] = done;
        // Icons and tab logos are kept on disk: read from there or downloaded (and kept as downloaded),
        // and decoded, off the UI thread. ItemInfo usually has them loaded before it hands out its icon.
        if (IsKept(source)) return Show(LoadWeb(source));
        try
        {
            // The others (Raider.IO renders, armory pictures) change at the same address, so they're
            // only in memory; WPF downloads them off the UI thread and the picture fills in.
            var img = new BitmapImage();
            img.BeginInit();
            img.UriSource = new Uri(source, UriKind.Absolute);
            img.CacheOption = BitmapCacheOption.OnLoad;
            img.DownloadFailed += (_, _) => Shown.Remove(source); // try again next time it's shown
            img.EndInit();
            if (!img.IsDownloading && img.CanFreeze) img.Freeze();
            Shown[source] = img;
            return img;
        }
        catch (Exception ex) when (ex is UriFormatException or IOException or UnauthorizedAccessException || IsBadPicture(ex))
        {
            return null;
        }
    }

    // The portrait file's picture: known, being read, or read now on the pool. One that wasn't there
    // or couldn't be read isn't kept, so the next binding tries again.
    static Task<BitmapSource?> Portrait(string file)
    {
        var read = Portraits.GetOrAdd(file, f => Task.Run(() => ReadPortrait(f)));
        if (read.IsCompleted && (!read.IsCompletedSuccessfully || read.Result is null)) Portraits.TryRemove(new(file, read));
        return read;
    }

    // For tests: the portrait as Get will show it, once read.
    internal static Task<BitmapSource?> PortraitAsync(string file) => Portrait(file);

    // A portrait file changed or went: the next binding reads it again. Any thread.
    public static void Forget(string file) => Portraits.TryRemove(file, out _);

    // A portrait file just written with these bytes: decoded now, so the rows rebuilt right after
    // show the new picture at once. Forgotten, a binding got a blank stand-in that the Home card's
    // picture (an ImageBrush) didn't fill in, and it stayed blank until the next rebuild, ~10 s on.
    public static void Replace(string file, byte[] bytes)
    {
        try { Portraits[file] = Task.FromResult<BitmapSource?>(Decode(bytes, PortraitPixels)); }
        catch (Exception ex) when (IsBadPicture(ex)) { Forget(file); }
    }

    static BitmapSource? ReadPortrait(string file)
    {
        try { return File.Exists(file) ? Decode(File.ReadAllBytes(file), PortraitPixels) : null; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException || IsBadPicture(ex)) { return null; }
    }

    // The picture if it's ready, else a stand-in that becomes it.
    static ImageSource? Show(Task<BitmapSource?> load) => load.IsCompletedSuccessfully ? load.Result : Slot(load);

    // A blank 1x1 picture whose drawing is swapped for the real one on the UI thread when it's ready:
    // a change inside an Image's Source makes the Image measure and draw again, like a WPF download
    // finishing. The next rebuild of the row gets the picture itself.
    static ImageSource Slot(Task<BitmapSource?> load)
    {
        var slot = new DrawingImage(Blank);
        var ui = Dispatcher.CurrentDispatcher;
        _ = load.ContinueWith(t =>
        {
            if (t.Result is not { } img) return;
            var drawing = new ImageDrawing(img, new Rect(0, 0, img.Width, img.Height));
            drawing.Freeze();
            ui.InvokeAsync(() => slot.Drawing = drawing);
        }, CancellationToken.None, TaskContinuationOptions.OnlyOnRanToCompletion, TaskScheduler.Default);
        return slot;
    }

    static readonly Drawing Blank = MakeBlank();
    static Drawing MakeBlank()
    {
        var drawing = new ImageDrawing(BitmapSource.Create(1, 1, 96, 96, PixelFormats.Bgra32, null, new byte[4], 4), new Rect(0, 0, 1, 1));
        drawing.Freeze();
        return drawing;
    }

    // Data that isn't a picture WPF can read (an error page, a cut-off file): NotSupportedException for
    // an unknown format, FileFormatException (a FormatException) for a broken one.
    static bool IsBadPicture(Exception ex) => ex is NotSupportedException or FormatException or ArgumentException;

    // For drawing (the character card, the item picture) and the tab logos: decoded and frozen, so
    // any thread can use it. Null when it can't be had (offline, gone); a later call tries again.
    public static async Task<BitmapSource?> LoadAsync(string source)
    {
        if (!IsWeb(source)) return await Task.Run(() => Fetch(source)).ConfigureAwait(false); // portraits change, so files aren't kept
        return await LoadWeb(source).ConfigureAwait(false);
    }

    // A web picture, loaded once and shared; a failed one is dropped so the next ask tries again.
    // Started on the pool: Fetch's first steps (checking and reading the kept file) are disk work.
    static async Task<BitmapSource?> LoadWeb(string url)
    {
        var img = await Loads.GetOrAdd(url, u => Task.Run(() => Fetch(u))).ConfigureAwait(false);
        if (img is null) Loads.TryRemove(url, out _);
        return img;
    }

    // Reading, downloading and decoding all happen off the UI thread (ConfigureAwait). Only a picture
    // that decodes is kept on disk, and a kept one that doesn't (damaged) is dropped and fetched again.
    static async Task<BitmapSource?> Fetch(string source)
    {
        try
        {
            if (!IsWeb(source)) return File.Exists(source) ? Decode(await File.ReadAllBytesAsync(source).ConfigureAwait(false)) : null;
            var kept = KeptFile(source);
            if (kept is not null && File.Exists(kept) && IsFresh(source, kept))
            {
                try
                {
                    var fromDisk = Decode(await File.ReadAllBytesAsync(kept).ConfigureAwait(false));
                    // It goes stale in memory when its file would have: from the file's own time.
                    if (IsRefreshed(source)) LoadedAt[source] = File.GetLastWriteTimeUtc(kept);
                    return fromDisk;
                }
                catch (Exception ex) when (IsBadPicture(ex)) { Files.TryDelete(kept); }
            }
            byte[] bytes;
            try { bytes = await Web.GetBytesAsync(source, Timeout).ConfigureAwait(false); }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && kept is not null && File.Exists(kept))
            {
                // Offline or the armory is slow: the old copy until the next try (Get's next look
                // after RefreshAfter, counted from now, not from the old file).
                var old = Decode(await File.ReadAllBytesAsync(kept).ConfigureAwait(false));
                if (IsRefreshed(source)) LoadedAt[source] = DateTime.UtcNow;
                return old;
            }
            // The armory's whole-body render (BlizzardArmory.HeadUrl): only the head and shoulders are
            // kept, as a square (much sharper than the armory's own 84 px avatar).
            if (BlizzardArmory.IsHeadShot(source)) bytes = CharacterArt.HeadShot(bytes, BlizzardArmory.HeadShareOf(source), BlizzardArmory.HeadDropOf(source)) ?? throw new FormatException("no character in the render");
            var img = Decode(bytes);
            if (kept is not null) Save(kept, bytes);
            if (IsRefreshed(source)) LoadedAt[source] = DateTime.UtcNow;
            return img;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException
                                       or UnauthorizedAccessException or UriFormatException || IsBadPicture(ex))
        {
            return null;
        }
    }

    // Where pictures are kept on disk (the Data page's Clear caches empties it; shown ones stay in memory).
    public static string KeptDir => Path.Combine(ConfigStore.Dir, "images");
    static string ArmoryDir => Path.Combine(KeptDir, "armory");

    static bool IsKept(string url) => Uri.TryCreate(url, UriKind.Absolute, out var uri)
        && (KeptHosts.Contains(uri.Host, StringComparer.OrdinalIgnoreCase) || RefreshedHosts.Contains(uri.Host, StringComparer.OrdinalIgnoreCase));

    static bool IsRefreshed(string url) => Uri.TryCreate(url, UriKind.Absolute, out var uri) && RefreshedHosts.Contains(uri.Host, StringComparer.OrdinalIgnoreCase);

    // A kept picture is fresh forever, an armory one for RefreshAfter.
    static bool IsFresh(string url, string file) => !IsRefreshed(url) || DateTime.UtcNow - File.GetLastWriteTimeUtc(file) < RefreshAfter;

    // Whether a picture is kept on disk and fresh, so there's no need to ask the web whether it's there.
    public static bool HasFresh(string url) => KeptFile(url) is { } file && File.Exists(file) && IsFresh(url, file);

    // Where a picture that never changes at its address is kept, or null for the others.
    static string? KeptFile(string url)
    {
        if (!IsKept(url)) return null;
        var name = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(url)))[..24].ToLowerInvariant();
        return Path.Combine(IsRefreshed(url) ? ArmoryDir : KeptDir, name);
    }

    // Never makes the data folder itself: after Uninstall removed it, a download that finishes in the
    // moment before the app quits mustn't bring it back.
    static void Save(string file, byte[] bytes)
    {
        if (!Directory.Exists(ConfigStore.Dir)) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            Files.WriteAtomic(file, bytes);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } // only a cache
    }

    // Decoded whole (OnLoad, so nothing stays open) and frozen, so any thread can use it. maxWidth: no
    // wider than that (keeping the shape), for pictures that are only ever shown small.
    static BitmapSource Decode(byte[] bytes, int maxWidth = 0)
    {
        var img = new BitmapImage();
        img.BeginInit();
        img.CacheOption = BitmapCacheOption.OnLoad;
        img.StreamSource = new MemoryStream(bytes);
        if (maxWidth > 0 && PixelWidth(bytes) > maxWidth) img.DecodePixelWidth = maxWidth; // never scaled up
        img.EndInit();
        img.Freeze();
        return img;
    }

    // Only the header is read (DelayCreation).
    static int PixelWidth(byte[] bytes) =>
        BitmapDecoder.Create(new MemoryStream(bytes), BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0].PixelWidth;
}

// Image.Source="{Binding SomeUrl, Converter={StaticResource WebImage}}"
sealed class WebImage : IValueConverter
{
    public object? Convert(object value, Type targetType, object parameter, CultureInfo culture) => ImageCache.Get(value as string);
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}
