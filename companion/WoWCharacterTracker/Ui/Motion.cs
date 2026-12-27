using System.ComponentModel;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace WoWCharacterTracker.Ui;

// The app's animations, as attached properties, all switched off by On (Settings, Animations, and
// Windows' own Animation effects):
//   Motion.Reveal="True"      unfolds the element when a click makes it appear (character details,
//                             with RowOpening): its height grows from 0 while it fades in. The content inside keeps its measured
//                             size, so only the frame's height changes each frame, not the content's layout.
//   Motion.Size="112"         a square element's width and height: a change grows or shrinks it
//                             there (a character's picture, when its row opens or closes).
//   Motion.High="240"         the same for its height alone (the race crest behind them).
//   Motion.FadeIn="True"      fades and slides the element in a little when it appears (details tabs);
//                             Motion.Pop(el) does the same on demand (the tour's card).
//   Motion.SlideGroup / SlideIndex
//                             slides the element in from the side when its Visibility turns Visible,
//                             from the right when its index is higher than the last one shown in the
//                             same group (pages: Characters, Items...; game tabs: Retail, Forever).
// Opacity and render transforms don't redo layout, so the slides and fades are cheap.
static class Motion
{
    public static bool Enabled { get; set; } = true;

    // Off in the app (Settings, Animations) or in Windows (Accessibility, Visual effects, Animation
    // effects): people who turned animations off there get none here either. WPF keeps the Windows
    // value and updates it when the setting changes, so reading it per animation is cheap.
    public static bool On => Enabled && SystemParameters.ClientAreaAnimation;

    // A list refresh (a sync rebuilds the character rows) shouldn't replay the unfold and fades on
    // what's already open, so they stay still for a moment after one. Only the user's clicks animate.
    static DateTime quietUntil;
    public static void Quiet() => quietUntil = DateTime.UtcNow.AddMilliseconds(400);
    static bool Animating => On && DateTime.UtcNow >= quietUntil;

    // 150 ms at most: longer slides (they were 220 and 280 ms) feel like waiting for the app.
    static readonly Duration Quick = TimeSpan.FromMilliseconds(150);
    static readonly TimeSpan Unfold = TimeSpan.FromMilliseconds(150);
    static IEasingFunction Ease => new CubicEase { EasingMode = EasingMode.EaseOut };

    // --- Steps ---

    // The unfold and the growing pictures go by the frames shown, not by the clock: opening a character takes
    // up to 200 ms the first time, and WPF's own animations were over before their first frame was drawn.
    sealed class Run(FrameworkElement el, DependencyProperty side, Action<double> step)
    {
        public readonly FrameworkElement El = el;
        public readonly DependencyProperty Side = side;
        public readonly Action<double> Step = step;
        public double Done;
    }
    static readonly List<Run> Runs = [];
    static readonly TimeSpan LongestStep = TimeSpan.FromMilliseconds(20); // however slow a frame is, so there are always a few
    static TimeSpan lastFrame;

    static void Start(FrameworkElement el, DependencyProperty side, Action<double> step)
    {
        Stop(el, side);
        if (Runs.Count == 0)
        {
            lastFrame = TimeSpan.MaxValue;
            CompositionTarget.Rendering += NextFrame;
        }
        Runs.Add(new Run(el, side, step));
    }

    static void Stop(FrameworkElement el, DependencyProperty side) => Runs.RemoveAll(r => r.El == el && r.Side == side);

    static void NextFrame(object? sender, EventArgs e)
    {
        var now = ((RenderingEventArgs)e).RenderingTime;
        if (now == lastFrame) return; // the same frame again
        var passed = now - lastFrame;
        lastFrame = now;
        if (passed < TimeSpan.Zero) return; // the first frame: from here on
        if (passed > LongestStep) passed = LongestStep;
        foreach (var run in Runs.ToList())
        {
            run.Done = run.El.IsLoaded ? Math.Min(1, run.Done + passed / Unfold) : 1;
            if (run.Done >= 1) Runs.Remove(run);
            run.Step(1 - Math.Pow(1 - run.Done, 3)); // eases out
        }
        if (Runs.Count == 0) CompositionTarget.Rendering -= NextFrame;
    }

    // --- Reveal (unfold) ---

    public static readonly DependencyProperty RevealProperty = DependencyProperty.RegisterAttached("Reveal", typeof(bool), typeof(Motion),
        new PropertyMetadata(false, (d, e) =>
        {
            if (d is not FrameworkElement el || !(bool)e.NewValue) return;
            if (Animating && RowOpening.Clicked) el.Height = el.Opacity = 0; // from the start, or it shows whole for a frame
            el.Loaded += RevealOnLoaded;
        }));
    public static void SetReveal(DependencyObject d, bool value) => d.SetValue(RevealProperty, value);
    public static bool GetReveal(DependencyObject d) => (bool)d.GetValue(RevealProperty);

    static void RevealOnLoaded(object sender, RoutedEventArgs e)
    {
        var el = (FrameworkElement)sender;
        var follow = RowOpening.Follow(el);
        if (el.Height != 0)
        {
            follow?.Invoke(1);
            return;
        }
        el.Height = double.NaN;
        el.Measure(new Size(el.ActualWidth + el.Margin.Left + el.Margin.Right, double.PositiveInfinity));
        var full = el.DesiredSize.Height - el.Margin.Top - el.Margin.Bottom;
        el.Height = 0;
        el.ClipToBounds = true;
        Start(el, FrameworkElement.HeightProperty, at =>
        {
            // Back to its natural height afterwards, so it follows its content again (icons arriving...).
            el.Height = at < 1 ? full * at : double.NaN;
            el.Opacity = at;
            if (at >= 1) el.ClipToBounds = false;
            follow?.Invoke(at);
        });
    }

