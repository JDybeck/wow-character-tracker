using System.Collections.ObjectModel;
using System.Windows.Input;
using System.Windows.Media;

namespace WoWCharacterTracker.ViewModels;

// The color theme picker in the settings menu: one row with the picked palette, which unfolds into
// small swatches of every palette (Ui/Theme), grouped. Saved per game in Config.Themes.
sealed class AppearanceViewModel : Observable
{
    readonly MainViewModel main;

    public AppearanceViewModel(MainViewModel main)
    {
        this.main = main;
        PickCommand = new RelayCommand(p => Pick((string)p!));
        ToggleCommand = new RelayCommand(_ => ShowAll = !ShowAll);
    }

    public ObservableCollection<ThemeGroup> Groups { get; } = [];
    public ICommand PickCommand { get; }
    public ICommand ToggleCommand { get; }
    public string Title => main.SelectedFlavor is { } tab ? $"Colors for {tab.Name}" : "Colors";

    ThemeChoice? current;
    public ThemeChoice? Current { get => current; private set => Set(ref current, value); }

    // The swatches are folded away until the row is clicked.
    bool showAll;
    public bool ShowAll { get => showAll; set => Set(ref showAll, value); }

    // The tab's palette, applied to the window; called when the tab changes.
    public void Apply()
    {
        if (main.SelectedFlavor is not { } tab) return;
        followed = ClassOf(tab);
        Theme.Apply(tab.Flavor, main.Config.Themes.GetValueOrDefault(tab.Flavor.Key), UseClassColors ? followed : null);
        Refresh(tab.Flavor);
    }

    // Class colors: the picked look with the accent of the class you play, and each character's row in
    // its own class's color with its race's crest (ClassLook).
    public bool UseClassColors
    {
        get => main.SelectedFlavor is { } tab && main.Config.ClassColors.Contains(tab.Flavor.Key);
        set
        {
            if (main.SelectedFlavor is not { } tab || value == UseClassColors) return;
            if (value) main.Config.ClassColors.Add(tab.Flavor.Key);
            else main.Config.ClassColors.Remove(tab.Flavor.Key);
            main.SaveConfig();
            Apply();
        }
    }

    // The class the colors were last applied with: that of Home's character, the one you play.
    string followed = "";
    static string ClassOf(FlavorViewModel tab) => tab.Home.Hero?.ClassFile ?? "";

    // Home may show another character now: Class colors follow when its class differs.
    public void FollowHero(FlavorViewModel tab)
    {
        if (tab == main.SelectedFlavor && UseClassColors && ClassOf(tab) != followed) Apply();
    }

    void Pick(string key)
    {
        if (main.SelectedFlavor is not { } tab) return;
        main.Config.Themes[tab.Flavor.Key] = key;
        main.SaveConfig();
        Apply();
    }

    void Refresh(Flavor flavor)
    {
        var picked = Theme.Find(flavor, main.Config.Themes.GetValueOrDefault(flavor.Key)).Key;
        Groups.Clear();
        foreach (var group in Theme.GroupsFor(flavor))
            Groups.Add(new ThemeGroup(group.Title, group.Options.Select(o => new ThemeChoice(o, o.Key == picked)).ToList()));
        Current = Groups.SelectMany(g => g.Choices).FirstOrDefault(c => c.IsSelected);
        Raise(nameof(Title));
        Raise(nameof(UseClassColors));
    }
}

sealed record ThemeGroup(string Title, IReadOnlyList<ThemeChoice> Choices);

// One palette in the picker: its name, a line about it, and swatches of its colors.
sealed class ThemeChoice(Theme.Option option, bool isSelected)
{
    public string Key => option.Key;
    public string Name => option.Name;
    public string Description => option.Description;
    public string Tip => $"{option.Name}: {option.Description}";
    public bool IsSelected => isSelected;
    public SolidColorBrush Bg { get; } = Brush(option.Colors.Card);
    public SolidColorBrush Accent { get; } = Brush(option.Colors.Accent);
    public SolidColorBrush AccentText { get; } = Brush(option.Colors.AccentText);
    public SolidColorBrush Second { get; } = Brush(option.Colors.SecondMid);

    static SolidColorBrush Brush(string hex) => ClassColors.Brush(Theme.ColorOf(hex));
}
