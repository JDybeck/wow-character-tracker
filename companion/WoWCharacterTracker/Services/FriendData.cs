using System.Globalization;
using System.Text.RegularExpressions;
using MoonSharp.Interpreter;

namespace WoWCharacterTracker.Services;

// What Battle.net friends shared (WoWCharacterTrackerDB.friends) and the sharing settings
// (WoWCharacterTrackerDB.share). Friends' data comes from someone else's PC, so it's checked again
// with the addon's rules (FriendData.lua): known fields only, strings cut to length, finite numbers.
static partial class FriendData
{
    const int MaxCharacters = 50;

    // Longest length per text field (the addon's FIELDS).
    static readonly Dictionary<string, int> Max = new()
    {
        ["char"] = 24, ["surname"] = 24, ["realm"] = 40, ["ruleset"] = 24, ["class"] = 24, ["classFile"] = 16, ["race"] = 24, ["raceFile"] = 16, ["sex"] = 6,
        ["faction"] = 10, ["spec"] = 32, ["talents"] = 1024, ["talentCalc"] = 256, ["gear"] = 512, ["enchants"] = 2048, ["zone"] = 64, ["professions"] = 256,
        ["highlights"] = 1024, ["moreHighlights"] = 2048, ["levels"] = 1600, ["recipes"] = 3000, ["days"] = 900, ["reputations"] = 1200,
    };
    // The category of each field that has one (the addon's FIELDS); the rest always go.
    static readonly Dictionary<string, string> FieldCategory = new()
    {
        ["talents"] = "talents", ["talentCalc"] = "talents", ["gear"] = "gear", ["enchants"] = "gear", ["zone"] = "location",
        ["professions"] = "professions", ["recipes"] = "professions", ["reputations"] = "reputations", ["money"] = "gold", ["highlights"] = "highlights", ["moreHighlights"] = "highlights",
        ["levels"] = "leveling", ["played"] = "leveling", ["levelTime"] = "leveling", ["xp"] = "leveling", ["xpMax"] = "leveling",
        ["maxLevel"] = "leveling", ["days"] = "leveling",
    };
    const int MaxDays = 7; // the addon's ns.SHARED_DAYS
    const int MaxLevels = 80;

    // A highlight line is "kind~at~level" and then these, in the addon's order (FriendData.lua HIGHLIGHT_FIELDS).
    // The newest 10 come in "highlights", the next ones (newer addons) in "moreHighlights".
    const int MaxHighlights = 30;
    internal static readonly Dictionary<string, string[]> HighlightFields = new()
    {
        ["boss"] = ["boss", "instance", "groupSize"],
        ["keyrun"] = ["instance", "keyLevel", "upgrades"],
        ["loot"] = ["item", "itemId", "quality"],
        ["mount"] = ["mount", "itemId", "bought"],
        ["duel"] = ["opponent", "lost", "fled"],
        ["makgora"] = ["opponent", "lost"],
        ["bg"] = ["instance", "lost"],
        ["profession"] = ["profession", "step"],
        ["mplus"] = ["step", "rating"],
        ["pvp"] = ["step", "bracket", "rating"],
        ["death"] = ["killer", "played", "gold", "zone"],
        ["achievement"] = ["achievement", "achievementId"],
        ["reputation"] = ["reputation", "factionId", "step", "renown"],
        ["weekly"] = ["item", "itemId", "quality", "sell", "quest", "bag"],
    };

    public static List<FriendContact> ReadFriends(DynValue friends)
    {
        var list = new List<FriendContact>();
        if (friends.Type != DataType.Table) return list;
        foreach (var p in friends.Table.Pairs)
        {
            if (p.Key.Type != DataType.String || p.Value.Type != DataType.Table) continue;
            var t = p.Value.Table;
            var version = t.Get("version").Type == DataType.String && VersionText().IsMatch(t.Get("version").String) ? t.Get("version").String : "";
            var chars = ReadCharacters(t.Get("chars"));
            list.Add(new FriendContact(p.Key.String, (long)Number(t.Get("seen")), version, (int)Number(t.Get("protocol")),
                Number(t.Get("refused")) > 0, [.. chars.Select(c => c.Snapshot)], [.. chars.Select(c => c.Inventory).OfType<Inventory>()],
                [.. chars.SelectMany(c => c.Highlights)]) { Days = [.. chars.SelectMany(c => c.Days)], Shares = Shares(chars), Main = MainOf(t.Get("chars"), chars.Select(c => c.Snapshot)) });
        }
        return list;
    }

