using System.Globalization;

namespace WoWCharacterTracker.Services;

// The header's search: how well a query fits a thing. Every word of the query has to be in the name or
// its extra words; case and accents don't count ("fagel" finds Fågelmannen).
static class Search
{
    static readonly CompareInfo Compare = CultureInfo.InvariantCulture.CompareInfo;
    const CompareOptions Loose = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;

    // null: no match. Lower ranks first: 0 the name starts with the query, 1 a word in the name does,
    // 2 the name has it somewhere, 3 only the extra words (realm, class, keywords) have it.
    public static int? Score(string query, string name, string words = "")
    {
        var q = query.Trim();
        if (q.Length == 0) return null;
        var all = $"{name} {words}";
        if (!q.Split(' ', StringSplitOptions.RemoveEmptyEntries).All(part => Has(all, part))) return null;
        if (Compare.IsPrefix(name, q, Loose)) return 0;
        if (Has(name, " " + q)) return 1;
        if (Has(name, q)) return 2;
        return 3;
    }

    static bool Has(string text, string part) => Compare.IndexOf(text, part, Loose) >= 0;
}

// What the search can open: a setting or a page, with the words people may type for it.
// Page is MainViewModel.Page ("" stays on the one that's open). Place is what has to be unfolded there
// (SearchViewModel.OpenTopic). Spot is the setting itself, a ui:Spot.Key in the page's XAML.
sealed record SearchTopic(string Title, string Where, string Page, string Words, string Spot = "", string Place = "", Func<Flavor, bool>? Shows = null)
{
    public static readonly IReadOnlyList<SearchTopic> All =
    [
        // Settings: the app
        new("Open with World of Warcraft", "Settings", "settings", "start startup tray autostart launch login", "open-with-wow"),
        new("Hide the window when the game closes", "Settings", "settings", "tray minimize close", "hide-with-game"),
        new("Install updates automatically", "Settings", "settings", "update auto version", "auto-update"),
        new("App version: standard or lite", "Settings", "settings", ".net dotnet small size switch exe runtime", "app-kind"),
        new("Animations", "Settings", "settings", "motion slide fade orb", "animations"),
        new("Test characters", "Settings", "settings", "demo sample try fake", "test-characters"),
        new("Track a game", "Settings", "settings", "turn off on forever retail game tab", "games"),
        new("Color theme", "Settings", "settings", "colors colours appearance look dark palette", "look"),
        new("Class colors", "Settings", "settings", "colours theme look race crest accent appearance", "class-colors"),
        new("Sync now", "Settings", "settings", "sync refresh reload read saved data again armory", "sync"),
        new("Manage data", "Settings", "settings", "remove delete clean export", "manage-data"),

        // Settings: the addon in game
        new("Keep all history", "Settings, In game", "settings", "history loot duels battlegrounds saved file", "keep-history"),
        new("Advanced combat logging", "Settings, In game", "settings", "combat log warcraftlogs", "combat-log"),
        new("Distances on the map", "Settings, In game", "settings", "meters yards metric units friends map distance", "distances"),
        new("Instant posting pattern", "Settings, In game", "settings", "corner grid live flash", "pattern-corner"),
        new("Label next to the posting pattern", "Settings, In game", "settings", "instant corner grid small text", "pattern-label"),

        // Manage data and Uninstall
        new("Open the data folders", "Settings, Manage data", "data", "explorer pictures portraits export where kept size", "data-folders"),
        new("Sort old screenshots", "Settings, Manage data", "data", "move screenshots folder character undo", "data-old-shots"),
        new("Remove characters", "Settings, Manage data", "data", "delete clean", "data-characters"),
        new("Remove old history", "Settings, Manage data", "data", "delete clean moments age", "data-history"),
        new("Remove what friends shared", "Settings, Manage data", "data", "delete clean friends data", "data-friends"),
        new("Clear caches", "Settings, Manage data", "data", "delete clean images icons downloaded cache", "data-caches"),
        new("Uninstall", "Settings", "uninstall", "remove delete addon app"),

        // Sharing: the places, their switches on the rail at the right edge
        new("Turn Discord posts on or off", "Sharing, right edge", "sharing", "discord pause switch", "discord-posts"),
        new("Turn guild chat on or off", "Sharing, right edge", "sharing", "announce guild chat switch", "guild-chat", Shows: _ => FlavorSettings.GuildChatOn),
        new("Turn party and raid chat on or off", "Sharing, right edge", "sharing", "announce group chat switch", "group-chat"),
        new("Discord webhooks", "Sharing, Discord", "sharing", "channel post server rename remove games rulesets tags moments share as a group offer in game guild members without the app", "discord", "discord"),
        new("Add a webhook", "Sharing, Discord", "sharing", "discord channel url link new", "discord-add", "discord"),
        new("Join a group", "Sharing, Discord", "sharing", "guild code discord webhook friends", "discord-join", "discord"),
        new("Send a test post", "Sharing, Discord", "sharing", "discord webhook try", "discord-test", "discord"),

        // Sharing: how much and what
        new("How much gets shared", "Sharing", "sharing", "preset quiet normal everything custom", "presets"),
        new("What gets posted", "Sharing", "sharing", "customize table moments screenshot ask first stream guild group", "moments", "moments"),

        // Sharing: Advanced
        new("Which levels get posted", "Sharing, Advanced", "sharing", "level steps up every levels dings", "level-steps"),
        new("Rares: Bind on Equip only", "Sharing, Advanced", "sharing", "rare loot boe blue filter discord", "rare-boe"),
        new("End bosses: first kill only", "Sharing, Advanced", "sharing", "boss kills filter dungeon", "first-boss-kill", Shows: f => !f.HasRatings),
        new("End boss in the dungeon run's post", "Sharing, Advanced", "sharing", "boss kills filter one post", "run-takes-boss", Shows: f => !f.HasRatings),
        new("Skip a boss kill when someone in the group matches", "Sharing, Advanced", "sharing", "regex friend twice duplicate filter", "skip-boss", Shows: f => !f.HasRatings),
        new("Mythic+: timed only", "Sharing, Advanced", "sharing", "keystone key runs filter", "key-timed", Shows: f => f.HasRatings),
        new("Mythic+ from key level", "Sharing, Advanced", "sharing", "keystone key runs minimum filter", "key-level", Shows: f => f.HasRatings),
        new("Profession skill steps", "Sharing, Advanced", "sharing", "milestones levels", "profession-steps"),
        new("Mythic+ rating steps", "Sharing, Advanced", "sharing", "keystone milestones", "mplus-steps", Shows: f => f.HasRatings),
        new("PvP rating steps", "Sharing, Advanced", "sharing", "arena milestones", "pvp-steps", Shows: f => f.HasRatings),
        new("Reputation from", "Sharing, Advanced", "sharing", "faction standing honored revered exalted renown", "reputation-from"),
        new("Name in posts", "Sharing, Advanced", "sharing", "surname first name full name", "name-in-posts", Shows: f => f.HasSurnames),
        new("Weekly recap", "Sharing, Advanced", "sharing", "week summary post discord", "recap"),
        new("Weekly recap day and time", "Sharing, Advanced", "sharing", "week summary hour post now", "recap-time"),
        new("Attach screenshots to Discord posts", "Sharing, Advanced", "sharing", "picture image", "attach-shots"),
        new("Hide chat in screenshots", "Sharing, Advanced", "sharing", "picture image privacy", "hide-chat"),
        new("Hide the whole interface in screenshots", "Sharing, Advanced", "sharing", "ui alt+z picture image action bars", "hide-ui"),
        new("Your picture style", "Sharing, Advanced", "sharing", "character portrait picture no background ultra max hd round armory", "picture-style", Shows: f => f.HasInGamePortraits),
        new("Hide the interface while your picture is taken", "Sharing, Advanced", "sharing", "ui portrait character", "picture-hides-ui", Shows: f => f.HasInGamePortraits),
        new("Keep every event screenshot", "Sharing, Advanced", "sharing", "save folder per character picture image", "keep-shots"),
        new("How long screenshots are kept", "Sharing, Advanced", "sharing", "keep days delete cleanup old", "keep-shots-days"),
        new("How much space screenshots can take", "Sharing, Advanced", "sharing", "keep size limit gb delete cleanup disk", "keep-shots-size"),
        new("Open the screenshots folder", "Sharing, Advanced", "sharing", "explorer kept event pictures", "shots-folder"),
        new("How long the ask box stays", "Sharing, Advanced", "sharing", "post to discord skip seconds popup question prompt", "ask-box"),
        new("Copy or paste posting settings", "Sharing, Advanced", "sharing", "share code reset defaults", "settings-codes"),

        // Sharing: the stream overlay
        new("Stream overlay", "Sharing, Stream overlay", "sharing", "streamlabs twitch settings obs", "stream", "stream"),
        new("Turn the stream overlay on or off", "Sharing, Stream overlay", "sharing", "streamlabs twitch switch obs", "stream-on", "stream"),
        new("Stream overlay address", "Sharing, Stream overlay", "sharing", "url copy browser source card highlights alert stream overlay obs", "stream-address", "stream"),
        new("Allow the overlay from LAN", "Sharing, Stream overlay", "sharing", "network other pc streaming stream overlay obs", "stream-lan", "stream"),
        new("Test the stream overlay", "Sharing, Stream overlay", "sharing", "preview alert text files stream overlay obs", "stream-test", "stream"),
        new("Overlay card background", "Sharing, Stream overlay", "sharing", "opacity see-through transparent stream overlay obs", "stream-card-bg", "stream"),
        new("Overlay highlights background", "Sharing, Stream overlay", "sharing", "opacity see-through transparent stream overlay obs", "stream-highlights-bg", "stream"),
        new("Overlay size", "Sharing, Stream overlay", "sharing", "scale bigger smaller stream overlay obs", "stream-size", "stream"),
        new("Overlay box width and height", "Sharing, Stream overlay", "sharing", "card highlights size stream overlay obs", "stream-boxes", "stream"),
        new("Overlay colors", "Sharing, Stream overlay", "sharing", "colours accent background preset theme stream overlay obs", "stream-colors", "stream"),
        new("Overlay border", "Sharing, Stream overlay", "sharing", "edge frame stream overlay obs", "stream-border", "stream"),
        new("What the overlay card shows", "Sharing, Stream overlay", "sharing", "stats level times today duel battleground record gold stream overlay obs", "stream-card", "stream"),
        new("Overlay at max level", "Sharing, Stream overlay", "sharing", "adventures road to max level times stream overlay obs", "stream-max-level", "stream"),
        new("Overlay highlights", "Sharing, Stream overlay", "sharing", "rare bind on equip loot list stream overlay obs", "stream-highlights", "stream"),
        new("Overlay alerts", "Sharing, Stream overlay", "sharing", "ding victory epic loot rare bind on equip popup stream overlay obs", "stream-alerts", "stream"),
        new("What the overlay counts", "Sharing, Stream overlay", "sharing", "from now today all session reset stream overlay obs", "stream-count", "stream"),
        new("Overlay settings per game", "Sharing, Stream overlay", "sharing", "forever retail stream overlay obs", "stream-games", "stream"),

        // Friends, Friend sharing
        new("Share with friends", "Friends, Friend sharing", "friends", "turn off on battle.net new characters privacy hide", "share-friends", "friends"),
        new("Which characters friends see", "Friends, Friend sharing", "friends", "own hide share privacy", "share-characters", "friends"),
        new("What friends see", "Friends, Friend sharing", "friends", "gear talents location professions reputations highlights level times gold privacy share", "share-what", "friends"),
        new("Show me on their world map", "Friends, Friend sharing", "friends", "friends map pin location other faction live updates share", "share-map", "friends"),
        new("Sharing with one friend", "Friends, Friend sharing", "friends", "nickname just for them receive share contact battletag", "share-one-friend", "friends"),
        new("Blocked friends", "Friends, Friend sharing", "friends", "unblock block", "share-blocked", "friends"),

        // On every page
        new("Check for updates", "Top of the window", "", "new version download", "updates"),
        new("Keep the console open", "Right edge", "", "pin log messages", "console-pin"),

        // Pages
        new("Settings", "Page", "settings", "options preferences gear"),
        new("Sharing", "Page", "sharing", "discord chat stream posts"),
        new("Friends", "Page", "friends", "battle.net battletag share nickname"),
        new("Stats", "Page", "stats", "leaderboard today week month all time score"),
        new("Professions", "Page", "professions", "craft crafting recipes trade skill"),
        new("Items", "Page", "items", "bags bank inventory carry carried gear all items"),
        new("Followed items", "Page", "followed", "wish list wishlist watch follow"),
    ];

    // Each row of the Sharing table is found by its moment's name too.
    public static IEnumerable<SearchTopic> For(Flavor flavor) =>
    [
        .. All.Where(t => t.Shows?.Invoke(flavor) ?? true),
        .. Moments.For(flavor).Select(m => new SearchTopic(m.Name, "Sharing, What gets posted", "sharing", "post discord screenshot ask", SpotOf(m), "moments")),
    ];

    public static string SpotOf(Moment m) => $"moment-{m.Key}";
}
