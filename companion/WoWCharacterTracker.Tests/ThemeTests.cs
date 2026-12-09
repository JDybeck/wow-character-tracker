using System.Xml;
using System.Xml.Linq;
using WoWCharacterTracker.Ui;

namespace WoWCharacterTracker.Tests;

public class ThemeTests
{
    [Fact]
    public void Unknown_or_missing_theme_falls_back_to_the_games_default()
    {
        Assert.Equal("midnight", Theme.Find(Flavors.Retail, null).Key);
        Assert.Equal("classic", Theme.Find(Flavors.Forever, "no-such-theme").Key);
    }

    // Every theme in both games, the game's own first, so saved picks of either game keep working.
    [Fact]
    public void Every_theme_is_offered_in_both_games()
    {
        var retail = Theme.OptionsFor(Flavors.Retail).Select(o => o.Key).ToList();
        var forever = Theme.OptionsFor(Flavors.Forever).Select(o => o.Key).ToList();
        Assert.Equal(retail.Order(), forever.Order());
        foreach (var key in new[] { "midnight", "arcane", "silvermoon", "classic", "wisp", "emerald", "ember", "alliance", "horde", "darnassus", "undercity", "icecrown" })
        {
            Assert.Equal(key, Theme.Find(Flavors.Retail, key).Key);
            Assert.Equal(key, Theme.Find(Flavors.Forever, key).Key);
        }
        Assert.Equal(["midnight", "arcane", "silvermoon"], retail.Take(3));
        Assert.Equal(["classic", "wisp", "emerald", "ember"], forever.Take(4));
    }

    [Fact]
    public void Theme_keys_are_unique_per_game()
    {
        foreach (var flavor in new[] { Flavors.Retail, Flavors.Forever })
        {
            var keys = Theme.OptionsFor(flavor).Select(o => o.Key).ToList();
            Assert.Equal(keys.Count, keys.Distinct().Count());
        }
    }

    // The keyboard focus ring needs 3:1 against what it sits on (WCAG 1.4.11): the page, a card, and
    // a filled accent (the open page's tab, a primary button). Palette.xaml's default and every theme.
    [Fact]
    public void Focus_ring_stands_out_on_every_theme()
    {
        var palette = AppXaml.Load("Themes/Palette.xaml").Doc;
        string Brush(string key) => (string)palette.Descendants(AppXaml.Wpf + "SolidColorBrush").Single(b => (string?)b.Attribute(AppXaml.X + "Key") == key).Attribute("Color")!;
        var ring = Brush("FocusRing");
        Assert.True(Contrast(ring, Brush("Bg")) >= 3, "on the default page");
        Assert.True(Contrast(ring, Brush("Card")) >= 3, "on the default card");
        Assert.True(Contrast(ring, Brush("Blue")) >= 3, "on the default accent");

        foreach (var o in Theme.OptionsFor(Flavors.Retail))
        {
            var p = o.Colors;
            Assert.True(Contrast(p.FocusRing, p.Bg) >= 3, $"{o.Key}: on the page");
            Assert.True(Contrast(p.FocusRing, p.Card) >= 3, $"{o.Key}: on a card");
            Assert.True(Contrast(p.FocusRing, p.CardHeader) >= 3, $"{o.Key}: on a card header");
            Assert.True(Contrast(p.FocusRing, p.Accent) >= 3, $"{o.Key}: on the accent");
        }
    }

    // Every pressable control's look shows where keyboard focus is (a ring on ui:FocusCue.Shown,
    // which is keyboard focus that came from the keyboard), and turns off WPF's dotted rectangle, which
    // is black on these dark pages and so can't be seen. Controls that never take focus are left out.
    [Fact]
    public void Every_pressable_control_shows_keyboard_focus()
    {
        var missing = new List<string>();
        foreach (var (file, doc) in AppXaml.All())
            foreach (var template in doc.Descendants(AppXaml.Wpf + "ControlTemplate"))
            {
                if ((string?)template.Attribute("TargetType") is not ("Button" or "ToggleButton" or "RadioButton" or "CheckBox" or "ButtonBase" or "ListBoxItem")) continue;
                var owner = AppXaml.Owner(template);
                if (owner is null || AppXaml.Sets(owner, "Focusable", "False")) continue;
                var ring = template.Element(AppXaml.Wpf + "ControlTemplate.Triggers")?.Descendants()
                    .Any(t => t.Name.LocalName is "Trigger" or "Condition" && (string?)t.Attribute("Property") == "ui:FocusCue.Shown") ?? false;
                if (!ring) missing.Add($"{file}:{AppXaml.Line(template)} has no focus ring");
                if (!AppXaml.Sets(owner, "FocusVisualStyle", "{x:Null}")) missing.Add($"{file}:{AppXaml.Line(owner)} keeps the dotted focus rectangle");
            }
        Assert.True(missing.Count == 0, string.Join(Environment.NewLine, missing));
    }

