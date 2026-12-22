namespace WoWCharacterTracker.Models;

// The Sharing table: one row per moment, a column per place it can go. Each row reads and writes the
// FlavorSettings fields and kind lists that already exist, so configs and Settings.lua don't change.
// Shot: the screenshot kind (shared where the moment is the same event: max level is a level-up, epic
// and rare are both loot; a PvP death has its own, see ShotOf). Announce/Ask: the addon's
// kind keys. Alert: the stream overlay's alert key. Test: the sample post (SampleEvents).
sealed record Moment(string Key, string Name, string Tip,
    Func<FlavorSettings, bool> GetPost, Action<FlavorSettings, bool> SetPost,
    string? Shot = null, string? Announce = null, string? AnnounceSample = null,
    string? Ask = null, string? Alert = null, string Test = "");

static class Moments
{
    public static readonly IReadOnlyList<Moment> All =
    [
        new("level", "Level-ups", "Dings, with how long the level took", s => s.PostLevels, (s, on) => s.PostLevels = on,
            Shot: "level", Announce: "level", AnnounceSample: "\"Ding! Level 23. 22 to 23 took 41m 12s.\"", Ask: "level", Alert: "level", Test: "level"),
        new("maxlevel", "Max level", "Posted with extra flair, even when the level rule skips that level", s => s.PostMaxLevel, (s, on) => s.PostMaxLevel = on,
            Shot: "level", Announce: "maxlevel", AnnounceSample: "\"Reached max level 60! Total played 6d 4h 12m.\"", Ask: "maxlevel", Alert: "maxlevel", Test: "max"),
        new("epic", "Epic loot", "Purple items. Legendary gear is always posted. The screenshot is for any posted loot.", s => s.PostEpic, (s, on) => s.PostEpic = on,
            Shot: "loot", Announce: "loot", AnnounceSample: "\"Looted [Item]!\" For epic and legendary items.", Ask: "epic", Alert: "epic", Test: "epic"),
        new("rare", "Rare loot", "Blue items", s => s.PostRare, (s, on) => s.PostRare = on, Shot: "loot", Announce: "rare", AnnounceSample: "\"Looted [Item]!\" For blue items (Bind on Equip only when that's on).", Ask: "rare", Alert: "rare", Test: "rare"),
        new("followed", "Followed items", "Anything on your Followed items list, whatever its quality", s => s.PostFollowed, (s, on) => s.PostFollowed = on,
            Announce: "followed", AnnounceSample: "\"Got [Item] from my followed items!\"", Alert: "followed", Test: "followed"),
        new("mount", "New mounts", "Bought or learned", s => s.PostMounts, (s, on) => s.PostMounts = on,
            Shot: "mount", Announce: "mount", AnnounceSample: "\"Got a new mount: Swift Palomino!\"", Ask: "mount", Alert: "mount", Test: "mount"),
        new("boss", "Boss kills", "The last boss of a dungeon and every raid boss, with the group. A raid also gets one summary post at its end with every boss killed.", s => s.PostBosses, (s, on) => s.PostBosses = on,
            Shot: "boss", Announce: "boss", AnnounceSample: "\"Killed Edwin VanCleef in The Deadmines!\"", Ask: "boss", Alert: "boss", Test: "boss"),
        new("run", "Dungeon runs", "One post per dungeon run: the bosses, the group with roles and who got what. The run's loot doesn't post on its own (legendaries still do), and with \"End boss in the dungeon run's post\" on (the default) neither does the end boss: the run's post comes a few minutes later with its screenshot.",
            s => s.PostRuns, (s, on) => s.PostRuns = on, Test: "run"),
        new("keyrun", "Mythic+ runs", "Finished keys from the level set under Advanced", s => s.PostKeyRuns, (s, on) => s.PostKeyRuns = on,
            Shot: "keyrun", Announce: "keyrun", AnnounceSample: "\"Timed +12 Ara-Kara, City of Echoes (+2)!\"", Ask: "keyrun", Alert: "keyrun", Test: "keyrun"),
        new("death", "Hardcore deaths", "What killed them, total played and the gold they had", s => s.PostDeaths, (s, on) => s.PostDeaths = on,
            Shot: "death", Announce: "death", AnnounceSample: "\"Fell at level 34 to Hogger. Rest in peace.\"", Ask: "death", Alert: "death", Test: "death"),
        new("died", "Deaths", "Any death of a character that isn't hardcore: what killed them and where. Not PvP deaths, those have their own row.",
            s => s.PostDied, (s, on) => s.PostDied = on, Shot: "died", Test: "died"),
        new("pvpdied", "PvP deaths", "Killed by another player, or dying in a battleground or arena, on a character that isn't hardcore",
            s => s.PostPvpDied, (s, on) => s.PostPvpDied = on, Shot: EventKinds.PvpDied, Test: "pvpdied"),
        new("duel", "Duels won", "Who you beat, or who ran away", s => s.PostDuels, (s, on) => s.PostDuels = on,
            Shot: "duel", Announce: "duel", AnnounceSample: "\"Won a duel against Grimtusk.\"", Ask: "duel", Alert: "duel", Test: "duel"),
        new("makgora", "Mak'gora won", "The hardcore duel to the death", s => s.PostMakgora, (s, on) => s.PostMakgora = on,
            Shot: "makgora", Announce: "makgora", AnnounceSample: "\"Won a Mak'gora against Grimtusk!\"", Ask: "makgora", Alert: "makgora", Test: "makgora"),
        new("bg", "Battleground wins", "Which battleground you won", s => s.PostBattlegrounds, (s, on) => s.PostBattlegrounds = on,
            Shot: "bg", Announce: "bg", AnnounceSample: "\"Won Warsong Gulch!\"", Ask: "bg", Alert: "bg", Test: "bg"),
        new("profession", "Profession milestones", "A main profession passing one of the steps", s => s.PostProfessions, (s, on) => s.PostProfessions = on,
            Shot: "profession", Announce: "profession", AnnounceSample: "\"Reached 150 Mining!\"", Ask: "profession", Alert: "profession", Test: "profession"),
        new("achievement", "Legacy achievements", "A first legacy achievement on your account: raids, dungeons, PvP ranks and reputations, adventures. Not the level or profession ones, those post by their own rows.",
            s => s.PostAchievements, (s, on) => s.PostAchievements = on,
            Shot: "achievement", Announce: "achievement", AnnounceSample: "\"Earned the legacy achievement [Conqueror of the Lair]!\"", Ask: "achievement", Alert: "achievement", Test: "achievement"),
        new("reputation", "Reputation milestones", "A faction reaching the standing set under Advanced or higher, each standing once per character. On Retail also a renown faction's top renown.",
            s => s.PostReputations, (s, on) => s.PostReputations = on,
            Shot: "reputation", Announce: "reputation", AnnounceSample: "\"Reached Exalted with Argent Dawn!\"", Ask: "reputation", Alert: "reputation", Test: "reputation"),
        new("weekly", "Weekly satchel", "Opening the satchel from Booty Bay's weekly In Demand quest: the valuable that came out and what a vendor pays for it",
            s => s.PostWeekly, (s, on) => s.PostWeekly = on,
            Shot: "weekly", Announce: "weekly", AnnounceSample: "\"Opened my weekly Undermine Satchel: [Gold Ring], sells for 100g!\"", Ask: "weekly", Alert: "weekly", Test: "weekly"),
        new("mplus", "Mythic+ rating", "Passing a rating step", s => s.PostMPlus, (s, on) => s.PostMPlus = on,
            Announce: "mplus", AnnounceSample: "\"Reached 2500 Mythic+ rating!\"", Ask: "mplus", Alert: "mplus", Test: "mplus"),
        new("pvp", "PvP rating", "Passing a rating step", s => s.PostPvp, (s, on) => s.PostPvp = on,
            Announce: "pvp", AnnounceSample: "\"Reached 1800 rating in 3v3!\"", Ask: "pvp", Alert: "pvp", Test: "pvp"),
    ];

