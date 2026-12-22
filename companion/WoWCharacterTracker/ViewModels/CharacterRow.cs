using System.Windows.Media;

namespace WoWCharacterTracker.ViewModels;

// One character in the list and its details: the latest snapshot, filled in from its events.
sealed class CharacterRow : Observable
{
    public required string Guid { get; init; }
    public required string Name { get; init; }
    public required string Realm { get; init; }
    public required int Level { get; init; }
    public bool AtMaxLevel { get; init; } // at the game's level cap: level times are old news
    public required string ClassName { get; init; }
    public required string ClassFile { get; init; }
    public required string Race { get; init; }
    public required string RaceFile { get; init; }
    public required string Sex { get; init; }
    public required string Spec { get; init; }
    public required string Role { get; init; }
    public required double ItemLevel { get; init; }
    public required long Played { get; init; }
    public required string Zone { get; init; }
    public required string Professions { get; init; }
    public required string Talents { get; init; }
    public required long LastSeen { get; init; }
    public required bool Hardcore { get; init; }
    public required string Ruleset { get; init; }
    public required bool Dead { get; init; }
    public required long Money { get; init; }   // copper
    public required string Crests { get; init; }
    // A Battle.net friend's character (the Friends page): shown, never yours to post, tag or remove.
    public bool IsFriend { get; set; }
    public bool IsOwn => !IsFriend;
    public string FriendTag { get; set; } = "";
    string friendName = "";
    public string FriendName // nickname, else the BattleTag
    {
        get => friendName;
        set
        {
            if (!Set(ref friendName, value) || recipeBook is not null) return;
            recipeProfessions = null; // they say whose they are
            Raise(nameof(RecipeProfessions)); Raise(nameof(NoRecipesText));
        }
    }
    // Friends page: whether this friend's characters show under their header (clicking the header
    // folds them; FriendsViewModel keeps who's folded, Config.FoldedFriends).
    bool friendOpen = true;
    Action<bool>? friendFolded;
    public bool FriendOpen
    {
        get => friendOpen;
        set { if (Set(ref friendOpen, value)) friendFolded?.Invoke(value); }
    }
    public void SetFriendOpen(bool open, Action<bool> changed)
    {
        friendFolded = null;
        FriendOpen = open;
        friendFolded = changed;
    }
    // When your addon last heard from that friend (their contact's `seen`), shown as "updated 5m ago".
    long friendSynced;
    public long FriendSynced { get => friendSynced; set { if (Set(ref friendSynced, value)) { Raise(nameof(FriendSyncedText)); Raise(nameof(FriendSeenLine)); } } }
    string friendSharesText = "";
    public string FriendSharesText { get => friendSharesText; set => Set(ref friendSharesText, value); } // "Shares with you: gear, talents" on the friend's header
    public string FriendSyncedText => FriendSynced > 0 ? $"updated {Format.Ago(FriendSynced)}" : "not updated yet";
    bool isHiddenFriend;
    public bool IsHiddenFriend { get => isHiddenFriend; set => Set(ref isHiddenFriend, value); } // hidden on the Friends page, shown anyway
    // A friend's main: the one you picked for them (Config.FriendMains, MainPickedHere), else the one
    // they marked as their own main (FriendContact.Main).
    bool isFriendMain;
    public bool IsFriendMain { get => isFriendMain; set { if (Set(ref isFriendMain, value)) RaiseMain(); } }
    public bool IsTheirOwnMain { get; set; } // the friend marked it as their main (FriendContact.Main)
    bool mainPickedHere;
    public bool MainPickedHere { get => mainPickedHere; set { if (Set(ref mainPickedHere, value)) RaiseMain(); } }
    public bool ShowsUnsetFriendMain => IsFriendMain && MainPickedHere; // yours to unset
    public bool ShowsTheirOwnMain => IsFriendMain && !MainPickedHere; // they picked it
    // Your own main (one per game, sent to friends) and pinned characters, which lead your lists.
    bool isOwnMain;
    public bool IsOwnMain { get => isOwnMain; set { if (Set(ref isOwnMain, value)) RaiseMain(); } }
    bool isPinned;
    public bool IsPinned { get => isPinned; set { if (Set(ref isPinned, value)) RaiseMain(); } }
    public bool ShowsMainTag => IsFriendMain || IsOwnMain;
    public string MainTagTip => IsOwnMain ? "Your main character: it leads your list, and friends you share with see it first"
        : MainPickedHere ? "Main character, picked by you: it leads their card and their list"
        : "Main character, picked by them: it leads their card and their list";
    void RaiseMain()
    {
        foreach (var name in new[] { nameof(ShowsUnsetFriendMain), nameof(ShowsTheirOwnMain), nameof(ShowsMainTag), nameof(MainTagTip) })
            Raise(name);
    }
    // A friend's character raced against one of yours (FriendsViewModel), null when none share a level.
    LevelRaceRow? rival;
    public LevelRaceRow? Rival
    {
        get => rival;
        set
        {
            if (rival?.Against == value?.Against && (rival?.Lines ?? []).SequenceEqual(value?.Lines ?? [])) return;
            rival = value;
            Raise(nameof(Rival)); Raise(nameof(HasRival));
        }
    }
    public bool HasRival => Rival is not null;
    public bool ShowsGold => IsOwn || HasMoney; // a friend who doesn't share gold has none to show
    public string Guild { get; init; } = "";
    public bool HasGuild => Guild.Length > 0;
    public string Surname { get; init; } = "";
    public string TalentPicks { get; init; } = ""; // Forever: "spellID~rank~maxRank~tree,..."
    public IReadOnlyList<IconChip> TalentPickList { get; private set; } = [];
    public bool HasTalentPicks => TalentPickList.Count > 0;
    public string TalentExport { get; init; } = ""; // the game's loadout string (retail)
    public bool HasTalentExport => TalentExport.Length > 0;
    string region = "";
    public string Region // "eu", "us"... for the Retail render and the armory (friends get yours)
    {
        get => region;
        set { if (Set(ref region, value)) { Raise(nameof(RealmText)); Raise(nameof(ArmoryUrl)); Raise(nameof(HasArmoryLink)); } }
    }
    public string RealmText => Realms.Label(Region, Realm);
    public string ArmoryGame { get; init; } = ""; // Flavor.ArmoryGame
    public string? ArmoryUrl => IsTest ? null : BlizzardArmory.ProfileUrl(ArmoryGame, Region, Name, Surname);
    public bool HasArmoryLink => ArmoryUrl is not null;
    public string TalentCalc { get; init; } = ""; // Forever: Wowhead classic-style code, "--505..."
    public bool HasTalentLink => HasTalentExport || TalentCalc.Length > 0;
    // Forever dual spec: the build that isn't active, null without a second spec (or before both were seen).
    public SpecBuildRow? OtherSpec { get; private set; }
    public bool HasOtherSpec => OtherSpec is not null;
    // With two specs, one build shows at a time: the active one, or the other after the switch button.
    bool showOtherSpec;
    public bool ShowOtherSpec
    {
        get => showOtherSpec;
        set
        {
            if (!Set(ref showOtherSpec, value)) return;
            Raise(nameof(ShowsActiveTalents)); Raise(nameof(TalentsLabel)); Raise(nameof(SwitchSpecText));
        }
    }
    public bool ShowsActiveTalents => !ShowOtherSpec;
    RelayCommand? switchSpec;
    public RelayCommand SwitchSpecCommand => switchSpec ??= new RelayCommand(_ => ShowOtherSpec = !ShowOtherSpec);
    // The active spec's name: the group the other build isn't.
    string ActiveSpecName => OtherSpec?.Build.Group == 1 ? "SECONDARY" : "PRIMARY";
    public string TalentsLabel => OtherSpec switch
    {
        null => "TALENTS",
        { } o when ShowOtherSpec => $"{o.Build.Name.ToUpperInvariant()} TALENTS (INACTIVE)",
        _ => $"ACTIVE TALENTS ({ActiveSpecName})",
    };
    public string SwitchSpecText => ShowOtherSpec ? "Show active spec" : $"Show {OtherSpec?.Build.Name.ToLowerInvariant()} spec";
    public string Stats { get; init; } = "";        // "Strength~120,Crit~5.2%,..."
    public string Recipes { get; init; } = "";      // "Alchemy~Potions=2330/Elixirs=2329" lines (ProfessionSkills.Recipes)
    IReadOnlyDictionary<string, IReadOnlyList<RecipeGroup>>? recipeLists;
    public IReadOnlyList<RecipeGroup> RecipesOf(string profession) =>
        (recipeLists ??= ProfessionSkills.Recipes(Recipes)).GetValueOrDefault(profession) ?? [];

