using System.Collections.Concurrent;
using System.Windows;
using System.Windows.Media;

namespace WoWCharacterTracker.Ui;

// Whether Class colors is on (the switch under the color theme): then each character's row and Home's card also take that
// character's own class color and race crest. Views bind to On (Templates.xaml, CharacterRowView, HomePage).
sealed class ClassLook : Observable
{
    public static ClassLook Current { get; } = new();

    bool on;
    public bool On { get => on; set => Set(ref on, value); }

    static readonly ConcurrentDictionary<string, Brush> Glows = new(StringComparer.OrdinalIgnoreCase);

    // The class's color fading out from the left edge; frozen and shared, one per class.
    public static Brush Glow(string classFile) => Glows.GetOrAdd(classFile, c =>
    {
        var color = ClassColors.For(c);
        color.A = 0x2E;
        var clear = color;
        clear.A = 0;
        var brush = new LinearGradientBrush(color, clear, new Point(0, 0), new Point(0.55, 0));
        brush.Freeze();
        return brush;
    });
}
