using System.Diagnostics;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WoWCharacterTracker.Services;
using WoWCharacterTracker.Services.LiveChannel;
using Xunit.Abstractions;

namespace WoWCharacterTracker.Tests;

// The live channel: grids drawn the way the addon draws them (LiveGrid.lua), in every corner, as the
// JPEG the game now writes, read back by the app; and how fast a new shot is picked up.
public class LiveGridTests(ITestOutputHelper output)
{
    const int Cols = 160, Cell = 2;

    // The addon's toBits: magic (0xC9 now, 0xC8 before batching), 2-byte length, payload, 2-byte sum;
    // then the cells (black = 1) with the clock row and column, mirrored for the right and bottom corners.
    // A JPEG like the game writes by default, or a PNG (its other screenshot format).
    internal static byte[] Shot(string payload, string corner, int quality = 90, int width = 1280, int height = 720, int magic = 0xC9, bool png = false, Action<byte[], int, int>? draw = null)
    {
        var data = Encoding.UTF8.GetBytes(payload);
        var bytes = new List<int> { magic, data.Length / 256, data.Length % 256 };
        var sum = 0;
        foreach (var b in data) { bytes.Add(b); sum = (sum + b) % 65536; }
        bytes.Add(sum / 256); bytes.Add(sum % 256);
        var bits = bytes.SelectMany(b => Enumerable.Range(0, 8).Select(i => (b >> (7 - i)) & 1)).ToList();
        var dataCols = Cols - 1;
        var rows = (int)Math.Ceiling(bits.Count / (double)dataCols) + 1;
        bool right = corner.Contains("RIGHT"), bottom = corner.Contains("BOTTOM");

        var rnd = new Random(3);
        var px = new byte[width * height * 4];
        for (var i = 0; i < px.Length; i += 4) { px[i] = (byte)rnd.Next(256); px[i + 1] = (byte)rnd.Next(256); px[i + 2] = (byte)rnd.Next(256); px[i + 3] = 255; }
        int gx0 = right ? width - Cols * Cell : 0, gy0 = bottom ? height - rows * Cell : 0;
        for (var r = 0; r < rows; r++)
        for (var c = 0; c < Cols; c++)
        {
            var black = r == 0 ? c % 2 : c == 0 ? r % 2 : (r - 1) * dataCols + (c - 1) < bits.Count ? bits[(r - 1) * dataCols + (c - 1)] : 0;
            var x = gx0 + (right ? Cols - 1 - c : c) * Cell;
            var y = gy0 + (bottom ? rows - 1 - r : r) * Cell;
            for (var dy = 0; dy < Cell; dy++)
            for (var dx = 0; dx < Cell; dx++)
            {
                var i = ((y + dy) * width + x + dx) * 4;
                px[i] = px[i + 1] = px[i + 2] = (byte)(black == 1 ? 0 : 255);
            }
        }
        draw?.Invoke(px, width, height);
        draw?.Invoke(px, width, height);
        var src = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, px, width * 4);
        BitmapEncoder enc = png ? new PngBitmapEncoder() : new JpegBitmapEncoder { QualityLevel = quality };
        enc.Frames.Add(BitmapFrame.Create(src));
        using var ms = new MemoryStream();
        enc.Save(ms);
        return ms.ToArray();
    }

    const string Level = "a=1792101300;C=PALADIN;g=4619-00B6511D;i=:22;k=level;l=22;n=Ronnie;d=1391;z=Redridge Mountains";

    [Theory]
    [InlineData("TOPLEFT")]
    [InlineData("TOPRIGHT")]
    [InlineData("BOTTOMLEFT")]
    [InlineData("BOTTOMRIGHT")]
    public void Every_corner_reads_back_from_a_jpeg(string corner)
    {
        // The preferred corner deliberately differs: a corner changed in the app but not yet /reloaded in game.
        var result = GridDecoder.Decode(Shot(Level, corner), out var payload, out var cell, out var found, preferred: "TOPLEFT");
        Assert.Equal(GridResult.Ok, result);
        Assert.Equal(corner, found);
        Assert.Equal(Level, payload);
        Assert.Equal(2, cell, 0.5);
    }

    [Theory]
    [InlineData(1280, 720)]
    [InlineData(1920, 1080)]
    [InlineData(2560, 1440)] // its noise once faked a clock column and threw the cell height off
    [InlineData(3440, 1440)]
    [InlineData(3840, 2160)]
    public void Common_resolutions_read(int width, int height)
    {
        foreach (var corner in GridDecoder.Corners)
            Assert.Equal(GridResult.Ok, GridDecoder.Decode(Shot(Level, corner, 90, width, height), out _, out _, out _, corner));
    }

    // Grid shots use the game's screenshotQuality 3 (its default), measured at about JPEG quality 81,
    // so this leaves a wide margin (quality 10 is where it breaks).
    [Theory]
    [InlineData(85)]
    [InlineData(81)]
    [InlineData(60)]
    [InlineData(40)]
    [InlineData(20)]
    public void Lower_jpeg_qualities_still_read(int quality)
    {
        foreach (var corner in GridDecoder.Corners)
            Assert.Equal(GridResult.Ok, GridDecoder.Decode(Shot(Level, corner, quality, 2568, 1360), out _, out _, out _, corner));
    }

    // The check-in shot's portrait (LiveGrid.lua): cut out at its spot and rounded off, so the corners
    // are see-through instead of showing the game world behind.
    [Fact]
    public void The_portrait_is_cut_out_round()
    {
        const int width = 1280, height = 720, x0 = 160 * 2 + 4 + 230 + 4;
        void Draw(byte[] px, int w, int h)
        {
            for (var y = 0; y < 64; y++)
                for (var x = 0; x < 64; x++)
                {
                    var i = (y * w + x0 + x) * 4;
                    px[i] = px[i + 1] = px[i + 2] = (byte)(y < 32 ? 20 : 220);
                }
        }
        var frame = ScreenPicture.Open(Shot(Level, "TOPLEFT", 95, width, height, draw: Draw))!;
        Assert.Equal(GridResult.Ok, GridDecoder.Decode(frame, out _, out var cell, out _, "TOPLEFT"));
        var pic = ScreenPicture.Open(GridDecoder.CropPortrait(frame, cell)!)!;
        Assert.Equal(64, pic.PixelWidth);
        var px = pic.Area(new(0, 0, 64, 64));
        Assert.Equal(0, px[3]);
        Assert.Equal(255, px[(32 * 64 + 32) * 4 + 3]);
    }

    // "See-through portrait" (LiveGrid.lua loadClear): the character drawn twice, on black above and
    // on white below, in a magenta box halfway down the screen's edge on the grid's side, a few pixels
    // off, over a noisy world. It comes back as the character alone: solid where it's drawn,
    // see-through around it, half see-through at a soft edge, and none of the magenta in it.
    [Theory]
    [InlineData("TOPLEFT", 0, true, 192)] // the addon takes this shot as a PNG
    [InlineData("TOPRIGHT", 5, true, 174, "0,0,1000,174")] // No background: the Framing preview's size, said with the crop
    [InlineData("TOPRIGHT", 5, true, 192)] // No background from an addon before 0.50.0
    [InlineData("TOPLEFT", 2, true, 200, "0,0,1000,200,w150")] // Max HD: side by side, black on the left, 150 px apart
    [InlineData("TOPRIGHT", 0, true, 200, "0,0,1000,200,w")] // ... only 4 px apart from 0.50.7
    [InlineData("BOTTOMLEFT", -7, true, 192)]
    [InlineData("BOTTOMRIGHT", 3, false, 192)] // a JPEG still finds it, if not as clean at the box's edges
    [InlineData("TOPLEFT", 2, true, 200, "0,0,1000,200,w150", true)] // Max HD with only a thin magenta frame, the world in the gap
    [InlineData("TOPRIGHT", 5, true, 174, "0,0,1000,174", true)] // ... and No background
    [InlineData("TOPRIGHT", 0, false, 200, "0,0,1000,200,w150", true)] // ... as a JPEG
    public void A_see_through_portrait_comes_out_without_its_background(string corner, int off, bool asPng, int face, string crop = "", bool frameOnly = false)
    {
        const int width = 1920, height = 1080, pad = 4;
        var gap = GridDecoder.WideGap(crop);
        var wide = gap is not null;
        var between = gap ?? pad;
        int boxW = face + 2 * pad, boxH = 2 * face + 3 * pad;
        if (wide) (boxW, boxH) = (2 * face + between + 2 * pad, face + 2 * pad);
        var bx = corner.Contains("RIGHT") ? width - boxW : 0;
        var by = (height - boxH) / 2 + off;
        // The "character": a green disc of radius 30 in the middle, its outer 3 px half see-through.
        void Draw(byte[] px, int w, int h)
        {
            for (var y = 0; y < boxH; y++)
                for (var x = 0; x < boxW; x++)
                {
                    var i = ((by + y) * w + bx + x) * 4;
                    // Across (u) and along (v) the two squares: stacked, they follow each other down.
                    int u = wide ? y : x, v = wide ? x : y;
                    var inU = u >= pad && u < pad + face;
                    var square = !inU ? -1 : v >= pad && v < pad + face ? 0 : v >= pad + between + face && v < pad + between + 2 * face ? 1 : -1;
                    // frameOnly: only the box's outer edge is magenta; the gap between the squares is the world.
                    var edge = u < pad || u >= pad + face || v < pad || v >= (wide ? boxW : boxH) - pad;
                    if (square < 0 && frameOnly && !edge) continue;
                    if (square < 0) { (px[i], px[i + 1], px[i + 2]) = ((byte)255, (byte)0, (byte)255); continue; }
                    var shade = square * 255;
                    double fu = u - pad - face / 2.0 + 0.5, fv = v - pad - square * (face + between) - face / 2.0 + 0.5;
                    double fx = wide ? fv : fu, fy = wide ? fu : fv;
                    var d = Math.Sqrt(fx * fx + fy * fy);
                    var a = d <= 27 ? 1.0 : d <= 30 ? 0.5 : 0;
                    (byte B, byte G, byte R) fg = (40, 200, 60);
                    px[i] = (byte)Math.Round(fg.B * a + shade * (1 - a));
                    px[i + 1] = (byte)Math.Round(fg.G * a + shade * (1 - a));
                    px[i + 2] = (byte)Math.Round(fg.R * a + shade * (1 - a));
                }
        }
        var frame = ScreenPicture.Open(Shot(Level, corner, 95, width, height, png: asPng, draw: Draw))!;
        Assert.Equal(GridResult.Ok, GridDecoder.Decode(frame, out _, out var cell, out var found, corner));
        var cut = GridDecoder.CropPortrait(frame, cell, found, crop);
        Assert.NotNull(cut);
        if (crop != "") // taken as drawn: the whole square, with room around it
        {
            Assert.InRange(ScreenPicture.Open(cut!)!.PixelWidth, face * 1.3 - 6, face * 1.3 + 6);
            return;
        }

        var pic = ScreenPicture.Open(cut!)!;
        Assert.InRange(pic.PixelWidth, face * 1.3 - 6, face * 1.3 + 6); // framed with room around it
        Assert.Equal(pic.PixelWidth, pic.PixelHeight);
        var n = pic.PixelWidth;
        var px = pic.Area(new(0, 0, n, n));
        int At(int x, int y) => (y * n + x) * 4;
        // The disc (radius 30), centered across and moved so its top is 12% down.
        int cy = (int)Math.Round(n * 0.12) + 30;
        var mid = At(n / 2, cy);
        Assert.Equal(255, px[mid + 3]);
        Assert.InRange(px[mid + 1], 185, 215); // green as drawn
        if (!asPng) return;
        Assert.Equal(0, px[At(0, 0) + 3]); // the background is see-through
        Assert.Equal(0, px[At(n - 1, cy) + 3]);
        Assert.Equal(0, px[At(n / 2, n - 1) + 3]);
        Assert.InRange(px[mid + 2], 45, 75);
        Assert.Equal(0, px[At(n / 2, (int)Math.Round(n * 0.12) - 3) + 3]); // room above it
        Assert.InRange(px[At(n / 2 + 28, cy) + 3], 90, 165); // the soft edge stays soft
        for (var i = 0; i < px.Length; i += 4)
            if (px[i + 3] > 60) Assert.False(px[i + 2] > 150 && px[i] > 150 && px[i + 1] < 110, "magenta left in the portrait");
    }

    // Only the grid's corner is unpacked, so a shot the game is still writing has to be told by its end.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_shot_cut_short_isnt_read(bool png)
    {
        var shot = Shot(Level, "TOPLEFT", png: png);
        Assert.NotEqual(GridResult.Ok, GridDecoder.Decode(shot[..(shot.Length * 3 / 4)], out _));
    }

    // A check-in says which picture its shot carries: with none picked yet ("ask") or "none", the app
    // cuts nothing from the empty spot (it would be the game world); an older addon always had one.
    [Theory]
    [InlineData("", true)]
    [InlineData(";pc=round", true)]
    [InlineData(";pc=clearhd", true)]
    [InlineData(";pc=uhd", true)]
    [InlineData(";pc=maxhd", true)]
    [InlineData(";pc=ask", false)]
    [InlineData(";pc=none", false)]
    public void A_check_in_says_whether_its_shot_has_a_picture(string picture, bool carries)
    {
        var e = Payload.Parse("g=4619-00B6511D;i=:snap;k=snapshot;l=22;n=Ronnie" + picture)!;
        Assert.Equal(carries, e.CarriesPicture);
    }

    // Framing on its own: a head drawn high and to the left comes out centered across with room on top.
    [Fact]
    public void A_see_through_picture_is_framed_for_a_circle()
    {
        const int size = 100;
        var px = new byte[size * size * 4];
        for (var y = 4; y < 44; y++) for (var x = 5; x < 45; x++) px[(y * size + x) * 4 + 3] = 255; // top left
        foreach (var (x, y) in new[] { (0, 0), (99, 1), (98, 99), (60, 2) }) px[(y * size + x) * 4 + 3] = 200; // stray pixels
        var (framed, n) = GridDecoder.Frame(px, size);
        Assert.Equal(130, n);
        int Alpha(int x, int y) => framed[(y * n + x) * 4 + 3];
        Assert.Equal(255, Alpha(65, 16)); // top 12% down, centered: x 45..84, y 16..55
        Assert.Equal(0, Alpha(65, 14));
        Assert.Equal(255, Alpha(45, 30));
        Assert.Equal(0, Alpha(44, 30));
        Assert.Equal(255, Alpha(84, 30));
        Assert.Equal(0, Alpha(85, 30));
    }

    // A camera inside the model (a gnome close up) draws a wide flat slab: not taken as a picture.
    // A head (a disc) or head and shoulders running off the bottom is.
    [Theory]
    [InlineData(10, 118, 50, 82, true)]   // the slab: full width, a quarter of the height
    [InlineData(34, 94, 34, 94, false)]   // a head
    [InlineData(14, 114, 40, 128, false)] // head and shoulders, off the bottom
    [InlineData(50, 78, 50, 78, false)]   // small and square: MinDrawn's call, not this one
    public void A_flat_slab_is_not_a_character(int x0, int x1, int y0, int y1, bool slab)
    {
        const int size = 128;
        var px = new byte[size * size * 4];
        for (var y = y0; y < y1; y++) for (var x = x0; x < x1; x++) px[(y * size + x) * 4 + 3] = 255;
        Assert.Equal(slab, GridDecoder.IsSlab(px, size));
    }

    // The crop (thousandths of the square) is cut out as placed, with clear room around it; a bad
    // crop text means the usual framing.
    [Fact]
    public void A_picture_is_cut_from_its_crop()
    {
        Assert.Null(GridDecoder.ParseCrop(""));
        Assert.Null(GridDecoder.ParseCrop("1,2"));
        Assert.Equal((0.25, 0.1, 0.5), GridDecoder.ParseCrop("250,100,500"));
        Assert.Equal((0.0, 0.0, 1.0), GridDecoder.ParseCrop("0,0,1000,174")); // and the box's size
        Assert.Equal(174, GridDecoder.BoxSize("0,0,1000,174"));
        Assert.Null(GridDecoder.BoxSize("0,0,1000"));
        Assert.Equal(1146, GridDecoder.BoxSize("0,0,1000,1146,w")); // Max HD, side by side
        Assert.Equal(860, GridDecoder.WideGap("0,0,1000,1146,w860")); // the gap between them
        Assert.Equal(4, GridDecoder.WideGap("0,0,1000,1146,w")); // 0.50.7: the box's padding
        Assert.Null(GridDecoder.WideGap("0,0,1000,174"));
        Assert.Equal((0.0, 0.0, 1.0), GridDecoder.ParseCrop("0,0,1000,1146,w860"));
        const int size = 100;
        var px = new byte[size * size * 4];
        px[(10 * size + 25) * 4 + 3] = 255; // the box's top left pixel
        px[(59 * size + 74) * 4 + 3] = 200; // its bottom right
        var (cut, n) = GridDecoder.Cut(px, size, (0.25, 0.1, 0.5));
        Assert.Equal(65, n);
        int off = (65 - 50) / 2;
        Assert.Equal(255, cut[(off * n + off) * 4 + 3]);
        Assert.Equal(200, cut[((off + 49) * n + off + 49) * 4 + 3]);
        Assert.Equal(0, cut[3]); // room around it
        // A box the character fills to its edges is still a see-through picture, so it replaces the kept one.
        var full = new byte[size * size * 4];
        for (var i = 3; i < full.Length; i += 4) full[i] = 255;
        var (tight, tn) = GridDecoder.Cut(full, size, (0.25, 0.1, 0.5));
        Assert.True(CharacterArt.IsSeeThrough(tight, tn, tn));
    }

    // Lift on its own: on black a pixel is color x alpha, on white plus 255 x (1 - alpha).
    [Fact]
    public void Black_and_white_give_the_color_and_how_solid_it_is()
    {
        byte[] Px(params byte[] bgr) => [bgr[0], bgr[1], bgr[2], 255];
        var onBlack = Px(0, 0, 0).Concat(Px(20, 100, 50)).Concat(Px(10, 50, 25)).ToArray();
        var onWhite = Px(255, 255, 255).Concat(Px(20, 100, 50)).Concat(Px(138, 178, 153)).ToArray();
        var lifted = GridDecoder.Lift(onBlack, onWhite);
        Assert.Equal(0, lifted[3]); // background
        Assert.Equal(new byte[] { 20, 100, 50, 255 }, lifted[4..8]); // solid
        Assert.InRange(lifted[11], 125, 130); // half
        Assert.InRange(lifted[9], 98, 102); // its color, not darkened
    }

    // The addon sends a few seconds of events in one grid, one per line; a line break inside a value
    // comes as %0A.
    [Fact]
    public void A_grid_with_several_events_reads_them_all()
    {
        const string loot = "a=1792101310;g=4619-00B6511D;i=:loot:872:1792101310;k=loot;m=Rock%0Aslicer;M=872;n=Ronnie;q=3";
        var shot = Shot(Level + "\n" + loot, "TOPLEFT", 81, 2568, 1360);
        Assert.Equal(GridResult.Ok, GridDecoder.Decode(shot, out var payload));
        var events = Payload.ParseAll(payload!);
        Assert.Equal(["level", "loot"], events.Select(e => e.Kind));
        Assert.Equal("Rock\nslicer", events[1].Item);
        Assert.Equal("Player-4619-00B6511D:loot:872:1792101310", events[1].Id);
    }

    // A grid as full as the addon makes them (3.8 KB) still fits the area the app reads.
    [Fact]
    public void A_full_grid_reads()
    {
        var lines = Enumerable.Range(0, 30).Select(i => Level.Replace("i=:22", $"i=:{i}") + ";z=" + new string('x', 40)).ToList();
        var payload = string.Join("\n", lines);
        while (Encoding.UTF8.GetByteCount(payload) > 3800) { lines.RemoveAt(lines.Count - 1); payload = string.Join("\n", lines); }
        foreach (var corner in GridDecoder.Corners)
        {
            Assert.Equal(GridResult.Ok, GridDecoder.Decode(Shot(payload, corner, 81, 2568, 1360), out var read, out _, out _, corner));
            Assert.Equal(lines.Count, Payload.ParseAll(read!).Count);
        }
    }

    // Grids from before batching (0xC8, one event) still read.
    [Fact]
    public void A_one_event_grid_from_an_older_addon_reads()
    {
        Assert.Equal(GridResult.Ok, GridDecoder.Decode(Shot(Level, "TOPLEFT", magic: 0xC8), out var payload));
        Assert.Equal("level", Assert.Single(Payload.ParseAll(payload!)).Kind);
    }

    [Fact]
    public void The_guid_gets_its_Player_prefix_back()
    {
        var e = Payload.Parse(Level)!;
        Assert.Equal("Player-4619-00B6511D", e.Guid);
        Assert.Equal("Player-4619-00B6511D:22", e.Id);
        // Older addons still send the whole GUID.
        Assert.Equal("Player-1-ABC", Payload.Parse("g=Player-1-ABC;i=:2;k=level;l=2")!.Guid);
    }

    [Fact]
    public void A_normal_screenshot_isnt_a_grid()
    {
        var rnd = new Random(5);
        var px = new byte[640 * 360 * 4];
        rnd.NextBytes(px);
        var src = BitmapSource.Create(640, 360, 96, 96, PixelFormats.Bgra32, null, px, 640 * 4);
        var enc = new JpegBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(src));
        using var ms = new MemoryStream(); enc.Save(ms);
        Assert.Equal(GridResult.NotAGrid, GridDecoder.Decode(ms.ToArray(), out _));
    }

    [Fact]
    public async Task A_new_shot_is_picked_up_quickly()
    {
        var game = Path.Combine(Path.GetTempPath(), "wct-channel-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(game, "Screenshots"));
        try
        {
            using var channel = new ScreenshotChannel(game, () => "TOPLEFT");
            var got = new TaskCompletionSource<Entry>();
            channel.EntryReceived += (e, _, _) => got.TrySetResult(e);
            channel.Start();
            await Task.Delay(700); // past the start-up scan

            // The "game" writes the shot in pieces over ~150 ms, holding the file the whole time.
            var shot = Shot(Level, "TOPLEFT", width: 2560, height: 1440);
            var file = Path.Combine(game, "Screenshots", "WoWScrnShot_101826_120000.jpg");
            using (var fs = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                for (var i = 0; i < shot.Length; i += shot.Length / 5 + 1)
                {
                    fs.Write(shot, i, Math.Min(shot.Length / 5 + 1, shot.Length - i));
                    fs.Flush();
                    await Task.Delay(30);
                }
            var written = Stopwatch.StartNew();
            var entry = await got.Task.WaitAsync(TimeSpan.FromSeconds(5));
            output.WriteLine($"Picked up {written.ElapsedMilliseconds} ms after the game finished writing ({shot.Length / 1024} KB).");
            Assert.Equal("level", entry.Kind);
            Assert.True(written.ElapsedMilliseconds < 600, $"took {written.ElapsedMilliseconds} ms");
            Assert.False(File.Exists(file)); // read and deleted
        }
        finally { Directory.Delete(game, recursive: true); }
    }
}