    // The Recipes tab: each profession with what the character knows of it (like the addon's button
    // per profession), and the open one's recipes in a window like the game's (RecipeBook). The
    // overview's profession bars open it too. Only professions with recipes open; the others say why.
    IReadOnlyList<ProfessionCharacter>? recipeProfessions;
    public IReadOnlyList<ProfessionCharacter> RecipeProfessions => recipeProfessions ??=
        [.. ProfessionSkills.Parse(Professions).Select(s => ProfessionCharacter.Of(this, s, IsFriend ? FriendName : ""))];
    public bool HasRecipes => RecipeProfessions.Any(p => p.HasRecipes);
    public string NoRecipesText => (IsFriend, RecipeProfessions.Count > 0) switch
    {
        (false, true) => "No recipes yet. Open a profession once in game and its recipes show up here.",
        (false, false) => "No professions yet.",
        (true, true) => $"No recipes shared yet. They show up once {FriendName} opens a profession in game with the addon.",
        (true, false) => "No professions shared.",
    };
    RecipeBook? recipeBook;
    public RecipeBook? RecipeBook
    {
        get => recipeBook;
        private set
        {
            if (!Set(ref recipeBook, value)) return;
            foreach (var p in RecipeProfessions) p.IsOpen = p == value?.Line;
            Raise(nameof(OpenRecipeProfession));
        }
    }
    public string OpenRecipeProfession => RecipeBook?.Line.Profession ?? "";
    RelayCommand? openRecipes;
    // From the Recipes tab's switch or an overview bar: a ProfessionCharacter, or a profession's name.
    public RelayCommand OpenRecipesCommand => openRecipes ??= new RelayCommand(p => OpenRecipes(p switch
    {
        ProfessionCharacter line => line.Profession,
        string name => name,
        _ => null,
    }));
    // After every row was made anew (Sync now): the same tab open as before, on the same profession's recipes.
    public void KeepTabFrom(CharacterRow? old)
    {
        if (old is null || ReferenceEquals(old, this)) return;
        if (old.DetailTab == "recipes" && old.OpenRecipeProfession.Length > 0) OpenRecipes(old.OpenRecipeProfession);
        DetailTab = old.DetailTab;
    }

    public void OpenRecipes(string? profession = null)
    {
        var line = RecipeProfessions.FirstOrDefault(p => p.HasRecipes && (profession is null || p.Profession == profession));
        if (line is null) return;
        if (RecipeBook?.Line.Profession != line.Profession) RecipeBook = new RecipeBook(line);
        DetailTab = "recipes";
    }
    // Factions and standings (Reputations.Parse), saved file only: renown first, then the highest.
    // The overview shows the first few until "Show all" is clicked.
    public string Reputations { get; init; } = "";
    const int ReputationsShownFirst = 8;
    IReadOnlyList<ReputationRow>? reputationList;
    public IReadOnlyList<ReputationRow> ReputationList => reputationList ??=
        [.. Services.Reputations.Sorted(Services.Reputations.Parse(Reputations)).Select(r => new ReputationRow(r))];
    public bool HasReputations => ReputationList.Count > 0;
    bool allReputations;
    public IReadOnlyList<ReputationRow> ReputationsShown => allReputations ? ReputationList : [.. ReputationList.Take(ReputationsShownFirst)];
    public bool HasMoreReputations => !allReputations && ReputationList.Count > ReputationsShownFirst;
    public string MoreReputationsText => $"Show all {ReputationList.Count}";
    RelayCommand? allReputationsCommand;
    public RelayCommand ShowAllReputationsCommand => allReputationsCommand ??= new RelayCommand(_ =>
    {
        allReputations = true;
        Raise(nameof(ReputationsShown));
        Raise(nameof(HasMoreReputations));
    });
    // The lists below are made once, until the row's data changes (TakeFrom), not on every read:
    // bindings, sorting and the card all read them.
    IReadOnlyList<(string Name, string Value)>? statList;
    public IReadOnlyList<(string Name, string Value)> StatList => statList ??= Stats.Split(',', StringSplitOptions.RemoveEmptyEntries)
        .Select(p => p.Split('~')).Where(p => p.Length == 2).Select(p => (p[0], p[1])).ToList();
    IReadOnlyList<IconChip>? statChips;
    public IReadOnlyList<IconChip> StatChips => statChips ??= StatList.Select(s => new IconChip($"{s.Name} {s.Value}",
        Wowhead.StatIcons.TryGetValue(s.Name, out var icon) ? Wowhead.IconUrl(icon, "small") : null, s.Name)).ToList();
    public bool HasStats => Stats.Length > 0;
    public string FullName => Surname.Length > 0 ? $"{Name} {Surname}" : Name;
    // The Home card's big name: the surname on a row of its own once the whole name passes 12 letters
    // (a first name and a surname are each at most 12), so a long name never gets cut off.
    public string HeroName => Surname.Length > 0 && FullName.Length > 12 ? $"{Name}\n{Surname}" : FullName;

