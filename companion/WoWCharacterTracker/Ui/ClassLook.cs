using System.Collections.Concurrent;
using System.Windows;
using System.Windows.Media;

namespace WoWCharacterTracker.Ui;

// Whether Class colors is on (the switch under the color theme): then each character's row, its opened details and Home's
// card also take that character's own class color, and rows and the card its race crest. Views bind to On (Templates.xaml,
// CharacterRowView, HomePage); ui:ClassLook.Of gives everything inside an element one class's accents.
sealed class ClassLook : Observable
{
    public static ClassLook Current { get; } = new();

    bool on;
    public bool On { get => on; private set => Set(ref on, value); }

    static readonly ConcurrentDictionary<string, Brush> Glows = new(StringComparer.OrdinalIgnoreCase), TopGlows = new(StringComparer.OrdinalIgnoreCase);

    // The class's color fading out from the left edge; frozen and shared, one per class.
    public static Brush Glow(string classFile) => Glows.GetOrAdd(classFile, c => Fade(c, new Point(0.55, 0)));

    // The same from the top edge down, for the opened details.
    public static Brush TopGlow(string classFile) => TopGlows.GetOrAdd(classFile, c => Fade(c, new Point(0, 1)));

    static LinearGradientBrush Fade(string classFile, Point end)
    {
        var color = ClassColors.For(classFile);
        color.A = 0x2E;
        var clear = color;
        clear.A = 0;
        var brush = new LinearGradientBrush(color, clear, new Point(0, 0), end);
        brush.Freeze();
        return brush;
    }

    // The look under the class colors (null: they're off), and each class's brushes on it, made when
    // first needed. Theme.Apply sets it; the elements with an Of then take their new brushes.
    Theme.Palette? look;
    readonly Dictionary<string, ResourceDictionary> brushes = new(StringComparer.OrdinalIgnoreCase);
    event Action? LookChanged;

    public void Use(Theme.Palette? palette)
    {
        On = palette is not null;
        if (palette == look) return;
        look = palette;
        brushes.Clear();
        LookChanged?.Invoke();
    }

    // The theme's brushes with this class's accents, or null for an unknown class or with Class colors off.
    ResourceDictionary? BrushesFor(string? classFile)
    {
        if (look is null || classFile is null || GameColors.Class(classFile) is null) return null;
        if (brushes.TryGetValue(classFile, out var made)) return made;
        var dict = new ResourceDictionary();
        foreach (var (name, hex, alpha) in Theme.Brushes(ClassPalette.For(classFile, look)))
        {
            var brush = new SolidColorBrush(Theme.ColorOf(hex, alpha));
            brush.Freeze();
            dict[name] = brush;
        }
        return brushes[classFile] = dict;
    }

    // ui:ClassLook.Of="{Binding ClassFile}": the element and all in it use that class's accents instead of
    // the theme's (which follow the character you play), while Class colors is on.
    public static readonly DependencyProperty OfProperty = DependencyProperty.RegisterAttached("Of", typeof(string), typeof(ClassLook), new PropertyMetadata(null, OnOfChanged));
    public static string? GetOf(DependencyObject o) => (string?)o.GetValue(OfProperty);
    public static void SetOf(DependencyObject o, string? value) => o.SetValue(OfProperty, value);

    // The element's own listener for a changed look, there while it's loaded (so a closed one can go away).
    static readonly DependencyProperty ListenerProperty = DependencyProperty.RegisterAttached("Listener", typeof(Action), typeof(ClassLook));

    static void OnOfChanged(DependencyObject o, DependencyPropertyChangedEventArgs e)
    {
        if (o is not FrameworkElement element) return;
        if (element.GetValue(ListenerProperty) is null)
        {
            Action listener = () => Paint(element);
            element.SetValue(ListenerProperty, listener);
            // Loaded can come twice without an Unloaded between.
            element.Loaded += (_, _) => { Current.LookChanged -= listener; Current.LookChanged += listener; Paint(element); };
            element.Unloaded += (_, _) => Current.LookChanged -= listener;
        }
        Paint(element);
    }

    static void Paint(FrameworkElement element)
    {
        var own = Current.BrushesFor(GetOf(element));
        var merged = element.Resources.MergedDictionaries;
        if (own is null ? merged.Count == 0 : merged.Count == 1 && merged[0] == own) return;
        if (own is null) merged.Clear();
        else if (merged.Count == 0) merged.Add(own);
        else merged[0] = own;
    }
}
