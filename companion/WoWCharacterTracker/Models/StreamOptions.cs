namespace WoWCharacterTracker.Models;

// How the stream overlay looks and what it shows (the Stream overlay panel), in config.json.
class StreamOptions
{
    public bool PanelOpen { get; set; } = true;

    // The card's and the highlights box's backgrounds, 0 (see-through) to 100 (solid).
    public int CardOpacity { get; set; } = 78;
    public int HighlightsOpacity { get; set; } = 78;

    public bool ShowStats { get; set; } = true;      // the card's character column: item level, played, gold, records
    public bool ShowLevels { get; set; } = true;     // the card's leveling column: the last level's time and the ones before
    public bool ShowToday { get; set; } = true;      // levels today and their average
    public bool ShowDuels { get; set; } = true;      // duel record, won and lost
    public bool ShowMakgora { get; set; } = true;    // Mak'gora record (only shown once there is one)
    public bool ShowBattlegrounds { get; set; } = true; // battleground record, won and lost (once there is one)
    public bool ShowHighlights { get; set; } = true;

    // What the card's right column shows once the character is at max level, where level times are
    // old news: "leveling" (the level times, as below max), "journey" (the road there: how long it
    // took, fastest and slowest level), "adventures" (dungeons, bosses, epics... counted in the range)
    // or "none" (the stats get the card). Below max it's always the level times.
    public string MaxLevelPanel { get; set; } = "adventures";
    public static readonly string[] MaxLevelPanels = ["leveling", "journey", "adventures", "none"];
    public string MaxLevelMode => MaxLevelPanels.Contains(MaxLevelPanel) ? MaxLevelPanel : "adventures";

    // Which lines the stats column shows (the Stats chips): item level, played, played at this level,
    // gold, talents (numbers only, 31/20/0), zone, and on Retail the keystone and ratings.
    public List<string> CardFields { get; set; } = [.. AllCardFields];
    public static readonly string[] AllCardFields = ["ilvl", "played", "levelPlayed", "gold", "talents", "zone", "keystone", "ratings"];

    // Size: the whole overlay in one source (percent, ?scale wins), and the card's own width and
    // smallest height in px (0 = fits its text), so it can cover a chat box. A single part in its
    // own source is still fitted to the source, these then set its shape.
    public int Scale { get; set; } = 100;
    public int CardWidth { get; set; }
    public int CardHeight { get; set; }

    // The highlights box's width and height in px (0 = fits its lines). With a height the box keeps
    // that size and shows the newest lines that fit, so a source fitted to it never rescales.
    public int HighlightsWidth { get; set; }
    public int HighlightsHeight { get; set; }

    // Colors as "#rrggbb": the boxes' edge and titles (empty = the character's class color) and
    // their background (empty = the dark default). Presets in StreamViewModel.
    public string Accent { get; set; } = "";
    public string Background { get; set; } = "";

    public bool ShowBorder { get; set; } = true;  // the thin colored edge around the card and highlights

    // Which highlights the highlights box shows (Highlights.Kinds): loot, boss, keyrun, mount, duel, makgora, bg, profession, death, mplus, pvp.
    public List<string> HighlightKinds { get; set; } = [.. AllKinds];
    public static readonly string[] AllKinds = ["loot", "boss", "keyrun", "mount", "duel", "makgora", "bg", "profession", "achievement", "reputation", "weekly", "death", "mplus", "pvp"];

    // Which moments pop up as the big alert (StreamAlert kinds). Rare loot is off by default (it's often).
    public List<string> AlertKinds { get; set; } = ["level", "maxlevel", "boss", "dungeon", "keyrun", "legendary", "epic", "followed", "mount", "duel", "makgora", "bg", "profession", "achievement", "reputation", "weekly", "death", "mplus", "pvp"];
    public static readonly string[] AllAlertKinds = ["level", "maxlevel", "boss", "dungeon", "keyrun", "legendary", "epic", "rare", "followed", "mount", "duel", "makgora", "bg", "profession", "achievement", "reputation", "weekly", "death", "mplus", "pvp"];

    // Bind on Equip only, like the Discord rule (Entry.PassesRareRule): for the RARE LOOT! alert (on,
    // as on Discord; those alerts are off by default anyway) and the highlights' rare lines (off, the
    // box has always listed every rare). Followed items don't care.
    public bool RareAlertBoeOnly { get; set; } = true;
    public bool RareHighlightBoeOnly { get; set; }

    // Followed item alerts came after 0.29.0: older configs get them switched on once (ConfigStore.Load).
    public bool HasFollowed { get; set; }

    // Battlegrounds came in 0.21.2, Mythic+ runs in 0.28.0, profession milestones in 0.29.0, the dungeon
    // alert after that: older configs get them switched on once (ConfigStore.Load).
    public bool HasBattlegrounds { get; set; }
    public bool HasKeyRuns { get; set; }
    public bool HasProfessions { get; set; }
    public bool HasDungeonAlerts { get; set; }
    public bool HasAchievements { get; set; } // legacy achievements, 0.42.1
    public bool HasReputations { get; set; } // reputation milestones
    public bool HasWeekly { get; set; } // the weekly satchel

    // The highlights box used to share the card's background: older configs start with the
    // value they already see. True when it changed something to save (ConfigStore.Load).
    public bool HasHighlightsOpacity { get; set; }
    public bool SplitHighlightsOpacity()
    {
        if (HasHighlightsOpacity) return false;
        HighlightsOpacity = CardOpacity;
        HasHighlightsOpacity = true;
        return true;
    }

    // What the overlay counts (records, highlights, level times): "all" (all time), "today" (since
    // local midnight) or "now" (since Since, the moment "Start counting now" was clicked). Empty in
    // configs from before 0.20.0: then Since decides, as it did. Everything is still tracked in the app.
    public string Range { get; set; } = "";
    public long Since { get; set; }

    public string RangeMode => Range is "all" or "today" or "now" ? Range : Since > 0 ? "now" : "all";

    // The first moment that counts (unix seconds, 0 = all time).
    public long From(DateTimeOffset now) => RangeMode switch
    {
        "today" => new DateTimeOffset(now.LocalDateTime.Date, now.Offset).ToUnixTimeSeconds(),
        "now" => Since,
        _ => 0,
    };
}
