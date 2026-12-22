using MoonSharp.Interpreter;

namespace WoWCharacterTracker.Services;

static class SavedVariables
{
    public static TrackerData Read(string path)
    {
        string text;
        // The game may still have the file open, so share it.
        using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        using (var sr = new StreamReader(fs))
        {
            text = sr.ReadToEnd();
        }

        var db = (SavedLua.TryRead(text) ?? Run(text)).Get("WoWCharacterTrackerDB");
        if (db.Type != DataType.Table) return TrackerData.Empty;

        return new TrackerData(ReadEvents(db.Table.Get("events"), db.Table.Get("eventSets")), ReadCharacters(db.Table.Get("chars")))
        {
            Inventories = ReadInventories(db.Table.Get("items")),
            XpTable = ReadXpTable(db.Table.Get("xpTable")),
            ItemClasses = ReadItemClasses(db.Table.Get("itemClasses")),
            Notes = ReadNotes(db.Table.Get("notes")),
            Nicknames = ReadNicknames(db.Table.Get("friendNames")),
            FriendOrder = ReadFriendOrder(db.Table.Get("friendOrder")),
            OwnPicks = ReadOwnPicks(db.Table.Get("ownPicks")),
            GroupCode = ReadGroupCode(db.Table.Get("groupCode")),
            GuildPosts = [.. ReadEvents(db.Table.Get("guildPosts"), DynValue.Nil, own: false).Select(GuildPosts.Clean)],
            InGame = ReadInGame(db.Table.Get("gameSettings")),
            Friends = FriendData.ReadFriends(db.Table.Get("friends")),
            Share = FriendData.ReadShare(db.Table.Get("share")),
            Incognito = IncognitoWindow.Read(db.Table.Get("incognito")),
            Today = ReadToday(db.Table.Get("today")),
            Days = ReadDays(db.Table.Get("days")),
            Calendar = ReadCalendar(db.Table.Get("calendar")),
            CleanedAt = db.Table.Get("cleanedAt") is { Type: DataType.Number } cleaned ? (long)cleaned.Number : 0,
        };
    }

    // The file run as Lua, for one that isn't only plain data (SavedLua). Throws when it isn't Lua either
    // (the game was still writing it): the tracker tries again on the next change.
    internal static Table Run(string text)
    {
        var script = new Script(CoreModules.Preset_SoftSandbox);
        script.DoString(text);
        return script.Globals;
    }

    // today[guid] = { day, ilvlStart, ilvl, moneyStart, money, quests, herbs, ore, skins, fish } (Today.lua).
    internal static List<DayTotals> ReadToday(DynValue table)
    {
        if (table.Type != DataType.Table) return [];
        return [.. Lua.Tables(table).Select(p => Day(p.Key, p.Value))];
    }

    // days[guid][day] = a finished day, the same fields as today's (Today.lua archive).
    internal static List<DayTotals> ReadDays(DynValue table)
    {
        if (table.Type != DataType.Table) return [];
        return [.. Lua.Tables(table).SelectMany(p => Lua.Tables(p.Value)
            .Select(d => Day(p.Key, d.Value) with { Day = d.Key }))];
    }

    // calendar[guid] = { at, events = { { title, kind, starts, ends, type, status }, ... } } (Calendar.lua).
    internal static List<CalendarEvent> ReadCalendar(DynValue table)
    {
        if (table.Type != DataType.Table) return [];
        static IEnumerable<Table> List(DynValue v) => v.Type == DataType.Table ? v.Table.Values.Where(e => e.Type == DataType.Table).Select(e => e.Table) : [];
        return [.. Lua.Tables(table).SelectMany(p => List(p.Value.Get("events"))
            .Select(e => new CalendarEvent(p.Key, S(e, "title").Replace("||", "|"), S(e, "kind"), (long)N(e, "starts"), (long)N(e, "ends"),
                S(e, "type"), S(e, "status")))
            .Where(e => e.Title.Length > 0 && e.Kind.Length > 0 && e.Starts > 0))];
    }

    static DayTotals Day(string guid, Table t) =>
        new(guid, S(t, "day"), N(t, "ilvlStart"), N(t, "ilvl"), (long)N(t, "moneyStart"), (long)N(t, "money"),
            (int)N(t, "quests"), (int)N(t, "herbs"), (int)N(t, "ore"), (int)N(t, "skins"), (int)N(t, "fish"))
        { Spent = (long)N(t, "spent"), Earned = (long)N(t, "earned"), ToAlts = (long)N(t, "toAlts"), FromAlts = (long)N(t, "fromAlts") };

