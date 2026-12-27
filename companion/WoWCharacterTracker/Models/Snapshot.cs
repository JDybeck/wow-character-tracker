namespace WoWCharacterTracker.Models;

// The latest state of a character, saved by the addon on every /played, /reload and logout.
// Xp, XpMax, MaxLevel, LevelTime (played on the current level) and Recipes ("Alchemy~2329,2330" lines,
// ProfessionSkills.Recipes) and Reputations (Reputations.Parse) come from the saved file only.
record Snapshot(string Guid, string Char, string Realm, int Level, string Class, string ClassFile,
    string Race, string RaceFile, string Sex, string Spec, string Role, double ItemLevel, long Played,
    string Zone, string Professions, string Talents, long LastSeen, bool Hardcore, string Ruleset,
    long Money = 0, string Crests = "", string? Guild = null, string Surname = "", string TalentPicks = "", string TalentExport = "",
    string Stats = "", string TalentCalc = "", string Region = "", long Xp = 0, long XpMax = 0, int MaxLevel = 0,
    string Keystone = "", string ZoneType = "", int MplusScore = 0, string PvpRatings = "", string Faction = "", long LevelTime = 0, string Recipes = "",
    SpecBuild? OtherSpec = null, string Reputations = "")
{
    // The character as an event (or live check-in) describes it. Read with the same keys as events
    // (Entry.From), so a new character field is added there once; what only the saved file has
    // (talent picks, stats, XP) is filled in by SavedVariables.
    public static Snapshot Of(Entry e) => new(e.Guid, e.Char, e.Realm, e.Level, e.Class, e.ClassFile,
        e.Race, e.RaceFile, e.Sex, e.Spec, e.Role, e.ItemLevel, e.Played, e.Zone, e.Professions, e.Talents,
        e.At, e.Hardcore, e.Ruleset, e.Money, e.Crests, e.Guild, e.Surname, TalentExport: e.TalentExport, TalentCalc: e.TalentCalc,
        Region: e.Region, Keystone: e.Keystone, ZoneType: e.ZoneType, MplusScore: e.MplusScore, PvpRatings: e.PvpRatings, Faction: e.Faction);
}

// Forever dual spec: the build of the spec that isn't active (the addon's otherSpec, saved file only).
// Group 1 is the primary spec, 2 the secondary. Fields as on the character (talents, top tree, picks, Wowhead code).
record SpecBuild(int Group, string Talents, string Spec, string TalentPicks, string TalentCalc)
{
    public string Name => Group == 1 ? "Primary" : "Secondary";
}

// The In game page's settings as last changed in game (the addon's options page), and when. Null:
// the change doesn't have that setting (an older addon), so the app's own value stays, as in the addon.
record InGameSettings(long At, bool? AnnounceGuild, bool? AnnounceParty, List<string>? AnnounceKinds, List<string>? AnnouncePartyKinds, List<string>? AskKinds,
    string? GridCorner, bool? GridLabel, bool? KeepAllHistory, int? AskSeconds = null, List<string>? Ignored = null,
    string? Preset = null, GameFilters? Filters = null,
    IReadOnlyDictionary<string, bool>? Posts = null, IReadOnlyDictionary<string, bool>? Shots = null, string? DistanceUnit = null, string? PortraitStyle = null,
    bool? HideChat = null, bool? HideUi = null, bool? PictureHideUi = null);

// The Sharing page's level steps and filters as changed in game (Settings.lua `filters`); null = not in the change.
record GameFilters(int? Split, int? Before, int? After, bool? RareBoe, bool? FirstKill, bool? EndBossInRun = null);

