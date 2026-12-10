using System.Diagnostics;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;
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

    // The check-in shot's portrait: a round face on a magenta square beside the grid (LiveGrid.lua),
    // drawn a few pixels off where it should be, over a noisy world. It comes back whole, round, with
    // see-through corners and none of the magenta or the world in it.
    [Theory]
    [InlineData("TOPLEFT", 0, true)] // the addon takes portrait shots as PNG
    [InlineData("TOPRIGHT", 5, true)]
    [InlineData("BOTTOMLEFT", -7, false)] // and a JPEG works too
    [InlineData("BOTTOMRIGHT", 3, false)]
    public void The_portrait_is_cut_round_from_its_backing(string corner, int off, bool png)
    {
        const int width = 1920, height = 1080, face = 128, pad = 6, back = face + 2 * pad;
        bool right = corner.Contains("RIGHT"), bottom = corner.Contains("BOTTOM");
        var bx = 160 * 2 + 4 + 230 + 4 + off;
        if (right) bx = width - bx - back;
        var by = bottom ? height - back : 0;
        void Draw(byte[] px, int w, int h)
        {
            for (var y = 0; y < back; y++)
                for (var x = 0; x < back; x++)
                {
                    var i = ((by + y) * w + bx + x) * 4;
                    double fx = x - pad - face / 2.0 + 0.5, fy = y - pad - face / 2.0 + 0.5;
                    var inFace = x >= pad && y >= pad && x < pad + face && y < pad + face && fx * fx + fy * fy <= face * face / 4.0;
                    // The face: a dark disc with a light-green stripe, so it has some variety.
                    (px[i], px[i + 1], px[i + 2]) = inFace ? (Math.Abs(fy) < 20 ? ((byte)80, (byte)200, (byte)90) : ((byte)10, (byte)10, (byte)12)) : ((byte)255, (byte)0, (byte)255);
                }
        }
        var frame = GridDecoder.Load(Shot(Level, corner, 95, width, height, png: png, draw: Draw))!;
        Assert.Equal(GridResult.Ok, GridDecoder.Decode(frame, out _, out var cell, out var found, corner));
        var png = GridDecoder.CropPortrait(frame, cell, found);
        Assert.NotNull(png);

        var pic = GridDecoder.Load(png!)!;
        Assert.InRange(pic.PixelWidth, face - 4, face + 4);
        Assert.Equal(pic.PixelWidth, pic.PixelHeight);
        var n = pic.PixelWidth;
        var px = new byte[n * n * 4];
        new FormatConvertedBitmap(pic, PixelFormats.Bgra32, null, 0).CopyPixels(px, n * 4, 0);
        Assert.Equal(0, px[3]); // corners see-through
        Assert.Equal(0, px[(n * n - 1) * 4 + 3]);
        for (var y = 0; y < n; y++)
            for (var x = 0; x < n; x++)
            {
                var i = (y * n + x) * 4;
                if (px[i + 3] < 128) continue;
                Assert.False(px[i + 2] > 120 && px[i] > 120 && px[i + 1] < 120, $"magenta left at {x},{y}");
            }
        var mid = (n / 2 * n + n / 2) * 4;
        Assert.Equal(255, px[mid + 3]);
        Assert.True(px[mid + 1] > 150, "the face's middle stripe"); // green
    }

    // An older addon's portrait (64, no backing): cut out where it always was, and still rounded off.
    [Fact]
    public void An_old_portrait_is_rounded_off_too()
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
        var frame = GridDecoder.Load(Shot(Level, "TOPLEFT", 95, width, height, draw: Draw))!;
        Assert.Equal(GridResult.Ok, GridDecoder.Decode(frame, out _, out var cell, out _, "TOPLEFT"));
        var pic = GridDecoder.Load(GridDecoder.CropPortrait(frame, cell)!)!;
        Assert.Equal(64, pic.PixelWidth);
        var px = new byte[64 * 64 * 4];
        new FormatConvertedBitmap(pic, PixelFormats.Bgra32, null, 0).CopyPixels(px, 64 * 4, 0);
        Assert.Equal(0, px[3]);
        Assert.Equal(255, px[(32 * 64 + 32) * 4 + 3]);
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
