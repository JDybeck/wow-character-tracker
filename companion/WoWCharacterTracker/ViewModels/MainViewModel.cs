using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;

namespace WoWCharacterTracker.ViewModels;

// The window: game tabs, app settings, the console, tags, and posting from the character details.
// The Discord panel has its own view model (Discord), and each game tab one of its own.
sealed class MainViewModel : Observable
{
    // store: where settings are kept (tests use a folder of their own).
    public MainViewModel(bool backfill, bool justUpdated, ConfigStore? store = null)
    {
        Backfill = backfill;
        Store = store ?? new ConfigStore();
        Updates = new UpdatesViewModel(justUpdated, () => Config.AutoUpdate);
        Updates.Found += () => { foreach (var tab in FlavorTabs) tab.WriteAddonSettings(); };
        Discord = new DiscordViewModel(this);
        Uninstall = new UninstallViewModel(this);
        Data = new DataViewModel(this);
        Appearance = new AppearanceViewModel(this);
        Stream = new StreamViewModel(this);
        Intro = new IntroViewModel(this);
        Search = new SearchViewModel(this);
        Log.Written += line => OnUi(() =>
        {
            Logs.Insert(0, line);
            while (Logs.Count > 300) Logs.RemoveAt(Logs.Count - 1);
            if (line.Level is LogLevel.Warn or LogLevel.Error && !ConsoleOpen) ConsoleAlert = true;
        });

        SyncCommand = new RelayCommand(SyncNowAsync, _ => SelectedFlavor?.Tracker is not null);
        ShowPageCommand = new RelayCommand(p =>
        {
            var target = (string)p!;
            if (target != Page)
            {
                Page = target;
                return;
            }
            // The open page's tab again: start that page over (MainWindow scrolls it to the top).
            SelectedFlavor?.ResetPage(target);
            PageReset?.Invoke();
        });
        OpenFriendCommand = new RelayCommand(p =>
        {
            if (p is not CharacterRow row || SelectedFlavor is not { } tab) return;
            Page = "friends";
            tab.Friends.Open(row);
        });
        OpenCharacterCommand = new RelayCommand(p =>
        {
            if (p is not CharacterRow row || SelectedFlavor is not { } tab) return;
            Page = "characters";
            tab.OpenCharacter(row);
        });
        ResetPostingCommand = new RelayCommand(_ => SelectedFlavor?.ResetPosting());
        CopyPostingCommand = new RelayCommand(_ =>
        {
            if (SelectedFlavor is not { } tab) return;
            if (ClipboardText.TrySet(tab.PostingCodeText))
                Log.Success($"[{tab.Name}] Posting settings copied. Share the code; others click Paste settings to use it.");
            else
                Log.Warn("The clipboard was busy, so nothing was copied. Try again.");
        });
        PastePostingCommand = new RelayCommand(_ =>
        {
            if (ClipboardText.TryGet() is { } text) SelectedFlavor?.ApplyPostingCode(text);
            else Log.Warn("The clipboard was busy, so nothing was pasted. Try again.");
        });
        RemoveCharacterCommand = new RelayCommand(p => SelectedFlavor?.RemoveCharacter((CharacterRow)p!));
        OwnMainCommand = new RelayCommand(p => { if (p is CharacterRow r) SelectedFlavor?.SetOwnMain(r, true); });
        NotOwnMainCommand = new RelayCommand(p => { if (p is CharacterRow r) SelectedFlavor?.SetOwnMain(r, false); });
        PinCommand = new RelayCommand(p => { if (p is CharacterRow r) SelectedFlavor?.SetPinned(r, true); });
        UnpinCommand = new RelayCommand(p => { if (p is CharacterRow r) SelectedFlavor?.SetPinned(r, false); });
        IgnoreCharacterCommand = new RelayCommand(p => { if (p is CharacterRow c) SelectedFlavor?.SetIgnored(c, true); });
        AskRemoveCommand = new RelayCommand(p => ((CharacterRow)p!).ConfirmRemove = true);
        CancelRemoveCommand = new RelayCommand(p => ((CharacterRow)p!).ConfirmRemove = false);
        PostCharacterCommand = new RelayCommand(p => PostCharacterAsync((CharacterRow)p!));
        // From a character's details (that character) or Home's feed (the moment says whose it is).
        PostHighlightCommand = new RelayCommand(p => _ = p switch
        {
            MomentRow m => PostHighlightAsync(m.Row, m.Character),
            HighlightRow h => PostHighlightAsync(h, SelectedFlavor?.SelectedCharacter),
            _ => Task.CompletedTask,
        });
        // A moment's kept screenshot, in Windows' picture viewer.
        // The button's answer is remembered (EventShots.Find, no disk probe per row), so a picture
        // deleted in Explorer meanwhile says so instead of doing nothing.
        ShowShotCommand = new RelayCommand(p =>
        {
            if (p is not string path) return;
            if (File.Exists(path)) Browser.Open(path);
            else Log.Warn($"That screenshot isn't there anymore: {path}");
        });
        SavePictureCommand = new RelayCommand(p => { if (p is CharacterRow c) SavePicture(c); });
        OpenTalentsCommand = new RelayCommand(OpenTalents);
        PostTalentsCommand = new RelayCommand(p =>
        {
            if (p is CharacterRow c) _ = PostTalentsAsync(c, null);
            else if (p is SpecBuildRow b) _ = PostTalentsAsync(b.Owner, b);
        });
        ExportCharacterCommand = new RelayCommand(p => { if (p is CharacterRow c) ExportCharacter(c); });
        ToggleCardOptionsCommand = new RelayCommand(_ => ShowCardOptions = !ShowCardOptions);
        AddTagCommand = new RelayCommand(p => AddTag((CharacterRow)p!));
        DeleteTagCommand = new RelayCommand(p => DeleteTag((string)p!));
        AskDeleteTagCommand = new RelayCommand(p => AskDeleteTag((ToggleOption)p!));
        ConfirmDeleteTagCommand = new RelayCommand(p => { if (((CharacterRow)p!).TagToDelete is { } tag) DeleteTag(tag); });
        CancelDeleteTagCommand = new RelayCommand(p => ((CharacterRow)p!).TagToDelete = null);
        TestKindCommand = new RelayCommand(p => SendKindTestAsync((string)p!));
        OpenUrlCommand = new RelayCommand(p => Browser.Open(p as string));
        ShowUninstallCommand = new RelayCommand(_ =>
        {
            Uninstall.Refresh();
            Page = "uninstall";
        });
        ShowDataCommand = new RelayCommand(_ =>
        {
            Data.Refresh();
            Page = "data";
        });
    }