    // WPF names a button or checkbox for UI Automation from its content only when that is text (a
    // string or one TextBlock). A glyph would be read as the icon font's private character, and a
    // panel (icon and label, a card) gives no name at all, so Narrator says just "button". Those
    // need a name; a glyph-only one also needs a tooltip, as a sighted user can't read it either.
    [Fact]
    public void Buttons_have_a_screen_reader_name_and_icon_buttons_a_tooltip()
    {
        var missing = new List<string>();
        foreach (var (file, doc) in AppXaml.All())
            foreach (var button in doc.Descendants().Where(e => e.Name.Namespace == AppXaml.Wpf && e.Name.LocalName is "Button" or "ToggleButton" or "RadioButton" or "CheckBox"))
            {
                if (AppXaml.ContentIsText(button)) continue;
                if (button.Attribute("AutomationProperties.Name") is null && button.Attribute("AutomationProperties.LabeledBy") is null)
                    missing.Add($"{file}:{AppXaml.Line(button)} has no AutomationProperties.Name");
                if (AppXaml.IsIconOnly(button) && button.Attribute("ToolTip") is null && button.Element(AppXaml.Wpf + button.Name.LocalName + ".ToolTip") is null)
                    missing.Add($"{file}:{AppXaml.Line(button)} has no ToolTip");
            }
        Assert.True(missing.Count == 0, string.Join(Environment.NewLine, missing));
    }

    // The grey text inside a box isn't its name to a screen reader, and neither is the tooltip.
    [Fact]
    public void Text_boxes_have_a_name()
    {
        var missing = AppXaml.All()
            .SelectMany(x => x.Doc.Descendants(AppXaml.Wpf + "TextBox")
                .Where(b => b.Attribute("AutomationProperties.Name") is null && b.Attribute("AutomationProperties.LabeledBy") is null)
                .Select(b => $"{x.File}:{AppXaml.Line(b)}"))
            .ToList();
        Assert.True(missing.Count == 0, string.Join(Environment.NewLine, missing));
    }

    // Sorting a list and opening a character's recipes are things to do, so the keyboard reaches them.
    [Fact]
    public void Sort_headers_and_profession_lines_take_keyboard_focus()
    {
        var controls = AppXaml.Load("Themes/Controls.xaml").Doc;
        var sortHeader = controls.Descendants(AppXaml.Wpf + "Style").Single(s => (string?)s.Attribute(AppXaml.X + "Key") == "SortHeader");
        Assert.False(AppXaml.Sets(sortHeader, "Focusable", "False"));

        var templates = AppXaml.Load("Themes/Templates.xaml").Doc;
        foreach (var key in new[] { "ProfessionChipTemplate", "ProfessionBarTemplate" })
        {
            var button = templates.Descendants(AppXaml.Wpf + "DataTemplate").Single(t => (string?)t.Attribute(AppXaml.X + "Key") == key).Element(AppXaml.Wpf + "Button");
            Assert.NotNull(button);
            Assert.NotEqual("False", (string?)button.Attribute("Focusable"));
        }

        // The Professions page's character lines open the recipes: a button, not a clickable box.
        var professions = AppXaml.Load("Views/ProfessionsView.xaml").Doc;
        var line = professions.Descendants(AppXaml.Wpf + "DataTemplate").Single(t => (string?)t.Attribute(AppXaml.X + "Key") == "CharacterLine");
        Assert.NotNull(line.Element(AppXaml.Wpf + "Button"));
        Assert.Empty(line.Descendants(AppXaml.Wpf + "MouseBinding"));
    }

