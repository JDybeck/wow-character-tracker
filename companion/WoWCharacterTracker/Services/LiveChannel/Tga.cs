using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WoWCharacterTracker.Services.LiveChannel;

// The game's TGA screenshots (the addon takes pictures as TGA: no compression to do, so the game
// writes them much quicker than a PNG). True-colour only, plain or run-length packed, 24 or 32 bits.
internal static class Tga
{
    // The picture as top-down BGRA rows, or null when it isn't a TGA this reads.
    internal static (int Width, int Height, byte[] Bgra)? Pixels(byte[] f)
    {
        if (f.Length < 18) return null;
        int idLength = f[0], mapType = f[1], type = f[2];
        int w = f[12] | f[13] << 8, h = f[14] | f[15] << 8, bits = f[16], desc = f[17];
        if (mapType != 0 || type is not (2 or 10) || bits is not (24 or 32) || w == 0 || h == 0) return null;
        var bpp = bits / 8;
        var px = new byte[w * h * 4];
        var at = 18 + idLength;
        var n = w * h;
        var i = 0;
        bool Put(int from)
        {
            if (from + bpp > f.Length) return false;
            var o = i++ * 4;
            px[o] = f[from]; px[o + 1] = f[from + 1]; px[o + 2] = f[from + 2];
            px[o + 3] = bpp == 4 ? f[from + 3] : (byte)255;
            return true;
        }
        if (type == 2)
        {
            if (at + (long)n * bpp > f.Length) return null;
            while (i < n) { Put(at); at += bpp; }
        }
        else
        {
            while (i < n)
            {
                if (at >= f.Length) return null;
                int head = f[at++], count = (head & 0x7F) + 1;
                if (i + count > n) return null;
                if ((head & 0x80) != 0)
                {
                    for (var k = 0; k < count; k++) if (!Put(at)) return null;
                    at += bpp;
                }
                else
                {
                    for (var k = 0; k < count; k++) { if (!Put(at)) return null; at += bpp; }
                }
            }
        }
        // The game's screenshots don't say their alpha means anything: opaque.
        if (bpp == 4 && (desc & 0x0F) == 0) for (var k = 3; k < px.Length; k += 4) px[k] = 255;
        if ((desc & 0x20) == 0) // rows bottom up: turned the right way
        {
            var row = w * 4;
            var tmp = new byte[row];
            for (var y = 0; y < h / 2; y++)
            {
                Buffer.BlockCopy(px, y * row, tmp, 0, row);
                Buffer.BlockCopy(px, (h - 1 - y) * row, px, y * row, row);
                Buffer.BlockCopy(tmp, 0, px, (h - 1 - y) * row, row);
            }
        }
        return (w, h, px);
    }

    internal static BitmapSource? Decode(byte[] f)
    {
        if (Pixels(f) is not { } p) return null;
        var bmp = BitmapSource.Create(p.Width, p.Height, 96, 96, PixelFormats.Bgra32, null, p.Bgra, p.Width * 4);
        bmp.Freeze();
        return bmp;
    }
}