    // What isn't known is left out (its cell or line hidden), never shown as "-" or "?": the no
    // meaningless data rule. Sorting uses the numbers, not these texts.
    public string? MoneyText => Money > 0 ? Format.Money(Money) : null; // the gold cell's tooltip
    public bool HasMoney => Money > 0;
    public IReadOnlyList<Coin> MoneyCoins => Coin.Full(Money);
    public IReadOnlyList<Coin> ShortCoins => Coin.Short(Money);
    public bool HasCrests => Crests.Length > 0;
    public string Keystone { get; init; } = "";      // retail: "level~mapID~dungeon", "none"
    public string KeystoneText => Format.Keystone(Keystone);
    public bool HasKeystone => KeystoneText.Length > 0;
    public int MplusScore { get; init; }            // retail: the Mythic+ score, 0 = none
    public string PvpRatings { get; init; } = "";   // retail: "bracket~rating,..."
    IReadOnlyList<IconChip>? ratingChips;
    public IReadOnlyList<IconChip> RatingChips => ratingChips ??= Format.Ratings(MplusScore, PvpRatings).Select(r => new IconChip($"{r.Name} {r.Rating}",
        Wowhead.RatingIcons.TryGetValue(r.Name, out var icon) ? Wowhead.IconUrl(icon, "small") : null,
        r.Name == "Mythic+" ? "Mythic+ score" : $"{r.Name} rating")).ToList();
    string? ratingsText;
    public string RatingsText => ratingsText ??= Format.RatingsText(MplusScore, PvpRatings);
    public bool HasRatings => RatingsText.Length > 0;
    // The highest of the Mythic+ score and the PvP ratings, for sorting by rating.
    int? bestRating;
    public int BestRating => bestRating ??= Format.Ratings(MplusScore, PvpRatings).Select(r => r.Rating).DefaultIfEmpty(0).Max();
    public IReadOnlyList<IconChip> CrestList { get; private set; } = [];
    public IReadOnlyList<IconChip> ProfessionList { get; private set; } = [];
    public bool HasProfessions => ProfessionList.Count > 0;
    // Yours always ("None yet" without any); a friend's only when they share them.
    public bool ShowsProfessions => IsOwn || HasProfessions;
    public required IReadOnlyList<LevelRow> Levels { get; init; }
    public required IReadOnlyList<HighlightRow> Highlights { get; init; }
    public IReadOnlyList<Entry> Events { get; init; } = []; // oldest first (ArmoryExport)
    public Inventory? Inventory { get; init; } // what the character carries, as saved (the Items page)
    // The Gear and bags tab, built the first time it's shown: it makes an item (and a Wowhead
    // lookup) per slot, which for dozens of characters at startup froze the window.
    public Func<CharacterGear>? MakeGear { private get; init; }
    CharacterGear? gear;
    public CharacterGear Gear => gear ??= MakeGear?.Invoke() ?? CharacterGear.Empty;

    // When this character's saved inventory is the same one, the gear tab built before is kept
    // instead of building every bag and bank slot again.
    bool SameGear(CharacterRow other) => Inventory is { } mine && other.Inventory is { } its
        && (ReferenceEquals(mine, its) || mine.SameAs(its)) && other.ClassFile == ClassFile && other.Spec == Spec;
    public void KeepGearFrom(CharacterRow old)
    {
        if (old.gear is { } built && SameGear(old)) gear = built;
    }

    // --- a new read of the game's data (CharacterRows) ---

    // How many times the row got new values, for what is built from rows (the Professions page).
    public int Version { get; private set; }

    // Everything Build fills in: the properties only settable while a row is made.
    static readonly System.Reflection.PropertyInfo[] Built = [.. typeof(CharacterRow).GetProperties()
        .Where(p => p.SetMethod?.ReturnParameter.GetRequiredCustomModifiers().Contains(typeof(System.Runtime.CompilerServices.IsExternalInit)) == true)];

    // The character did something: this row becomes the fresh one, and what's the user's (the open
    // tab, the note, a tag being typed) or looked up (the picture) stays. On the UI thread.
    public void TakeFrom(CharacterRow fresh)
    {
        var sameRecipes = Recipes == fresh.Recipes && Professions == fresh.Professions;
        if (!SameGear(fresh)) gear = null;
        foreach (var p in Built) p.SetValue(this, p.GetValue(fresh));
        if (fresh.Region.Length > 0) Region = fresh.Region;
        OtherSpec = fresh.OtherSpec is { } other ? new SpecBuildRow(this, other.Build) : null;
        if (OtherSpec is null) showOtherSpec = false;
        (reputationList, statList, statChips, ratingChips, ratingsText, bestRating, timed) = (null, null, null, null, null, null, null);
        if (!sameRecipes)
        {
            (recipeLists, recipeProfessions) = (null, null);
            if (recipeBook is { } open)
            {
                recipeBook = null;
                if (RecipeProfessions.FirstOrDefault(p => p.HasRecipes && p.Profession == open.Line.Profession) is { } line) RecipeBook = new RecipeBook(line);
            }
        }
        Version++;
        Raise(""); // everything bound to the row
        LoadIconsAgain();
    }

