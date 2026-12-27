using WoWCharacterTracker.Services.LiveChannel;
using Xunit;

namespace WoWCharacterTracker.Tests;

public class TgaTests
{
    static byte[] Header(int type, int w, int h, int bits, int desc) =>
        [0, 0, (byte)type, 0, 0, 0, 0, 0, 0, 0, 0, 0, (byte)w, (byte)(w >> 8), (byte)h, (byte)(h >> 8), (byte)bits, (byte)desc];

    // The game's screenshot: 24 bits, rows bottom up. Read top down, as BGRA.
    [Fact]
    public void A_plain_bottom_up_picture_is_read_top_down()
    {
        byte[] body = [1, 2, 3, 4, 5, 6, /* bottom row */ 7, 8, 9, 10, 11, 12 /* top row */];
        var p = Tga.Open([.. Header(2, 2, 2, 24, 0), .. body]);
        Assert.NotNull(p);
        Assert.Equal((2, 2), (p.Width, p.Height));
        Assert.Equal(new byte[] { 7, 8, 9, 255, 10, 11, 12, 255, 1, 2, 3, 255, 4, 5, 6, 255 }, p.Area(0, 0, 2, 2));
    }

    [Fact]
    public void A_packed_picture_is_unpacked()
    {
        // one run of 3 pixels, then 1 raw pixel; 32 bits, top down, alpha bits unset (so opaque)
        byte[] body = [0x82, 1, 2, 3, 0, 0x00, 9, 9, 9, 0];
        var p = Tga.Open([.. Header(10, 2, 2, 32, 0x20), .. body]);
        Assert.NotNull(p);
        Assert.Equal(new byte[] { 1, 2, 3, 255, 1, 2, 3, 255, 1, 2, 3, 255, 9, 9, 9, 255 }, p.Area(0, 0, 2, 2));
    }

    [WindowsFact]
    public void A_picture_becomes_a_jpeg_of_the_same_size()
    {
        var jpeg = Tga.Open([.. Header(2, 16, 8, 24, 0), .. new byte[16 * 8 * 3]])!.ToJpeg();
        var frame = System.Windows.Media.Imaging.BitmapDecoder.Create(new MemoryStream(jpeg), default, default).Frames[0];
        Assert.Equal((16, 8), (frame.PixelWidth, frame.PixelHeight));
    }

    [Fact]
    public void Other_files_and_cut_off_ones_are_not_read()
    {
        Assert.Null(Tga.Open([0x89, (byte)'P', (byte)'N', (byte)'G', 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]));
        Assert.Null(Tga.Open([.. Header(2, 2, 2, 24, 0), 1, 2, 3]));
        Assert.Null(Tga.Open([.. Header(10, 2, 2, 24, 0), 0x83]));
    }

    // Any part of a picture is the same as that part of the whole, also where packed runs go on into the next row.
    [Theory]
    [InlineData(10, 24, 0)]
    [InlineData(10, 32, 0x20)]
    [InlineData(2, 24, 0x20)]
    [InlineData(2, 32, 0)]
    public void A_part_is_read_as_in_the_whole(int type, int bits, int desc)
    {
        const int w = 37, h = 23;
        var bpp = bits / 8;
        var rnd = new Random(5);
        var body = new List<byte>();
        for (var left = w * h; left > 0;)
        {
            var count = type == 2 ? 1 : Math.Min(left, rnd.Next(1, 129));
            var run = type == 10 && rnd.Next(2) == 0;
            if (type == 10) body.Add((byte)(count - 1 | (run ? 0x80 : 0)));
            for (var i = 0; i < (run ? 1 : count) * bpp; i++) body.Add((byte)rnd.Next(256));
            left -= count;
        }
        var tga = Tga.Open([.. Header(type, w, h, bits, desc), .. body])!;
        var whole = tga.Area(0, 0, w, h);
        foreach (var (x, y, pw, ph) in new[] { (0, 0, w, 1), (5, 3, 20, 11), (w - 4, h - 6, 4, 6), (0, h - 1, 1, 1) })
        {
            var part = tga.Area(x, y, pw, ph);
            for (var j = 0; j < ph; j++) Assert.Equal(whole.AsSpan(((y + j) * w + x) * 4, pw * 4), part.AsSpan(j * pw * 4, pw * 4));
        }
    }
}
