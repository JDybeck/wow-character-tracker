using System.Text.Json.Serialization;

namespace WoWCharacterTracker.Models;

// Per tab: which folder, which webhooks and what to post.
class FlavorSettings
{
    public string? Path { get; set; }

    // Webhooks this tab posts to. Null means never chosen: the first webhook is used.
    // An empty list means the user turned them all off. Replaced, never changed in place (Config.Webhooks).
    public IReadOnlyList<string>? ActiveWebhookIds { get; set; }

    public bool IsActive(WebhookInfo w, IReadOnlyList<WebhookInfo> all) =>
        ActiveWebhookIds is { } ids ? ids.Contains(w.Id) : all.Count > 0 && all[0] == w;

    // From before several webhooks could be active. Moved into ActiveWebhookIds on load.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ActiveWebhookId { get; set; }

    // The Discord switch: nothing for this game posts while paused, and what happens meanwhile isn't
    // posted later. Webhooks stay as they are.
    public bool DiscordPaused { get; set; }

    // The weekly recap (WeeklyRecap): the Stats page's week posted to this tab's webhooks once a week,
    // on RecapDay at RecapHour (local time). Off until turned on. RecapSentAt: the planned time
    // (unix seconds) of the last one that went out, so each week posts once.
    public bool PostRecap { get; set; }
    public DayOfWeek RecapDay { get; set; } = DayOfWeek.Sunday;
    public int RecapHour { get; set; } = 20;
    public long RecapSentAt { get; set; }

    // Moments (keys) that are on only because a group the player joined wants them: they post to groups'
    // webhooks and nowhere else. Turning the moment off or on in the Sharing table takes it out again.
    // Replaced, never changed in place: the tracker's thread reads it.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? GroupOnly { get; set; }

    public void NotGroupOnly(string key)
    {
        if (GroupOnly?.Contains(key) == true) GroupOnly = [.. GroupOnly.Where(k => k != key)];
        TidyGroupOnly();
    }

    // One turned off some other way (in game, a preset, a pasted code) isn't the group's any more.
    public void TidyGroupOnly()
    {
        if (GroupOnly is null) return;
        var on = Moments.All.Where(m => m.GetPost(this)).Select(m => m.Key).ToHashSet();
        GroupOnly = GroupOnly.Where(on.Contains).ToList() is { Count: > 0 } left ? left : null;
    }

    // These settings without what's only on for groups: what the player's own webhooks go by.
    FlavorSettings Own()
    {
        if (GroupOnly is not { Count: > 0 } only) return this;
        var own = (FlavorSettings)MemberwiseClone();
        own.GroupOnly = null;
        foreach (var m in Moments.All.Where(m => only.Contains(m.Key))) m.SetPost(own, false);
        return own;
    }

    // These settings for a guild member's moments (GuildPosts): the group's own list decides which, by the
    // rules set here (which levels, Bind on Equip...). Not the player's own followed items and skipped names.
    public FlavorSettings ForGuild(IReadOnlyCollection<string> moments)
    {
        var guild = (FlavorSettings)MemberwiseClone();
        guild.GroupOnly = null;
        foreach (var m in Moments.All) m.SetPost(guild, moments.Contains(m.Key));
        guild.PostFollowed = false;
        guild.SkipBossGroupRegex = "";
        return guild;
    }

    // Level-ups: up to LevelSplit, post every LevelEveryBefore levels; after that every LevelEveryAfter.
    public bool PostLevels { get; set; } = true;
    public int LevelSplit { get; set; } = 30;
    public int LevelEveryBefore { get; set; } = 5;
    public int LevelEveryAfter { get; set; } = 1;

