using System.Collections.Concurrent;
using System.Windows;
using System.Windows.Threading;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WoWCharacterTracker.Ui;

// Draws an item's tooltip as a PNG for loot and mount posts, the way the game and Wowhead show it:
// the icon on the left, then the same tooltip the app shows on hover (WowTooltip, from Wowhead's
// tooltip HTML through Services/TooltipHtml).
static class ItemTooltipImage
{
    const double Scale = 2; // drawn at 2x so it stays sharp when Discord scales it

    // Null when Wowhead doesn't know the item (or can't be reached) or drawing fails; the post then
    // goes out without the picture. Safe to call from any thread. type "spell" draws a spell's tooltip
    // the same way (mounts learned without an item).
    // A post goes to each webhook in turn, so the same picture is asked for once per webhook: it's
    // drawn once and shared. A failed one isn't kept, so the next post tries again.
    static readonly ConcurrentDictionary<(int Id, string Flavor, string Type), Task<byte[]?>> Drawn = new();

    public static Task<byte[]?> RenderAsync(int id, Flavor flavor, string type = "item")
    {
        if (id <= 0 || Application.Current is null) return Task.FromResult<byte[]?>(null);
        if (Drawn.Count > 32) Drawn.Clear(); // only recent posts need it
        var key = (id, flavor.Key, type);
        var task = Drawn.GetOrAdd(key, _ => DrawAsync(id, flavor, type));
        _ = task.ContinueWith(t => { if (!t.IsCompletedSuccessfully || t.Result is null) Drawn.TryRemove(new(key, t)); }, TaskScheduler.Default);
        return task;
    }

    static async Task<byte[]?> DrawAsync(int id, Flavor flavor, string type)
    {
        if (Application.Current is not { } app) return null;
        var info = await Wowhead.GetAsync(type, id, flavor);
        if (info?.Html is not { Length: > 0 } html) return null;
        var icon = info.Icon.Length > 0 ? await ImageCache.LoadAsync(Wowhead.IconUrl(info.Icon, "large")) : null;
        // Below input and layout, so drawing a picture for a post never makes the window stutter.
        // Only the layout and drawing need the UI thread; the PNG encode of the 2x picture runs on the pool.
        var drawn = await app.Dispatcher.InvokeAsync(() => Draw(html, icon), DispatcherPriority.Background);
        return drawn is null ? null : await Task.Run(() => Encode(drawn));
    }

    // On the UI thread: the tooltip laid out and drawn, frozen.
    internal static BitmapSource? Draw(string html, BitmapSource? icon)
    {
        try
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(2) };
            if (icon is not null)
            {
                row.Children.Add(new Border
                {
                    Width = 52, Height = 52, CornerRadius = new CornerRadius(5), Margin = new Thickness(0, 0, 6, 0),
                    VerticalAlignment = VerticalAlignment.Top, BorderThickness = new Thickness(2),
                    BorderBrush = ClassColors.Hex(0x3A3A3A),
                    Background = new ImageBrush(icon) { Stretch = Stretch.UniformToFill },
                });
            }
            var tip = new WowTooltip { Html = html, VerticalAlignment = VerticalAlignment.Top };
            tip.Build();
            row.Children.Add(tip);
            return ImageRender.Render(row, new Size(double.PositiveInfinity, double.PositiveInfinity), Scale);
        }
        catch (Exception ex)
        {
            Log.Warn("Couldn't draw the item picture, posting without it: " + ex.Message);
            return null;
        }
    }

    // Any thread.
    internal static byte[]? Encode(BitmapSource drawn)
    {
        try { return ImageRender.Png(drawn); }
        catch (Exception ex)
        {
            Log.Warn("Couldn't draw the item picture, posting without it: " + ex.Message);
            return null;
        }
    }
}
