using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WoWCharacterTracker.Services.LiveChannel;

enum GridResult { NotAGrid, Damaged, Ok }

static class GridDecoder
{
    // 0xC9: 160 columns of 2 px, short keys, one event per line (current). 0xC8: the same with one
    // event per grid. 0xC7: 128 columns of 5 px, long keys (older addons).
    const int ColsSmall = 160, ColsOld = 128;
    const int MagicLines = 0xC9, MagicSmall = 0xC8, MagicOld = 0xC7;

    // The corners the addon can draw in (Settings.lua gridCorner). The grid's clock row and column
    // always start at the screen corner, so for the right and bottom corners it's mirrored.
    public static readonly string[] Corners = ["TOPLEFT", "TOPRIGHT", "BOTTOMLEFT", "BOTTOMRIGHT"];

    // How much of each corner is read: the grid is 320 px wide and a few dozen tall on screen
    // (the old layout up to 640 x ~60), less when the picture is scaled down.
    const int AreaW = 1000, AreaH = 400;

    public static GridResult Decode(byte[] image, out string? payload) => Decode(image, out payload, out _, out _);

    public static GridResult Decode(byte[] image, out string? payload, out double cellSize, out string corner, string preferred = "TOPLEFT")
    {
        if (Load(image) is { } frame) return Decode(frame, out payload, out cellSize, out corner, preferred);
        (payload, cellSize, corner) = (null, 0, preferred);
        return GridResult.NotAGrid;
    }

    // The picture, decoded once for both the grid and the portrait (a screenshot is a full screen of pixels).
    public static BitmapSource? Load(byte[] image)
    {
        try
        {
            using var ms = new MemoryStream(image);
            var frame = BitmapDecoder.Create(ms, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
            frame.Freeze();
            return frame;
        }
        catch (Exception) { return null; }
    }

    // Finds the grid in one of the corners (the preferred one first) and reads its bytes.
    // cellSize: one grid cell in the picture's pixels (2 on screen, less if the picture is scaled).
    public static GridResult Decode(BitmapSource frame, out string? payload, out double cellSize, out string corner, string preferred = "TOPLEFT")
    {
        payload = null;
        cellSize = 0;
        corner = preferred;
        if (frame.PixelWidth < 64 || frame.PixelHeight < 16) return GridResult.NotAGrid;

        var result = GridResult.NotAGrid;
        foreach (var c in Corners.OrderBy(c => c == preferred ? 0 : 1))
        {
            var r = DecodeCorner(frame, c, out var p, out var size);
            if (r == GridResult.Ok) { payload = p; cellSize = size; corner = c; return r; }
            if (r == GridResult.Damaged) result = r; // a grid was there but didn't check out
        }
        return result;
    }

    static GridResult DecodeCorner(BitmapSource frame, string corner, out string? payload, out double cellSize)
    {
        payload = null;
        cellSize = 0;
        bool right = corner.Contains("RIGHT"), bottom = corner.Contains("BOTTOM");
        var w = Math.Min(frame.PixelWidth, AreaW);
        var h = Math.Min(frame.PixelHeight, AreaH);
        var x0 = right ? frame.PixelWidth - w : 0;
        var y0 = bottom ? frame.PixelHeight - h : 0;
        var bgra = new FormatConvertedBitmap(new CroppedBitmap(frame, new System.Windows.Int32Rect(x0, y0, w, h)), PixelFormats.Bgra32, null, 0);
        var px = new byte[w * h * 4];
        bgra.CopyPixels(px, w * 4, 0);

        // x and y count from the screen corner the grid is in.
        int Lum(int x, int y)
        {
            return Luminance(px, (bottom ? h - 1 - y : y) * w + (right ? w - 1 - x : x));
        }

        // Cell size from the clock row (white, black, white...). Cells are square (the picture is only
        // ever scaled evenly), so the height is the same. (The clock column is only a few cells tall,
        // and the scene below it could fake an even pattern and throw a measured height off.)
        var cellW = ClockPeriod(i => Lum(i, 1), w, minRuns: 16);
        if (cellW is null) return GridResult.NotAGrid;
        var cellH = cellW;

        // A cell is black when its middle is dark: the middle 3x3 pixels for big cells (JPEG smudges
        // edges), the center pixel for small ones.
        var small = cellW.Value < 4 || cellH.Value < 4;
        int Bit(int r, int c)
        {
            var cx = (int)((c + 0.5) * cellW.Value);
            var cy = (int)((r + 0.5) * cellH.Value);
            if (cx < 1 || cy < 1 || cx >= w - 1 || cy >= h - 1) return -1;
            if (small) return Lum(cx, cy) < 128 ? 1 : 0;
            var sum = 0;
            for (var dy = -1; dy <= 1; dy++)
            for (var dx = -1; dx <= 1; dx++) sum += Lum(cx + dx, cy + dy);
            return sum / 9 < 128 ? 1 : 0;
        }

        // Bits run left to right, top to bottom (as seen from the corner), through the cells past the
        // clock column. The magic byte sits in the first 8 cells either way, and says how wide the grid is.
        var dataCols = 8;
        int ReadByte(int index)
        {
            var b = 0;
            for (var k = 0; k < 8; k++)
            {
                var bit = index * 8 + k;
                var v = Bit(bit / dataCols + 1, bit % dataCols + 1);
                if (v < 0) return -1;
                b = b * 2 + v;
            }
            return b;
        }

        var magic = ReadByte(0);
        if (magic is MagicLines or MagicSmall) dataCols = ColsSmall - 1;
        else if (magic == MagicOld) dataCols = ColsOld - 1;
        else return GridResult.NotAGrid;
        int hi = ReadByte(1), lo = ReadByte(2);
        if (hi < 0 || lo < 0) return GridResult.Damaged;
        var length = hi * 256 + lo;
        if (length is 0 or > 4000) return GridResult.Damaged;

        var data = new byte[length];
        var sum = 0;
        for (var i = 0; i < length; i++)
        {
            var b = ReadByte(3 + i);
            if (b < 0) return GridResult.Damaged;
            data[i] = (byte)b;
            sum = (sum + b) % 65536;
        }
        int ch = ReadByte(3 + length), cl = ReadByte(4 + length);
        if (ch < 0 || cl < 0 || ch * 256 + cl != sum) return GridResult.Damaged;

        payload = Encoding.UTF8.GetString(data);
        cellSize = cellW.Value;
        return GridResult.Ok;
    }

    // The addon's check-in shot also shows the character's round portrait at a fixed spot beside the
    // grid, on the inner side of its corner (PORTRAIT_X in LiveGrid.lua, in screen pixels from the
    // corner; a cell is 2 of them). Cut out there and rounded off with see-through corners, so none of
    // the game world behind it comes along. Returns it as a PNG, or null when the spot is empty (an
    // older addon, or the portrait didn't draw).
    const int PortraitX = 160 * 2 + 4 + 230 + 4, PortraitSize = 64;
    public static byte[]? CropPortrait(BitmapSource frame, double cellSize, string corner = "TOPLEFT")
    {
        try
        {
            if (PortraitSpot(frame, cellSize / 2, corner) is not { } r) return null;
            var size = r.Width;
            var px = new byte[size * size * 4];
            new FormatConvertedBitmap(new CroppedBitmap(frame, r), PixelFormats.Bgra32, null, 0).CopyPixels(px, size * 4, 0);

            // Something drawn there has some variety; a blank spot is one flat color.
            var lums = Enumerable.Range(0, size * size).Select(i => Luminance(px, i)).ToList();
            var mean = lums.Average();
            if (lums.Average(l => Math.Abs(l - mean)) < 6) return null;

            // The game's own round edge is soft and has the world in it: cut just inside.
            AddonPortraits.RoundOff(px, size, inset: Math.Max(1, size / 40.0));
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(BitmapSource.Create(size, size, 96, 96, PixelFormats.Bgra32, null, px, size * 4)));
            using var outMs = new MemoryStream();
            png.Save(outMs);
            return outMs.ToArray();
        }
        catch (Exception) { return null; }
    }