    public bool Backfill { get; }
    public Config Config { get; private set; } = new();

    // config.json and the addon's Settings.lua are written in the background (ConfigStore), so a click
    // never waits for the disk. Every quit path flushes it (Shutdown, App).
    public ConfigStore Store { get; }
    public void SaveConfig() => Store.Save(Config);
    public UpdatesViewModel Updates { get; }
    public DiscordViewModel Discord { get; }
    public UninstallViewModel Uninstall { get; }
    public DataViewModel Data { get; }
    public AppearanceViewModel Appearance { get; }
    public StreamViewModel Stream { get; }
    public IntroViewModel Intro { get; }
    public SearchViewModel Search { get; }

    // Settings, Animations: slides, fades and the tab orb (Ui/Motion), or everything instant.
    public bool Animations
    {
        get => Config.Animations;
        set { Config.Animations = Motion.Enabled = value; SaveConfig(); Raise(nameof(Animations)); }
    }

    // The console slides out from the rail (hover or click) and hides again, unless it's pinned.
    // ConsoleAlert: a warning or error came in since it was last open (the rail's dot).
    bool consoleOpen;
    public bool ConsoleOpen
    {
        get => consoleOpen || Config.ConsolePinned;
        set
        {
            if (!Set(ref consoleOpen, value)) return;
            if (ConsoleOpen) ConsoleAlert = false;
        }
    }
    public bool ConsolePinned
    {
        get => Config.ConsolePinned;
        set
        {
            Config.ConsolePinned = value;
            SaveConfig();
            Raise(nameof(ConsolePinned));
            Raise(nameof(ConsoleOpen));
            if (value) ConsoleAlert = false;
        }
    }
    bool consoleAlert;
    public bool ConsoleAlert { get => consoleAlert; set => Set(ref consoleAlert, value); }
    ICommand? toggleConsole;
    public ICommand ToggleConsoleCommand => toggleConsole ??= new RelayCommand(_ => ConsoleOpen = !consoleOpen);

