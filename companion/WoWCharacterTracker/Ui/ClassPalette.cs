namespace WoWCharacterTracker.Ui;

// A class's color as the accent of any look (the Class colors switch, on top of the picked look). The game's own colors don't all work
// there: white words can't be read on Priest white or Rogue yellow, and Shaman and Death Knight are too
// dark to read on the cards. So fills are darkened and words lightened just enough. The second accent
// (tabs, chips, bars) is the class's too, so nothing of the look's own colors is left beside it. The
// backgrounds stay the look's, and so does everything that means something (item qualities, green,
// red). Plain strings, so tests can check every class without WPF.
static class ClassPalette
{
    const double FillContrast = 4.6, TextContrast = 5.5; // WCAG AA asks 4.5 for text

    // Fills start from these instead of the game's color: gold keeps its hue when darkened (pale
    // yellow turns olive), and white has none to keep, so it gets a cool grey.
    static readonly Dictionary<string, int> FillFrom = new(StringComparer.OrdinalIgnoreCase) { ["ROGUE"] = 0xE8C21A, ["PRIEST"] = 0xA9B8CC };

    // The look with the class's accents, or the look as it is for an unknown class.
    public static Theme.Palette For(string classFile, Theme.Palette p)
    {
        if (GameColors.Class(classFile) is not int color) return p;
        var from = FillFrom.GetValueOrDefault(classFile, color);
        var fill = Until(from, 0x000000, c => Contrast(c, 0xFFFFFF) >= FillContrast);
        // The lightest background a word sits on is the card header.
        var header = Rgb(p.CardHeader);
        var text = Until(color, 0xFFFFFF, c => Contrast(c, header) >= TextContrast);
        string accent = GameColors.Hex(fill), hover = GameColors.Hex(Mix(fill, from, 0.35)),
            words = GameColors.Hex(text), bright = GameColors.Hex(Mix(text, 0xFFFFFF, 0.75));
        return p with
        {
            Accent = accent, AccentHover = hover, AccentText = words, AccentTextBright = bright,
            Second = accent, SecondMid = hover, SecondLight = words, SecondText = GameColors.Hex(Mix(text, 0xFFFFFF, 0.35)),
            SecondTextBright = bright, SecondDeep = GameColors.Hex(Mix(fill, 0x000000, 0.35)),
        };
    }

    // color, mixed towards the other in small steps until it's good.
    static int Until(int color, int towards, Func<int, bool> good)
    {
        for (var step = 0; step < 50; step++)
            if (Mix(color, towards, step / 50.0) is var c && good(c)) return c;
        return towards;
    }

    static int Mix(int a, int b, double part)
    {
        int Channel(int shift) => (int)Math.Round((a >> shift & 0xFF) * (1 - part) + (b >> shift & 0xFF) * part);
        return Channel(16) << 16 | Channel(8) << 8 | Channel(0);
    }

    static int Rgb(string hex) => Convert.ToInt32(hex[1..], 16);

    // WCAG contrast ratio.
    static double Contrast(int a, int b)
    {
        static double Luminance(int rgb)
        {
            double Channel(int shift) => (rgb >> shift & 0xFF) / 255.0 is var s && s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
            return 0.2126 * Channel(16) + 0.7152 * Channel(8) + 0.0722 * Channel(0);
        }
        var (la, lb) = (Luminance(a), Luminance(b));
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }
}
