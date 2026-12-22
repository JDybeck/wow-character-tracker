using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WoWCharacterTracker.Services.LiveChannel;

// A screenshot read in parts: the grid is a small corner of it, and most shots carry nothing else. The
// whole screen unpacked is 14 MB at 2560x1360 and 30 MB at 5120x1440, twice over with WPF's own copy.
// Used on the thread that opened it.
sealed class ScreenPicture
{
    readonly BitmapSource? frame; // JPEG or PNG, unpacked by Windows as far down as asked for
    readonly Tga? tga;

    public int PixelWidth => tga?.Width ?? frame!.PixelWidth;
    public int PixelHeight => tga?.Height ?? frame!.PixelHeight;

    ScreenPicture(BitmapSource? frame, Tga? tga) => (this.frame, this.tga) = (frame, tga);

    // Null when it isn't a picture, or not all of it is written yet: only the grid's corner is unpacked,
    // so a missing rest wouldn't show there.
    public static ScreenPicture? Open(byte[] image)
    {
        if (Tga.Open(image) is { } tga) return new ScreenPicture(null, tga);
        if (image.AsSpan().StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8]) && !image.AsSpan().EndsWith((ReadOnlySpan<byte>)[0xFF, 0xD9])) return null;
        if (image.AsSpan().StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47]) && !image.AsSpan().EndsWith((ReadOnlySpan<byte>)[0x49, 0x45, 0x4E, 0x44, 0xAE, 0x42, 0x60, 0x82])) return null; // IEND
        try
        {
            // The stream stays with the frame: with no cache, each Area reads from it.
            return new ScreenPicture(BitmapDecoder.Create(new MemoryStream(image, writable: false),
                BitmapCreateOptions.PreservePixelFormat | BitmapCreateOptions.IgnoreImageCache, BitmapCacheOption.None).Frames[0], null);
        }
        catch (Exception) { return null; }
    }

    // A part of it as top-down BGRA rows.
    public byte[] Area(Int32Rect r)
    {
        if (tga is not null) return tga.Area(r.X, r.Y, r.Width, r.Height);
        var px = new byte[r.Width * r.Height * 4];
        new FormatConvertedBitmap(new CroppedBitmap(frame!, r), PixelFormats.Bgra32, null, 0).CopyPixels(px, r.Width * 4, 0);
        return px;
    }
}
