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

    public static TheoryData<string> ClassFiles =>
        ["WARRIOR", "PALADIN", "HUNTER", "ROGUE", "PRIEST", "DEATHKNIGHT", "SHAMAN", "MAGE", "WARLOCK", "MONK", "DRUID", "DEMONHUNTER", "EVOKER"];

    // Class colors: every look keeps its backgrounds with the class as the accent, readable for every
    // class though the game's own colors aren't (white Priest, yellow Rogue, dark blue Shaman).
    [Theory]
    [MemberData(nameof(ClassFiles))]
    public void Class_colors_can_be_read_for_every_class(string classFile)
    {
        foreach (var look in Theme.OptionsFor(Flavors.Retail))
        {
            var basis = look.Colors;
            var p = ClassPalette.For(classFile, basis);
            Assert.NotEqual(basis.Accent, p.Accent);
            Assert.Equal((basis.Bg, basis.Card, basis.CardHeader), (p.Bg, p.Card, p.CardHeader));
            Assert.True(Contrast(p.Accent, "#FFFFFF") >= 4.5, $"white on the accent: {p.Accent}");
            Assert.True(Contrast(p.AccentText, p.CardHeader) >= 4.5, $"accent words on a card header: {p.AccentText}");
            Assert.True(Contrast(p.AccentTextBright, p.CardHeader) >= 4.5, $"bright accent words: {p.AccentTextBright}");
            Assert.True(Contrast(p.FocusRing, p.Accent) >= 3, $"focus ring on the accent: {p.Accent}");
            // The second accent (tabs, chips, bars) is the class's too: none of the look's own is left beside it.
            Assert.True(Contrast(p.Second, "#FFFFFF") >= 4.5, $"white on the second accent: {p.Second}");
            Assert.True(Contrast(p.SecondText, p.CardHeader) >= 4.5, $"second accent words: {p.SecondText}");
            Assert.True(Contrast(p.SecondLight, p.Card) >= 3, $"second accent bars: {p.SecondLight}");
            Assert.Empty(new[] { basis.Second, basis.SecondMid, basis.SecondLight, basis.SecondText, basis.SecondTextBright, basis.SecondDeep }
                .Intersect([p.Second, p.SecondMid, p.SecondLight, p.SecondText, p.SecondTextBright, p.SecondDeep]));
        }
    }

    // An opened character's details take its own class's accents, yours and friends' alike.
    [Theory]
    [InlineData("CharactersPage.xaml", "CharacterDetails")]
    [InlineData("FriendsPage.xaml", "FriendDetails")]
    public void An_opened_characters_details_take_its_class(string file, string key)
    {
        var (_, page) = AppXaml.All().Single(x => x.File.EndsWith(file, StringComparison.Ordinal));
        var details = page.Descendants(AppXaml.Wpf + "DataTemplate").Single(t => t.Attributes().Any(a => a.Name.LocalName == "Key" && a.Value == key));
        Assert.Equal("{Binding ClassFile}", (string?)details.Elements().First().Attributes().Single(a => a.Name.LocalName == "ClassLook.Of"));
    }

    // Before a character is known, or for a class that isn't: the look as it is.
    [Theory]
    [InlineData("")]
    [InlineData("TINKER")]
    public void Class_colors_without_a_known_class_leave_the_look(string classFile)
    {
        var look = Theme.Find(Flavors.Forever, "wisp").Colors;
        Assert.Equal(look, ClassPalette.For(classFile, look));
    }

    [Fact]
    public void A_races_crest_is_found_in_any_letter_case_and_unknown_races_have_none()
    {
        Assert.Equal("NightElf", RaceCrests.Known("NIGHTELF"));
        Assert.All(RaceCrests.All, r => Assert.StartsWith("https://warcraft.wiki.gg/images/", RaceCrests.Url(r)));
        // Skyborne have no crest of their own: their side's, or none while that isn't known.
        Assert.Equal("Alliance", RaceCrests.Known("Skyborne", Factions.Of("", "Skyborne", "High Order Skyborne")));
        Assert.Equal("Horde", RaceCrests.Known("Skyborne", "Horde"));
        Assert.Equal("Tauren", RaceCrests.Known("Tauren", "Horde"));
        Assert.Null(RaceCrests.Known("Skyborne"));
        Assert.Null(RaceCrests.Url(""));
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

    // A ContentPresenter's DataContext becomes its Content, so a plain {Binding X} on its other properties looks for X
    // on the content, finds nothing and does nothing: Home's loot rows showed the character's picture behind the item's
    // icon (0.51.0). Such bindings name their source (RelativeSource or ElementName).
    [Fact]
    public void Content_presenters_dont_bind_to_their_own_content_by_mistake()
    {
        string[] allowed =
        [
            "Views/SetupHelper.xaml IsEnabled", // does nothing, and shouldn't: Browse stays usable for a game that's off
        ];
        var found = AppXaml.All()
            .SelectMany(x => x.Doc.Descendants(AppXaml.Wpf + "ContentPresenter")
                .Where(e => (string?)e.Attribute("Content") is { } content && content != "{Binding}")
                .SelectMany(e => e.Attributes().Where(a => a.Name.LocalName != "Content" && a.Value.StartsWith("{Binding", StringComparison.Ordinal)
                    && !a.Value.Contains("RelativeSource", StringComparison.Ordinal) && !a.Value.Contains("ElementName", StringComparison.Ordinal)))
                .Select(a => (Key: $"{x.File} {a.Name.LocalName}", Line: AppXaml.Line(a.Parent!))))
            .Where(f => !allowed.Contains(f.Key))
            .Select(f => $"{f.Key} (line {f.Line})")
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

    // ---- Design tokens: colors, the type scale and corner radii come from Palette.xaml ----

    // Brush properties a color literal could be typed into.
    static readonly string[] ColorProperties = ["Foreground", "Background", "BorderBrush", "TextElement.Foreground", "Fill", "Stroke", "CaretBrush"];

    // The game's own colors and brands look the same on every theme, as they do in the game and on
    // the web, so they stay literal (with a comment where they're used).
    static readonly Dictionary<string, string> LiteralColors = new(StringComparer.OrdinalIgnoreCase)
    {
        ["#1EFF00"] = "WoW's uncommon green (enchants, set bonuses, equipped)",
        ["#FFD100"] = "WoW's gold (a currency's name)",
        ["#9146FF"] = "Twitch's purple (the maker's channel link)",
    };

    // A hex color in a view or style can't follow the game's theme (Ui/Theme recolors Palette.xaml's
    // brushes only) and drifts from the tokens; use a Palette.xaml brush instead.
    [Fact]
    public void Views_and_styles_take_colors_from_the_palette()
    {
        var found = new List<string>();
        foreach (var (file, doc) in AppXaml.All().Where(x => x.File != "Themes/Palette.xaml"))
            foreach (var (e, property, value) in AppXaml.PropertyValues(doc, ColorProperties))
                if (value.StartsWith('#') && !LiteralColors.ContainsKey(value))
                    found.Add($"{file}:{AppXaml.Line(e)} {property}=\"{value}\" is a literal color: use a Palette.xaml brush");
        Assert.True(found.Count == 0, string.Join(Environment.NewLine, found));
    }

    // The type scale (Palette.xaml): 11 is the smallest text (PR 153), 24 and 34 are for display.
    static readonly double[] TypeScale = [11, 12, 13, 15, 20, 24, 34];
    static readonly double[] RadiusSet = [4, 8, 10, 12];

    static Dictionary<string, double> PaletteNumbers(string localName, string prefix) =>
        AppXaml.Load("Themes/Palette.xaml").Doc.Root!.Elements()
            .Where(e => e.Name.LocalName == localName && ((string?)e.Attribute(AppXaml.X + "Key"))?.StartsWith(prefix, StringComparison.Ordinal) == true)
            .ToDictionary(e => (string)e.Attribute(AppXaml.X + "Key")!, e => double.Parse(e.Value, System.Globalization.CultureInfo.InvariantCulture));

    [Fact]
    public void Palette_defines_the_type_scale_and_the_radii()
    {
        var fonts = PaletteNumbers("Double", "Font");
        Assert.True(fonts.Values.Order().SequenceEqual(TypeScale), $"Palette.xaml's Font* sizes are [{string.Join(", ", fonts.Values.Order())}], expected [{string.Join(", ", TypeScale)}]");
        var radii = PaletteNumbers("CornerRadius", "Radius");
        Assert.True(radii.Values.Order().SequenceEqual(RadiusSet), $"Palette.xaml's Radius* values are [{string.Join(", ", radii.Values.Order())}], expected [{string.Join(", ", RadiusSet)}]");
    }

    // Every text size is a step on the type scale. Icon glyphs keep their own sizes (picked to sit
    // with the text beside them); so may a text glyph (the sort arrow) with a comment saying so.
    [Fact]
    public void Font_sizes_come_from_the_type_scale()
    {
        var keys = PaletteNumbers("Double", "Font").Keys.ToHashSet();
        var found = new List<string>();
        foreach (var (file, doc) in AppXaml.All())
            foreach (var (e, property, value) in AppXaml.PropertyValues(doc, ["FontSize", "TextElement.FontSize"]))
            {
                if (AppXaml.ResourceKey(value) is { } key)
                {
                    if (!keys.Contains(key)) found.Add($"{file}:{AppXaml.Line(e)} {property} uses {key}, which isn't on the type scale");
                }
                else if (!AppXaml.IsGlyphTarget(e) && !AppXaml.HasCommentSaying(e, "glyph"))
                    found.Add($"{file}:{AppXaml.Line(e)} {property}=\"{value}\" is a raw size: use a Font* size from Palette.xaml");
            }
        Assert.True(found.Count == 0, string.Join(Environment.NewLine, found));
    }

    // Corners are 4, 8, 10 or 12 (Radius* in Palette.xaml). Literals are fine for a circle (half its
    // size) and for corners rounded on some sides only, from the same set ("12,12,0,0").
    [Fact]
    public void Corner_radii_come_from_the_radius_set()
    {
        var keys = PaletteNumbers("CornerRadius", "Radius").Keys.ToHashSet();
        var found = new List<string>();
        foreach (var (file, doc) in AppXaml.All())
            foreach (var (e, property, value) in AppXaml.PropertyValues(doc, ["CornerRadius"]))
            {
                if (AppXaml.ResourceKey(value) is { } key)
                {
                    if (!keys.Contains(key)) found.Add($"{file}:{AppXaml.Line(e)} CornerRadius uses {key}, which isn't a Radius* token");
                    continue;
                }
                if (value.StartsWith('{')) continue; // a binding
                var parts = value.Split(',').Select(v => double.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
                var circle = parts.Length == 1 && (string?)e.Attribute("Width") == (string?)e.Attribute("Height")
                    && double.TryParse((string?)e.Attribute("Width"), System.Globalization.CultureInfo.InvariantCulture, out var size) && size == 2 * parts[0];
                var sides = parts.Length == 4 && parts.All(v => v == 0 || RadiusSet.Contains(v));
                if (!circle && !sides) found.Add($"{file}:{AppXaml.Line(e)} CornerRadius=\"{value}\" is a raw radius: use a Radius* token from Palette.xaml");
            }
        Assert.True(found.Count == 0, string.Join(Environment.NewLine, found));
    }

    // A StaticResource or DynamicResource key that's defined nowhere only fails when the window opens,
    // on Windows: this finds it at test time (and on Linux, where WPF can't load the XAML).
    [Fact]
    public void Every_resource_key_the_xaml_uses_is_defined()
    {
        var all = AppXaml.All().ToList();
        var defined = all.SelectMany(x => x.Doc.Descendants()).Select(e => (string?)e.Attribute(AppXaml.X + "Key")).OfType<string>().ToHashSet();
        var missing = new List<string>();
        foreach (var (file, doc) in all)
            foreach (var e in doc.Descendants())
                foreach (var a in e.Attributes())
                    foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(a.Value, @"\{(?:Static|Dynamic)Resource ([A-Za-z0-9_.]+)\}"))
                        if (!defined.Contains(m.Groups[1].Value)) missing.Add($"{file}:{AppXaml.Line(e)} {a.Name.LocalName} uses {m.Groups[1].Value}, which no XAML file defines");
        Assert.True(missing.Count == 0, string.Join(Environment.NewLine, missing));
    }

    // What Ui/Theme sets per game is what Palette.xaml defines, so a theme reaches every use.
    [Fact]
    public void Themes_set_only_palette_brushes()
    {
        var palette = PaletteBrushes();
        foreach (var o in Theme.OptionsFor(Flavors.Retail))
            foreach (var (key, hex, _) in Theme.Brushes(o.Colors))
            {
                Assert.True(palette.ContainsKey(key), $"{o.Key} sets {key}, which Palette.xaml doesn't define");
                Assert.Matches("^#[0-9A-F]{6}$", hex);
            }
    }

    // Colors text is set in. Each needs 4.5:1 on the cards, their headers and the page, on every theme
    // (WCAG AA; large text could go to 3:1, but none of these needs to).
    static readonly string[] TextTokens =
        ["Text", "TextSoft", "Muted", "Dim", "InfoText", "Green", "Amber", "Red", "RedText", "Orange",
         "BlueText", "BlueTextBright", "IndigoText", "IndigoTextBright", "Indigo"];

    static Dictionary<string, string> PaletteBrushes() =>
        AppXaml.Load("Themes/Palette.xaml").Doc.Root!.Elements(AppXaml.Wpf + "SolidColorBrush")
            .ToDictionary(b => (string)b.Attribute(AppXaml.X + "Key")!, b => (string)b.Attribute("Color")!);

    [Fact]
    public void Text_colors_are_readable_on_every_theme()
    {
        var palette = PaletteBrushes();
        var low = new List<string>();
        void Check(string where, string token, string text, string background, string backgroundName)
        {
            Assert.True(text.Length == 7, $"{where}: {token} is {text}: text needs an opaque color");
            if (Contrast(text, background) is var ratio and < 4.5) low.Add($"{where}: {token} {text} on {backgroundName} {background} is {ratio:0.00}:1, text needs 4.5:1");
        }
        foreach (var token in TextTokens)
        {
            Assert.True(palette.ContainsKey(token), $"{token} isn't in Palette.xaml");
            foreach (var bg in new[] { "Card", "CardHeader", "Bg" }) Check("Palette.xaml", token, palette[token], palette[bg], bg);
        }
        foreach (var o in Theme.OptionsFor(Flavors.Retail))
        {
            var themed = Theme.Brushes(o.Colors).ToDictionary(b => b.Key, b => b.Hex);
            foreach (var token in TextTokens)
                foreach (var (bg, hex) in new[] { ("Card", o.Colors.Card), ("CardHeader", o.Colors.CardHeader), ("Bg", o.Colors.Bg) })
                    Check(o.Key, token, themed.GetValueOrDefault(token) ?? palette[token], hex, bg);
        }
        Assert.True(low.Count == 0, string.Join(Environment.NewLine, low));
    }

    // Text is set in a text color, so the contrast check above covers it. Faint and Ghost are for
    // icons and edges (3:1 is enough there), not words.
    [Fact]
    public void Text_uses_text_colors()
    {
        var found = new List<string>();
        foreach (var (file, doc) in AppXaml.All())
            foreach (var (e, property, value) in AppXaml.PropertyValues(doc, ["Foreground", "TextElement.Foreground"]))
                if (AppXaml.ResourceKey(value) is { } key && !TextTokens.Contains(key) && !AppXaml.IsGlyphTarget(e))
                    found.Add($"{file}:{AppXaml.Line(e)} {property} uses {key} for text: use a text color ({string.Join(", ", TextTokens)})");
        Assert.True(found.Count == 0, string.Join(Environment.NewLine, found));
    }

    // WoW's rare and Shaman blue (#0070DD) is 3.9:1 on the cards. Words in a class or quality color
    // bind the text brush (ClassTextBrush, TextBrush), which swaps in a readable blue; icon frames,
    // rings and fills keep the game's color.
    [Fact]
    public void Class_and_quality_colored_text_uses_the_text_brush()
    {
        var found = new List<string>();
        foreach (var (file, doc) in AppXaml.All())
            foreach (var (e, property, value) in AppXaml.PropertyValues(doc, ["Foreground", "TextElement.Foreground"]))
            {
                var path = System.Text.RegularExpressions.Regex.Match(value, @"^\{Binding (?:Path=)?([A-Za-z.\[\]0-9]+)").Groups[1].Value;
                var last = path.Split('.')[^1];
                if (last is "ClassBrush" || path is "Brush" or "Info.Brush" or "Item.Brush" or "Row.Brush")
                    if (!AppXaml.IsGlyphTarget(e) && AppXaml.DataType(e) is not "vm:ReputationRow" and not "vm:Coin")
                        found.Add($"{file}:{AppXaml.Line(e)} {property} binds {path} for text: bind the text brush, which keeps the rare blue readable");
            }
        Assert.True(found.Count == 0, string.Join(Environment.NewLine, found));
    }

    // Icons, frames and fills keep the game's rare and Shaman blue; words get a lighter blue that
    // reaches 4.5:1 on every theme's cards and page, and on the in-app WoW tooltip.
    [Fact]
    public void Rare_blue_has_a_readable_text_variant()
    {
        Assert.Equal(GameColors.RareBlue, GameColors.Quality(3));
        Assert.Equal(GameColors.RareBlue, GameColors.Class("SHAMAN"));
        Assert.Equal(0x3B8FF0, GameColors.Readable(GameColors.RareBlue));
        foreach (var other in new[] { 0xA335EE, 0x1EFF00, 0xFFFFFF, 0x3FC7EB }) Assert.Equal(other, GameColors.Readable(other));

        string game = GameColors.Hex(GameColors.RareBlue), text = GameColors.Hex(GameColors.Readable(GameColors.RareBlue));
        var palette = PaletteBrushes();
        Assert.True(Contrast(game, palette["Card"]) < 4.5, "the game's blue now reads fine as text: the variant can go");
        var backgrounds = new List<(string Where, string Hex)> { ("Palette.xaml Card", palette["Card"]), ("Palette.xaml CardHeader", palette["CardHeader"]), ("Palette.xaml Bg", palette["Bg"]), ("the WoW tooltip", "#070C1A") };
        foreach (var o in Theme.OptionsFor(Flavors.Retail))
            backgrounds.AddRange([($"{o.Key} Card", o.Colors.Card), ($"{o.Key} CardHeader", o.Colors.CardHeader), ($"{o.Key} Bg", o.Colors.Bg)]);
        foreach (var (where, bg) in backgrounds)
            Assert.True(Contrast(text, bg) >= 4.5, $"{text} on {where} {bg} is {Contrast(text, bg):0.00}:1, text needs 4.5:1");
    }

    // The brushes behind it (WPF: runs on Windows).
    [Fact]
    public void Text_brushes_swap_only_the_rare_blue()
    {
        var shaman = ClassColors.Hex(GameColors.RareBlue);
        Assert.Equal(System.Windows.Media.Color.FromRgb(0x3B, 0x8F, 0xF0), ClassColors.Text(shaman).Color);
        var mage = ClassColors.Hex(0x3FC7EB);
        Assert.Same(mage, ClassColors.Text(mage));
        var part = GroupPart.Of(new Entry { Group = "Character A~60~SHAMAN~Shaman~Orc~Realm~" }.Members).Single();
        Assert.Equal(0x3B, part.TextBrush.Color.R);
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

    // Every place a property gets a value: an attribute on an element, or a style or trigger Setter
    // (then the Setter is returned; IsGlyphTarget finds what it sets).
    internal static IEnumerable<(XElement Element, string Property, string Value)> PropertyValues(XDocument doc, string[] properties)
    {
        foreach (var e in doc.Descendants())
        {
            if (e.Name == Wpf + "Setter")
            {
                if ((string?)e.Attribute("Property") is { } p && properties.Contains(p) && (string?)e.Attribute("Value") is { } v) yield return (e, p, v);
                continue;
            }
            foreach (var a in e.Attributes())
                if (a.Name.Namespace == XNamespace.None && properties.Contains(a.Name.LocalName)) yield return (e, a.Name.LocalName, a.Value);
        }
    }

    // "Muted" for "{StaticResource Muted}" or "{DynamicResource Muted}", else null.
    internal static string? ResourceKey(string value) =>
        System.Text.RegularExpressions.Regex.Match(value, @"^\{(?:Static|Dynamic)Resource ([A-Za-z0-9_.]+)\}$") is { Success: true } m ? m.Groups[1].Value : null;

    // An icon glyph: a TextBlock in the icon font, or a Setter on one (by TargetName, or in its style).
    internal static bool IsGlyphTarget(XElement e)
    {
        if (e.Name == Wpf + "TextBlock") return IsIconText(e);
        if (e.Name != Wpf + "Setter") return false;
        if ((string?)e.Attribute("TargetName") is { } target)
        {
            var template = e.Ancestors().FirstOrDefault(a => a.Name.LocalName is "ControlTemplate" or "DataTemplate");
            var named = template?.Descendants().FirstOrDefault(d => (string?)d.Attribute(X + "Name") == target);
            return named is not null && IsGlyphTarget(named);
        }
        var style = e.Ancestors(Wpf + "Style").FirstOrDefault();
        if (style is null) return false;
        if (style.Parent is { Name.LocalName: "TextBlock.Style" } && style.Parent.Parent is { } owner) return IsIconText(owner);
        if ((string?)style.Attribute("TargetType") is not "TextBlock") return false;
        var names = ((string?)style.Attribute(X + "Key") ?? "") + ((string?)style.Attribute("BasedOn") ?? "");
        return names.Contains("Icon", StringComparison.Ordinal) || names.Contains("Glyph", StringComparison.Ordinal)
            || style.Elements(Wpf + "Setter").Any(s => (string?)s.Attribute("Property") == "FontFamily" && ((string?)s.Attribute("Value") ?? "").Contains("Icons", StringComparison.Ordinal));
    }

    // The XML comment right before an element says so (a literal kept on purpose, with its reason).
    internal static bool HasCommentSaying(XElement e, string word) =>
        e.NodesBeforeSelf().LastOrDefault(n => n is not XText t || !string.IsNullOrWhiteSpace(t.Value)) is XComment c
        && c.Value.Contains(word, StringComparison.OrdinalIgnoreCase);

    // The DataType of the DataTemplate an element is in ("vm:HighlightRow"), if any.
    internal static string? DataType(XElement e) =>
        (string?)e.Ancestors(Wpf + "DataTemplate").FirstOrDefault()?.Attribute("DataType") is { } t
            ? t.Replace("{x:Type ", "").TrimEnd('}') : null;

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

    internal static bool IsIconText(XElement text)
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
