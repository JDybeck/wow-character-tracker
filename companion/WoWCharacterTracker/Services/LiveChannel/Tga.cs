using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WoWCharacterTracker.Services.LiveChannel;

// The game's TGA screenshots (the addon takes pictures as TGA: no compression to do, so the game
// writes them much quicker than a PNG). True-colour only, plain or run-length packed, 24 or 32 bits.
// Only the parts asked for are unpacked (Area).
sealed class Tga
{
    readonly byte[] f;
    readonly int start, bpp;
    readonly bool packed, bottomUp, opaque;
    // Packed: for each row in the file, the packet its first pixel is in (where, and that packet's first pixel).
    readonly (int At, int Pixel)[] rows = [];

    public int Width { get; }
    public int Height { get; }

    // The picture, or null when it isn't a TGA this reads or it was cut short.
    public static Tga? Open(byte[] f)
    {
        if (f.Length < 18) return null;
        int mapType = f[1], type = f[2], w = f[12] | f[13] << 8, h = f[14] | f[15] << 8, bits = f[16];
        if (mapType != 0 || type is not (2 or 10) || bits is not (24 or 32) || w == 0 || h == 0) return null;
        var tga = new Tga(f, w, h);
        return tga.packed ? tga.FindRows() ? tga : null : tga.start + (long)w * h * tga.bpp <= f.Length ? tga : null;
    }

    Tga(byte[] f, int width, int height)
    {
        this.f = f;
        (Width, Height) = (width, height);
        start = 18 + f[0];
        packed = f[2] == 10;
        bpp = f[16] / 8;
        bottomUp = (f[17] & 0x20) == 0;
        // The game's screenshots don't say their alpha means anything: opaque.
        opaque = bpp == 3 || (f[17] & 0x0F) == 0;
        if (packed) rows = new (int, int)[height];
    }

    bool FindRows()
    {
        int at = start, row = 0;
        long pixel = 0, all = (long)Width * Height;
        while (pixel < all)
        {
            if (at >= f.Length) return false;
            int head = f[at], count = (head & 0x7F) + 1;
            if (pixel + count > all) return false;
            for (; row < Height && (long)row * Width < pixel + count; row++) rows[row] = (at, (int)pixel);
            at += 1 + ((head & 0x80) != 0 ? bpp : count * bpp);
            if (at > f.Length) return false;
            pixel += count;
        }
        return true;
    }

    // A part of the picture as top-down BGRA rows.
    public byte[] Area(int x, int y, int width, int height)
    {
        var px = new byte[width * height * 4];
        for (var j = 0; j < height; j++)
        {
            var row = bottomUp ? Height - 1 - (y + j) : y + j;
            if (packed) Unpack(row, x, width, px, j * width * 4);
            else for (var i = 0; i < width; i++) Put(start + (int)(((long)row * Width + x + i) * bpp), px, (j * width + i) * 4);
        }
        return px;
    }

    // The whole picture as a JPEG, for what can't show a TGA (Discord, Windows).
    public byte[] ToJpeg()
    {
        var jpeg = new JpegBitmapEncoder { QualityLevel = 90 };
        jpeg.Frames.Add(BitmapFrame.Create(BitmapSource.Create(Width, Height, 96, 96, PixelFormats.Bgr32, null, Area(0, 0, Width, Height), Width * 4)));
        using var ms = new MemoryStream();
        jpeg.Save(ms);
        return ms.ToArray();
    }

    void Unpack(int row, int x, int width, byte[] px, int to)
    {
        var (at, pixel) = rows[row];
        int from = row * Width + x, end = from + width;
        while (pixel < end)
        {
            int head = f[at++], count = (head & 0x7F) + 1;
            var run = (head & 0x80) != 0;
            for (var p = Math.Max(pixel, from); p < Math.Min(pixel + count, end); p++) Put(run ? at : at + (p - pixel) * bpp, px, to + (p - from) * 4);
            at += run ? bpp : count * bpp;
            pixel += count;
        }
    }

    void Put(int from, byte[] px, int to)
    {
        px[to] = f[from]; px[to + 1] = f[from + 1]; px[to + 2] = f[from + 2];
        px[to + 3] = opaque ? (byte)255 : f[from + 3];
    }
}