    // What a friend shares with you, from the fields their newest character came with (the addon's
    // ns.friendSharedCategories): nothing on the wire says it. Only the characters ReadCharacters keeps
    // count, with each field as it reads it, so a broken or dropped entry can't add a category. Empty
    // fields don't travel, so a shared category can be missing (no professions yet), and map positions
    // never show here.
    public static List<string> SharedCategories(DynValue chars) => Shares(ReadCharacters(chars));

    static List<string> Shares(List<(Snapshot Snapshot, Inventory? Inventory, List<Entry> Highlights, List<DayTotals> Days, HashSet<string> Categories)> chars)
    {
        if (chars.Count == 0) return [];
        var newest = chars.Max(c => c.Snapshot.LastSeen);
        var found = chars.Where(c => c.Snapshot.LastSeen == newest).SelectMany(c => c.Categories).ToHashSet();
        return [.. ShareCategories.Order.Where(found.Contains)];
    }

    // The categories a character's fields came with: a text that's still there once cleaned, or a finite number.
    static HashSet<string> CategoriesOf(Table t) =>
        [.. FieldCategory.Where(f => Max.TryGetValue(f.Key, out var max)
            ? Text(t.Get(f.Key), max, lines: true).Length > 0
            : t.Get(f.Key).Type == DataType.Number && double.IsFinite(t.Get(f.Key).Number)).Select(f => f.Value)];

    // The friend's own main (a GUID, "" for none): every character they share carries it (the addon's
    // FriendData.lua `main`), and the newest one they sent says what it is now, so an older pick
    // can't stick. Only from characters ReadCharacters kept.
    static string MainOf(DynValue chars, IEnumerable<Snapshot> kept)
    {
        if (chars.Type != DataType.Table) return "";
        var newest = kept.MaxBy(c => c.LastSeen);
        if (newest is null) return "";
        foreach (var p in chars.Table.Pairs)
        {
            if (p.Value.Type != DataType.Table || p.Value.Table.Get("guid") is not { Type: DataType.String } guid || guid.String != newest.Guid) continue;
            var main = p.Value.Table.Get("main");
            return main.Type == DataType.String && PlayerGuid().IsMatch(main.String) ? main.String : "";
        }
        return "";
    }

    // Several WoW accounts on one PC, each with its own saved friends: per friend, the newest news wins.
    public static List<FriendContact> Merge(IEnumerable<List<FriendContact>> perAccount) =>
        [.. perAccount.SelectMany(f => f).GroupBy(f => f.Tag).Select(g => g.MaxBy(f => f.Seen)!)];

    static List<(Snapshot Snapshot, Inventory? Inventory, List<Entry> Highlights, List<DayTotals> Days, HashSet<string> Categories)> ReadCharacters(DynValue chars)
    {
        var list = new List<(Snapshot, Inventory?, List<Entry>, List<DayTotals>, HashSet<string>)>();
        if (chars.Type != DataType.Table) return list;
        foreach (var p in chars.Table.Pairs)
        {
            if (p.Value.Type != DataType.Table) continue;
            var t = p.Value.Table;
            string S(string key) => Text(t.Get(key), Max[key], lines: key is "enchants" or "highlights" or "moreHighlights" or "levels" or "recipes" or "days" or "reputations");
            double N(string key) => Number(t.Get(key));
            var guid = Lua.Str(t, "guid") ?? "";
            var name = S("char");
            if (!PlayerGuid().IsMatch(guid) || name.Length == 0) continue;
            var snapshot = new Snapshot(guid, name, Realms.Of(guid, S("realm"), fromFriend: true), (int)N("level"), S("class"), S("classFile"), S("race"), S("raceFile"),
                Sex: S("sex") == "female" ? "female" : "male", Spec: S("spec"), Role: "", ItemLevel: N("ilvl"), Played: Whole(N("played")), Zone: S("zone"), Professions: S("professions"), Talents: S("talents"),
                LastSeen: N("at") is var at && at <= LatestTime() ? (long)at : 0, Hardcore: false, Ruleset: S("ruleset"), Money: (long)N("money"), TalentCalc: S("talentCalc"), Faction: S("faction"),
                Xp: Whole(N("xp")), XpMax: Whole(N("xpMax")), MaxLevel: (int)Math.Min(Whole(N("maxLevel")), 200), LevelTime: Whole(N("levelTime")), Recipes: S("recipes"), Reputations: S("reputations")) { Surname = S("surname") };
            // No gear shared: no inventory, so the gear tab says it isn't shared.
            var inventory = S("gear").Length > 0 ? Inventory.Parse(guid, k => k is "gear" or "enchants" ? S(k) : "", _ => 0) : null;
            list.Add((snapshot, inventory, [.. ReadHighlights(snapshot, S("highlights") + "\n" + S("moreHighlights")), .. ReadLevels(snapshot, S("levels"))], [.. ReadDays(guid, S("days"))], CategoriesOf(t)));
        }
        // At most MaxCharacters: the ones seen longest ago go.
        return [.. list.OrderByDescending(c => c.Item1.LastSeen).Take(MaxCharacters)];
    }