    // Where the addon draws the portrait, or null when that's off the picture.
    static System.Windows.Int32Rect? PortraitSpot(BitmapSource frame, double scale, string corner)
    {
        int x = (int)Math.Round(PortraitX * scale), size = (int)Math.Round(PortraitSize * scale);
        if (corner.Contains("RIGHT")) x = frame.PixelWidth - x - size;
        var y = corner.Contains("BOTTOM") ? frame.PixelHeight - size : 0;
        if (size < 16 || x < 0 || y < 0 || x + size > frame.PixelWidth || y + size > frame.PixelHeight) return null;
        return new System.Windows.Int32Rect(x, y, size, size);
    }

    // Brightness 0-255 of pixel number index in BGRA bytes.
    static int Luminance(byte[] bgra, int index)
    {
        var i = index * 4;
        return (bgra[i + 2] * 299 + bgra[i + 1] * 587 + bgra[i] * 114) / 1000;
    }

    // Measures the alternating pattern along a line from the corner. Returns the average cell size
    // in pixels, or null when the line doesn't look like a clock.
    static double? ClockPeriod(Func<int, int> lum, int length, int minRuns)
    {
        var runs = new List<int>();
        var dark = lum(0) < 128;
        if (dark) return null; // the clock starts with a white cell
        var run = 0;
        for (var i = 0; i < length && runs.Count < 24; i++)
        {
            var d = lum(i) < 128;
            if (d == dark) { run++; continue; }
            runs.Add(run);
            dark = d;
            run = 1;
        }
        if (runs.Count < minRuns) return null;

        // Check the runs are even (leaving out the last one, which may run into the scene).
        var counted = runs.Take(runs.Count - 1).Take(15).ToList();
        var avg = counted.Average();
        if (avg < 2 || avg > 60) return null;
        if (counted.Any(r => Math.Abs(r - avg) > avg * 0.45 + 1)) return null;
        return avg;
    }
}
