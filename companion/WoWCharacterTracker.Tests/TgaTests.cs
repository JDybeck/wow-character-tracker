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
        var p = Tga.Pixels([.. Header(2, 2, 2, 24, 0), .. body]);
        Assert.NotNull(p);
        var (w, h, px) = p.Value;
        Assert.Equal((2, 2), (w, h));
        Assert.Equal(new byte[] { 7, 8, 9, 255, 10, 11, 12, 255, 1, 2, 3, 255, 4, 5, 6, 255 }, px);
    }

    [Fact]
    public void A_packed_picture_is_unpacked()
    {
        // one run of 3 pixels, then 1 raw pixel; 32 bits, top down, alpha bits unset (so opaque)
        byte[] body = [0x82, 1, 2, 3, 0, 0x00, 9, 9, 9, 0];
        var p = Tga.Pixels([.. Header(10, 2, 2, 32, 0x20), .. body]);
        Assert.NotNull(p);
        Assert.Equal(new byte[] { 1, 2, 3, 255, 1, 2, 3, 255, 1, 2, 3, 255, 9, 9, 9, 255 }, p.Value.Bgra);
    }

    [Fact]
    public void Other_files_and_cut_off_ones_are_not_read()
    {
        Assert.Null(Tga.Pixels([0x89, (byte)'P', (byte)'N', (byte)'G', 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]));
        Assert.Null(Tga.Pixels([.. Header(2, 2, 2, 24, 0), 1, 2, 3]));
        Assert.Null(Tga.Pixels([.. Header(10, 2, 2, 24, 0), 0x83]));
    }
}