    // Nothing new: only "5m ago" moves on, and what wasn't found last time may be there now.
    public void TimePassed()
    {
        foreach (var name in new[] { nameof(LastSeenText), nameof(LevelPercentTip), nameof(FriendSyncedText), nameof(FriendSeenLine) }) Raise(name);
        foreach (var h in Highlights) h.LookForShotAgain();
        if (CrestList.Concat(TalentPickList).Any(c => c.Info?.CanRetry == true) || Highlights.Any(h => h.Info?.CanRetry == true)) LoadIconsAgain();
    }

    // Only when they were loaded: the character was opened.
    void LoadIconsAgain()
    {
        if (icons is null || Game is not { } game) return;
        icons = null;
        _ = LoadIconsAsync(game);
    }

    // The character's timed levels, worked out once.
    IReadOnlyList<LevelStats.Level>? timed;
    public IReadOnlyList<LevelStats.Level> Timed => timed ??= LevelStats.Timed(Events);
    public CharacterLeveling Leveling { get; init; } = new();

    // The details are split into tabs: "overview", "gear" (gear and bags), "leveling", "highlights", "recipes" and "notes".
    string detailTab = "overview";
    public string DetailTab
    {
        get => detailTab;
        set
        {
            if (!Set(ref detailTab, value)) return;
            Raise(nameof(IsOverviewTab)); Raise(nameof(IsGearTab)); Raise(nameof(IsLevelingTab)); Raise(nameof(IsNotesTab)); Raise(nameof(IsHighlightsTab));
            Raise(nameof(IsRecipesTab));
            if (value == "recipes" && RecipeBook is null) OpenRecipes();
        }
    }
    public bool IsRecipesTab { get => DetailTab == "recipes"; set { if (value) DetailTab = "recipes"; } }
    public bool IsHighlightsTab { get => DetailTab == "highlights"; set { if (value) DetailTab = "highlights"; } }

    // The Overview shows the newest few; the Highlights tab has them all.
    const int HighlightPreview = 5;
    public IReadOnlyList<HighlightRow> RecentHighlights => Highlights.Count > HighlightPreview ? Highlights.Take(HighlightPreview).ToList() : Highlights;
    public bool HasMoreHighlights => Highlights.Count > HighlightPreview;
    public string AllHighlightsText => $"All {Highlights.Count} highlights";
    RelayCommand? showHighlights;
    public RelayCommand ShowHighlightsCommand => showHighlights ??= new RelayCommand(_ => DetailTab = "highlights");
    public bool IsNotesTab { get => DetailTab == "notes"; set { if (value) DetailTab = "notes"; } }

    // The user's own notes for the character (the Notes tab), stored by the app's config.
    string note = "";
    Action<string>? saveNote;
    public string Note
    {
        get => note;
        set { if (Set(ref note, value)) saveNote?.Invoke(value); }
    }
    public void SetNote(string text, Action<string> save)
    {
        saveNote = null;
        Note = text;
        saveNote = save;
    }
    public bool IsOverviewTab { get => DetailTab == "overview"; set { if (value) DetailTab = "overview"; } }
    public bool IsGearTab { get => DetailTab == "gear"; set { if (value) DetailTab = "gear"; } }
    public bool IsLevelingTab { get => DetailTab == "leveling"; set { if (value) DetailTab = "leveling"; } }

    // Fills in icons and tooltips: crests and items from Wowhead, professions from the built-in list.
    // Loaded once, when the character is opened (its overview, card and talent posts use them).
    Task? icons;
    public Task LoadIconsAsync(Flavor flavor) => icons ??= LoadIcons(flavor);

    // The tab's shared lookup of everything from the game (FlavorViewModel.Lookup).
    public GameLookup? Lookup { private get; init; }
    // The game its lookup is for, null without one (tests).
    public Flavor? Game => Lookup?.Flavor;

    // Crests, talents, loot and recipes are things from the game, so they get the same ItemInfo (and
    // the same tooltip and Wowhead link, Ui/ItemTip) as items in bags.
    public ItemInfo? Find(string type, int id) => id > 0 ? Lookup?.For(type, id) : null;

    async Task LoadIcons(Flavor flavor)
    {
        CrestList = CrestChips(Crests);
        foreach (var chip in CrestList) chip.Info = Find("currency", chip.Tag);
        ProfessionList = ProfessionChips(Professions);
        TalentPickList = TalentChips(TalentPicks);
        foreach (var h in Highlights) h.Info = Find("item", h.ItemId);
        Raise(nameof(TalentPickList));
        Raise(nameof(HasTalentPicks));
        Raise(nameof(CrestList));
        Raise(nameof(ProfessionList));
        Raise(nameof(HasProfessions));
        Raise(nameof(ShowsProfessions));

        foreach (var chip in CrestList.Where(c => c.Info is not null))
        {
            chip.Info!.Fallback(chip.Tooltip);
            await chip.Info.LoadAsync(flavor);
            chip.IconUrl = chip.Info.IconUrl;
        }
        await LoadTalentIconsAsync(TalentPickList, Find, flavor);
        if (OtherSpec is not null) await OtherSpec.LoadIconsAsync(flavor);
        foreach (var h in Highlights) await h.LoadIconAsync(flavor);
    }

    // A talent chip's name and icon from Wowhead ("5/5" becomes "Deflection 5/5").
    internal static async Task LoadTalentIconsAsync(IReadOnlyList<IconChip> chips, Func<string, int, ItemInfo?> find, Flavor flavor)
    {
        foreach (var chip in chips) chip.Info = find("spell", chip.Tag);
        foreach (var chip in chips.Where(c => c.Info is not null))
        {
            await chip.Info!.LoadAsync(flavor);
            chip.IconUrl = chip.Info.IconUrl;
            if (chip.Info.Name.Length > 0) chip.Text = $"{chip.Info.Name} {chip.Text}";
        }
    }