    public ObservableCollection<LogLine> Logs { get; } = [];
    public ObservableCollection<FlavorViewModel> FlavorTabs { get; } = [];

    // A game still on an older folder (Forever's beta): its warning shows on every tab, not just its own.
    public FlavorViewModel? OldFolderTab => FlavorTabs.FirstOrDefault(t => t.OldFolderNote is not null);

    FlavorViewModel? selectedFlavor;
    public FlavorViewModel? SelectedFlavor
    {
        get => selectedFlavor;
        set
        {
            var old = selectedFlavor;
            if (!Set(ref selectedFlavor, value) || value is null) return;
            if (old is not null) old.IsSelected = false;
            value.IsSelected = true;
            ShowListsWhereOpen();
            Appearance.Apply();
            Config.SelectedFlavor = value.Flavor.Key;
            SaveSoon(); // not on the click itself: the write waits for the disk
            Discord.Refresh();
            Search.Refresh();
        }
    }

    // "characters", "sharing" and so on.
    string page = "home";
    public string Page { get => page; set { if (Set(ref page, value)) ShowListsWhereOpen(); } }

    // Only the open tab's Items, Stats and Professions pages build their lists (IsShown).
    void ShowListsWhereOpen()
    {
        foreach (var tab in FlavorTabs)
        {
            tab.Items.IsShown = tab.IsSelected && page == "items";
            tab.Stats.IsShown = tab.IsSelected && page == "stats";
            tab.Professions.IsShown = tab.IsSelected && page == "professions";
        }
    }

    public ICommand SyncCommand { get; }
    public ICommand ShowPageCommand { get; }
    public event Action? PageReset;
    public ICommand OpenFriendCommand { get; }
    public ICommand OpenCharacterCommand { get; }
    public ICommand ResetPostingCommand { get; }
    public ICommand CopyPostingCommand { get; }
    public ICommand PastePostingCommand { get; }
    public ICommand RemoveCharacterCommand { get; }
    public ICommand OwnMainCommand { get; }
    public ICommand NotOwnMainCommand { get; }
    public ICommand PinCommand { get; }
    public ICommand UnpinCommand { get; }
    public ICommand IgnoreCharacterCommand { get; }
    public ICommand AskRemoveCommand { get; }
    public ICommand CancelRemoveCommand { get; }
    public ICommand PostCharacterCommand { get; }
    public ICommand PostHighlightCommand { get; }
    public ICommand ShowShotCommand { get; }
    public ICommand SavePictureCommand { get; }
    public ICommand OpenTalentsCommand { get; }
    public ICommand PostTalentsCommand { get; }
    public ICommand ExportCharacterCommand { get; }
    public ICommand ToggleCardOptionsCommand { get; }
    public ICommand AddTagCommand { get; }
    public ICommand DeleteTagCommand { get; }
    public ICommand AskDeleteTagCommand { get; }
    public ICommand ConfirmDeleteTagCommand { get; }
    public ICommand CancelDeleteTagCommand { get; }
    public ICommand TestKindCommand { get; }
    public ICommand OpenUrlCommand { get; }
    public ICommand ShowUninstallCommand { get; }
    public ICommand ShowDataCommand { get; }