    public bool PostRare { get; set; }
    // Only rares that bind when equipped: the world drops worth a shout, not every dungeon blue.
    // On for configs from before 0.29.0 too, so posted rares get quieter for everyone.
    public bool RareBoeOnly { get; set; } = true;
    public bool PostEpic { get; set; }   // epic and legendary
    // The Followed items tab: this game's list (ids differ per game) and whether getting one posts.
    // The list is replaced, never changed in place, since the tracker's thread reads it.
    public bool PostFollowed { get; set; } = true;
    public List<FollowedItem> FollowedItems { get; set; } = [];
    // The keys of the ready-made lists switched on (only those the game offers: Flavor.ReadyMadeLists).
    public List<string> ReadyMadeLists { get; set; } = [];
    IEnumerable<ReadyMadeList> ListsOn => ReadyMadeList.All.Where(l => ReadyMadeLists.Contains(l.Key));
    // The user's own items, then the ready-made ones not among them, each item once.
    [System.Text.Json.Serialization.JsonIgnore]
    public IReadOnlyList<FollowedItem> AllFollowed => ReadyMadeLists.Count == 0
        ? FollowedItems
        : [.. FollowedItems.Concat(ListsOn.SelectMany(l => l.Items)).DistinctBy(i => i.Id)];
    // The list that follows an item the user didn't add themselves, for its mark on the page.
    public ReadyMadeList? ListWith(int id) => FollowedItems.Any(i => i.Id == id) ? null : ListsOn.FirstOrDefault(l => l.Contains(id));
    public bool PostMounts { get; set; } = true;
    public bool PostBosses { get; set; }
    public bool PostDeaths { get; set; }
    // Deaths of characters that aren't hardcore ("died"), PvP ones on their own. Off by default: the
    // addon only records them while one of these is on.
    public bool PostDied { get; set; }
    public bool PostPvpDied { get; set; }
    public bool FirstBossKillOnly { get; set; } = true; // each character's first kill of each end boss, not the farming after
    // Dungeon runs (Runs.lua, not on Retail): one post per 5-player dungeon run with its bosses, the
    // group and who got what, in place of the run's loot posts (legendaries still post on their own).
    public bool PostRuns { get; set; }
    // With runs posted, the dungeon's end boss goes into the run's post (which gets its screenshot)
    // instead of a post of its own a few minutes before. Off: both post, as before 0.50.9.
    public bool RunTakesEndBoss { get; set; } = true;

    // Finished Mythic+ runs (Retail, in place of end boss kills): from this key level up, and
    // optionally only the ones in time.
    public bool PostKeyRuns { get; set; } = true;
    public int KeyRunMinLevel { get; set; } = 10;
    public bool KeyRunTimedOnly { get; set; }
    // What the box takes. Keys start at +2, but 1 is allowed (same as 2): the box saves per
    // keystroke, so a minimum of 2 turned a typed "1" into 2 before the next digit came.
    public const int KeyLevelMin = 1, KeyLevelMax = 40;

    // Profession milestones: a primary profession's skill passing one of the steps. The defaults
    // depend on the game (Flavor.Defaults: the Classic rank caps on Forever, the max of 100 on
    // Retail); empty means not set yet, which ConfigStore.Load fills in from the game's defaults.
    public bool PostProfessions { get; set; } = true;
    public List<int> ProfessionSteps { get; set; } = [];
    public static readonly int[] ClassicProfessionSteps = [75, 150, 225, 300];
    public static readonly int[] RetailProfessionSteps = [100];

    // Forever's legacy achievements (raids, dungeons, PvP, adventures; not the level or profession ones).
    // Configs from before 0.42.1 get the profession row's choices once (ConfigStore.Load, HasAchievements),
    // which has the same defaults, so a Quiet, Normal or Everything config stays that preset.
    public bool PostAchievements { get; set; } = true;
    public bool HasAchievements { get; set; }

    public void TakeAchievementsFromProfessions()
    {
        PostAchievements = PostProfessions;
        if (Shoots("profession")) SetShot("achievement", true);
        if (PostScreenshot.TryGetValue("profession", out var attach)) PostScreenshot = new(PostScreenshot) { ["achievement"] = attach };
        if (AnnounceKinds.Contains("profession") && !AnnounceKinds.Contains("achievement")) AnnounceKinds = [.. AnnounceKinds, "achievement"];
        if (AnnouncePartyKinds?.Contains("profession") == true && !AnnouncePartyKinds.Contains("achievement")) AnnouncePartyKinds = [.. AnnouncePartyKinds, "achievement"];
        if (AskKinds?.Contains("profession") == true && !AskKinds.Contains("achievement")) AskKinds = [.. AskKinds, "achievement"];
        HasAchievements = true;
    }

    // Reputation milestones: a faction reaching ReputationFrom (5 Friendly to 8 Exalted) or higher, each
    // standing once per character and faction, and a Retail renown faction reaching its top renown.
    // Configs from before get the profession row's choices once (ConfigStore.Load, HasReputations), like
    // legacy achievements, so a Quiet, Normal or Everything config stays that preset.
    public bool PostReputations { get; set; } = true;
    public int ReputationFrom { get; set; } = Reputations.Exalted;
    public bool HasReputations { get; set; }