    // The latest time a line can have: now and a day, for a PC whose clock is off. Anything later is
    // dropped: a far future one isn't a date (DateTimeOffset throws) and would stop the page's refresh.
    static long LatestTime() => DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 86_400;

    // The character's highlights, one per line, as events of that character. Unknown kinds and
    // lines without a time are dropped, numbers must be whole and not negative.
    static IEnumerable<Entry> ReadHighlights(Snapshot c, string text)
    {
        foreach (var line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Take(MaxHighlights))
        {
            var p = line.Split('~');
            if (p.Length < 3 || !HighlightFields.TryGetValue(p[0], out var keys)
                || !long.TryParse(p[1], NumberStyles.None, CultureInfo.InvariantCulture, out var at) || at <= 0 || at > LatestTime()) continue;
            var values = new Dictionary<string, string>
            {
                ["id"] = $"{c.Guid}:{p[0]}:{at}", ["kind"] = p[0], ["at"] = p[1], ["level"] = p[2], ["guid"] = c.Guid, ["char"] = c.Char, ["realm"] = c.Realm,
            };
            for (var i = 0; i < keys.Length && i + 3 < p.Length; i++) values[keys[i]] = p[i + 3];
            yield return Entry.From(k => values.GetValueOrDefault(k, ""),
                k => long.TryParse(values.GetValueOrDefault(k), NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n < 1_000_000_000_000 ? n : 0);
        }
    }

    // The character's level times, "level~seconds~at" per line (FriendData.lua), as level events, so
    // the Leveling tab works as for your own. Bad lines are dropped, one per level.
    static IEnumerable<Entry> ReadLevels(Snapshot c, string text)
    {
        var seen = new HashSet<int>();
        foreach (var line in text.Split('\n').Take(MaxLevels))
        {
            var p = line.Split('~');
            if (p.Length != 3 || !int.TryParse(p[0], NumberStyles.None, CultureInfo.InvariantCulture, out var level) || level is < 2 or > 200
                || !long.TryParse(p[1], NumberStyles.None, CultureInfo.InvariantCulture, out var seconds) || seconds <= 0 || seconds > 100_000_000
                || !long.TryParse(p[2], NumberStyles.None, CultureInfo.InvariantCulture, out var at) || at > LatestTime() || !seen.Add(level)) continue;
            var values = new Dictionary<string, string>
            {
                ["id"] = $"{c.Guid}:{level}", ["kind"] = "level", ["guid"] = c.Guid, ["char"] = c.Char, ["realm"] = c.Realm,
            };
            var numbers = new Dictionary<string, long> { ["level"] = level, ["seconds"] = seconds, ["at"] = at };
            yield return Entry.From(k => values.GetValueOrDefault(k, ""), k => numbers.GetValueOrDefault(k));
        }
    }

    // The character's last days, "day~quests~herbs~ore~skins~fish~ilvlStart~ilvl~moneyStart~money~bosses~epics~mounts~duels~bgs~deaths"
    // per line (FriendData.lua encodeDays). Bad lines and days twice are dropped; empty parts read as 0,
    // empty moment counts (highlights not shared) as not sent.
    static IEnumerable<DayTotals> ReadDays(string guid, string text)
    {
        var seen = new HashSet<string>();
        foreach (var line in text.Split('\n').Take(MaxDays))
        {
            var p = line.Split('~');
            if (p.Length != 16 || !DayText().IsMatch(p[0]) || !seen.Add(p[0])) continue;
            long W(int i) => long.TryParse(p[i], NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n < 1_000_000_000_000 ? n : 0;
            double L(int i) => double.TryParse(p[i], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var n) && n is >= 0 and < 2000 ? n : 0;
            int C(int i) => (int)Math.Min(W(i), 100_000);
            yield return new DayTotals(guid, p[0], L(6), L(7), W(8), W(9), C(1), C(2), C(3), C(4), C(5))
            {
                HasMoments = p[10].Length > 0,
                Bosses = C(10), Epics = C(11), Mounts = C(12), Duels = C(13), Battlegrounds = C(14), Deaths = C(15),
            };
        }
    }

    [GeneratedRegex(@"^\d{4}-\d{2}-\d{2}$")]
    private static partial Regex DayText();

    // A count from a friend: whole, not negative, and not absurdly large.
    static long Whole(double n) => n is >= 0 and < 1_000_000_000_000 ? (long)n : 0;

    public static ShareSettings? ReadShare(DynValue share)
    {
        if (share.Type != DataType.Table) return null;
        var t = share.Table;
        var d = t.Get("defaults").Type == DataType.Table ? t.Get("defaults").Table : null;
        var general = new GeneralCategories();
        if (d is not null)
            general = new(Lua.Flag(d, "gear") ?? general.Gear, Lua.Flag(d, "talents") ?? general.Talents,
                Lua.Flag(d, "location") ?? general.Location, Lua.Flag(d, "gold") ?? general.Gold, Lua.Flag(d, "professions") ?? general.Professions,
                Lua.Flag(d, "map") ?? general.Map, Lua.Flag(d, "otherFaction") ?? general.OtherFaction, Lua.Flag(d, "highlights") ?? general.Highlights, Lua.Flag(d, "leveling") ?? general.Leveling,
                Lua.Flag(d, "reputations") ?? general.Reputations);
        var chars = new Dictionary<string, bool>();
        foreach (var p in Lua.StringPairs(t.Get("chars")))
            if (p.Value.Type == DataType.Boolean) chars[p.Key.String] = p.Value.Boolean;
        var contacts = new Dictionary<string, ShareContact>();
        foreach (var p in Lua.StringPairs(t.Get("contacts")))
            if (p.Value.Type == DataType.Table)
            {
                var c = p.Value.Table;
                contacts[p.Key.String] = new(Lua.Flag(c, "share") == true, Lua.Flag(c, "receive") == true,
                    Lua.Flag(c, "gear"), Lua.Flag(c, "talents"), Lua.Flag(c, "location"), Lua.Flag(c, "gold"), Lua.Flag(c, "professions"),
                    Lua.Flag(c, "map"), Lua.Flag(c, "otherFaction"), Lua.Flag(c, "highlights"), Lua.Flag(c, "leveling"), Lua.Flag(c, "reputations"));
            }
        var blocked = Lua.StringPairs(t.Get("blocked")).Where(p => p.Value.CastToBool()).Select(p => p.Key.String).ToHashSet();
        var rate = (int)Number(t.Get("mapRate"));
        return new(Lua.Flag(t, "enabled") ?? true, Lua.Flag(t, "newChars") ?? true, general, chars, contacts, blocked, (long)Number(t.Get("at")),
            ShareSettings.MapRates.Contains(rate) ? rate : 5);
    }


    // No | (WoW's escape character) and no control characters (line breaks only where allowed), cut to max.
    static string Text(DynValue v, int max, bool lines = false)
    {
        if (v.Type != DataType.String) return "";
        var s = new string([.. v.String.Where(c => c != '|' && (!char.IsControl(c) || (lines && c == '\n')))]);
        return s.Length > max ? s[..max] : s;
    }

    static double Number(DynValue v) => v.CastToNumber() is double n && double.IsFinite(n) ? n : 0;

    [GeneratedRegex(@"^Player-\d+-[0-9A-Fa-f]+$")]
    private static partial Regex PlayerGuid();

    [GeneratedRegex(@"^[\w.\-]{1,16}$")]
    private static partial Regex VersionText();
}
