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
        if (Tga.Decode(image) is { } tga) return tga;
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

    // The addon's check-in shot also shows the character's portrait: see-through when that setting is
    // on (ClearPortrait below), else the game's round portrait at a fixed spot beside the
    // grid, on the inner side of its corner (PORTRAIT_X in LiveGrid.lua, in screen pixels from the
    // corner; a cell is 2 of them). Cut out there and rounded off with see-through corners, so none of
    // the game world behind it comes along. Returns it as a PNG, or null when the spot is empty (an
    // older addon, or the portrait didn't draw).
    const int PortraitX = 160 * 2 + 4 + 230 + 4, PortraitSize = 64;
    public static byte[]? CropPortrait(BitmapSource frame, double cellSize, string corner = "TOPLEFT", string crop = "")
    {
        try
        {
            if (ClearPortrait(frame, cellSize / 2, corner, crop) is { } clear) return clear;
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

    // The "See-through portrait" setting (LiveGrid.lua loadClear): the character drawn twice as a 3D
    // model, on black above and on white below, inside a magenta box ClearPad wide around and between
    // them, halfway down the screen's edge on the grid's side. The two pictures give the character
    // alone (Lift), with a see-through background. Null when there's no such box.
    // Drawn as big as the addon's Framing preview, which the crop's fourth number says (BoxSize); an
    // addon before 0.50.0 drew 128 ("clear") or 192 ("clearhd"): whichever box is there.
    static readonly int[] ClearSizes = [192, 128]; // biggest first, see ClearPortrait
    const int ClearPad = 4;
    internal const double MinDrawn = 0.03; // a real character is 25-50%, the barbershop sliver 0.1%
    static byte[]? ClearPortrait(BitmapSource frame, double scale, string corner, string crop = "")
    {
        // Biggest first: a smaller size's search strip sees only part of a bigger box, while a bigger
        // size's shape check never takes a smaller box.
        var wide = WideGap(crop);
        foreach (var clearSize in BoxSize(crop) is { } said ? [said] : ClearSizes)
            if (FindClearBox(frame, scale, corner, clearSize, wide) is { } box) return LiftBox(frame, box, clearSize, crop, wide);
        return null;
    }

    static byte[]? LiftBox(BitmapSource frame, System.Windows.Int32Rect box, int clearSize, string crop = "", int? wide = null)
    {
        var s = box.Width / (double)(wide is { } g ? 2 * clearSize + g + 2 * ClearPad : clearSize + 2 * ClearPad);
        int size = (int)Math.Round(clearSize * s), pad = (int)Math.Round(ClearPad * s), second = (int)Math.Round((ClearPad + (wide ?? ClearPad) + clearSize) * s);
        // Black above white, or side by side (wide, black on the left, the gap between: Max HD).
        var white = wide is not null ? new System.Windows.Int32Rect(box.X + second, box.Y + pad, size, size) : new System.Windows.Int32Rect(box.X + pad, box.Y + second, size, size);
        if (size < 16 || white.Y + size > frame.PixelHeight || white.X + size > frame.PixelWidth) return null;
        var onBlack = Pixels(frame, new System.Windows.Int32Rect(box.X + pad, box.Y + pad, size, size));
        var onWhite = Pixels(frame, white);
        var px = Lift(onBlack, onWhite);
        // The model didn't draw, or only a sliver of it did (seen after the barbershop): no picture, so
        // the one kept stays. A drawn character covers a good part of its square.
        if (Enumerable.Range(0, size * size).Count(i => px[i * 4 + 3] > 128) < size * size * MinDrawn) return null;
        // A camera inside the model (seen on a gnome) draws a flat slab of hat or shoulder: no picture either.
        if (IsSlab(px, size)) return null;
        var (framed, n) = ParseCrop(crop) is { } c ? Cut(px, size, c) : Frame(px, size);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(BitmapSource.Create(n, n, 96, 96, PixelFormats.Bgra32, null, framed, n * 4)));
        using var outMs = new MemoryStream();
        png.Save(outMs);
        return outMs.ToArray();
    }

    // A head and shoulders is about as tall as it's wide or taller (the shoulders run off the bottom).
    // A band much wider than tall and under 40% of the square's height is a slab of something the
    // camera sat inside of, not a character.
    internal static bool IsSlab(byte[] px, int size)
    {
        var rows = new int[size];
        var cols = new int[size];
        for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
                if (px[(y * size + x) * 4 + 3] > 128) { rows[y]++; cols[x]++; }
        var least = Math.Max(2, size / 40);
        int left = Array.FindIndex(cols, c => c >= least), right = Array.FindLastIndex(cols, c => c >= least);
        int top = Array.FindIndex(rows, r => r >= least), bottom = Array.FindLastIndex(rows, r => r >= least);
        if (left < 0 || top < 0) return false;
        int w = right - left + 1, h = bottom - top + 1;
        return h < size * 0.4 && w >= 2 * h;
    }

    // The see-through box's square in screen pixels, the crop's fourth number (an addon from 0.50.0
    // on), or null.
    internal static int? BoxSize(string crop)
    {
        var parts = crop.Split(',');
        return parts.Length is 4 or 5 && int.TryParse(parts[3], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var n)
            && n is >= 32 and <= 2048 ? n : null;
    }

    // A fifth part "w<gap>": the two squares side by side instead of stacked (Max HD), with gap
    // screen pixels of magenta between them (a model draws past its frame's sides); a bare "w" (0.50.7)
    // had ClearPad. Null when stacked.
    internal static int? WideGap(string crop)
    {
        var parts = crop.Split(',');
        if (parts.Length != 5 || !parts[4].StartsWith('w')) return null;
        if (parts[4].Length == 1) return ClearPad;
        return int.TryParse(parts[4].AsSpan(1), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var g)
            && g is >= 0 and <= 2048 ? g : null;
    }

    // The square to cut out of the picture (the check-in's crop): x, y and side as shares of it, or
    // null. The addon sends "0,0,1000", the picture as framed in game.
    internal static (double X, double Y, double S)? ParseCrop(string crop)
    {
        var parts = crop.Split(',');
        if (parts.Length is not (3 or 4 or 5)) return null;
        var v = new double[3];
        for (var i = 0; i < 3; i++)
            if (!int.TryParse(parts[i], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var t)) return null;
            else v[i] = t / 1000.0;
        if (v[2] < 0.05 || v[2] > 1) return null;
        return (Math.Clamp(v[0], 0, 1 - v[2]), Math.Clamp(v[1], 0, 1 - v[2]), v[2]);
    }

    // The crop's square cut out as placed, centered on a square with FrameRoom more clear
    // room around it, like Frame's: a box cutting through the head still has a clear top band, so
    // it's told apart from a round portrait (CharacterArt.IsSeeThrough).
    internal static (byte[] Pixels, int Size) Cut(byte[] px, int size, (double X, double Y, double S) c)
    {
        int side = Math.Max(1, (int)Math.Round(c.S * size)), x0 = (int)Math.Round(c.X * size), y0 = (int)Math.Round(c.Y * size);
        side = Math.Min(side, Math.Min(size - x0, size - y0));
        var n = (int)Math.Round(side * (1 + FrameRoom));
        int off = (n - side) / 2;
        var outPx = new byte[n * n * 4];
        for (var y = 0; y < side; y++)
            Array.Copy(px, ((y0 + y) * size + x0) * 4, outPx, ((off + y) * n + off) * 4, side * 4);
        return (outPx, n);
    }

    // The see-through character framed for a round picture: the game's portrait zoom puts the head
    // high and off to one side, so the circle would cut off hair and ears. On a bigger see-through
    // square (FrameRoom more), it's centered across on what's drawn and moved down so the top of it
    // sits FrameTop from the top; the bottom (shoulders) may still run off, as on a bust.
    internal const double FrameRoom = 0.3;
    const double FrameTop = 0.12;
    internal static (byte[] Pixels, int Size) Frame(byte[] px, int size)
    {
        // Where it's drawn, soft edges too: rows and columns with a fair few pixels, so the odd stray one (a
        // JPEG's ringing at the box's edge) doesn't count.
        // The outer few pixels don't count: a JPEG smears the box's magenta edge into whole lines there.
        var rows = new int[size];
        var cols = new int[size];
        var edge = Math.Max(2, size / 64);
        for (var y = edge; y < size - edge; y++)
            for (var x = edge; x < size - edge; x++)
                if (px[(y * size + x) * 4 + 3] > 40) { rows[y]++; cols[x]++; }
        var least = Math.Max(2, size / 40);
        int left = Array.FindIndex(cols, c => c >= least), right = Array.FindLastIndex(cols, c => c >= least), top = Array.FindIndex(rows, r => r >= least);
        if (left < 0 || top < 0) return (px, size);
        var n = (int)Math.Round(size * (1 + FrameRoom));
        int dx = (int)Math.Round(n / 2.0 - (left + right + 1) / 2.0), dy = (int)Math.Round(n * FrameTop) - top;
        var outPx = new byte[n * n * 4];
        for (var y = 0; y < size; y++)
        {
            var ty = y + dy;
            if (ty < 0 || ty >= n) continue;
            for (var x = 0; x < size; x++)
            {
                var tx = x + dx;
                if (tx < 0 || tx >= n) continue;
                Array.Copy(px, (y * size + x) * 4, outPx, (ty * n + tx) * 4, 4);
            }
        }
        return (outPx, n);
    }

    static byte[] Pixels(BitmapSource frame, System.Windows.Int32Rect r)
    {
        var px = new byte[r.Width * r.Height * 4];
        new FormatConvertedBitmap(new CroppedBitmap(frame, r), PixelFormats.Bgra32, null, 0).CopyPixels(px, r.Width * 4, 0);
        return px;
    }

    // The same picture drawn on black and on white gives it alone: where they differ the background
    // shows through (on black a pixel is color x alpha, on white the same plus 255 x (1 - alpha)).
    // Faint differences (a little compression or the odd light) count as solid or as nothing.
    internal static byte[] Lift(byte[] onBlack, byte[] onWhite)
    {
        var px = new byte[onBlack.Length];
        for (var i = 0; i < px.Length; i += 4)
        {
            var diff = (onWhite[i] - onBlack[i] + onWhite[i + 1] - onBlack[i + 1] + onWhite[i + 2] - onBlack[i + 2]) / 3.0;
            var alpha = Math.Clamp(1 - diff / 255, 0, 1);
            if (alpha < 0.06) continue;
            if (alpha > 0.94) alpha = 1;
            for (var c = 0; c < 3; c++) px[i + c] = (byte)Math.Clamp(Math.Round(onBlack[i + c] / alpha), 0, 255);
            px[i + 3] = (byte)Math.Round(alpha * 255);
        }
        return px;
    }

    // The magenta box: the rows and columns with a long run of it, in a strip along the screen's
    // edge around its middle. Its top and bottom are long runs across, its sides and middle long
    // runs down; the world has the odd magenta-ish pixel, never that many in a row. Null when it
    // isn't there or isn't the shape it should be.
    static System.Windows.Int32Rect? FindClearBox(BitmapSource frame, double scale, string corner, int clearSize, int? wide = null)
    {
        double expectedW = (clearSize + 2 * ClearPad) * scale, expectedH = (2 * clearSize + 3 * ClearPad) * scale;
        if (wide is { } gap) (expectedW, expectedH) = ((2 * clearSize + gap + 2 * ClearPad) * scale, (clearSize + 2 * ClearPad) * scale);
        // The box sits at the screen's edge, or in from it (a zoomed-in picture's models reach past
        // their squares, and the addon keeps them on the screen): searched across 45% of the width.
        int margin = (int)Math.Round(24 * scale), h = (int)Math.Round(expectedH) + 2 * margin;
        var w = Math.Max((int)Math.Round(expectedW) + margin, (int)(frame.PixelWidth * 0.45));
        var x = corner.Contains("RIGHT") ? frame.PixelWidth - w : 0;
        var y = (frame.PixelHeight - h) / 2;
        x = Math.Max(0, x); y = Math.Max(0, y);
        w = Math.Min(w, frame.PixelWidth - x); h = Math.Min(h, frame.PixelHeight - y);
        if (w < 16 || h < 16) return null;

        var px = Pixels(frame, new System.Windows.Int32Rect(x, y, w, h));
        var key = new bool[w * h];
        for (var k = 0; k < key.Length; k++) key[k] = IsBacking(px[k * 4 + 2], px[k * 4 + 1], px[k * 4]);
        var rows = new int[h];
        var cols = new int[w];
        for (var j = 0; j < h; j++)
            for (int i = 0, run = 0; i < w; i++)
            {
                run = key[j * w + i] ? run + 1 : 0;
                rows[j] = Math.Max(rows[j], run);
            }
        for (var i = 0; i < w; i++)
            for (int j = 0, run = 0; j < h; j++)
            {
                run = key[j * w + i] ? run + 1 : 0;
                cols[i] = Math.Max(cols[i], run);
            }
        int across = (int)(expectedW / 2), down = (int)(expectedH / 2);
        int top = Array.FindIndex(rows, n => n >= across), bottom = Array.FindLastIndex(rows, n => n >= across);
        int left = Array.FindIndex(cols, n => n >= down), right = Array.FindLastIndex(cols, n => n >= down);
        if (top < 0 || left < 0) return null;
        int bw = right - left + 1, bh = bottom - top + 1;
        if (Math.Abs(bw - expectedW) > expectedW * 0.25 || Math.Abs(bh * expectedW / expectedH - bw) > Math.Max(4, bw * 0.06)) return null;
        return new System.Windows.Int32Rect(x + left, y + top, bw, bh);
    }

    // Magenta after a JPEG: strong red and blue, little green.
    static bool IsBacking(byte r, byte g, byte b) => r > 150 && b > 150 && g < 110 && Math.Abs(r - b) < 90;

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
