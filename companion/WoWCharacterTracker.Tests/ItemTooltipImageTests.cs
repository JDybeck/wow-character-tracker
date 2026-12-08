using System.Windows.Media;
using System.Windows.Media.Imaging;
using WoWCharacterTracker.Ui;

namespace WoWCharacterTracker.Tests;

// The item picture for loot and mount posts: drawn on the UI thread, encoded to PNG on the pool.
public class ItemTooltipImageTests
{
    const string Html = "<table><tr><td><b class=\"q4\">Item A</b><br>Binds when picked up<br>Two-Hand<br>"
        + "<span>120 - 180 Damage</span><br>+15 Strength<div class=\"whtt-sellprice\">Sell Price: <span class=\"moneygold\">12</span></div></td></tr></table>";

    static BitmapSource Icon()
    {
        var px = new byte[16 * 16 * 4];
        for (var i = 0; i < px.Length; i += 4) { px[i] = 40; px[i + 1] = 120; px[i + 2] = 200; px[i + 3] = 255; }
        var icon = BitmapSource.Create(16, 16, 96, 96, PixelFormats.Bgra32, null, px, 16 * 4);
        icon.Freeze();
        return icon;
    }

    static void OnSta(Action run)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try { run(); }
            catch (Exception ex) { failure = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure is not null) throw failure;
    }

    static byte[] Pixels(byte[] png)
    {
        var frame = BitmapDecoder.Create(new MemoryStream(png), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
        var px = new byte[frame.PixelWidth * frame.PixelHeight * 4];
        new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0).CopyPixels(px, frame.PixelWidth * 4, 0);
        return px;
    }

    // Encoding on the pool gives the same picture as encoding it on the UI thread did (compared
    // decoded, pixel for pixel, so encoder details like chunk order don't matter).
    [Fact]
    public void The_png_encoded_on_the_pool_is_the_same_as_on_the_ui_thread()
    {
        byte[]? before = null, after = null;
        OnSta(() =>
        {
            // The same drawn picture, encoded on the UI thread (as before) and on the pool (as now). Drawing
            // twice isn't compared: text layout may differ by a pixel between two draws on CI.
            var drawn = ItemTooltipImage.Draw(Html, Icon());
            Assert.NotNull(drawn);
            Assert.True(drawn.IsFrozen);
            before = ImageRender.Png(drawn);
            after = Task.Run(() => ItemTooltipImage.Encode(drawn)).GetAwaiter().GetResult();
        });

        Assert.True(after is not null, "the pool encode failed (see the log warning)");
        var was = BitmapDecoder.Create(new MemoryStream(before!), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
        var picture = BitmapDecoder.Create(new MemoryStream(after!), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
        Assert.Equal((was.PixelWidth, was.PixelHeight, was.DpiX), (picture.PixelWidth, picture.PixelHeight, picture.DpiX));
        Assert.True(picture.PixelHeight >= 104, $"{picture.PixelWidth}x{picture.PixelHeight}"); // drawn at 2x: the 52 px icon alone is 104
        Assert.Equal(Pixels(before!), Pixels(after!));
    }
}