    public void TakeReputationsFromProfessions()
    {
        PostReputations = PostProfessions;
        if (Shoots("profession")) SetShot("reputation", true);
        if (PostScreenshot.TryGetValue("profession", out var attach)) PostScreenshot = new(PostScreenshot) { ["reputation"] = attach };
        if (AnnounceKinds.Contains("profession") && !AnnounceKinds.Contains("reputation")) AnnounceKinds = [.. AnnounceKinds, "reputation"];
        if (AnnouncePartyKinds?.Contains("profession") == true && !AnnouncePartyKinds.Contains("reputation")) AnnouncePartyKinds = [.. AnnouncePartyKinds, "reputation"];
        if (AskKinds?.Contains("profession") == true && !AskKinds.Contains("reputation")) AskKinds = [.. AskKinds, "reputation"];
        HasReputations = true;
    }

    // Forever's weekly In Demand satchel: what came out of it and what it sells for. Configs from before it
    // came get the legacy achievement row's choices once (ConfigStore.Load, HasWeekly), same defaults.
    public bool PostWeekly { get; set; } = true;
    public bool HasWeekly { get; set; }

    public void TakeWeeklyFromAchievements()
    {
        PostWeekly = PostAchievements;
        if (Shoots("achievement")) SetShot("weekly", true);
        if (PostScreenshot.TryGetValue("achievement", out var attach)) PostScreenshot = new(PostScreenshot) { ["weekly"] = attach };
        if (AnnounceKinds.Contains("achievement") && !AnnounceKinds.Contains("weekly")) AnnounceKinds = [.. AnnounceKinds, "weekly"];
        if (AnnouncePartyKinds?.Contains("achievement") == true && !AnnouncePartyKinds.Contains("weekly")) AnnouncePartyKinds = [.. AnnouncePartyKinds, "weekly"];
        if (AskKinds?.Contains("achievement") == true && !AskKinds.Contains("weekly")) AskKinds = [.. AskKinds, "weekly"];
        HasWeekly = true;
    }

    // Forever asked about every boss before a dungeon's last one by default, 3 to 5 boxes a dungeon, and
    // players skipped them. Configs from before stop asking about bosses once (ConfigStore.Load,
    // HasQuietAsk); the Ask first box brings it back.
    public bool HasQuietAsk { get; set; }

    public void StopAskingAboutBosses()
    {
        AskKinds?.Remove("boss");
        HasQuietAsk = true;
    }

    // PvP deaths got their own screenshot box (they shared "died" before). Configs from before get the
    // "died" box's choices once (Config.Load, HasPvpDiedShot), so nothing changes until it's ticked.
    public bool HasPvpDiedShot { get; set; }

    public void TakePvpDiedShotFromDied()
    {
        if (Screenshot.TryGetValue("died", out var shot)) Screenshot = new(Screenshot) { [EventKinds.PvpDied] = shot };
        if (PostScreenshot.TryGetValue("died", out var attach)) PostScreenshot = new(PostScreenshot) { [EventKinds.PvpDied] = attach };
        HasPvpDiedShot = true;
    }

    // A config made fresh (new install, or a game seen for the first time) already has today's defaults,
    // so the one-time ConfigStore.Load migrations above must never run on it: they'd undo what the
    // player picked in the first session (a ticked boss Ask, a PvP death box set apart from "died").
    public FlavorSettings Migrated()
    {
        HasAchievements = HasReputations = HasWeekly = HasQuietAsk = HasPvpDiedShot = true;
        return this;
    }

    // Duels, hardcore Mak'gora, battleground wins, and retail rating milestones (posted when a step is passed).
    public bool PostDuels { get; set; }
    public bool PostMakgora { get; set; } = true;
    public bool PostBattlegrounds { get; set; }
    public bool PostMPlus { get; set; } = true;
    public bool PostPvp { get; set; } = true;
    public List<int> MPlusSteps { get; set; } = [.. DefaultMPlusSteps];
    public List<int> PvpSteps { get; set; } = [.. DefaultPvpSteps];
    public static readonly int[] DefaultMPlusSteps = [2000, 2500, 3000, 3500, 4000];
    public static readonly int[] DefaultPvpSteps = [1800, 2100, 2400, 2700];
    // The first defaults, replaced on load by the ones above if they were never changed.
    public static readonly int[] OldMPlusSteps = [1000, 1500, 2000, 2500, 3000, 3500];
    public static readonly int[] OldPvpSteps = [1400, 1600, 1800, 2100, 2400];

