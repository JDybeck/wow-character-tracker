using System.Windows;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace WoWCharacterTracker.Ui;

// A setting the header's search can take you to: ui:Spot.Key="class-colors" in a page's XAML names it, and
// SearchTopic.Spot asks for it. Show scrolls to it, puts the keyboard there and rings it for a moment.
static class Spot
{
    public static readonly DependencyProperty KeyProperty = DependencyProperty.RegisterAttached("Key", typeof(string), typeof(Spot), new PropertyMetadata(""));
    public static void SetKey(DependencyObject d, string value) => d.SetValue(KeyProperty, value);
    public static string GetKey(DependencyObject d) => (string)d.GetValue(KeyProperty);

    // Call it once the page is laid out. A setting that's hidden right now (the overlay's, while it's off)
    // shows the closest visible spot around it instead, or just the page when there's none.
    public static void Show(DependencyObject root, string key)
    {
        var found = Find(root, key).ToList();
        if ((found.FirstOrDefault(e => e.IsVisible) ?? found.Select(VisibleAround).FirstOrDefault(e => e is not null)) is not { } spot) return;
        // The keyboard first: focus scrolls too, only as far as the control itself.
        if (!spot.Focus()) spot.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
        // Some room around it, and the top of one that's taller than the page.
        spot.BringIntoView(new Rect(0, -40, spot.ActualWidth, Math.Min(spot.ActualHeight, 300) + 100));
        SpotRing.Around(spot);
    }

    static IEnumerable<FrameworkElement> Find(DependencyObject parent, string key)
    {
        if (parent is LazyPage { IsVisible: false }) yield break; // another page
        if (parent is FrameworkElement el && GetKey(el) == key) yield return el;
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            foreach (var found in Find(VisualTreeHelper.GetChild(parent, i), key)) yield return found;
    }

    static FrameworkElement? VisibleAround(FrameworkElement hidden)
    {
        for (var d = VisualTreeHelper.GetParent(hidden); d is not null; d = VisualTreeHelper.GetParent(d))
            if (d is FrameworkElement { IsVisible: true } el && GetKey(el).Length > 0) return el;
        return null;
    }
}

// The ring around the setting that was searched for: there for two seconds, then it fades. It scrolls
// with the page and takes no clicks. One at a time.
sealed class SpotRing : Adorner
{
    static SpotRing? shown;
    readonly AdornerLayer layer;
    readonly Pen pen;

    SpotRing(FrameworkElement spot, AdornerLayer layer) : base(spot)
    {
        this.layer = layer;
        pen = new Pen(spot.TryFindResource("FocusRing") as Brush ?? Brushes.White, 2);
        IsHitTestVisible = false;
    }

    public static void Around(FrameworkElement spot)
    {
        shown?.Remove();
        if (AdornerLayer.GetAdornerLayer(spot) is not { } layer) return;
        var ring = shown = new SpotRing(spot, layer);
        layer.Add(ring);
        var wait = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        wait.Tick += (_, _) => { wait.Stop(); ring.Leave(); };
        wait.Start();
    }

    void Leave()
    {
        if (!Motion.On) { Remove(); return; }
        var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(400));
        fade.Completed += (_, _) => Remove();
        BeginAnimation(OpacityProperty, fade);
    }

    void Remove()
    {
        layer.Remove(this);
        if (shown == this) shown = null;
    }

    protected override void OnRender(DrawingContext dc)
    {
        var box = new Rect(AdornedElement.RenderSize);
        box.Inflate(7, 5);
        dc.DrawRoundedRectangle(null, pen, box, 8, 8);
    }
}