    public async Task StartAsync()
    {
        Config = await Store.LoadAsync();
        Motion.Enabled = Config.Animations;
        Raise(nameof(ConsolePinned));
        Raise(nameof(ConsoleOpen));
        Log.Info("Character Tracker started.");
        Discord.ShowAddWebhook = Config.Webhooks.Count == 0;

        // On by default, so tracking is running before you start the game. Re-applied every start
        // so the startup entry follows the exe if it was moved.
        if (Config.OpenWithWow is null)
        {
            Config.OpenWithWow = true;
            SaveConfig();
        }
        Autostart.Apply(Config.OpenWithWow.Value);
        Raise(nameof(OpenWithWow));

        foreach (var f in Flavors.All)
        {
            var tab = new FlavorViewModel(this, f);
            tab.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(FlavorViewModel.OldFolderNote)) Raise(nameof(OldFolderTab)); };
            FlavorTabs.Add(tab);
        }
        // Opens on the last tab, unless that game is turned off and another one isn't.
        var last = FlavorTabs.FirstOrDefault(t => t.Flavor.Key == Config.SelectedFlavor) ?? FlavorTabs[0];
        SelectedFlavor = last.IsOn ? last : FlavorTabs.FirstOrDefault(t => t.IsOn) ?? last;

        Stream.Apply();
        // A new install gets the tour (screenshot runs only when they ask for it). Checked before the
        // tabs start, since finding the game saves its folder.
        if (Config.WantsIntro && ScreenshotMode.Target is null) Intro.OpenAt(IntroViewModel.Steps[0].Key);
        // Each tab finds its folder and checks its addon on the pool, and fills in when that's done.
        foreach (var tab in FlavorTabs) _ = tab.StartAsync();
        StartRecapTimer();
        _ = Task.Run(ExtractedFiles.CleanUp); // what older versions unpacked into %TEMP%
        _ = Task.Run(CharacterArt.RoundOffOldPortraits); // square in-game portraits from older versions
        if (Config.Webhooks.Count == 0)
            Log.Warn("No Discord webhook yet. Add one on Sharing so posts can go out.");
        await Task.WhenAll(FlavorTabs.Where(t => t.IsOn).Select(t => t.CheckDiscordAsync()));

        // Test runs stay off the network for this, unless they fake an old version to test it.
        if (ConfigStore.IsTest && Environment.GetEnvironmentVariable("CHARACTERTRACKER_FAKE_VERSION") is null) return;
        await Updates.StartAsync();
    }

    // The weekly recap (FlavorViewModel.PostRecapIfDueAsync): looked at every five minutes, so it goes
    // out a few minutes after its hour, or soon after the app opens when that time was missed.
    void StartRecapTimer()
    {
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMinutes(5) };
        timer.Tick += async (_, _) =>
        {
            foreach (var tab in FlavorTabs) await tab.PostRecapIfDueAsync(DateTimeOffset.Now);
        };
        timer.Start();
    }

    public void Shutdown()
    {
        SaveWaiting();
        foreach (var tab in FlavorTabs) tab.Shutdown();
        Stream.Shutdown();
        DayHistory.WaitForAllWrites();
        Store.Flush(); // last: what the steps above saved is on disk before the app goes
    }

    public static void OnUi(Action a)
    {
        var d = Application.Current?.Dispatcher;
        if (d is null) return;
        if (d.CheckAccess()) a(); else d.BeginInvoke(a);
    }

    // The ? menu in the header (the tour, what's new, commands, feedback, updates).
    bool showHelp;
    public bool ShowHelp { get => showHelp; set => Set(ref showHelp, value); }
    ICommand? openChangelog;
    public ICommand OpenChangelogCommand => openChangelog ??= new RelayCommand(_ => { ShowHelp = false; Updates.ShowChangelog = true; });

    // --- app settings (the Settings page, the gear in the header) ---

    // A tray icon starts at login, the window opens when WoW starts and goes back to the tray when
    // WoW closes. Off means a normal app you open and close yourself.
    public bool OpenWithWow
    {
        get => Config.OpenWithWow ?? false;
        set
        {
            Config.OpenWithWow = value;
            SaveConfig();
            Autostart.Apply(value);
            Raise(nameof(OpenWithWow));
            Log.Info(value
                ? "The app now opens when World of Warcraft starts (it waits in the tray)."
                : "The app no longer opens with World of Warcraft. Closing the window quits it.");
        }
    }

    public bool HideWhenGameCloses
    {
        get => Config.HideWhenGameCloses;
        set
        {
            Config.HideWhenGameCloses = value;
            SaveConfig();
            Raise(nameof(HideWhenGameCloses));
        }
    }

    // Off until turned on: a found update installs by itself, once no game is running.
    public bool AutoUpdate
    {
        get => Config.AutoUpdate;
        set
        {
            Config.AutoUpdate = value;
            SaveConfig();
            Raise(nameof(AutoUpdate));
            Log.Info(value
                ? "Updates now install by themselves when no game is running."
                : "Updates no longer install by themselves. The header offers them.");
            if (value) Updates.TryAutoInstall();
        }
    }

    // Shows the made-up Forever characters (Zeb, Fågelmannen, Goggo) for testing. Not saved.
    bool showTestCharacters;
    public bool ShowTestCharacters
    {
        get => showTestCharacters;
        set
        {
            if (!Set(ref showTestCharacters, value)) return;
            foreach (var tab in FlavorTabs) tab.Refresh();
            if (!value) return;
            if (FlavorTabs.FirstOrDefault(t => t.Flavor.HasRulesets) is { IsOn: true } forever) SelectedFlavor = forever; // where the test characters are
            Log.Info("Test characters on (Forever tab). They're never posted on their own, but Test buttons and Post to Discord work with them.");
        }
    }

    // --- Sync now: reads the game's saved data again and posts what's new; the button spins meanwhile ---

    bool isSyncing;
    public bool IsSyncing { get => isSyncing; set => Set(ref isSyncing, value); }

    async Task SyncNowAsync(object? _)
    {
        if (SelectedFlavor?.Tracker is not { } tracker) return;
        IsSyncing = true;
        Log.Info($"[{SelectedFlavor.Name}] Syncing...");
        RefreshArmoryPictures();
        var started = DateTime.Now;
        try { await tracker.SyncAsync(report: true); }
        finally
        {
            // Long enough to see that something happened, even when the sync is instant.
            var left = TimeSpan.FromMilliseconds(600) - (DateTime.Now - started);
            if (left > TimeSpan.Zero) await Task.Delay(left);
            IsSyncing = false;
        }
    }

    // Armory pictures are kept two days (ImageCache); Sync now gets them all again right away (the
    // author's pick), the addon's copies included.
    void RefreshArmoryPictures()
    {
        ImageCache.RefreshArmory();
        CharacterArt.ForgetArmory();
        AddonPortraits.RefreshArmory();
        foreach (var tab in FlavorTabs) tab.RefreshPictures();
    }

    public void CheckDiscordAll()
    {
        foreach (var tab in FlavorTabs) _ = tab.CheckDiscordAsync();
    }

    // --- the character card (Post to Discord) ---

    // What the character card includes (the gear next to Post to Discord). Same for every character.
    public static readonly (string Key, string Label)[] CardParts =
    [
        ("ilvl", "Item level"), ("played", "Total played"), ("gold", "Gold"), ("crests", "Crests"),
        ("professions", "Professions"), ("talents", "Talents"), ("stats", "Stats"), ("guild", "Guild"), ("zone", "Last seen"),
        ("levels", "Recent levels"), ("highlights", "Highlights"),
    ];

    IReadOnlyList<ToggleOption>? cardOptions;
    public IReadOnlyList<ToggleOption> CardOptions => cardOptions ??= CardParts
        .Select(p => new ToggleOption(p.Label, !Config.CardHidden.Contains(p.Key), on =>
        {
            Config.CardHidden.Remove(p.Key);
            if (!on) Config.CardHidden.Add(p.Key);
            SaveConfig();
        }))
        .ToList();

    bool showCardOptions;
    public bool ShowCardOptions { get => showCardOptions; set => Set(ref showCardOptions, value); }

    // Opens a build in Wowhead's talent calculator: the character's active one, or its other dual spec.
    void OpenTalents(object? p)
    {
        if (SelectedFlavor is not { } tab) return;
        var url = p switch
        {
            CharacterRow c => Wowhead.TalentCalcUrl(tab.Flavor, c.ClassFile, c.TalentCalc, c.TalentExport),
            SpecBuildRow b => Wowhead.TalentCalcUrl(tab.Flavor, b.Owner.ClassFile, b.TalentCalc, ""),
            _ => null,
        };
        if (url is not null) Browser.Open(url);
    }

    // Posts the character's talents (level, race, class, the build and its Wowhead link) to the
    // webhooks a character card would go to. other: the dual spec that isn't active, null for the active one.
    async Task PostTalentsAsync(CharacterRow c, SpecBuildRow? other)
    {
        if (SelectedFlavor is not { } tab) return;
        foreach (var w in WebhooksFor(tab, c))
            if (await PosterFor(tab, w).PostTalentsAsync(c, other))
                Log.Success($"[{tab.Name}] Posted {c.Name}'s {(other is null ? "" : other.Build.Name.ToLowerInvariant() + " ")}talents to \"{w.Name}\".");
    }

    // Saves a copy of your character's in-game picture, named after the character (the kept file is
    // named by its GUID), where the user picks.
    void SavePicture(CharacterRow c)
    {
        if (c.GamePictureFile is not { } file || !File.Exists(file)) return;
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            FileName = string.Concat(c.FullName.Split(Path.GetInvalidFileNameChars())) + ".png",
            DefaultExt = ".png",
            Filter = "PNG picture (*.png)|*.png",
        };
        if (dialog.ShowDialog() != true) return;
        try
        {
            File.Copy(file, dialog.FileName, overwrite: true);
            Log.Success($"Saved {c.Name}'s picture to {dialog.FileName}.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"Couldn't save {c.Name}'s picture: {ex.Message}");
        }
    }

    // Saves the character as a JSON file for the armory proof of concept (ArmoryExport), where the user picks.
    void ExportCharacter(CharacterRow c)
    {
        if (SelectedFlavor is not { } tab) return;
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            FileName = ArmoryExport.FileName(c),
            DefaultExt = ".json",
            Filter = "JSON file (*.json)|*.json",
        };
        if (dialog.ShowDialog() != true) return;
        try
        {
            Files.WriteAtomic(dialog.FileName, ArmoryExport.ToJson(ArmoryExport.From(c, tab.Flavor, Updater.Current, DateTimeOffset.Now)));
            Log.Success($"[{tab.Name}] Exported {c.Name} to {dialog.FileName}.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"[{tab.Name}] Couldn't save {c.Name}'s export: {ex.Message}");
        }
    }

    // --- notes ---

    public string NoteFor(string guid) => Config.NoteOf(guid);

    // Notes edited in game (read from the saved file): the ones newer than the app's replace them.
    public void TakeGameNotes(IEnumerable<GameNote> notes)
    {
        var taken = notes.Where(Config.TakeNewerNote).ToList();
        if (taken.Count == 0) return;
        SaveConfig();
        foreach (var tab in FlavorTabs) tab.NotesChanged(hint: false);
        foreach (var n in taken) Log.Info($"Took the note for {FlavorTabs.Select(t => t.RowFor(n.Guid)?.Name).FirstOrDefault(s => s is not null) ?? "a character"} from the game.");
    }

    // Friends' nicknames set in game, newer than the app's: every tab shows them, and every game's
    // Settings.lua gets them (the other game's addon shows the same names).
    public void TakeGameNicknames(IEnumerable<GameNickname> names)
    {
        var taken = names.Where(Config.TakeNewerNickname).ToList();
        if (taken.Count == 0) return;
        FriendsShownChanged();
        foreach (var n in taken) Log.Info($"Took the nickname for {n.Tag} from the game.");
    }

    // The Friends page's order dragged in game, newer than the app's: every tab shows it.
    public void TakeGameFriendOrder(GameFriendOrder? order)
    {
        if (Config.TakeNewerFriendOrder(order)) FriendsShownChanged();
    }

    // Dragged on the Friends page (the friends that page shows, in their new order): merged into the
    // whole order, saved, and every game's addon shows it.
    public void SetFriendOrder(IReadOnlyList<string> shown)
    {
        Config.FriendOrder = FriendOrder.Merge(Config.FriendOrder, shown);
        Config.FriendOrderAt = Math.Max(DateTimeOffset.UtcNow.ToUnixTimeSeconds(), Config.FriendOrderAt + 1);
        FriendsShownChanged();
    }

    // Friends' names or order changed: saved, every tab's Friends page redrawn, every game's Settings.lua written.
    void FriendsShownChanged()
    {
        SaveConfig();
        foreach (var tab in FlavorTabs)
        {
            tab.Friends.NamesChanged();
            tab.WriteAddonSettings();
        }
    }

    // Saved a moment after the last keystroke, not on every one.
    public void SaveNote(string guid, string text)
    {
        Config.SetNote(guid, text, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        SaveSoon(addonSettings: true); // /wct note reads it from Settings.lua
    }

    // Settings that change many times a second (sliders, typing) are saved a moment after the last
    // change instead of on every one. addonSettings: the game's Settings.lua is written then too (notes,
    // typed posting settings). Shutdown saves what's still waiting.
    System.Windows.Threading.DispatcherTimer? saveTimer;
    bool addonSettingsWaiting;

    public void SaveSoon(bool addonSettings = false)
    {
        addonSettingsWaiting |= addonSettings;
        if (saveTimer is null)
        {
            saveTimer = new() { Interval = TimeSpan.FromSeconds(1) };
            saveTimer.Tick += (_, _) => SaveWaiting();
        }
        saveTimer.Stop();
        saveTimer.Start();
    }

    void SaveWaiting()
    {
        if (saveTimer is not { IsEnabled: true }) return;
        saveTimer.Stop();
        SaveConfig();
        if (!addonSettingsWaiting) return;
        addonSettingsWaiting = false;
        foreach (var tab in FlavorTabs) tab.NotesChanged(); // writes Settings.lua (and hints a /reload)
    }

    // --- tags ---

    public IReadOnlyList<ToggleOption> TagOptionsFor(string guid) =>
        Config.Tags.Select(tag => new ToggleOption(tag, Config.TagsOf(guid).Contains(tag), on => SetTag(guid, tag, on))).ToList();

    void SetTag(string guid, string tag, bool on)
    {
        Config.SetTag(guid, tag, on);
        SaveConfig();
    }

    // Makes a new tag (if it's new) and puts it on the character.
    void AddTag(CharacterRow c)
    {
        var tag = c.NewTag.Trim();
        if (tag.Length == 0) return;
        if (!Config.Tags.Contains(tag, StringComparer.OrdinalIgnoreCase)) Config.Tags.Add(tag);
        tag = Config.Tags.First(t => t.Equals(tag, StringComparison.OrdinalIgnoreCase));
        SetTag(c.Guid, tag, true);
        c.NewTag = "";
        RefreshTags();
        Log.Info($"Tagged {c.Name} as \"{tag}\". Webhooks can be set to post only for tags, under the gear.");
    }

    // The x on a character's tag chip: a tag no character or webhook uses goes at once; one in use
    // asks first, under the tags, naming who has it.
    void AskDeleteTag(ToggleOption chip)
    {
        var tag = chip.Name;
        var rows = FlavorTabs.SelectMany(t => t.Characters.Concat(t.IgnoredCharacters)).DistinctBy(c => c.Guid).ToList();
        var tagged = Config.CharacterTags.Where(kv => kv.Value.Contains(tag)).Select(kv => kv.Key).ToList();
        var names = tagged.Select(g => rows.FirstOrDefault(c => c.Guid == g)?.Name).OfType<string>()
            .Order(StringComparer.CurrentCultureIgnoreCase).ToList();
        if (tagged.Count > names.Count) names.Add(tagged.Count - names.Count == 1 ? "a character not in your list" : $"{tagged.Count - names.Count} characters not in your list");
        var hooks = Config.Webhooks.Where(w => w.Tags?.Contains(tag) == true).Select(w => w.Name.Length > 0 ? w.Name : "(no name)").ToList();
        if (names.Count == 0 && hooks.Count == 0) { DeleteTag(tag); return; }
        foreach (var c in rows) c.TagToDelete = null;
        if (rows.FirstOrDefault(c => c.TagOptions.Contains(chip)) is not { } row) return;
        row.DeleteTagQuestion = Format.DeleteTagQuestion(tag, names, hooks, [.. Config.OnlyBy(tag).Select(w => w.Name.Length > 0 ? w.Name : "(no name)")]);
        row.TagToDelete = tag;
    }

    // "Delete this tag everywhere": after the ask under a character's tags, or a webhook tag chip's right-click menu.
    void DeleteTag(string tag)
    {
        var off = Config.DeleteTag(tag);
        SaveConfig();
        RefreshTags();
        Log.Info($"Deleted the tag \"{tag}\" from all characters and webhooks."
            + (off.Count > 0 ? $" It was the only tag of {Format.AndList(off)}, which {(off.Count == 1 ? "is" : "are")} turned off now instead of posting for every character." : ""));
    }

    void RefreshTags()
    {
        foreach (var tab in FlavorTabs)
            foreach (var c in tab.Characters) c.TagOptions = TagOptionsFor(c.Guid);
        Discord.Refresh();
    }

    // --- posting from the app ---

    public DiscordPoster PosterFor(FlavorViewModel tab, WebhookInfo w) =>
        new(w.Url, tab.Flavor, Config.For(tab.Flavor).NameStyle, guid => Config.StandardPortraits.Contains(guid), guid => tab.RowFor(guid)?.Picture);

    // The tab's webhooks that take this character: on Forever only those for its ruleset, and only
    // webhooks that post for its tags. Says so in the console when there are none.
    List<WebhookInfo> WebhooksFor(FlavorViewModel tab, CharacterRow c, string? moment = null)
    {
        var hooks = Config.WebhooksFor(tab.Flavor, c.Guid, c.Ruleset, c.Hardcore, moment, c.Guild);
        if (hooks.Count == 0 && moment is not null && Config.WebhooksFor(tab.Flavor, c.Guid, c.Ruleset, c.Hardcore, guild: c.Guild).Count > 0)
            Log.Warn($"[{tab.Name}] No webhook takes {MomentName(moment)} posts. Pick it under a webhook's Moments on Sharing, or pick none there for all of them.");
        else if (hooks.Count == 0)
            Log.Warn($"[{tab.Name}] No webhook to post {c.Name} to. Turn one on under Sharing" +
                     (tab.Flavor.HasRulesets ? $" (and check it takes {c.Ruleset} characters)." : "."));
        return hooks;
    }

    static string MomentName(string key) =>
        Moments.WebhookChoices.FirstOrDefault(c => c.Key == key).Name ?? key;

    // Sends the character's card to the webhooks that take this character.
    async Task PostCharacterAsync(CharacterRow c)
    {
        if (SelectedFlavor is not { } tab) return;
        var hooks = WebhooksFor(tab, c);
        if (hooks.Count == 0) return;
        var hidden = Config.CardHidden.ToList();
        var card = await CardImage.RenderAsync(c, tab.Flavor, hidden, Config.For(tab.Flavor).NameStyle);
        foreach (var w in hooks)
            if (await PosterFor(tab, w).PostCharacterAsync(c, hidden, card))
                Log.Success($"[{tab.Name}] Posted {c.Name}'s character card to \"{w.Name}\".");
    }

    // Posts one highlight (a loot, boss kill, mount...) from the character details, to the same
    // webhooks a character card would go to.
    async Task PostHighlightAsync(HighlightRow h, CharacterRow? c)
    {
        if (SelectedFlavor is not { } tab || h.Source is not { } e || c is null) return;
        foreach (var w in WebhooksFor(tab, c, Moments.KeyOf(e))) // says so when there's none
            if (await PosterFor(tab, w).PostAsync(e) == Services.Discord.DiscordWebhook.Result.Sent)
            {
                Log.Success($"[{tab.Name}] Posted {h.Text.Trim()} to \"{w.Name}\".");
                tab.Home.MarkPosted(e.Id);
            }
    }

    // A game started or closed: Home says Playing now or Last played, and each tab's Screenshots
    // channel polls only while its own game runs.
    public void GameStartedOrStopped()
    {
        foreach (var tab in FlavorTabs)
        {
            tab.Tracker?.GamesChanged();
            tab.RefreshHome();
        }
    }

    // The Test buttons on the "What gets posted" page: a sample of that kind of post.
    async Task SendKindTestAsync(string kind)
    {
        if (SelectedFlavor is not { } tab) return;
        var hooks = Config.ActiveWebhooks(tab.Flavor);
        if (hooks.Count == 0)
        {
            Log.Warn($"[{tab.Name}] Turn on a webhook on Sharing first.");
            return;
        }
        var sample = tab.SampleEntry(kind);
        // Only where that moment would go (a webhook's Moments), like the real post.
        var moment = Moments.KeyOf(sample);
        hooks = [.. hooks.Where(w => tab.Settings.PostsTo(w, moment))];
        if (hooks.Count == 0)
        {
            Log.Warn($"[{tab.Name}] No webhook takes {MomentName(moment!)} posts. Pick it under a webhook's Moments on Sharing, or pick none there for all of them.");
            return;
        }
        foreach (var w in hooks)
            if (await PosterFor(tab, w).PostAsync(sample, isTest: true) == Services.Discord.DiscordWebhook.Result.Sent)
                Log.Success($"[{tab.Name}] Test {kind} post sent to \"{w.Name}\".");
    }
}