    // The row an event belongs to, for the moments a webhook takes (WebhookInfo.Moments). Null for
    // what isn't a moment (tests, check-ins): every webhook gets those.
    public static string? KeyOf(Entry e)
    {
        if (e.IsAsk) return e.AskedKind.Length > 0 ? KeyOf(e.Moment) : null;
        if (e.Followed && e.Kind is "loot" or "mount") return "followed";
        return e.Kind switch
        {
            "level" => e.MaxLevel ? "maxlevel" : "level",
            "loot" => e.Quality >= 4 ? "epic" : "rare", // legendaries go with the epics
            "died" => e.Pvp ? "pvpdied" : "died",
            "test" or "snapshot" or "portrait" => null,
            _ => e.Kind,
        };
    }

    // The screenshot box an event goes by: its kind, but a PvP death has its own box apart from other deaths.
    public static string ShotOf(Entry e) => e.Kind == "died" && e.Pvp ? EventKinds.PvpDied : e.Kind;

    // The weekly recap isn't a moment, but a webhook can be picked for it the same way.
    public const string Recap = "recap";

    // What a webhook can be set to take: one chip per row (any game's), then the weekly recap.
    public static IReadOnlyList<(string Key, string Name)> WebhookChoices { get; } =
        [.. All.Select(m => (m.Key, m.Name)), (Recap, "Weekly recap")];

