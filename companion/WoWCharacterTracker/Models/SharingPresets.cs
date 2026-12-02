namespace WoWCharacterTracker.Models;

// The three "how much gets shared" choices on the Sharing page. Normal is the game's defaults, what a
// new user starts with. A preset sets what gets posted,
// screenshots, what the addon tells chat and asks about. It never touches webhooks, the on/off switch
// for each place, followed items, names or anything else personal.
static class SharingPresets
{
    public const string Quiet = "quiet", Normal = "normal", Everything = "everything", Custom = "custom";
    public static readonly string[] Keys = [Quiet, Normal, Everything];

    public static void Apply(FlavorSettings s, Flavor flavor, string preset)
    {
        var d = flavor.Defaults();
        var rows = Moments.For(flavor);
        var on = preset switch
        {
            Quiet => rows.Where(m => m.Key is "level" or "maxlevel" or "epic" or "followed"),
            Normal => rows.Where(m => m.GetPost(d)),
            // Runs trade the loot posts for one, a style, not more. Every death of a character that isn't
            // hardcore is a lot of posts: a channel of its own people pick themselves.
            _ => rows.Where(m => m.Key is not ("run" or "died" or "pvpdied")),
        };
        var keys = on.Select(m => m.Key).ToHashSet();
        foreach (var m in Moments.All) m.SetPost(s, keys.Contains(m.Key));

        (s.LevelSplit, s.LevelEveryBefore, s.LevelEveryAfter) = preset switch
        {
            Quiet => (d.LevelSplit, 10, 10),
            Everything => (d.LevelSplit, 1, 1),
            _ => (d.LevelSplit, d.LevelEveryBefore, d.LevelEveryAfter),
        };
        s.FirstBossKillOnly = preset != Everything;
        s.RareBoeOnly = true;

        var shots = preset switch
        {
            Quiet => [],
            Normal => EventKinds.ShotKinds.Where(d.Shoots).ToHashSet(),
            // Only the shots of the rows it posts: a config saved before a row that Everything leaves off
            // (deaths that aren't hardcore) has no box for its shot, and must still read as Everything.
            _ => on.Select(m => m.Shot).OfType<string>().ToHashSet(),
        };
        s.Screenshot = EventKinds.ShotKinds.ToDictionary(k => k, shots.Contains);
        // Attaching is the standard: a screenshot that's taken goes with its post. Quiet takes none, and
        // must not leave attaching off for shots turned on later.
        s.PostScreenshot = EventKinds.ShotKinds.ToDictionary(k => k, _ => true);

        var announce = rows.Where(m => m.Announce is { } a && preset switch
        {
            Quiet => m.Key is "level" or "maxlevel" or "epic",
            Normal => d.AnnounceKinds.Contains(a),
            _ => true,
        }).Select(m => m.Announce!).ToList();
        (s.AnnounceKinds, s.AnnouncePartyKinds) = (announce, [.. announce]);

        s.AskKinds = preset == Everything ? [] : [.. d.AskKinds ?? []];
    }

    // A preset picked in game (the addon window's Sharing tab, an In game setting): applied when it's
    // one of the three and the settings don't match it yet. True when something changed.
    public static bool TakeFromGame(FlavorSettings s, Flavor flavor, string? preset)
    {
        if (preset is null || !Keys.Contains(preset) || Detect(s, flavor) == preset) return false;
        Apply(s, flavor, preset);
        return true;
    }

    // In game settings that are newer (FlavorSettings.TakeInGame), and the preset only when a different
    // one was picked in game: the addon carries the preset it last saw along with every change, and
    // applying that one again would undo the change it came with. applied: the preset put in, if any.
    public static bool TakeInGame(FlavorSettings s, Flavor flavor, InGameSettings? game, out string? applied)
    {
        applied = null;
        var before = Detect(s, flavor);
        if (!s.TakeInGame(game)) return false;
        if (game!.Preset != before && TakeFromGame(s, flavor, game.Preset)) applied = game.Preset;
        return true;
    }

    // The preset these settings match, or Custom.
    public static string Detect(FlavorSettings s, Flavor flavor)
    {
        foreach (var key in Keys)
        {
            var probe = new FlavorSettings();
            Apply(probe, flavor, key);
            if (Same(s, probe, flavor)) return key;
        }
        return Custom;
    }

    // Only what the game offers counts: the default lists carry kinds the other game has.
    static bool Same(FlavorSettings a, FlavorSettings b, Flavor flavor)
    {
        var rows = Moments.For(flavor);
        var shots = rows.Select(m => m.Shot).OfType<string>().ToHashSet();
        var announce = rows.Select(m => m.Announce).OfType<string>().ToHashSet();
        var ask = rows.Select(m => m.Ask).OfType<string>().ToHashSet();
        bool SameKinds(IEnumerable<string> x, IEnumerable<string> y, HashSet<string> offered) =>
            x.Where(offered.Contains).Order().SequenceEqual(y.Where(offered.Contains).Order());
        return rows.All(m => m.GetPost(a) == m.GetPost(b))
            && (a.LevelSplit, a.LevelEveryBefore, a.LevelEveryAfter, a.FirstBossKillOnly, a.RareBoeOnly)
                == (b.LevelSplit, b.LevelEveryBefore, b.LevelEveryAfter, b.FirstBossKillOnly, b.RareBoeOnly)
            && shots.All(k => a.Shoots(k) == b.Shoots(k) && a.PostsShot(k) == b.PostsShot(k))
            && SameKinds(a.AnnounceKinds, b.AnnounceKinds, announce)
            && SameKinds(a.AnnouncePartyKinds ?? a.AnnounceKinds, b.AnnounceKinds, announce)
            && SameKinds(a.AskKinds ?? [], b.AskKinds ?? [], ask);
    }
}