    // Reaching max level: posted with extra flair even when the level rule skips that level.
    // Off means max level is just another level for the level rule.
    public bool PostMaxLevel { get; set; } = true;

    // Boss kills aren't posted when someone in the group matches this regex (e.g. friends who run
    // the tracker too, so the same kill isn't posted several times). Empty means never skip.
    public string SkipBossGroupRegex { get; set; } = "";

    // Forever has surnames. Which name posts use: "full" (Liora Fernsong), "first" or "last".
    public string NameStyle { get; set; } = "full";

    // The member that matches, or null.
    public GroupMember? SkipBossBecause(Entry e)
    {
        if (string.IsNullOrWhiteSpace(SkipBossGroupRegex) || SkipRegex() is not { } re) return null;
        try { return e.Members.FirstOrDefault(m => re.IsMatch(m.Name) || re.IsMatch(m.FullName)); }
        catch (System.Text.RegularExpressions.RegexMatchTimeoutException) { return null; }
    }

    // Empty, or a pattern that works (the settings page says when it doesn't).
    [System.Text.Json.Serialization.JsonIgnore]
    public bool SkipRegexValid => string.IsNullOrWhiteSpace(SkipBossGroupRegex) || SkipRegex() is not null;

    // Built once per pattern (every sync asks for each waiting boss kill, several times), null when the
    // pattern isn't valid (the settings page says so). Not saved: fields stay out of the config file.
    // One object, so the tracker's thread never sees a new pattern with the old Regex.
    sealed record CompiledPattern(string Pattern, System.Text.RegularExpressions.Regex? Re);
    CompiledPattern? skipRegex;

    System.Text.RegularExpressions.Regex? SkipRegex()
    {
        var pattern = SkipBossGroupRegex;
        if (skipRegex is { } known && known.Pattern == pattern) return known.Re;
        System.Text.RegularExpressions.Regex? re;
        try { re = new(pattern, System.Text.RegularExpressions.RegexOptions.IgnoreCase, TimeSpan.FromMilliseconds(200)); }
        catch (ArgumentException) { re = null; }
        skipRegex = new(pattern, re);
        return re;
    }

    // Per kind of event: take a screenshot in game, and attach it to the Discord post.
    public Dictionary<string, bool> Screenshot { get; set; } = [];
    public Dictionary<string, bool> PostScreenshot { get; set; } = [];
    public bool HideChatInShots { get; set; } = true; // chat made see-through while a screenshot is taken
    public bool HideUiInShots { get; set; } // the whole interface hidden for the shot, like Alt+Z
    public bool PictureHidesUi { get; set; } = true; // the same for the character picture's shot, on unless turned off
    // Games with in-game portraits: which picture of your character the app takes at login, an In game
    // setting (the addon's ns.portraitStyle): "round" (the game's portrait), "clearhd"
    // (No background, see-through: two 3D models on black and white at the screen's edge for a moment), "uhd" / "maxhd" or "none" (the armory picture,
    // nothing shown in game). No background ("clearhd") until another is picked: a config from before,
    // with no pick (null, once "ask" for the addon's box at login, PortraitChoice.lua), or one the app
    // doesn't know, gets it too.
    public const string DefaultPortraitStyle = "clearhd";
    string portraitStyle = DefaultPortraitStyle;
    public string? PortraitStyle { get => portraitStyle; set => portraitStyle = PortraitStyleOrNull(value) ?? DefaultPortraitStyle; }
    // "uhd" (Ultra HD) and "maxhd" (Max HD), opt-in while they're tested: No background with its models
    // scaled up, twice the pixels (stacked) or as big as the screen allows (side by side).
    public static readonly string[] PortraitStyles = ["round", "clearhd", "uhd", "maxhd", "none"];
    public static bool IsSeeThroughStyle(string? style) => style is "clearhd" or "uhd" or "maxhd";
    // "clear", a removed style, may still be saved in a config or an addon change.
    public static string? PortraitStyleOrNull(string? style) => style == "clear" ? "clearhd" : PortraitStyles.Contains(style) ? style : null;
    // Every event screenshot kept in Screenshots\WoW Character Tracker (EventShots), and the cleanup:
    // days to keep (0 = forever) and the most GB to keep (0 = no limit), oldest go first.
    public bool KeepShots { get; set; } = true;
    public int KeepShotsDays { get; set; }
    public int KeepShotsGb { get; set; }
    // The addon's saved history: off keeps only the newest 300 loot, duels and battlegrounds per
    // character (Shared.lua trimEvents); on keeps everything.
    public bool KeepAllHistory { get; set; }