    // --- Size (grow, shrink) ---

    public static readonly DependencyProperty SizeProperty = DependencyProperty.RegisterAttached("Size", typeof(double), typeof(Motion),
        new PropertyMetadata(double.NaN, (d, e) => { if (d is FrameworkElement el) Resize(el, (double)e.NewValue); }));
    public static void SetSize(DependencyObject d, double value) => d.SetValue(SizeProperty, value);
    public static double GetSize(DependencyObject d) => (double)d.GetValue(SizeProperty);

    public static readonly DependencyProperty HighProperty = DependencyProperty.RegisterAttached("High", typeof(double), typeof(Motion),
        new PropertyMetadata(double.NaN, (d, e) => { if (d is FrameworkElement el) Resize(el, FrameworkElement.HeightProperty, el.ActualHeight, (double)e.NewValue); }));
    public static void SetHigh(DependencyObject d, double value) => d.SetValue(HighProperty, value);
    public static double GetHigh(DependencyObject d) => (double)d.GetValue(HighProperty);

    static void Resize(FrameworkElement el, double size)
    {
        var from = el.ActualWidth;
        Resize(el, FrameworkElement.WidthProperty, from, size);
        Resize(el, FrameworkElement.HeightProperty, from, size);
    }

    static void Resize(FrameworkElement el, DependencyProperty side, double from, double size)
    {
        if (el.IsLoaded && Animating && from > 0) Start(el, side, at => el.SetValue(side, from + (size - from) * at));
        else
        {
            Stop(el, side);
            el.SetValue(side, size);
        }
    }

    // --- FadeIn ---

    public static readonly DependencyProperty FadeInProperty = DependencyProperty.RegisterAttached("FadeIn", typeof(bool), typeof(Motion),
        new PropertyMetadata(false, (d, e) => { if (d is FrameworkElement el && (bool)e.NewValue) el.Loaded += FadeOnLoaded; }));
    public static void SetFadeIn(DependencyObject d, bool value) => d.SetValue(FadeInProperty, value);
    public static bool GetFadeIn(DependencyObject d) => (bool)d.GetValue(FadeInProperty);

    static void FadeOnLoaded(object sender, RoutedEventArgs e) => Pop((FrameworkElement)sender);

    // The same fade and small slide, on demand (the tour's card on each step).
    public static void Pop(FrameworkElement el)
    {
        if (!Animating) return;
        var move = Translate(el);
        move.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-6, 0, Quick) { EasingFunction = Ease });
        el.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, Quick));
    }

    // --- Slide (pages, game tabs) ---

    public static readonly DependencyProperty SlideGroupProperty = DependencyProperty.RegisterAttached("SlideGroup", typeof(string), typeof(Motion),
        new PropertyMetadata(null, (d, e) => Watch(d)));
    public static void SetSlideGroup(DependencyObject d, string value) => d.SetValue(SlideGroupProperty, value);
    public static string GetSlideGroup(DependencyObject d) => (string)d.GetValue(SlideGroupProperty);

    public static readonly DependencyProperty SlideIndexProperty = DependencyProperty.RegisterAttached("SlideIndex", typeof(int), typeof(Motion),
        new PropertyMetadata(0));
    public static void SetSlideIndex(DependencyObject d, int value) => d.SetValue(SlideIndexProperty, value);
    public static int GetSlideIndex(DependencyObject d) => (int)d.GetValue(SlideIndexProperty);

    // The index last shown per group, to slide the right way.
    static readonly Dictionary<string, int> Shown = [];
    static readonly DependencyPropertyDescriptor VisibilityWatch = DependencyPropertyDescriptor.FromProperty(UIElement.VisibilityProperty, typeof(UIElement));

    static void Watch(DependencyObject d)
    {
        if (d is not FrameworkElement el) return;
        // Only this element's own Visibility counts (not a parent's), so a page doesn't also slide
        // when its whole game tab is switched.
        VisibilityWatch.AddValueChanged(el, (_, _) => { if (el.Visibility == Visibility.Visible) Slide(el); });
        if (el.Visibility == Visibility.Visible) el.Loaded += (_, _) => Shown.TryAdd(GetSlideGroup(el), GetSlideIndex(el));
    }

    static void Slide(FrameworkElement el)
    {
        var group = GetSlideGroup(el);
        var index = GetSlideIndex(el);
        var from = Shown.TryGetValue(group, out var last) ? Math.Sign(index - last) : 0;
        Shown[group] = index;
        if (!On || from == 0) return;
        var move = Translate(el);
        move.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(from * 40, 0, Quick) { EasingFunction = Ease });
        el.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.2, 1, Quick));
    }

    // The element's own TranslateTransform (a new one if it has none, or a frozen one from a style).
    static TranslateTransform Translate(UIElement el)
    {
        if (el.RenderTransform is TranslateTransform { IsFrozen: false } t) return t;
        var fresh = new TranslateTransform();
        el.RenderTransform = fresh;
        return fresh;
    }
}