// One character's day (the addon's today[guid]), Day as "2026-11-09": item level and copper at the
// day's start and now, and what was turned in and gathered.
record DayTotals(string Guid, string Day, double IlvlStart, double Ilvl, long MoneyStart, long Money,
    int Quests, int Herbs, int Ore, int Skins, int Fish)
{
    // A friend's day also counts their moments (FriendData.lua encodeDays), from all their events.
    // HasMoments: it did (a friend sharing highlights, on 0.41.0 or newer); then these beat their highlights.
    public bool HasMoments { get; init; }
    public int Bosses { get; init; }
    public int Epics { get; init; }
    public int Mounts { get; init; }
    public int Duels { get; init; }
    public int Battlegrounds { get; init; }
    public int Deaths { get; init; }

    // Copper spent and made that day, counted by the addon as the gold moved (Today.lua).
    // A day with neither has only its start and end (MoneyStart, Money).
    public long Spent { get; init; }
    public long Earned { get; init; }
    // Copper mailed to and taken from your own other characters that day: neither spent nor made.
    public long ToAlts { get; init; }
    public long FromAlts { get; init; }
}

// One event from a character's game calendar (the addon's calendar[guid].events, Calendar.lua).
// Kind: invite, guild, announcement, community, holiday or reset. Starts and Ends in Unix seconds
// (Ends 0 when the game gave none). Type: raid, dungeon, pvp or meeting, "" otherwise. Status: the
// character's answer ("signedup", "tentative"...), "" when there is none.
record CalendarEvent(string Guid, string Title, string Kind, long Starts, long Ends, string Type, string Status);

// Everything read for one game tab: events, character snapshots, what each character carries, and
// the XP each level needs on that client ([level] = XP).
record TrackerData(List<Entry> Events, List<Snapshot> Characters)
{
    // Each character's guild ("" = none). Live check-ins leave it out when there's none, so it's from the
    // newest snapshot that knows it.
    public Dictionary<string, string> Guilds() => Characters.Where(c => c.Guild is not null).GroupBy(c => c.Guid)
        .ToDictionary(g => g.Key, g => g.MaxBy(c => c.LastSeen)!.Guild!);

    public List<Inventory> Inventories { get; init; } = [];
    public Dictionary<int, long> XpTable { get; init; } = [];
    public Dictionary<int, int> ItemClasses { get; init; } = []; // itemId -> the game's item class (Inventory.lua)
    public List<GameNote> Notes { get; init; } = []; // notes edited in game (NoteBox.lua)
    public List<GameNickname> Nicknames { get; init; } = []; // friends' nicknames set in game (Friends.lua)
    public GameFriendOrder? FriendOrder { get; init; } // the Friends tab's order, dragged in game
    public GameOwnPicks? OwnPicks { get; init; } // your main and pinned characters, picked in game
    public GameGroupCode? GroupCode { get; init; } // a group's code asked for in game (GuildSetup.lua)
    public List<Entry> GuildPosts { get; init; } = []; // moments of guild members without the app, to post for them (GuildPosts.lua)
    public InGameSettings? InGame { get; init; } // In game page settings changed in game (Shared.lua)
    public List<FriendContact> Friends { get; init; } = []; // what Battle.net friends shared (Friends.lua), never your own characters
    public ShareSettings? Share { get; init; } // sharing settings as changed in game
    public List<IncognitoWindow> Incognito { get; init; } = []; // stretches of incognito: nothing from them is posted (Shared.lua)
    public List<DayTotals> Today { get; init; } = []; // each character's day so far (Today.lua)
    public List<DayTotals> Days { get; init; } = [];  // finished days, the last 8 per character (Today.lua days), for the Stats page
    public List<CalendarEvent> Calendar { get; init; } = []; // what's coming up in each character's game calendar (Calendar.lua)
    public long CleanedAt { get; init; } // the newest Data page cleanup the addon has done (Cleanup.lua); merged: the oldest of all accounts

    // What each account's saved file holds, and the accounts whose file couldn't be read this time (Tracker's first run).
    public IReadOnlyDictionary<string, IEnumerable<Entry>> ByAccount { get; init; } = new Dictionary<string, IEnumerable<Entry>>();
    public IReadOnlyList<string> UnreadAccounts { get; init; } = [];

    public static TrackerData Empty { get; } = new([], []);
}
