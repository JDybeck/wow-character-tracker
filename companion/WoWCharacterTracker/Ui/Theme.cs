using System.Windows;
using System.Windows.Media;

namespace WoWCharacterTracker.Ui;

// Each game tab has its own look, picked from lore palettes (Config.Themes, per game). Both games
// offer every palette; the defaults differ: Retail follows the current expansion (Midnight),
// Forever is Classic+ (gold).
// The tab's palette lives in its own merged dictionary, filled once. Switching palettes recolors
// those same brushes in place: a brush's new color only redraws what uses it, while swapping or
// re-adding resources makes WPF walk every element of the window (both game tabs' built pages)
// to look their DynamicResources up again, which stalled the window most of a second per tab
// switch. The colors change in one step: fading them redrew the window on every animation frame.
static class Theme
{
    // Background, card, card header, line, then the accent (buttons, checks, frames), its hover,
    // its light and lightest text, then the second accent (chips, webhook list) from strong to lightest.
    public sealed record Palette(string Bg, string Card, string CardHeader, string Line,
        string Accent, string AccentHover, string AccentText, string AccentTextBright,
        string Second, string SecondMid, string SecondLight, string SecondText, string SecondTextBright, string SecondDeep)
    {
        // The keyboard focus ring: the accent's lightest tint, so it belongs to the theme and still
        // stands out: 14:1 or more on every theme's page and cards, 4:1 or more next to its filled
        // accent (an open page's tab). WCAG asks 3:1 (ThemeTests).
        public string FocusRing => AccentTextBright;

        // The second line shade (chip and text box edges, a button's hover): as far past Line as Line
        // is past Card. On the slate default that's #323F55 for Palette.xaml's #334155.
        public string Line2 => Beyond(Card, Line);

        static string Beyond(string from, string to)
        {
            int Channel(string hex, int at) => Convert.ToInt32(hex.Substring(at, 2), 16);
            int Step(int at) => Math.Clamp(2 * Channel(to, at) - Channel(from, at), 0, 255);
            return $"#{Step(1):X2}{Step(3):X2}{Step(5):X2}";
        }
    }

    public sealed record Option(string Key, string Name, string Description, Palette Colors);

    static readonly Option[] RetailOptions =
    [
        new("midnight", "Midnight", "Void violet, the current expansion", new("#07040F", "#0E0A1E", "#150F2A", "#241A3D",
            "#7C3AED", "#8B5CF6", "#C4B5FD", "#EDE9FE",
            "#A21CAF", "#C026D3", "#E879F9", "#F0ABFC", "#FAE8FF", "#581C87")),
        new("arcane", "Void arcane", "Deep indigo, electric arcane blue, mystic purple", new("#05061A", "#0B0D28", "#111437", "#1F2452",
            "#2F5BFF", "#4D78FF", "#A9C1FF", "#E3EBFF",
            "#7E22CE", "#9333EA", "#C084FC", "#D8B4FE", "#F3E8FF", "#3B0764")),
        new("silvermoon", "Silvermoon", "Quel'Thalas crimson and gold", new("#0D0507", "#170A0D", "#200E12", "#3A1A20",
            "#B91C1C", "#DC2626", "#FCA5A5", "#FEE2E2",
            "#B45309", "#D97706", "#FBBF24", "#FCD34D", "#FEF3C7", "#78350F")),
    ];

