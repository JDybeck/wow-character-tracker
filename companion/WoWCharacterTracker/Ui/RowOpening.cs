using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace WoWCharacterTracker.Ui;

// Keeps a clicked row in sight while it opens (RowOpening.On on the list's rows). The list itself scrolled
// to a focused row before its details had their height, so a character far down the list opened with its
// name out of view. Here the row stays where it was clicked, and moves up only as far as its details need,
// never past the top. Motion.Reveal, which unfolds the details, calls Follow for every step.
static class RowOpening
{
    public static readonly DependencyProperty OnProperty = DependencyProperty.RegisterAttached("On", typeof(bool), typeof(RowOpening),
        new PropertyMetadata(false, (d, e) => { if (d is ListBoxItem row && (bool)e.NewValue) Watch(row); }));
    public static void SetOn(DependencyObject d, bool value) => d.SetValue(OnProperty, value);
    public static bool GetOn(DependencyObject d) => (bool)d.GetValue(OnProperty);

    static ListBoxItem? clicked;  // until its details are there
    static ListBoxItem? focusing; // while the click itself is handled
    static double clickedAt;      // its place in the list's view then

    static void Watch(ListBoxItem row)
    {
        row.PreviewMouseLeftButtonDown += (_, _) =>
        {
            clicked = null;
            if (row.IsSelected || ScrollOf(row) is not { } scroll) return;
            clicked = focusing = row;
            clickedAt = Top(row, scroll);
            row.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => focusing = null);
        };
        row.RequestBringIntoView += (_, e) => { if (focusing == row && e.TargetObject == row) e.Handled = true; };
    }

    // Whether a click is opening a row right now (its details are being made).
    public static bool Clicked => clicked is not null;

    // For the details of a row that was just clicked: what keeps that row in its place. Null for any other
    // (opened from Home, by a key, or scrolled back into view).
    public static Action? Follow(DependencyObject details)
    {
        if (clicked is not { } row || !row.IsAncestorOf(details) || ScrollOf(row) is not { } scroll) return null;
        clicked = null;
        var from = clickedAt;
        return () =>
        {
            if (!row.IsLoaded) return;
            row.UpdateLayout();
            if (!scroll.IsAncestorOf(row)) return;
            scroll.ScrollToVerticalOffset(scroll.VerticalOffset + Top(row, scroll) - Place(from, row.ActualHeight, scroll.ViewportHeight));
        };
    }

    // Where the row's top belongs: where it was clicked, or higher when it doesn't fit below there.
    public static double Place(double clickedAt, double height, double view) => Math.Min(clickedAt, Math.Max(0, view - height));

    static double Top(ListBoxItem row, ScrollViewer scroll) => row.TranslatePoint(new Point(0, 0), scroll).Y;

    static ScrollViewer? ScrollOf(DependencyObject row)
    {
        var d = row;
        while (d is not null and not ScrollViewer) d = VisualTreeHelper.GetParent(d);
        return d as ScrollViewer;
    }
}