    // The addon tells the guild and/or the group in game chat (Announce.lua), each its own kinds:
    // level, maxlevel, boss, keyrun, loot (epic and better, as a link), followed, mount, duel, makgora, bg, profession, mplus, pvp, death.
    // AnnounceKinds is guild chat's. The group's is null in configs from before 0.32.0 (both shared
    // one list), and ConfigStore.Load copies the guild's.
    public bool AnnounceGuild { get; set; }
    public bool AnnounceParty { get; set; }
    // Guild chat is hidden in the app and off in the addon (Announce.lua GUILD_CHAT_ON) until we know
    // why the game blocks it. AnnounceGuild is kept, so a player's choice is back when it returns.
    public static bool GuildChatOn => false;
    public List<string> AnnounceKinds { get; set; } = [.. DefaultAnnounceKinds];
    public List<string>? AnnouncePartyKinds { get; set; }
    public static readonly string[] DefaultAnnounceKinds = ["level", "maxlevel", "boss", "loot", "mount", "profession", "achievement", "reputation", "weekly", "mplus", "pvp"];

    // Highlights no setting posts that the addon offers to post (Ask.lua): boss, rare, epic. Null until
    // chosen; ConfigStore.Load fills it from the game's defaults.
    public List<string>? AskKinds { get; set; }
    public static readonly string[] AllAskKinds = ["boss", "rare", "epic"];

    // Where the addon draws its data grid for the instant posts (TOPLEFT, TOPRIGHT, BOTTOMLEFT,
    // BOTTOMRIGHT) and whether the small label shows next to it. The app reads every corner either way.
    public string GridCorner { get; set; } = "TOPLEFT";
    public bool GridLabel { get; set; } = true;
    public static readonly string[] Corners = ["TOPLEFT", "TOPRIGHT", "BOTTOMLEFT", "BOTTOMRIGHT"];
    public static string CornerOrDefault(string? corner) => Corners.Contains(corner) ? corner! : "TOPLEFT";
    // Distances to friends on the addon's world map (MapPins.lua): auto is yards in the Americas region, meters elsewhere.
    public string DistanceUnit { get; set; } = "auto";
    public static readonly string[] DistanceUnits = ["auto", "meters", "yards"];
    public static string DistanceUnitOrDefault(string? unit) => DistanceUnits.Contains(unit) ? unit! : "auto";
    public bool? AdvancedCombatLog { get; set; } // the game's Advanced Combat Logging; null = leave the player's setting alone

    // When the In game settings last changed in the app, or came from the game. They can be changed in
    // both, and the newest change wins (like notes). Goes to the addon as Settings.lua inGameAt.
    public long InGameAt { get; set; }

    // How long the in-game box offering to post a highlight stays, in seconds (Ask.lua, an In game setting).
    public int AskSeconds { get; set; } = 10;
    public static readonly int[] AskSecondsChoices = [5, 10, 15, 30, 60];
    public static int AskSecondsOrDefault(int seconds) => seconds is >= 3 and <= 120 ? seconds : 10;