    // One-click picks for a webhook's moments, like a channel just for deaths. Null keys: all moments.
    public static IReadOnlyList<(string Name, string[]? Keys)> WebhookPresets { get; } =
    [
        ("All", null),
        ("Deaths", ["death", "died", "pvpdied"]),
        ("Loot", ["epic", "rare", "followed", "mount", "weekly"]),
        ("Milestones", ["level", "maxlevel", "profession", "reputation", "achievement", "mplus", "pvp"]),
        ("Dungeons", ["boss", "run", "keyrun"]),
        ("PvP", ["duel", "makgora", "bg", "pvp", "pvpdied"]),
    ];

    public static IReadOnlyList<Moment> For(Flavor flavor) => [.. All.Where(m => EventKinds.OfferedIn(m.Key, flavor.HasRatings))];

    // The rule under a row's name, for the rows that have one.
    public static string? Rule(Moment m, FlavorSettings s) =>
        s.GroupOnly?.Contains(m.Key) != true ? OwnRule(m, s)
        : OwnRule(m, s) is { } rule ? $"{rule} (only for your group)" : "only for your group";

    static string? OwnRule(Moment m, FlavorSettings s) => m.Key switch
    {
        "level" => s.LevelEveryBefore == s.LevelEveryAfter
            ? (s.LevelEveryBefore == 1 ? "every level" : $"every {s.LevelEveryBefore}")
            : $"every {s.LevelEveryBefore} to {s.LevelSplit}, then every {(s.LevelEveryAfter == 1 ? "level" : s.LevelEveryAfter.ToString(System.Globalization.CultureInfo.InvariantCulture))}",
        "rare" => s.RareBoeOnly ? "Bind on Equip only" : null,
        "boss" => s.FirstBossKillOnly ? "first kill only" : null,
        "run" => s.RunTakesEndBoss ? "in place of the run's loot and end boss posts" : "in place of the run's loot posts",
        "keyrun" => $"+{s.KeyRunMinLevel} and up" + (s.KeyRunTimedOnly ? ", in time" : ""),
        "profession" => string.Join(", ", s.ProfessionSteps),
        "reputation" => s.ReputationFrom >= Reputations.Exalted ? "Exalted" : $"{Reputations.StandingName(s.ReputationFrom)} and up",
        _ => null,
    };
}
