using System.Windows.Input;

namespace WoWCharacterTracker.ViewModels;

// One step of the setup helper: its title, one line, and the key the view shows its part by.
sealed record IntroStep(string Key, string Title, string Text)
{
    // For a step that only tells (nothing to set up, so nothing to skip): its lines.
    public IReadOnlyList<IntroPoint> Points { get; init; } = [];
}

// One thing to know: a Segoe icon, what it's about, and a sentence or two.
sealed record IntroPoint(string Glyph, string Title, string Text);

// "Help me set it up": game folders, the addon, Discord and how much gets shared, one step at a time,
// each one doing the setup right there (the same checks and buttons as the rest of the app) and each
// one skippable, then what to expect in game and where things are in the app. Opens by itself for a
// new install (Config.WantsIntro) and from the ? menu.
sealed class IntroViewModel(MainViewModel main) : Observable
{
    public static readonly IReadOnlyList<IntroStep> Steps =
    [
        new("games", "Your games",
            "Welcome! First, where your games are. The app found what it could; change a folder, or turn off a game you don't play."),
        new("addon", "The addon",
            "The addon notices your dings, kills, loot and mounts in game and hands them to the app. Nothing is written to the game folder until you click Install, and the app keeps it up to date from then on. Is the game running? Restart it once afterwards, so it finds the addon."),
        new("discord", "Where should your moments go?",
            "Click Add and paste a Discord webhook (channel settings, Integrations, Webhooks, Copy URL). Send test shows what a post looks like. No Discord? Skip this."),
        new("sharing", "How much gets shared?",
            "Pick how chatty it is. You can change it any time, or choose per moment, on Sharing."),
        new("game", "In the game",
            "What to expect the next time you log in, and what to try first.")
        {
            Points =
            [
                new("\uE756", "Type /wct test", "It checks that the game reaches the app. The console here says so within a few seconds."),
                new("\uE737", "The addon's own window", "/wct, or the WCT button on the minimap: your characters, level times and friends, and most of these settings."),
                new("\uE722", "Your character's picture", "Taken when you log in: your character shows on screen for a split second. Pick the style and the pose on the window's Picture tab."),
                new("\uE716", "Battle.net friends", "See each other's characters in the game and here. Nobody gets anything until you allow it, on the window's Friends tab."),
            ],
        },
        new("done", "You're all set",
            "That's it. Play, and your moments show up here. Where things live:")
        {
            Points =
            [
                new("\uE80F", "Home", "The character you play, and the newest moments of yours and your friends, with Share."),
                new("\uE77B", "Characters", "Click one for its gear, level times, recipes and notes. Items and Followed are at the right."),
                new("\uE721", "Search", "Finds characters, friends, items and settings."),
                new("\uE8BD", "The right edge", "Quick switches for Discord, group chat and the stream, and the console."),
                new("\uE713", "Settings", "The gear at the top: colors, updates and what the addon does in game."),
                new("\uE9CE", "Help", "The ? at the top: this helper again, what's new and the in game commands."),
            ],
        },
    ];

    bool isOpen;
    public bool IsOpen { get => isOpen; private set => Set(ref isOpen, value); }

    int index;
    public int Index
    {
        get => index;
        set
        {
            if (!Set(ref index, Math.Clamp(value, 0, Steps.Count - 1))) return;
            foreach (var name in new[] { nameof(Step), nameof(Counter), nameof(IsFirst), nameof(IsLast), nameof(CanSkip), nameof(NextText), nameof(Progress) }) Raise(name);
        }
    }

    public IntroStep Step => Steps[index];
    public string Counter => $"Step {index + 1} of {Steps.Count}";
    public bool IsFirst => index == 0;
    public bool IsLast => index == Steps.Count - 1;
    public bool CanSkip => Step.Points.Count == 0;
    public string NextText => IsLast ? "Let's go" : "Next";
    // One bar per step: done, the open one, or still to come.
    public IReadOnlyList<string> Progress => [.. Steps.Select((_, i) => i < index ? "done" : i == index ? "open" : "")];

    // Built once: a getter that made a new command each time handed every binding re-read a fresh one.
    ICommand? openCommand, nextCommand, backCommand, closeCommand;
    public ICommand OpenCommand => openCommand ??= new RelayCommand(_ => OpenAt(Steps[0].Key));
    public ICommand NextCommand => nextCommand ??= new RelayCommand(_ => { if (IsLast) Close(); else Index++; });
    public ICommand BackCommand => backCommand ??= new RelayCommand(_ => Index--);
    public ICommand CloseCommand => closeCommand ??= new RelayCommand(_ => Close());

    public void OpenAt(string key)
    {
        main.ShowHelp = false;
        Index = Math.Max(0, Steps.ToList().FindIndex(s => s.Key == key));
        IsOpen = true;
    }

    // Closing counts as done: it doesn't open by itself again, the ? menu brings it back.
    void Close()
    {
        var finished = IsLast;
        IsOpen = false;
        main.Config.IntroDone = true;
        main.SaveConfig();
        if (finished) main.Page = "home";
    }
}