    // Settings changed in game count only when that was after the app's last change.
    public bool TakeInGame(InGameSettings? game)
    {
        if (game is null || game.At <= InGameAt) return false;
        InGameAt = game.At;
        // What the change doesn't have (an older addon) stays as the app has it.
        (AnnounceGuild, AnnounceParty) = (game.AnnounceGuild ?? AnnounceGuild, game.AnnounceParty ?? AnnounceParty);
        (AnnounceKinds, AnnouncePartyKinds) = (game.AnnounceKinds ?? AnnounceKinds, game.AnnouncePartyKinds ?? AnnouncePartyKinds);
        AskKinds = game.AskKinds ?? AskKinds;
        KeepAllHistory = game.KeepAllHistory ?? KeepAllHistory;
        AskSeconds = game.AskSeconds is int seconds ? AskSecondsOrDefault(seconds) : AskSeconds;
        (GridCorner, GridLabel) = (game.GridCorner is { } corner ? CornerOrDefault(corner) : GridCorner, game.GridLabel ?? GridLabel);
        Ignored = game.Ignored is { } ignored ? [.. ignored] : Ignored;
        DistanceUnit = game.DistanceUnit is { } unit ? DistanceUnitOrDefault(unit) : DistanceUnit;
        PortraitStyle = PortraitStyleOrNull(game.PortraitStyle) ?? PortraitStyle; // "ask" is no pick
        (HideChatInShots, HideUiInShots) = (game.HideChat ?? HideChatInShots, game.HideUi ?? HideUiInShots);
        PictureHidesUi = game.PictureHideUi ?? PictureHidesUi;
        if (game.Filters is { } f)
        {
            static int Level(int? typed, int now) => typed is int n ? Math.Clamp(n, 1, 100) : now;
            (LevelSplit, LevelEveryBefore, LevelEveryAfter) = (Level(f.Split, LevelSplit), Level(f.Before, LevelEveryBefore), Level(f.After, LevelEveryAfter));
            (RareBoeOnly, FirstBossKillOnly) = (f.RareBoe ?? RareBoeOnly, f.FirstKill ?? FirstBossKillOnly);
            RunTakesEndBoss = f.EndBossInRun ?? RunTakesEndBoss;
        }
        // The Sharing table's Discord and screenshot boxes, from an addon that has them.
        foreach (var m in Moments.All)
            if (game.Posts?.TryGetValue(m.Key, out var post) == true) m.SetPost(this, post);
        foreach (var kind in EventKinds.ShotKinds)
            if (game.Shots?.TryGetValue(kind, out var shot) == true) SetShot(kind, shot);
        return true;
    }

    // Characters not tracked (Ignore tracking): never posted or listed with the others, and in game
    // nothing is recorded, announced or shared for them. An In game setting, so the addon's toggle and
    // the app's agree. Replaced, never changed in place: the tracker's thread reads it.
    public HashSet<string> Ignored { get; set; } = [];
    // Sharing with Battle.net friends (Friends.lua `share`): null until changed in the app or taken
    // from the game, and only then written to Settings.lua, so the app never resets the game's.
    public ShareSettings? Share { get; set; }

    // The game's sharing settings, when they're newer than the app's.
    public bool TakeShare(ShareSettings? game)
    {
        if (game is null || game.At <= (Share?.At ?? 0)) return false;
        Share = game;
        return true;
    }

    // Changes the sharing settings in the app, with a time newer than the last change.
    public void EditShare(Func<ShareSettings, ShareSettings> edit)
    {
        var old = Share ?? ShareSettings.Empty;
        Share = edit(old) with { At = Math.Max(DateTimeOffset.UtcNow.ToUnixTimeSeconds(), old.At + 1) };
    }

    // Your main and pinned characters on this game (GameOwnPicks), and when they were last picked here
    // or in game: the newer pick wins. Settings.lua ownMain, ownPinned and ownPicksAt.
    public string OwnMain { get; set; } = "";
    public List<string> OwnPinned { get; set; } = [];
    public long OwnPicksAt { get; set; }

    // Picked in the app: main "" is none; pin adds or removes one pinned character.
    public void SetOwnMain(string guid) => SetOwnPicks(guid, OwnPinned);
    public void SetOwnPinned(string guid, bool pinned) =>
        SetOwnPicks(OwnMain, pinned ? [.. OwnPinned.Where(g => g != guid), guid] : [.. OwnPinned.Where(g => g != guid)]);

    void SetOwnPicks(string main, List<string> pinned)
    {
        (OwnMain, OwnPinned) = (main, pinned);
        OwnPicksAt = Math.Max(DateTimeOffset.UtcNow.ToUnixTimeSeconds(), OwnPicksAt + 1);
    }

    // The newest group code asked for in game that got an answer here (joined or not): the addon forgets it.
    public long GroupCodeAt { get; set; }

    // Picked in game, when that's newer than the app's last pick.
    public bool TakeOwnPicks(GameOwnPicks? game)
    {
        if (game is null || game.At <= OwnPicksAt) return false;
        (OwnMain, OwnPinned, OwnPicksAt) = (game.Main, [.. game.Pinned], game.At);
        return true;
    }

    // Characters removed in the app: guid -> when. A character played after that shows up again.
    public Dictionary<string, long> Removed { get; set; } = [];

    // Cleanups from the Data page the addon hasn't done on every account yet (DataCleanup). Replaced, never mutated.
    public List<CleanupOrder> Cleanups { get; set; } = [];

    // The stress test's characters were cleaned out (StressTestCleanup), once.
    public bool StressTestCleaned { get; set; }