    static readonly Option[] ForeverOptions =
    [
        new("classic", "Classic gold", "Warm bronze and gold, Classic+", new("#080604", "#120E08", "#19130B", "#2B2216",
            "#B45309", "#D97706", "#FCD34D", "#FEF3C7",
            "#A16207", "#CA8A04", "#FACC15", "#FDE68A", "#FEF9C3", "#713F12")),
        new("wisp", "Forever wisp", "The trailer's blue wisp glow", new("#03080D", "#07121B", "#0B1A26", "#15303F",
            "#0E7490", "#0891B2", "#67E8F9", "#CFFAFE",
            "#1D4ED8", "#2563EB", "#60A5FA", "#93C5FD", "#DBEAFE", "#1E3A8A")),
        new("emerald", "Emerald Dream", "Dreamy greens and teal", new("#030A06", "#08140C", "#0C1D12", "#17331F",
            "#15803D", "#16A34A", "#86EFAC", "#DCFCE7",
            "#0F766E", "#0D9488", "#5EEAD4", "#99F6E4", "#CCFBF1", "#134E4A")),
        new("ember", "Blackrock ember", "Molten orange and red", new("#0A0503", "#140A06", "#1C0F08", "#35190E",
            "#C2410C", "#EA580C", "#FDBA74", "#FFEDD5",
            "#B91C1C", "#DC2626", "#F87171", "#FCA5A5", "#FEE2E2", "#7F1D1D")),
    ];

    // Faction and city looks. Every theme is offered in both games (GroupsFor).
    static readonly Option[] SharedOptions =
    [
        new("alliance", "Alliance", "Stormwind blue and gold", new("#04070F", "#0A1122", "#0F182E", "#1C2A4A",
            "#1D4ED8", "#2563EB", "#93C5FD", "#DBEAFE",
            "#B45309", "#CA8A04", "#FACC15", "#FDE68A", "#FEF9C3", "#713F12")),
        new("horde", "Horde", "Orgrimmar red and black iron", new("#090606", "#120C0B", "#1A1110", "#2E201D",
            "#B91C1C", "#DC2626", "#FCA5A5", "#FEE2E2",
            "#57534E", "#78716C", "#A8A29E", "#D6D3D1", "#F5F5F4", "#292524")),
        new("darnassus", "Darnassus", "Night elf moonlight, indigo and moonwell teal", new("#05060F", "#0B0D1C", "#111428", "#222645",
            "#4F46E5", "#6366F1", "#A5B4FC", "#E0E7FF",
            "#0F766E", "#0D9488", "#5EEAD4", "#99F6E4", "#CCFBF1", "#134E4A")),
        new("undercity", "Undercity", "Plague green and Forsaken purple", new("#060805", "#0D110B", "#131910", "#232D1D",
            "#4D7C0F", "#65A30D", "#BEF264", "#ECFCCB",
            "#6B21A8", "#7E22CE", "#C084FC", "#D8B4FE", "#F3E8FF", "#3B0764")),
        new("icecrown", "Icecrown", "The Lich King's frost and saronite silver", new("#04080C", "#0A121A", "#0F1A24", "#1E3244",
            "#0369A1", "#0284C7", "#7DD3FC", "#E0F2FE",
            "#475569", "#64748B", "#CBD5E1", "#E2E8F0", "#F8FAFC", "#1E293B")),
    ];

    public sealed record Group(string Title, IReadOnlyList<Option> Options);

    // The picker's groups: this game's own looks (the first is its default), the faction and city
    // looks, then the other game's.
    public static IReadOnlyList<Group> GroupsFor(Flavor flavor)
    {
        var (own, other) = flavor == Flavors.Retail ? (RetailOptions, ForeverOptions) : (ForeverOptions, RetailOptions);
        var otherName = flavor == Flavors.Retail ? Flavors.Forever.Name : Flavors.Retail.Name;
        return [new($"{flavor.Name} looks", own), new("Factions and cities", SharedOptions), new($"{otherName} looks", other)];
    }

    public static IReadOnlyList<Option> OptionsFor(Flavor flavor) => GroupsFor(flavor).SelectMany(g => g.Options).ToList();

    // The picked option, or the game's default (the first) for an unknown or missing key.
    public static Option Find(Flavor flavor, string? key) =>
        OptionsFor(flavor).FirstOrDefault(o => o.Key == key) ?? OptionsFor(flavor)[0];

    public static Color ColorOf(string hex, byte alpha = 0xFF)
    {
        var c = (Color)ColorConverter.ConvertFromString(hex);
        c.A = alpha;
        return c;
    }