    // A click on a plain box (MouseBinding) can't be reached with the keyboard. Known ones, with why.
    [Fact]
    public void No_new_mouse_only_actions()
    {
        string[] allowed =
        [
            "Views/DiscordPanel.xaml", // the webhook's name: the same on/off as the box next to it, which is a button
            "Views/RecipeBookView.xaml", // recipe rows and folds: to become a list with selection (arrow keys), not one tab stop per recipe
        ];
        var found = AppXaml.All()
            .Where(x => x.Doc.Descendants(AppXaml.Wpf + "MouseBinding").Any() && !allowed.Contains(x.File))
            .Select(x => x.File)
            .ToList();
        Assert.True(found.Count == 0, string.Join(Environment.NewLine, found));
    }

    // The open page and the picked view are announced as selected: they're radio buttons (UI
    // Automation's selection item), not plain buttons marked with a Tag only the look can see.
    [Fact]
    public void Page_tabs_and_segments_expose_which_one_is_open()
    {
        var templates = AppXaml.Load("Themes/Templates.xaml").Doc;
        foreach (var key in new[] { "PageTab", "SegmentButton" })
        {
            var style = templates.Descendants(AppXaml.Wpf + "Style").Single(s => (string?)s.Attribute(AppXaml.X + "Key") == key);
            Assert.Equal("RadioButton", (string?)style.Attribute("TargetType"));
            Assert.DoesNotContain(style.Descendants(AppXaml.Wpf + "Trigger"), t => (string?)t.Attribute("Property") == "Tag");
        }

        var uses = AppXaml.All()
            .SelectMany(x => x.Doc.Descendants().Where(e => (string?)e.Attribute("Style") is "{StaticResource PageTab}" or "{StaticResource SegmentButton}").Select(e => (x.File, e)))
            .ToList();
        Assert.NotEmpty(uses);
        foreach (var (file, e) in uses)
        {
            var at = $"{file}:{AppXaml.Line(e)}";
            Assert.True(e.Name.LocalName == "RadioButton", $"{at} is a {e.Name.LocalName}");
            Assert.True(((string?)e.Attribute("IsChecked"))?.Contains("Mode=OneWay") == true, $"{at} has no one-way IsChecked");
            Assert.True(e.Attribute("Tag") is null, $"{at} still has a Tag");
        }
    }

    // WCAG contrast ratio of two #RRGGBB colors (parsed here, so it runs without WPF).
    static double Contrast(string a, string b)
    {
        static double Luminance(string hex)
        {
            static double Channel(string hex, int at) =>
                Convert.ToInt32(hex.Substring(at, 2), 16) / 255.0 is var s && s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
            return 0.2126 * Channel(hex, 1) + 0.7152 * Channel(hex, 3) + 0.0722 * Channel(hex, 5);
        }
        var (la, lb) = (Luminance(a), Luminance(b));
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }
}

// The app's XAML read as plain XML, so these checks need no WPF and run anywhere.
static class AppXaml
{
    internal static readonly XNamespace Wpf = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    internal static readonly XNamespace X = "http://schemas.microsoft.com/winfx/2006/xaml";