    // What gets posted (the level rule, each kind, rating steps, screenshots) taken over from other
    // settings: Reset to defaults and pasted settings codes. Folder, webhooks and names stay.
    public void CopyPostingFrom(FlavorSettings d)
    {
        (PostLevels, LevelSplit, LevelEveryBefore, LevelEveryAfter) = (d.PostLevels, d.LevelSplit, d.LevelEveryBefore, d.LevelEveryAfter);
        (PostRare, RareBoeOnly, PostEpic, PostMounts, PostBosses, PostDeaths) = (d.PostRare, d.RareBoeOnly, d.PostEpic, d.PostMounts, d.PostBosses, d.PostDeaths);
        PostFollowed = d.PostFollowed; // the list itself is the user's own, not a posting setting
        (FirstBossKillOnly, PostRuns, RunTakesEndBoss) = (d.FirstBossKillOnly, d.PostRuns, d.RunTakesEndBoss);
        (PostKeyRuns, KeyRunMinLevel, KeyRunTimedOnly) = (d.PostKeyRuns, d.KeyRunMinLevel, d.KeyRunTimedOnly);
        (PostMaxLevel, PostDuels, PostMakgora, PostBattlegrounds, PostMPlus, PostPvp) = (d.PostMaxLevel, d.PostDuels, d.PostMakgora, d.PostBattlegrounds, d.PostMPlus, d.PostPvp);
        (PostProfessions, ProfessionSteps, PostAchievements, PostWeekly) = (d.PostProfessions, [.. d.ProfessionSteps], d.PostAchievements, d.PostWeekly);
        (PostReputations, ReputationFrom) = (d.PostReputations, d.ReputationFrom);
        (PostDied, PostPvpDied) = (d.PostDied, d.PostPvpDied);
        (MPlusSteps, PvpSteps) = ([.. d.MPlusSteps], [.. d.PvpSteps]);
        Screenshot = new(d.Screenshot);
        PostScreenshot = new(d.PostScreenshot);
    }

    public bool Shoots(string kind) => Screenshot.GetValueOrDefault(kind);
    public bool PostsShot(string kind) => Shoots(kind) && PostScreenshot.GetValueOrDefault(kind);

    // The Sharing table's screenshot box: taken in game, and attached unless Advanced said not to.
    // Screenshot and PostScreenshot are replaced, never changed in place: the tracker's thread reads them.
    public void SetShot(string kind, bool on)
    {
        Screenshot = new(Screenshot) { [kind] = on };
        if (on && !PostScreenshot.ContainsKey(kind)) PostScreenshot = new(PostScreenshot) { [kind] = true };
    }

    public void SetAttachShots(bool on)
    {
        var attach = new Dictionary<string, bool>(PostScreenshot);
        foreach (var k in EventKinds.ShotKinds) attach[k] = on;
        PostScreenshot = attach;
    }

    public bool LevelWanted(int level)
    {
        if (!PostLevels) return false;
        var every = Math.Max(1, level <= LevelSplit ? LevelEveryBefore : LevelEveryAfter);
        return level % every == 0;
    }

    // Whether this tab posts the event. Legendary gear is always posted, with extra flair; legendary
    // materials (Elementium Bar) aren't, unless followed.
    // Wants, plus what needs the character's history: a boss this character killed before isn't posted
    // again when only first kills are. history: every event known for the tab.
    // With moments on for groups only, it's wanted when either a group or the player's own webhooks want it.
    public bool Wants(Entry e, IEnumerable<Entry> history) =>
        WantsHere(e, history) || (GroupOnly is { Count: > 0 } && Own().WantsHere(e, history));

    // Whether this webhook gets an event the tab wants (which webhooks take what is Config.WebhooksFor).
    public bool WantsFor(WebhookInfo w, Entry e, IEnumerable<Entry> history) =>
        GroupOnly is not { Count: > 0 } || (w.Group is null ? Own() : this).WantsHere(e, history);

    // Whether this webhook posts that kind of moment: one that's on for groups only goes to groups' webhooks.
    public bool PostsTo(WebhookInfo w, string? moment) =>
        w.AcceptsMoment(moment) && (w.Group is not null || moment is null || GroupOnly?.Contains(moment) != true);

    bool WantsHere(Entry e, IEnumerable<Entry> history) =>
        !DiscordPaused && !Ignored.Contains(e.Guid) && Wants(e) && !(e.Kind == "boss" && IsRepeatKill(e, history));

    public bool IsRepeatKill(Entry e, IEnumerable<Entry> history) =>
        FirstBossKillOnly && history.Any(o => o.Kind == "boss" && o.Guid == e.Guid && o.Boss == e.Boss && o.At < e.At);