    // The user's tags as on/off chips for this character, and the box for making a new one.
    IReadOnlyList<ToggleOption> tagOptions = [];
    public IReadOnlyList<ToggleOption> TagOptions { get => tagOptions; set { tagOptions = value; Raise(nameof(TagOptions)); } }
    string newTag = "";
    public string NewTag { get => newTag; set => Set(ref newTag, value); }

    // Deleting a tag that's in use asks first, right under the tags: which tag, and the question.
    string? tagToDelete;
    public string? TagToDelete { get => tagToDelete; set { if (Set(ref tagToDelete, value)) Raise(nameof(AsksDeleteTag)); } }
    public bool AsksDeleteTag => TagToDelete is not null;
    string deleteTagQuestion = "";
    public string DeleteTagQuestion { get => deleteTagQuestion; set => Set(ref deleteTagQuestion, value); }

    // Remove from list asks first, right there in the details.
    bool confirmRemove;
    public bool ConfirmRemove { get => confirmRemove; set => Set(ref confirmRemove, value); }

    public string Initial => Name.Length > 0 ? Name[..1].ToUpperInvariant() : "";
    public string ItemLevelText => ItemLevel > 0 ? ItemLevel.ToString("0") : "";
    public bool HasItemLevel => ItemLevel > 0;
    // The Overview's item level tile: opens the Gear and bags tab (a friend's Gear tab only when they
    // share gear; friends always share their item level).
    public bool LinksGear => IsOwn || Inventory is not null;
    public string GearLinkText => IsFriend ? "Gear" : "Gear and bags";
    public string ItemLevelTip => LinksGear ? $"The game's average item level of what's equipped. Click for the {GearLinkText.ToLowerInvariant()}"
        : "The game's average item level of what's equipped. They don't share their gear";
    public RelayCommand ShowGearCommand => showGear ??= new RelayCommand(_ => { if (LinksGear) DetailTab = "gear"; });
    RelayCommand? showGear;
    // The XP bar in whole percent (under the level), from the newest snapshot that has it, and when that was.
    public int? LevelPercent { get; init; }
    public long LevelPercentAt { get; init; }
    public string LevelPercentText => LevelPercent is { } p ? $"{p}%" : "";
    // The Home card's slim XP bar: only while leveling, and not at level 1 (bank alts never level).
    public bool ShowsXpBar => LevelPercent is not null && !AtMaxLevel && Level > 1;
    public string? LevelPercentTip => LevelPercent is { } p ? $"{p}% into level {Level}, updated {Format.Ago(LevelPercentAt)}" : null;
    public string PlayedText => Played > 0 ? Format.Played(Played) : "";
    public bool ShowsPlayed => IsOwn && Played > 0;
    public string PlayedLine => Played > 0 ? $"{Format.Played(Played)} played" : "";
    public string LastSeenText => Format.Ago(LastSeen);
    public string TalentsText => Talents;
    public string ZoneText => Zone;
    public bool HasZone => Zone.Length > 0;
    // "Level 12 Warrior · Elwynn Forest", the zone only when known (Home's friends list).
    public string LevelLine => $"Level {Level} {ClassName}".TrimEnd() + (HasZone ? $" · {Zone}" : "");
    // A friend's group header: "last seen 2h ago  ·  updated 5m ago".
    public string FriendSeenLine => LastSeenText.Length > 0 ? $"last seen {LastSeenText}  ·  {FriendSyncedText}" : FriendSyncedText;
    public string ZoneType { get; init; } = "";       // dungeon, raid, pvp, rest, zone (Places)
    Places.Kind? ZoneKind => Places.Of(Zone, ZoneType);
    public string? ZoneIconUrl => ZoneKind is { } k ? Wowhead.IconUrl(k.Icon, "small") : null;
    public string ZoneKindName => ZoneKind?.Name ?? "";
    public string Description => string.Join(" ", new[] { Race, Spec, ClassName }.Where(s => s.Length > 0));
    public bool HasLevels => Levels.Count > 0;
    public bool HasHighlights => Highlights.Count > 0;
    public bool IsTest => TestCharacters.IsTest(Guid);
    public string? Tag => IsTest ? "TEST" : Dead ? "DEAD" : Hardcore ? "HARDCORE" : null;

    public SolidColorBrush ClassBrush => ClassColors.Brush(ClassColors.For(ClassFile));
    public SolidColorBrush ClassTextBrush => ClassColors.Text(ClassBrush); // for the name and initial (ClassColors.Text)
    public SolidColorBrush ClassSoftBrush => ClassColors.Brush(ClassColors.For(ClassFile), 0x26);

    // For the Class colors look (ClassLook): the row's frame, item level box and glow in the
    // character's own class color, and its race's crest.
    public SolidColorBrush ClassFrameBrush => ClassColors.Brush(ClassColors.For(ClassFile), 0x70);
    public SolidColorBrush ClassFrameStrongBrush => ClassColors.Brush(ClassColors.For(ClassFile), 0xC8);
    public Brush ClassGlowBrush => ClassLook.Glow(ClassFile);
    public Brush ClassTopGlowBrush => ClassLook.TopGlow(ClassFile);
    public string? RaceCrestUrl => RaceCrests.Url(RaceFile);

    // "Alliance", "Horde" or "" (Factions.Of): the crest on the portrait, the details' glow.
    public string Faction { get; init; } = "";
    public Brush? FactionGlow => FactionColors.Glow(Faction);
    public string? FactionCrestUrl => Factions.CrestIcon(Faction) is { } icon ? Wowhead.IconUrl(icon, "small") : null;

    // Tank, healer, or melee/ranged/caster damage (Roles), as a small WoW icon with its name as the tooltip.
    public bool IsRetail { get; init; }
    public string RoleKind => Roles.Of(Role, ClassFile, Spec, IsRetail);
    public string RoleName => Roles.Name(RoleKind);
    // Next to the class: the spec's own icon, or the class's own (the character creation icon) when
    // the spec isn't known (SpecIcons).
    public string? SpecIconUrl => SpecIcons.Of(ClassFile, Spec) is { } icon ? Wowhead.IconUrl(icon, "medium")
        : CharacterArt.ClassIconUrl(ClassFile, "medium");
    public string SpecIconTip => (Spec.Length > 0 ? Spec : ClassName) is { Length: > 0 } what
        ? RoleName.Length > 0 ? $"{what} ({RoleName})" : what
        : RoleName;