    static string Dir
    {
        get
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "companion", "WoWCharacterTracker", "Themes"))) dir = dir.Parent;
            return Path.Combine(dir!.FullName, "companion", "WoWCharacterTracker");
        }
    }

    internal static (string File, XDocument Doc) Load(string file) =>
        (file, XDocument.Load(Path.Combine(Dir, file), LoadOptions.SetLineInfo));

    internal static IEnumerable<(string File, XDocument Doc)> All()
    {
        var dir = Dir;
        return Directory.GetFiles(dir, "*.xaml", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(dir, f).Replace('\\', '/'))
            .Where(f => !f.StartsWith("bin/", StringComparison.Ordinal) && !f.StartsWith("obj/", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)
            .Select(Load);
    }

    internal static int Line(XElement e) => ((IXmlLineInfo)e).LineNumber;

    // The control or style a template belongs to: past property elements (Button.Template,
    // Setter.Value) and setters up to the Style, or to the control the template is set on.
    internal static XElement? Owner(XElement template)
    {
        for (var e = template.Parent; e is not null; e = e.Parent)
            if (!e.Name.LocalName.Contains('.') && e.Name.LocalName is not ("Setter" or "Trigger" or "DataTrigger" or "MultiTrigger" or "MultiDataTrigger"))
                return e;
        return null;
    }

    // A style's setter (its own or one it's BasedOn), or an attribute on a control.
    internal static bool Sets(XElement owner, string property, string value)
    {
        if (owner.Name.LocalName != "Style") return (string?)owner.Attribute(property) == value;
        if (owner.Elements(Wpf + "Setter").FirstOrDefault(s => (string?)s.Attribute("Property") == property) is { } setter)
            return (string?)setter.Attribute("Value") == value;
        return (string?)owner.Attribute("BasedOn") is { } basedOn && basedOn.StartsWith("{StaticResource ", StringComparison.Ordinal)
            && KeyedStyles.Value.TryGetValue(basedOn["{StaticResource ".Length..^1], out var parent) && Sets(parent, property, value);
    }

    static readonly Lazy<Dictionary<string, XElement>> KeyedStyles = new(() => All()
        .SelectMany(x => x.Doc.Descendants(Wpf + "Style"))
        .Where(s => s.Attribute(X + "Key") is not null)
        .GroupBy(s => (string)s.Attribute(X + "Key")!)
        .ToDictionary(g => g.Key, g => g.First()));

    // UI Automation can name it from its content: words in Content, or a single TextBlock of words.
    // No content at all (the template draws it from the data) gives no name either.
    internal static bool ContentIsText(XElement button)
    {
        if (button.Attribute("Content") is { } content) return !IsGlyph(content.Value);
        return Parts(button) is [{ Name.LocalName: "TextBlock" } text] && !IsIconText(text);
    }

    static List<XElement> Parts(XElement button) => [.. button.Elements().Where(e => !e.Name.LocalName.Contains('.'))];

    // Its content is only glyphs and pictures: no words a screen reader could say.
    internal static bool IsIconOnly(XElement button)
    {
        if (button.Attribute("Content") is { } content) return IsGlyph(content.Value);
        var parts = Parts(button);
        if (parts.Count == 0) return false; // content comes from a binding or the style
        var all = parts.SelectMany(p => p.DescendantsAndSelf()).Where(e => !IsInPropertyElement(e, parts)).ToList();
        if (all.Any(e => e.Name.LocalName is "ContentPresenter" or "ContentControl" or "ItemsControl" or "TextBox" or "Label" or "AccessText")) return false;
        return all.Where(e => e.Name.LocalName == "TextBlock").All(IsIconText);
    }

    // Inside a TextBlock.Style, Button.ToolTip and the like: not what the button shows.
    static bool IsInPropertyElement(XElement e, List<XElement> roots)
    {
        for (var up = e; up is not null && !roots.Contains(up); up = up.Parent)
            if (up.Name.LocalName.Contains('.') || up.Parent?.Name.LocalName.Contains('.') == true) return true;
        return false;
    }

    static bool IsIconText(XElement text)
    {
        var ownStyle = text.Element(Wpf + "TextBlock.Style")?.Element(Wpf + "Style");
        var style = (string?)text.Attribute("Style") ?? (string?)ownStyle?.Attribute("BasedOn") ?? "";
        var font = (string?)text.Attribute("FontFamily") ?? "";
        if (style.Contains("Icon", StringComparison.Ordinal) || style.Contains("Glyph", StringComparison.Ordinal)
            || font.Contains("Icons", StringComparison.Ordinal) || font.Contains("MDL2", StringComparison.Ordinal)) return true;
        if (text.Attribute("Text") is { } t) return IsGlyph(t.Value);
        // Text set by its own style (and its triggers): words unless every value is a glyph.
        var styled = ownStyle?.Descendants(Wpf + "Setter").Where(st => (string?)st.Attribute("Property") == "Text").Select(st => (string?)st.Attribute("Value") ?? "").ToList();
        if (styled is { Count: > 0 }) return styled.All(IsGlyph);
        var inline = string.Concat(text.Nodes().OfType<XText>().Select(n => n.Value)).Trim();
        return !text.Elements().Any(e => !e.Name.LocalName.Contains('.')) && (inline.Length == 0 || IsGlyph(inline));
    }

    // Segoe Fluent Icons and MDL2 glyphs live in the private use area.
    static bool IsGlyph(string s) => s.Length > 0 && !s.StartsWith('{') && s.All(c => c is >= '' and <= '' || char.IsWhiteSpace(c));
}

public class TurnedOffTests
{
    [Fact]
    public void A_game_is_on_unless_turned_off()
    {
        var config = new Config();
        Assert.True(config.IsOn(Flavors.Retail));
        config.TurnedOff.Add(Flavors.Retail.Key);
        Assert.False(config.IsOn(Flavors.Retail));
        Assert.True(config.IsOn(Flavors.Forever));
    }
}