    // An item on this game's followed list: loot, or a mount that came as an item.
    public bool Follows(Entry e) => e.Kind is "loot" or "mount" && e.ItemId > 0
        && FollowedIds().Contains(e.ItemId);

    // Every followed item id (yours and the lists switched on), built again only when either changes:
    // Follows runs for every event on every sync. One immutable set, so the tracker's thread reads it safely.
    sealed record FollowedSet(List<FollowedItem> Items, int Count, string Lists, HashSet<int> Ids);
    FollowedSet? followedSet;

    HashSet<int> FollowedIds()
    {
        var items = FollowedItems;
        var lists = string.Join(",", ReadyMadeLists);
        if (followedSet is { } known && ReferenceEquals(known.Items, items) && known.Count == items.Count && known.Lists == lists)
            return known.Ids;
        var ids = items.Select(i => i.Id).Concat(ListsOn.SelectMany(l => l.Items.Select(i => i.Id))).ToHashSet();
        followedSet = new FollowedSet(items, items.Count, lists, ids);
        return ids;
    }

    // This event posted as a followed item, whatever the other loot rules say. It stays one event, so
    // one post, when another rule wants it too.
    public bool PostsAsFollowed(Entry e) => PostFollowed && Follows(e);

    // The events with the followed ones marked, for the overlay.
    public IReadOnlyList<Entry> MarkFollowed(IReadOnlyList<Entry> events) =>
        AllFollowed.Count == 0 ? events : [.. events.Select(e => Follows(e) ? e with { Followed = true } : e)];

    // A dungeon run's loot, which goes into the run's one post instead. So does its end boss when
    // RunTakesEndBoss is on: the run's post comes minutes later (on leaving or after a quiet while)
    // and carries the boss's screenshot (Tracker.RunShot). A raid's bosses still post on their own,
    // also a raid's last boss from an addon before 0.50.9 (no Raid flag, but more than a party).
    public bool HeldForRun(Entry e) => PostRuns && e.Run > 0
        && (e.Kind == "loot" || (e.Kind == "boss" && RunTakesEndBoss && !e.MidBoss && !e.Raid && e.GroupSize <= 5));

    public bool Wants(Entry e) => PostsAsFollowed(e) || e.Kind switch
    {
        "ask" => true, // the player clicked Post in game

        "level" => (e.MaxLevel && PostMaxLevel) || LevelWanted(e.Level),
        "loot" when e.Quality >= 5 => !e.Mat,
        _ when HeldForRun(e) => false,
        "loot" => e.Quality == 4 ? PostEpic : e.Quality == 3 && PostRare && e.PassesRareRule(RareBoeOnly),
        "mount" => PostMounts,
        "boss" => PostBosses && SkipBossBecause(e) is null,
        // A raid's summary (Runs.lua): one post at its end, with the bosses, so a boss killed before
        // still shows when First kill only keeps its own post back.
        "run" when e.Raid => PostBosses && e.BossList.Count > 0 && SkipBossBecause(e) is null,
        "run" => PostRuns && (e.Cleared || e.Drops.Length > 0) && SkipBossBecause(e) is null,
        "keyrun" => PostKeyRuns && e.KeyLevel >= KeyRunMinLevel && (e.Timed || !KeyRunTimedOnly),
        "death" => PostDeaths,
        "died" => e.Pvp ? PostPvpDied : PostDied,
        "duel" => PostDuels && !e.Lost, // only wins are posted
        "makgora" => PostMakgora && !e.Lost,
        "bg" => PostBattlegrounds && !e.Lost,
        "profession" => PostProfessions && OnStep(e.Step, ProfessionSteps),
        "achievement" => PostAchievements,
        "reputation" => PostReputations,
        "weekly" => PostWeekly,
        "mplus" => PostMPlus && OnStep(e.Step, MPlusSteps),
        "pvp" => PostPvp && OnStep(e.Step, PvpSteps),
        _ => false,
    };

    // A milestone's step is one of the Steps set here. The addon picks the step from the Settings.lua
    // it read at login or /reload, so a game still running on older steps (or the addon's defaults)
    // records steps the Sharing page no longer has, like 75 Skinning with "150, 225, 300". The event
    // stays in history; it just isn't posted. No step (an older addon) or no steps set: as before.
    static bool OnStep(int step, List<int> steps) => step <= 0 || steps.Count == 0 || steps.Contains(step);

}