    string? pictureUrl;
    public string? PictureUrl { get => pictureUrl; set => Set(ref pictureUrl, value); }

    // The picture is your see-through in-game portrait (the character alone): shown whole, not cut to the circle.
    bool pictureWhole;
    public bool PictureWhole { get => pictureWhole; private set => Set(ref pictureWhole, value); }

    // Where the character is drawn in a see-through picture (share of it): the views show only that part, big.
    System.Windows.Rect pictureTrim = new(0, 0, 1, 1);
    public System.Windows.Rect PictureTrim { get => pictureTrim; private set => Set(ref pictureTrim, value); }

    // Your character's in-game picture file while it's the one shown (null otherwise, and for a
    // friend's): its Overview shows it big, opens it full size and saves it under the character's name.
    string? gamePictureFile;
    public string? GamePictureFile { get => gamePictureFile; private set { if (Set(ref gamePictureFile, value)) Raise(nameof(ShowsBigPicture)); } }
    public bool ShowsBigPicture => GamePictureFile is not null;

    public PictureSubject Picture => new(Guid, Region, Realm, Name, RaceFile, Sex, ClassFile);

    // The picture by the one rule (CharacterPicture); the class icon while the rest is looked up.
    // A newer load (a style picked, a chip clicked) started while this one waited on the armory:
    // only the newest one sets the picture, so a slow older answer can't overwrite it.
    int pictureLoad;
    DateTime pictureWritten; // the in-game picture file shown
    public async Task LoadPictureAsync(Flavor flavor)
    {
        pictureFlavor = flavor;
        var load = ++pictureLoad;
        if (IsFriend)
        {
            PictureUrl ??= CharacterArt.ClassIconUrl(ClassFile);
            var armory = await CharacterPicture.ArmoryAsync(flavor, Picture, ArmorySd);
            if (load != pictureLoad) return;
            HasGamePortrait = armory is not null;
            if (armory is not null && !useStandard) { PictureUrl = armory; return; }
        }
        else
        {
            var inGame = CharacterPicture.GamePortrait(flavor, Guid, standardChosen: false) is not null;
            if (CharacterPicture.GamePortrait(flavor, Guid, useStandard) is { } own)
            {
                (HasGamePortrait, FromArmory) = (true, false);
                var written = File.GetLastWriteTimeUtc(own);
                var (whole, trim) = await Task.Run(() => CharacterArt.SeeThroughFile(own));
                if (load != pictureLoad) return;
                var rewritten = PictureUrl == own && written != pictureWritten;
                pictureWritten = written;
                PictureUrl = own;
                PictureTrim = trim;
                PictureWhole = whole;
                GamePictureFile = own;
                if (rewritten) { Raise(nameof(PictureUrl)); Raise(nameof(GamePictureFile)); } // a new picture under the same name
                return;
            }
            PictureWhole = false;
            GamePictureFile = null;
            PictureUrl ??= CharacterArt.ClassIconUrl(ClassFile);
            // None captured yet: the armory picture, when it has one.
            var armory = inGame ? null : await CharacterPicture.ArmoryAsync(flavor, Picture, ArmorySd);
            if (load != pictureLoad) return;
            ArmoryStyle = CharacterPicture.IsArmoryOnly(flavor) ? "armory" : CharacterPicture.IsUnpicked(flavor) ? "ask" : null;
            (HasGamePortrait, FromArmory) = (inGame || armory is not null, !inGame && armory is not null);
            if (armory is not null && !useStandard) { PictureUrl = armory; return; }
        }
        if (await CharacterPicture.StandardAsync(flavor, Picture) is { } url && load == pictureLoad) PictureUrl = url;
    }

    // Which picture to show when there's more than the standard (race) one: yours on Forever, the
    // in-game portrait once one was captured; a friend's, the armory picture. The choice is saved
    // (Config.StandardPortraits) through the callback.
    Flavor? pictureFlavor;
    bool useStandard;
    Action<bool>? portraitChosen;
    bool hasGamePortrait;
    public bool HasGamePortrait { get => hasGamePortrait; private set => Set(ref hasGamePortrait, value); }
    // Yours: the armory picture stands in until an in-game portrait is captured (the chip says so).
    bool fromArmory;
    public bool FromArmory { get => fromArmory; private set { if (Set(ref fromArmory, value)) { Raise(nameof(GamePortraitLabel)); Raise(nameof(GamePortraitTip)); } } }
    public string GamePortraitLabel => FromArmory ? "Armory" : "In-game";
    // Why no in-game portrait is captured: "armory" (Armory picked as the character picture) or
    // "ask" (no picture picked yet), else null (one comes at the next login).
    string? armoryStyle;
    string? ArmoryStyle { get => armoryStyle; set { if (armoryStyle != value) { armoryStyle = value; Raise(nameof(GamePortraitTip)); } } }
    public string GamePortraitTip => !FromArmory ? "The portrait your character has in game, captured when you log in"
        : ArmoryStyle == "armory" ? "The armory picture: Armory is picked as the character picture, so no in-game portrait is captured"
        : ArmoryStyle == "ask" ? "The armory picture, until you pick a character picture in game (the box at login)"
        : "The armory picture, until the in-game portrait is captured at your next login";
    public bool UseGamePortrait { get => !useStandard; set { if (value) ChoosePortrait(false); } }
    public bool UseStandardPortrait { get => useStandard; set { if (value) ChoosePortrait(true); } }

    public void SetPortraitChoice(bool standard, Action<bool> chosen)
    {
        var same = useStandard == standard;
        (useStandard, portraitChosen) = (standard, chosen);
        if (!same) RaiseChoice();
    }

    void ChoosePortrait(bool standard)
    {
        if (useStandard == standard) return;
        useStandard = standard;
        portraitChosen?.Invoke(standard);
        RaisePortrait();
    }

    void RaiseChoice()
    {
        Raise(nameof(UseGamePortrait)); Raise(nameof(UseStandardPortrait));
        Raise(nameof(UseArmoryHd)); Raise(nameof(UseArmorySd));
    }