    // gameSettings: the In game settings as changed in the addon's options page (Shared.lua editSettings).
    internal static InGameSettings? ReadInGame(DynValue value)
    {
        if (value.Type != DataType.Table) return null;
        var t = value.Table;
        var at = (long)N(t, "at");
        if (at <= 0) return null;
        static List<string> On(DynValue kinds) => kinds.Type != DataType.Table ? [] :
            [.. kinds.Table.Pairs.Where(p => p.Key.Type == DataType.String && p.Value.CastToBool()).Select(p => p.Key.String)];
        // A setting the change doesn't have is null: the addon then reads the app's value (Shared.lua ns.setting).
        var announce = t.Get("announce");
        var a = announce.Type == DataType.Table ? announce.Table : null; // the addon takes this table whole
        var ask = t.Get("ask");
        return new InGameSettings(at,
            a?.Get("guild").CastToBool(), a?.Get("party").CastToBool(),
            a is null ? null : On(a.Get("kinds")),
            a?.Get("partyKinds").Type == DataType.Table ? On(a.Get("partyKinds")) : null, // an older addon had one list for both
            ask.Type == DataType.Table ? On(ask) : null,
            Lua.Str(t, "gridCorner"),
            Lua.Flag(t, "gridLabel"), Lua.Flag(t, "keepAllHistory"),
            t.Get("askSeconds").CastToNumber() is double seconds ? (int)seconds : null,
            t.Get("ignored").Type == DataType.Table ? On(t.Get("ignored")) : null,
            Lua.Str(t, "preset"),
            ReadFilters(t.Get("filters")),
            Switches(t.Get("posts")), Switches(t.Get("screenshot")),
            Lua.Str(t, "distanceUnit"), Lua.Str(t, "portraitStyle"),
            Lua.Flag(t, "hideChat"), Lua.Flag(t, "hideUI"), Lua.Flag(t, "pictureHideUI"));
    }

    // { key = true/false }: the Sharing table's Discord and screenshot boxes, off ones included.
    static Dictionary<string, bool>? Switches(DynValue value)
    {
        if (value.Type != DataType.Table) return null;
        return Lua.StringPairs(value).Where(p => p.Value.Type == DataType.Boolean)
            .ToDictionary(p => p.Key.String, p => p.Value.Boolean);
    }

    static GameFilters? ReadFilters(DynValue value)
    {
        if (value.Type != DataType.Table) return null;
        var f = value.Table;
        int? Number(string key) => f.Get(key).CastToNumber() is double n ? (int)n : null;
        return new GameFilters(Number("split"), Number("before"), Number("after"), Lua.Flag(f, "rareBoe"), Lua.Flag(f, "firstKill"), Lua.Flag(f, "endBossInRun"));
    }

    // notes[guid] = { text, at }: notes edited in game. The game keeps "|" as "||".
    static List<GameNote> ReadNotes(DynValue table)
    {
        var notes = new List<GameNote>();
        if (table.Type != DataType.Table) return notes;
        foreach (var (guid, t) in Lua.Tables(table))
            notes.Add(new GameNote(guid, S(t, "text").Replace("||", "|"), (long)N(t, "at")));
        return notes;
    }

    // friendNames[battleTag] = { name, at }: friends' nicknames set in game ("" = cleared).
    internal static List<GameNickname> ReadNicknames(DynValue table)
    {
        if (table.Type != DataType.Table) return [];
        return [.. Lua.Tables(table).Where(p => N(p.Value, "at") > 0)
            .Select(p => new GameNickname(p.Key, S(p.Value, "name").Replace("||", "|"), (long)N(p.Value, "at")))];
    }

    // friendOrder = { tags = { battleTag, ... }, at }: the Friends tab's order, dragged in game.
    internal static GameFriendOrder? ReadFriendOrder(DynValue value)
    {
        if (value.Type != DataType.Table) return null;
        var at = (long)N(value.Table, "at");
        var tags = value.Table.Get("tags");
        if (at <= 0 || tags.Type != DataType.Table) return null;
        return new GameFriendOrder(Lua.StringList(tags), at);
    }

    // ownPicks = { main = guid, pinned = { guid, ... }, at }: your main and pinned characters, picked in game.
    internal static GameOwnPicks? ReadOwnPicks(DynValue value)
    {
        if (value.Type != DataType.Table) return null;
        var at = (long)N(value.Table, "at");
        if (at <= 0) return null;
        return new GameOwnPicks(Lua.Str(value.Table, "main") ?? "", Lua.StringList(value.Table.Get("pinned")), at);
    }

    // groupCode = { code, name, from, guild, at }: a group's code asked for in game.
    internal static GameGroupCode? ReadGroupCode(DynValue value)
    {
        if (value.Type != DataType.Table) return null;
        var at = (long)N(value.Table, "at");
        if (at <= 0 || Lua.Str(value.Table, "code") is not { Length: > 0 } code) return null;
        return new GameGroupCode(code, Lua.Str(value.Table, "name") ?? "", Lua.Str(value.Table, "from") ?? "", Lua.Str(value.Table, "guild") ?? "", at);
    }