    // Every brush a palette sets (Palette.xaml's key, the color, its alpha), RowBg's gradient aside.
    // Plain strings, so tests can check every theme's colors without WPF.
    public static IEnumerable<(string Key, string Hex, byte Alpha)> Brushes(Palette p) =>
    [
        ("Bg", p.Bg, 0xFF), ("Card", p.Card, 0xFF), ("CardHeader", p.CardHeader, 0xFF),
        ("Line", p.Line, 0xFF), ("LineSoft", p.Line, 0x80), ("Hover", p.Line, 0x4D), ("Selected", p.Line, 0x99),
        ("Line2", p.Line2, 0xFF), ("Line2Soft", p.Line2, 0x80), ("Raised", p.Line, 0xCC), ("HeaderSoft", p.CardHeader, 0x66),
        ("Blue", p.Accent, 0xFF), ("BlueHover", p.AccentHover, 0xFF), ("BlueSoft", p.Accent, 0x33), ("BlueLine", p.AccentHover, 0x80),
        ("BlueBadge", p.Accent, 0x26), ("BlueBadgeLine", p.Accent, 0x80),
        ("BlueText", p.AccentText, 0xFF), ("BlueTextBright", p.AccentTextBright, 0xFF), ("FocusRing", p.FocusRing, 0xFF),
        ("IndigoStrong", p.Second, 0xFF), ("IndigoMid", p.SecondMid, 0xFF), ("Indigo", p.SecondLight, 0xFF),
        ("IndigoChip", p.SecondMid, 0x33), ("IndigoLine", p.SecondMid, 0x80), ("IndigoLineSoft", p.SecondMid, 0x4D),
        ("IndigoText", p.SecondText, 0xFF), ("IndigoTextBright", p.SecondTextBright, 0xFF),
        ("IndigoSoft", p.SecondDeep, 0x33), ("IndigoPanel", p.SecondDeep, 0x33),
        // The framed character rows: an accent edge, stronger on hover and when open.
        ("Frame", p.Accent, 0x8C), ("FrameStrong", p.AccentHover, 0xE6),
    ];

    static ResourceDictionary? current;

    // classFile: with Class colors on, the class the accent takes (ClassPalette; "" when no character is
    // known yet). null: off, the look as it is.
    public static void Apply(Flavor flavor, string? key, string? classFile = null)
    {
        var p = Find(flavor, key).Colors;
        ClassLook.Current.Use(classFile is null ? null : p);
        if (classFile is not null) p = ClassPalette.For(classFile, p);
        // Recolor the brushes already in use, unless something froze one (a frozen brush can't
        // change): then a fresh dictionary goes in whole, one walk as before.
        var recolor = current is not null && current.Values.Cast<object>().All(v => v is Freezable { IsFrozen: false });
        var dict = recolor ? current! : new ResourceDictionary();
        foreach (var (name, hex, alpha) in Brushes(p)) Set(name, hex, alpha);
        // The framed character rows: over a soft top-to-bottom shade of the card colors.
        Color top = ColorOf(p.CardHeader), bottom = ColorOf(p.Card);
        if (recolor && dict["RowBg"] is LinearGradientBrush { GradientStops: [{ IsFrozen: false } a, { IsFrozen: false } b] })
        {
            a.Color = top;
            b.Color = bottom;
        }
        else dict["RowBg"] = new LinearGradientBrush(top, bottom, 90);

        if (dict == current) return;
        var merged = Application.Current.Resources.MergedDictionaries;
        if (current is not null && merged.IndexOf(current) is var i and >= 0) merged[i] = dict;
        else merged.Add(dict); // last, so it wins over Palette.xaml's defaults
        current = dict;

        // Left unfrozen so the next palette can recolor them.
        void Set(string name, string hex, byte alpha = 0xFF)
        {
            var color = ColorOf(hex, alpha);
            if (recolor && dict[name] is SolidColorBrush brush) brush.Color = color;
            else dict[name] = new SolidColorBrush(color);
        }
    }
}