    void RaisePortrait()
    {
        RaiseChoice();
        if (pictureFlavor is { } f) _ = LoadPictureAsync(f);
    }

    // A friend's armory picture: old (SD) or new (HD) models. The Friends page's switch sets it for
    // all (Config.ArmorySd), a character's own choice overrides it (Config.ArmoryModels, only kept
    // while it differs, so picking the switch's again follows the switch).
    bool armorySdDefault;
    bool? armorySdOverride;
    Action<bool?>? armoryChosen;
    public bool ArmorySd => armorySdOverride ?? armorySdDefault;
    public bool UseArmoryHd { get => !useStandard && !ArmorySd; set { if (value) ChooseArmory(false); } }
    public bool UseArmorySd { get => !useStandard && ArmorySd; set { if (value) ChooseArmory(true); } }

    public void SetArmoryChoice(bool sdDefault, bool? sdOverride, Action<bool?> chosen)
    {
        var before = ArmorySd;
        (armorySdDefault, armorySdOverride, armoryChosen) = (sdDefault, sdOverride, chosen);
        if (ArmorySd != before) RaiseChoice();
    }

    // The switch for all friends moved (its owner drops the saved choices that now match it).
    public void SetArmoryDefault(bool sd)
    {
        if (armorySdDefault == sd) return;
        armorySdDefault = sd;
        if (armorySdOverride == sd) armorySdOverride = null;
        RaisePortrait();
    }

    void ChooseArmory(bool sd)
    {
        if (useStandard) { useStandard = false; portraitChosen?.Invoke(false); }
        armorySdOverride = sd == armorySdDefault ? null : sd;
        armoryChosen?.Invoke(armorySdOverride);
        RaisePortrait();
    }

    // One row per character: the latest snapshot, filled in from events when there isn't one yet.
    // lookup: the tab's shared things from the game (icons and names are looked up once).
    // rows: the rows from the last time, kept and brought up to date (CharacterRows); none: all new.
    public static List<CharacterRow> Build(TrackerData data, Flavor flavor, GameLookup lookup, CharacterRows? from = null)
    {
        from ??= new();
        var inventories = data.Inventories.GroupBy(i => i.Guid).ToDictionary(g => g.Key, g => g.MaxBy(i => Math.Max(i.ScannedAt, i.BankAt))!);
        // XP only comes with the saved file, so the newest snapshot that has it.
        var xpSnaps = data.Characters.Where(c => c.XpMax > 0).GroupBy(c => c.Guid).ToDictionary(g => g.Key, g => g.MaxBy(c => c.LastSeen)!);
        var events = data.Events.GroupBy(e => e.Guid).ToDictionary(g => g.Key, g => g.OrderBy(e => e.At).ToList());
        var snaps = data.Characters.GroupBy(c => c.Guid).ToDictionary(g => g.Key, g => g.MaxBy(c => c.LastSeen)!);
        // Live check-ins leave the guild out when there's none, so take the newest snapshot that knows it.
        var guilds = data.Characters.Where(c => c.Guild is not null).GroupBy(c => c.Guid)
            .ToDictionary(g => g.Key, g => g.MaxBy(c => c.LastSeen)!.Guild!);
        // A live check-in may carry the talent code before the saved file has it, or the other way round.
        // Some things only come with the saved file (talent picks, stats) or only with some check-ins
        // (the talent code), so each is taken from the newest snapshot that has it.
        var snapsOf = data.Characters.ToLookup(c => c.Guid);
        string Newest(string guid, Func<Snapshot, string> field) =>
            snapsOf[guid].Where(c => field(c).Length > 0).MaxBy(c => c.LastSeen) is { } n ? field(n) : "";
        Func<CharacterGear> MakeGear(Inventory? inv, string classFile, string spec) => () => CharacterGear.From(inv, lookup, flavor, classFile, spec);

        var rows = new List<CharacterRow>();
        foreach (var guid in snaps.Keys.Union(events.Keys))
        {
            snaps.TryGetValue(guid, out var s);
            var all = events.GetValueOrDefault(guid) ?? [];
            var levels = all.Where(e => e.Kind == "level").ToList();
            var last = all.LastOrDefault();
            if (s is null && last is null) continue;
            rows.Add(from.Row(guid, new([.. snapsOf[guid]], all, inventories.GetValueOrDefault(guid), data.XpTable), Make));

            CharacterRow Make()
            {
                var hardcore = (s?.Hardcore ?? false) || all.Any(e => e.Hardcore);
                var level = Math.Max(s?.Level ?? 0, all.Count > 0 ? all.Max(e => e.Level) : 0);
                // The newest of the snapshot and the last event says what the character has now.
                var newer = last is not null && last.At > (s?.LastSeen ?? 0) ? last : null;
                // Played on the level being played: since the ding (played then), else what the addon saved
                // (a friend's shared levelTime). Nothing at max level.
                var played = Math.Max(s?.Played ?? 0, all.Count > 0 ? all.Max(e => e.Played) : 0);
                var ding = levels.Where(e => e.Level == level && e.Played > 0).MaxBy(e => e.At);
                var thisLevel = ding is not null && played > ding.Played ? played - ding.Played : s is { LevelTime: > 0 } && s.Level == level ? s.LevelTime : 0;
                var cap = Math.Max(xpSnaps.GetValueOrDefault(guid)?.MaxLevel ?? 0, s?.MaxLevel ?? 0);
                var atMax = cap > 0 && level >= cap || all.Any(e => e.MaxLevel);
                if (atMax) thisLevel = 0;

                var row = new CharacterRow
                {
                    Guid = guid,
                    Name = Pick(s?.Char, last?.Char),
                    Realm = Realms.Of(guid, Pick(s?.Realm, last?.Realm)),
                    Level = level,
                    AtMaxLevel = atMax,
                    ClassName = Pick(s?.Class, last?.Class),
                    ClassFile = Pick(s?.ClassFile, last?.ClassFile),
                    Race = Pick(s?.Race, last?.Race),
                    RaceFile = Pick(s?.RaceFile, last?.RaceFile),
                    Faction = Factions.Of(Pick(s?.Faction, last?.Faction), Pick(s?.RaceFile, last?.RaceFile), Pick(s?.Race, last?.Race)),
                    Sex = Pick(s?.Sex, last?.Sex) is { Length: > 0 } sex ? sex : "male",
                    Spec = Pick(s?.Spec, last?.Spec) is var spec && spec != Pick(s?.Class, last?.Class) ? spec : "", // old Forever data had the class as spec
                    Role = s?.Role ?? "",
                    IsRetail = flavor.HasSpecs,
                    ItemLevel = s?.ItemLevel is > 0 ? s.ItemLevel : last?.ItemLevel ?? 0,
                    Played = played,
                    Zone = Pick(s?.Zone, last?.Zone),
                    ZoneType = s?.Zone is { Length: > 0 } ? s.ZoneType : last?.ZoneType ?? "", // from where the zone came from
                    Professions = Pick(s?.Professions, last?.Professions),
                    Talents = Pick(s?.Talents, last?.Talents),
                    LastSeen = Math.Max(s?.LastSeen ?? 0, last?.At ?? 0),
                    Hardcore = hardcore,
                    Ruleset = Pick(s?.Ruleset, last?.Ruleset) is { Length: > 0 } rs ? rs : hardcore ? "Hardcore" : "Normal",
                    Dead = all.Any(e => e.Kind == "death"),
                    Money = newer is { Money: > 0 } ? newer.Money : s?.Money ?? last?.Money ?? 0,
                    Crests = Pick(s?.Crests, last?.Crests),
                    Keystone = newer is { Keystone.Length: > 0 } ? newer.Keystone : Pick(s?.Keystone, last?.Keystone),
                    MplusScore = newer is { MplusScore: > 0 } ? newer.MplusScore : s?.MplusScore is > 0 ? s.MplusScore : last?.MplusScore ?? 0,
                    PvpRatings = newer is { PvpRatings.Length: > 0 } ? newer.PvpRatings : Pick(s?.PvpRatings, last?.PvpRatings),
                    Guild = guilds.GetValueOrDefault(guid) ?? all.LastOrDefault(e => e.Guild is not null)?.Guild ?? "",
                    Surname = Pick(s?.Surname, last?.Surname),
                    TalentPicks = Newest(guid, c => c.TalentPicks),
                    TalentExport = Newest(guid, c => c.TalentExport),
                    TalentCalc = Newest(guid, c => c.TalentCalc),
                    Region = Newest(guid, c => c.Region),
                    ArmoryGame = flavor.ArmoryGame,
                    Stats = Newest(guid, c => c.Stats),
                    Recipes = Newest(guid, c => c.Recipes),
                    Reputations = Newest(guid, c => c.Reputations),
                    Levels = levels
                        .OrderByDescending(e => e.Level)
                        // A ding the addon couldn't time keeps its row (when and where), without a time.
                        .Select(e => new LevelRow($"{e.Level - 1} to {e.Level}", e.Seconds > 0 ? Format.Duration(e.Seconds) : "", e.Zone, When(e.At)))
                        .ToList(),
                    Highlights = all
                        .Where(e => EventKinds.Highlights.Contains(e.Kind))
                        .OrderByDescending(e => e.At)
                        .Select(HighlightRow.From)
                        .ToList(),
                    Events = all,
                    Lookup = lookup,
                    Inventory = inventories.GetValueOrDefault(guid),
                    MakeGear = MakeGear(inventories.GetValueOrDefault(guid), Pick(s?.ClassFile, last?.ClassFile), Pick(s?.Spec, last?.Spec)),
                    Leveling = CharacterLeveling.From(all, level, xpSnaps.GetValueOrDefault(guid), data.XpTable, estimate: flavor.EstimatesXp, thisLevel),
                    LevelPercent = LevelStats.Percent(xpSnaps.GetValueOrDefault(guid), level),
                    LevelPercentAt = xpSnaps.GetValueOrDefault(guid)?.LastSeen ?? 0,
                };
                // The saved file has the other spec, a check-in may already have swapped to it: then it's the active one.
                if (snapsOf[guid].Where(c => c.OtherSpec is not null).MaxBy(c => c.LastSeen)?.OtherSpec is { } other
                    && other.TalentCalc != row.TalentCalc)
                    row.OtherSpec = new SpecBuildRow(row, other);
                return row;
            }
        }
        from.Done();

        return rows.OrderByDescending(r => r.LastSeen).ToList();
    }