    // itemClasses[itemId] = the item's class (consumable, weapon, armor, trade goods...).
    static Dictionary<int, int> ReadItemClasses(DynValue table)
    {
        var classes = new Dictionary<int, int>();
        if (table.Type != DataType.Table) return classes;
        foreach (var p in table.Table.Pairs)
            if (p.Key.CastToNumber() is double id && p.Value.CastToNumber() is double c) classes[(int)id] = (int)c;
        return classes;
    }

    // What many events share is saved once, and an event says which it goes by (EventSets.lua):
    // eventSets = { whoSet = { { guid, char, realm... }, ... }, buildSet = { { talents, professions... }, ... } }.
    // An event's own field wins. Events from before, or saved whole, have all their own.
    internal static List<Entry> ReadEvents(DynValue events, DynValue sets, bool own = true)
    {
        Table? Set(Table e, string name) => sets.Type == DataType.Table && sets.Table.Get(name) is { Type: DataType.Table } all
            && e.Get(name) is { Type: DataType.Number } n && all.Table.Get(n) is { Type: DataType.Table } set ? set.Table : null;

        var list = new List<Entry>();
        if (events.Type != DataType.Table) return list;

        foreach (var v in events.Table.Values)
        {
            if (v.Type != DataType.Table) continue;
            var t = v.Table;
            Table? who = Set(t, "whoSet"), build = Set(t, "buildSet");
            Table Has(string k) => !t.Get(k).IsNil() ? t : who is not null && !who.Get(k).IsNil() ? who : build ?? t;
            list.Add(Entry.From(k => S(Has(k), k), k => N(Has(k), k), own));
        }

        return list.Where(x => x.Id.Length > 0).ToList();
    }

    static List<Snapshot> ReadCharacters(DynValue chars)
    {
        var list = new List<Snapshot>();
        if (chars.Type != DataType.Table) return list;

        foreach (var pair in chars.Table.Pairs)
        {
            if (pair.Value.Type != DataType.Table || pair.Key.Type != DataType.String) continue;
            var t = pair.Value.Table;
            var e = Entry.From(k => S(t, k), k => N(t, k));
            list.Add(Snapshot.Of(e) with
            {
                Guid = pair.Key.String,
                Char = S(t, "char"),
                Professions = S(t, "professions"),
                LastSeen = (long)N(t, "lastSeen"),
                Guild = t.Get("guild").IsNil() ? null : S(t, "guild"), // "" = no guild, nil = not known yet
                TalentPicks = S(t, "talentPicks"),
                Stats = S(t, "stats"),
                Xp = (long)N(t, "xp"),
                XpMax = (long)N(t, "xpMax"),
                MaxLevel = (int)N(t, "maxLevel"),
                LevelTime = (long)N(t, "levelTime"),
                Recipes = S(t, "recipes"),
                Reputations = S(t, "reputations"),
                OtherSpec = ReadSpecBuild(t.Get("otherSpec")),
            });
        }

        return list;
    }

    // chars[guid].otherSpec: the inactive dual spec build (Character.lua ns.dualSpec).
    static SpecBuild? ReadSpecBuild(DynValue v)
    {
        if (v.Type != DataType.Table) return null;
        var t = v.Table;
        var group = (int)N(t, "group");
        if (group is not (1 or 2) || S(t, "talents").Length == 0) return null;
        return new SpecBuild(group, S(t, "talents"), S(t, "spec"), S(t, "talentPicks"), S(t, "talentCalc"));
    }

    // items[guid]: gear, bags and bank (the addon's Inventory.lua).
    static List<Inventory> ReadInventories(DynValue items)
    {
        if (items.Type != DataType.Table) return [];
        return [.. Lua.Tables(items).Select(p => Inventory.Parse(p.Key, k => S(p.Value, k), k => N(p.Value, k)))];
    }

    // xpTable[level] = XP that level needs on this client.
    static Dictionary<int, long> ReadXpTable(DynValue table)
    {
        var xp = new Dictionary<int, long>();
        if (table.Type != DataType.Table) return xp;
        foreach (var p in table.Table.Pairs)
            if (p.Key.CastToNumber() is double level && p.Value.CastToNumber() is double need && need > 0) xp[(int)level] = (long)need;
        return xp;
    }

    // CastToString skips booleans, so those become "true"/"false" here (the same as the live channel sends).
    static string S(Table t, string key)
    {
        var v = t.Get(key);
        return v.Type == DataType.Boolean ? (v.Boolean ? "true" : "false") : v.CastToString() ?? "";
    }
    static double N(Table t, string key) => t.Get(key).CastToNumber() ?? 0;
}