    // Forever talent picks, "spellID~rank~maxRank~tree,...": a chip per talent ("5/5" until
    // Wowhead gives the name and icon), ordered by tree.
    internal static IReadOnlyList<IconChip> TalentChips(string picks) => picks.Length == 0 ? [] : picks.Split(',')
        .Select(p => p.Split('~'))
        .Where(p => p.Length >= 4 && int.TryParse(p[0], out _))
        .OrderBy(p => int.TryParse(p[3], out var t) ? t : 0)
        .Select(p => new IconChip($"{p[1]}/{p[2]}") { Tag = int.Parse(p[0]) })
        .ToList();

    // "id~qty~name,..." from newer addons; older ones wrote "Name 45, Name 120" (no icons then).
    static IReadOnlyList<IconChip> CrestChips(string crests)
    {
        if (crests.Length == 0) return [];
        if (!crests.Contains('~'))
            return crests.Split(", ").Select(c => new IconChip(c)).ToList();
        return crests.Split(',').Select(c => c.Split('~')).Where(p => p.Length >= 3)
            .Select(p => new IconChip(p[1], null, p[2]) { Tag = int.TryParse(p[0], out var id) ? id : 0 })
            .ToList();
    }

    // "Mining 104" with the profession's icon (the card shows these too), the max on hover.
    static IReadOnlyList<IconChip> ProfessionChips(string professions) => [.. ProfessionSkills.Parse(professions)
        .Select(p => new IconChip(p.Text, ProfessionSkills.IconUrl(p.Name), p.FullText))];

    static string When(long at) => DateTimeOffset.FromUnixTimeSeconds(at).LocalDateTime.ToString("MMM d, HH:mm", System.Globalization.CultureInfo.InvariantCulture); // English months, like the rest of the app
    static string Pick(string? a, string? b) => a is { Length: > 0 } ? a : b ?? "";
}
