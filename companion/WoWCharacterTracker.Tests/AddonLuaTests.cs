using System.Globalization;
using MoonSharp.Interpreter;

namespace WoWCharacterTracker.Tests;

// The addon's Lua, checked with MoonSharp (the same interpreter the app reads saved files with).
public class AddonLuaTests
{
    internal static string AddonDir
    {
        get
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "addon", "WoWCharacterTracker"))) dir = dir.Parent;
            return Path.Combine(dir!.FullName, "addon", "WoWCharacterTracker");
        }
    }

    // Every Lua file of the addon, in any of its folders, by file name (names are unique across folders).
    internal static IEnumerable<string> AllLuaFiles() => Directory.GetFiles(AddonDir, "*.lua", SearchOption.AllDirectories);

    // An addon file by its name alone, wherever it sits (Core\Shared.lua is "Shared.lua"), so tests
    // don't change when a file moves to another folder.
    internal static string AddonFile(string name) =>
        Directory.GetFiles(AddonDir, name, SearchOption.AllDirectories).Single();

    // The files the .toc loads, in order, as written there (Core\Shared.lua: folders with a backslash).
    internal static List<string> TocEntries() =>
        [.. File.ReadAllLines(AddonFile("WoWCharacterTracker.toc")).Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith('#'))];

    // The same, by file name alone (Shared.lua), for checks on the load order.
    internal static List<string> TocFileNames() => [.. TocEntries().Select(e => e[(e.LastIndexOf('\\') + 1)..])];

    public static TheoryData<string> LuaFiles() => [.. AllLuaFiles().Select(f => Path.GetFileName(f)!)];

    [Theory]
    [MemberData(nameof(LuaFiles))]
    public void Addon_file_compiles(string file) =>
        new Script().LoadString(File.ReadAllText(AddonFile(file)), codeFriendlyName: file);

    // A clock and C_Timer for Announce.lua: runTimers() runs what's due, moving the clock as it goes.
    internal const string FakeTimers = """
        clock = 1000
        function GetTime() return clock end
        timers = {}
        C_Timer = { After = function(delay, fn) table.insert(timers, { at = clock + delay, fn = fn }) end }
        function runTimers(untilClock)
          while true do
            table.sort(timers, function(a, b) return a.at < b.at end)
            local t = timers[1]
            if not t or t.at > untilClock then break end
            table.remove(timers, 1)
            clock = math.max(clock, t.at)
            t.fn()
          end
          clock = untilClock
        end
        """;

    // Lines go out at most every 2 seconds and 8 a minute; the rest wait, none are lost.
    [Fact]
    public void A_burst_of_lines_is_spaced_out_and_none_are_lost()
    {
        var sent = new List<double>();
        var script = new Script();
        script.DoString(FakeTimers);
        StubChat(script, (_, _) => sent.Add(script.Globals.Get("clock").Number));
        script.Globals["IsInGuild"] = (Func<bool>)(() => true);
        script.DoString("WoWCharacterTrackerSettings = { announce = { guild = true, kinds = { level = true } } }");
        var ns = new Table(script);
        foreach (var file in new[] { "Shared.lua", "Announce.lua" })
            script.Call(script.LoadString(File.ReadAllText(AddonFile(file))), "WoWCharacterTracker", ns);
        ns["GUILD_CHAT_ON"] = true; // guild lines are off in the addon, their code is still tested

        for (var i = 1; i <= 10; i++) script.Call(ns.Get("announce"), script.DoString($"return {{ kind = 'level', level = {i} }}"));
        script.DoString("runTimers(1200)");

        Assert.Equal(10, sent.Count);
        Assert.All(sent.Zip(sent.Skip(1)), p => Assert.True(p.Second - p.First >= 2));
        Assert.True(sent[8] - sent[0] >= 60); // the 9th waits until the first is a minute old
    }

    // The chat function as the game has it now: C_ChatInfo's, without the old global (only there
    // with the loadDeprecationFallbacks CVar, off by default).
    static void StubChat(Script script, Action<string, string> send)
    {
        script.Globals["chatSent"] = send;
        script.DoString("C_ChatInfo = { SendChatMessage = function(msg, channel) chatSent(msg, channel) end }");
    }

    // Older clients only have the global: lines still go out.
    [Fact]
    public void Lines_use_the_old_global_when_c_chat_info_has_none()
    {
        var sent = new List<string>();
        var script = new Script();
        script.DoString(FakeTimers);
        script.Globals["SendChatMessage"] = (Action<string, string>)((msg, channel) => sent.Add($"{channel}: {msg}"));
        script.Globals["IsInGuild"] = (Func<bool>)(() => true);
        script.DoString("WoWCharacterTrackerSettings = { announce = { guild = true, kinds = { level = true } } }");
        var ns = new Table(script);
        foreach (var file in new[] { "Shared.lua", "Announce.lua" })
            script.Call(script.LoadString(File.ReadAllText(AddonFile(file))), "WoWCharacterTracker", ns);
        ns["GUILD_CHAT_ON"] = true; // guild lines are off in the addon, their code is still tested
        script.Call(ns.Get("announce"), script.DoString("return { kind = 'level', level = 5 }"));
        script.DoString("runTimers(1100)");
        Assert.Equal(["GUILD: Ding! Level 5."], sent);
    }

    // During the game's chat lockdown (a boss fight) the line waits and goes out after it.
    [Fact]
    public void Lines_wait_out_the_chat_lockdown()
    {
        var sent = new List<string>();
        var script = new Script();
        script.DoString(FakeTimers);
        StubChat(script, (msg, _) => sent.Add(msg));
        script.DoString("locked = true; C_ChatInfo.InChatMessagingLockdown = function() return locked end");
        script.Globals["IsInGuild"] = (Func<bool>)(() => true);
        script.DoString("WoWCharacterTrackerSettings = { announce = { guild = true, kinds = { level = true } } }");
        var ns = new Table(script);
        foreach (var file in new[] { "Shared.lua", "Announce.lua" })
            script.Call(script.LoadString(File.ReadAllText(AddonFile(file))), "WoWCharacterTracker", ns);
        ns["GUILD_CHAT_ON"] = true; // guild lines are off in the addon, their code is still tested
        script.Call(ns.Get("announce"), script.DoString("return { kind = 'level', level = 5 }"));
        script.DoString("runTimers(1100)");
        Assert.Empty(sent);
        script.DoString("locked = false; runTimers(1200)");
        Assert.Equal(["Ding! Level 5."], sent);
    }

    // Rare loot has its own chat switch: epic's doesn't cover it, and with Bind on Equip only on (the
    // same rule as its Discord posts) only a BoE rare gets a line.
    [Theory]
    [InlineData("{ loot = true }", false, false, false)]
    [InlineData("{ rare = true }", false, false, true)]
    [InlineData("{ rare = true }", true, false, false)]
    [InlineData("{ rare = true }", true, true, true)]
    public void Rare_loot_has_its_own_chat_switch(string kinds, bool rareBoe, bool boe, bool said)
    {
        var sent = Announce($"{{ post = {{ rareBoe = {(rareBoe ? "true" : "false")} }}, announce = {{ guild = true, kinds = {kinds} }} }}",
            $"{{ kind = 'loot', itemId = 9372, item = 'Cruel Barb', quality = 3, boe = {(boe ? "true" : "false")} }}");
        Assert.Equal(said, sent.Count == 1);
    }

    // Runs Announce.lua with WoW's chat functions stubbed; returns what it sent ("CHANNEL: text").
    static List<string> Announce(string settings, string eventLua, bool inGuild = true, bool inGroup = false, bool inRaid = false)
    {
        var sent = new List<string>();
        var script = new Script();
        script.DoString(FakeTimers);
        StubChat(script, (msg, channel) => sent.Add($"{channel}: {msg}"));
        script.Globals["IsInGuild"] = (Func<bool>)(() => inGuild);
        script.Globals["IsInGroup"] = (Func<bool>)(() => inGroup);
        script.Globals["IsInRaid"] = (Func<bool>)(() => inRaid);
        script.Globals["InCombatLockdown"] = (Func<bool>)(() => false);
        script.DoString("function GetItemInfo(id) return \"Sul'thraze\", '|cffa335ee|Hitem:'..id..\"|h[Sul'thraze the Lasher]|h|r\" end");
        script.DoString("WoWCharacterTrackerSettings = " + settings);
        var ns = new Table(script);
        foreach (var file in new[] { "Shared.lua", "Announce.lua" })
            script.Call(script.LoadString(File.ReadAllText(AddonFile(file))), "WoWCharacterTracker", ns);
        ns["GUILD_CHAT_ON"] = true; // guild lines are off in the addon, their code is still tested
        script.Call(ns.Get("announce"), script.DoString("return " + eventLua));
        script.DoString("runTimers(1100)");
        return sent;
    }

    // ns.record: what characterInfo knows plus the event's fields, and its id. characterInfo's
    // maxLevel (the level cap, for the snapshot) must not make every event a max level ding.
    [Fact]
    public void Recorded_events_are_not_max_level_unless_they_say_so()
    {
        var script = new Script();
        var ns = new Table(script);
        script.Call(script.LoadString(File.ReadAllText(AddonFile("Shared.lua"))), "WoWCharacterTracker", ns);
        script.DoString("function time() return 1000 end");
        var recorded = new List<Table>();
        ns["characterInfo"] = (Func<Table>)(() => script.DoString("return { guid = 'Player-1', level = 5, maxLevel = 60, talentExport = 'BYQA' }").Table);
        ns["addEvent"] = (Action<Table>)recorded.Add;

        script.Call(ns.Get("record"), "loot", script.DoString("return { item = 'X', at = 900 }"), "loot:1:900");
        script.Call(ns.Get("record"), "level", script.DoString("return { level = 60, maxLevel = true }"), "60");
        script.Call(ns.Get("record"), "death");

        Assert.True(recorded[0].Get("maxLevel").IsNil());
        Assert.True(recorded[0].Get("talentExport").IsNil()); // the check-in carries it, saved events don't
        Assert.Equal("Player-1:loot:1:900", recorded[0].Get("id").String);
        Assert.Equal(900, recorded[0].Get("at").Number);
        Assert.True(recorded[1].Get("maxLevel").Boolean);
        Assert.Equal("Player-1:death:1000", recorded[2].Get("id").String);
    }

    const string GuildOnly = "{ announce = { guild = true, party = false, kinds = { level = true, boss = true, loot = true, duel = true } } }";

    [Fact]
    public void A_level_up_goes_to_guild_chat_with_its_time() =>
        Assert.Equal(["GUILD: Ding! Level 23. 22 to 23 took 41m 12s."], Announce(GuildOnly, "{ kind = 'level', level = 23, seconds = 2472 }"));

    [Fact]
    public void Loot_is_an_item_link_and_only_epic_or_better() =>
        Assert.Equal(["GUILD: Looted |cffa335ee|Hitem:17069|h[Sul'thraze the Lasher]|h|r!"],
            [.. Announce(GuildOnly, "{ kind = 'loot', item = \"Sul'thraze the Lasher\", itemId = 17069, quality = 4 }"),
             .. Announce(GuildOnly, "{ kind = 'loot', item = 'Blue thing', itemId = 1, quality = 3 }")]);

    // The game refusing a line is caught, and kept for /wct debug instead of vanishing.
    [Fact]
    public void A_refused_chat_line_is_kept_for_debug()
    {
        var script = new Script();
        script.DoString(FakeTimers);
        script.DoString("""
            C_ChatInfo = { SendChatMessage = function() error('blocked') end }
            WoWCharacterTrackerSettings = { announce = { guild = true, kinds = { level = true } } }
            """);
        script.Globals["IsInGuild"] = (Func<bool>)(() => true);
        var ns = new Table(script);
        foreach (var file in new[] { "Shared.lua", "Announce.lua" })
            script.Call(script.LoadString(File.ReadAllText(AddonFile(file))), "WoWCharacterTracker", ns);
        ns["GUILD_CHAT_ON"] = true; // guild lines are off in the addon, their code is still tested
        script.Call(ns.Get("announce"), script.DoString("return { kind = 'level', level = 5 }"));
        script.DoString("runTimers(1100)");
        Assert.StartsWith("GUILD: ", ns.Get("lastChatSend").String);
        Assert.Contains("blocked", ns.Get("lastChatSend").String);
        Assert.Equal(0, script.Call(ns.Get("pendingAnnouncements")).Number);
    }

    // Newer clients only have C_Item.GetItemInfo: the line still carries the link.
    [Fact]
    public void Loot_links_come_from_c_item_when_the_global_is_gone()
    {
        var sent = new List<string>();
        var script = new Script();
        script.DoString(FakeTimers);
        StubChat(script, (msg, _) => sent.Add(msg));
        script.Globals["IsInGuild"] = (Func<bool>)(() => true);
        script.DoString("""
            C_Item = { GetItemInfo = function(id) return 'X', '|cnIQ4:|Hitem:'..id..'|h[X]|h|r' end }
            WoWCharacterTrackerSettings = { announce = { guild = true, kinds = { loot = true } } }
            """);
        var ns = new Table(script);
        foreach (var file in new[] { "Shared.lua", "Announce.lua" })
            script.Call(script.LoadString(File.ReadAllText(AddonFile(file))), "WoWCharacterTracker", ns);
        ns["GUILD_CHAT_ON"] = true; // guild lines are off in the addon, their code is still tested
        script.Call(ns.Get("announce"), script.DoString("return { kind = 'loot', item = 'X', itemId = 5, quality = 4 }"));
        script.DoString("runTimers(1100)");
        Assert.Equal(["Looted |cnIQ4:|Hitem:5|h[X]|h|r!"], sent);
    }

    [Fact]
    public void Boss_kills_leave_the_group_out_and_go_to_the_raid_in_a_raid() =>
        Assert.Equal(["RAID: Killed Edwin VanCleef in The Deadmines!"],
            Announce("{ announce = { party = true, kinds = { boss = true } } }",
                "{ kind = 'boss', boss = 'Edwin VanCleef', instance = 'The Deadmines', group = 'Zeb~40~WARRIOR~Warrior~Orc~' }", inGroup: true, inRaid: true));

    // Guild and group chat each get only their own kinds: a death for the guild, a boss for the group.
    [Fact]
    public void Guild_and_group_chat_each_get_their_own_kinds()
    {
        const string settings = "{ announce = { guild = true, party = true, kinds = { death = true, level = true }, partyKinds = { boss = true, level = true } } }";
        Assert.Equal(["GUILD: Fell at level 34 to Hogger. Rest in peace."],
            Announce(settings, "{ kind = 'death', level = 34, killer = 'Hogger' }", inGroup: true));
        Assert.Equal(["PARTY: Killed Edwin VanCleef in The Deadmines!"],
            Announce(settings, "{ kind = 'boss', boss = 'Edwin VanCleef', instance = 'The Deadmines' }", inGroup: true));
        Assert.Equal(["GUILD: Ding! Level 5.", "PARTY: Ding! Level 5."], Announce(settings, "{ kind = 'level', level = 5 }", inGroup: true));
    }

    // A Settings.lua from before the group had its own kinds: both chats use kinds.
    [Fact]
    public void Group_chat_uses_the_guild_kinds_without_its_own() =>
        Assert.Equal(["PARTY: Ding! Level 5."], Announce("{ announce = { party = true, kinds = { level = true } } }", "{ kind = 'level', level = 5 }", inGroup: true));

    // A followed item is its own line in a chat that has followed items on, the usual one in another.
    [Fact]
    public void A_followed_item_line_goes_only_where_followed_items_are_on()
    {
        const string settings = "{ followed = { [17069] = true }, announce = { guild = true, party = true, kinds = { loot = true }, partyKinds = { loot = true, followed = true } } }";
        Assert.Equal(["GUILD: Looted |cffa335ee|Hitem:17069|h[Sul'thraze the Lasher]|h|r!",
                      "PARTY: Got |cffa335ee|Hitem:17069|h[Sul'thraze the Lasher]|h|r from my followed items!"],
            Announce(settings, "{ kind = 'loot', item = \"Sul'thraze the Lasher\", itemId = 17069, quality = 4 }", inGroup: true));
    }

    [Fact]
    public void Key_runs_go_out_from_the_posts_key_level()
    {
        const string settings = "{ announce = { guild = true, kinds = { keyrun = true } }, post = { keyrun = { on = true, min = 10 } } }";
        Assert.Equal(["GUILD: Timed +12 Ara-Kara, City of Echoes (+2)!", "GUILD: Finished +11 The Rookery."],
            [.. Announce(settings, "{ kind = 'keyrun', instance = 'Ara-Kara, City of Echoes', keyLevel = 12, upgrades = 2 }"),
             .. Announce(settings, "{ kind = 'keyrun', instance = 'The Rookery', keyLevel = 11, upgrades = 0 }"),
             .. Announce(settings, "{ kind = 'keyrun', instance = 'The Rookery', keyLevel = 7, upgrades = 1 }")]);
    }

    // Events.lua on Retail: a finished key is recorded from the completion info (the table API, or
    // the older one with separate values), practice runs aren't, and end boss kills aren't either.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_finished_key_is_recorded_as_a_key_run(bool tableApi)
    {
        var script = new Script();
        script.DoString("""
            function time() return 5000 end
            -- One party member, whose spec the client knows (else the group says only the class).
            function IsInGroup() return true end
            function GetNumGroupMembers() return 2 end
            function UnitExists(u) return u == 'party1' end
            function UnitName(u) return 'Dreadus', 'ArgentDawn' end
            function UnitLevel() return 90 end
            function UnitClass() return 'Demon Hunter', 'DEMONHUNTER' end
            function UnitRace() return 'Night Elf' end
            function GetInspectSpecialization(u) return 577 end
            function GetSpecializationInfoByID(id) return id, 'Havoc' end
            C_ChallengeMode = { GetMapUIInfo = function(id) return id == 503 and 'Ara-Kara, City of Echoes' or nil end }
            """);
        script.DoString(tableApi
            ? "C_ChallengeMode.GetChallengeCompletionInfo = function() return { mapChallengeModeID = 503, level = 12, time = 1601500, onTime = true, keystoneUpgradeLevels = 2, practiceRun = practice, newOverallDungeonScore = 2847.6 } end"
            : "C_ChallengeMode.GetCompletionInfo = function() return 503, 12, 2400000, false, 0, practice, 2800, 2810 end");
        var ns = new Table(script);
        script.Globals["ns"] = ns;
        var recorded = new List<Table>();
        ns["say"] = (Action<string>)(_ => { });
        ns["characterInfo"] = (Func<Table>)(() => script.DoString("return { guid = 'Player-1', level = 90 }").Table);
        ns["addEvent"] = (Action<Table>)recorded.Add;
        ns["IS_RETAIL"] = true;
        ns["recentBosses"] = new Table(script);
        foreach (var file in new[] { "Shared.lua", "Events.lua", "PvP.lua" })
            script.Call(script.LoadString(File.ReadAllText(AddonFile(file))), "WoWCharacterTracker", ns);

        script.Call(ns.Get("recordKeyRun"));
        script.Call(ns.Get("recordBoss"), "Ragnaros"); // an old raid soloed on Retail: not a moment there
        script.DoString("practice = true");
        script.Call(ns.Get("recordKeyRun"));

        var e = Assert.Single(recorded);
        Assert.Equal("keyrun", e.Get("kind").String);
        Assert.Equal("Player-1:keyrun:503:5000", e.Get("id").String);
        Assert.Equal("Ara-Kara, City of Echoes", e.Get("instance").String);
        Assert.Equal(12, e.Get("keyLevel").Number);
        Assert.Equal(tableApi ? 2 : 0, e.Get("upgrades").Number);
        Assert.Equal(tableApi ? 1601 : 2400, e.Get("seconds").Number);
        Assert.Equal(tableApi ? 2847 : 2810, e.Get("rating").Number);
        Assert.Equal("Dreadus~90~DEMONHUNTER~Demon Hunter~Night Elf~ArgentDawn~Havoc", e.Get("group").String);
    }

    // Shared.lua, Events.lua and PvP.lua as on Retail, with the game's rating APIs stubbed by setup.
    static (Script Script, Table Ns, List<Table> Recorded) RatingScript(string setup)
    {
        var script = new Script();
        script.DoString("""
            function time() return 5000 end
            function GetNumGroupMembers() return 0 end
            function IsInGroup() return false end
            function UnitGUID() return 'Player-1' end
            WoWCharacterTrackerDB = { events = {}, ratings = { ['Player-1'] = { mplus = 0 } } }
            WoWCharacterTrackerSettings = { post = { mplusSteps = { 2000, 3000 }, pvpSteps = { 1800, 2100 } } }
            """ + "\n" + setup);
        var ns = new Table(script);
        var recorded = new List<Table>();
        ns["say"] = (Action<string>)(_ => { });
        ns["characterInfo"] = (Func<Table>)(() => script.DoString("return { guid = 'Player-1', level = 90 }").Table);
        ns["addEvent"] = (Action<Table>)(e =>
        {
            recorded.Add(e);
            script.DoString("return WoWCharacterTrackerDB.events").Table.Append(DynValue.NewTable(e));
        });
        ns["IS_RETAIL"] = true;
        foreach (var file in new[] { "Shared.lua", "Events.lua", "PvP.lua" })
            script.Call(script.LoadString(File.ReadAllText(AddonFile(file))), "WoWCharacterTracker", ns);
        return (script, ns, recorded);
    }

    // A Mythic+ step comes from the finished key's own scores, whatever the game reported at login.
    [Theory]
    [InlineData(2990.5, 3011.2, 3000)]  // crossed by this key
    [InlineData(3011, 3020, 0)]         // already past it
    [InlineData(3011, 3011, 0)]         // no better
    public void Mythic_plus_steps_come_from_the_finished_key(double oldScore, double newScore, int expected)
    {
        var (script, ns, recorded) = RatingScript($$"""
            C_ChallengeMode = {
              GetMapUIInfo = function() return 'Ara-Kara' end,
              GetChallengeCompletionInfo = function()
                return { mapChallengeModeID = 503, level = 12, time = 1601500, onTime = true, keystoneUpgradeLevels = 1,
                  oldOverallDungeonScore = {{oldScore.ToString(CultureInfo.InvariantCulture)}},
                  newOverallDungeonScore = {{newScore.ToString(CultureInfo.InvariantCulture)}} }
              end,
            }
            """);

        script.Call(ns.Get("recordKeyRun"));

        var steps = recorded.Where(e => e.Get("kind").String == "mplus").ToList();
        if (expected == 0) Assert.Empty(steps);
        else
        {
            Assert.Equal(expected, Assert.Single(steps).Get("step").Number);
            Assert.Equal(3011, steps[0].Get("rating").Number);
        }
    }

    // A rating the game answers with at login is only the baseline, however low the old saved one
    // was. Zeros (not answered yet) change nothing, and only a climb past a step in the session counts.
    [Fact]
    public void Pvp_steps_only_count_when_crossed_during_the_session()
    {
        var (script, ns, recorded) = RatingScript("""
            rated = 0
            function GetPersonalRatedInfo(index) return index == 2 and rated or 0 end
            """);
        var check = ns.Get("checkPvpRatings");

        script.Call(check); // not answered yet
        script.DoString("rated = 2150");
        script.Call(check); // already there at login
        Assert.Empty(recorded);

        script.DoString("rated = 2050");
        script.Call(check); // lost some
        script.DoString("rated = 2110");
        script.Call(check); // climbed past 2100

        var e = Assert.Single(recorded);
        Assert.Equal("pvp", e.Get("kind").String);
        Assert.Equal(2100, e.Get("step").Number);
        Assert.Equal("3v3", e.Get("bracket").String);
        Assert.True(script.DoString("return WoWCharacterTrackerDB.ratings == nil").Boolean);

        script.DoString("rated = 2080");
        script.Call(check); // dropped below the step again
        script.DoString("rated = 2105");
        script.Call(check); // and back: already posted this season
        Assert.Single(recorded);
    }

    // Events.lua with the game's skill list stubbed (Classic style); the recorded events come back.
    static (Script Script, Table Ns, List<Table> Recorded) ProfessionScript()
    {
        var script = new Script();
        script.DoString("""
            function time() return 5000 end
            function UnitGUID() return 'Player-1' end
            skills = { { 'Mining', 140, 150 }, { 'Herbalism', 70, 75 } }
            function GetNumSkillLines() return #skills end
            function GetSkillLineInfo(i) return skills[i][1], false, nil, skills[i][2], 0, 0, skills[i][3] end
            WoWCharacterTrackerDB = {}
            WoWCharacterTrackerSettings = { post = { professionSteps = { 75, 150, 225, 300 } } }
            """);
        var ns = new Table(script);
        var recorded = new List<Table>();
        ns["say"] = (Action<string>)(_ => { });
        foreach (var file in new[] { "Shared.lua", "Character.lua", "Events.lua" })
            script.Call(script.LoadString(File.ReadAllText(AddonFile(file))), "WoWCharacterTracker", ns);
        ns["characterInfo"] = (Func<Table>)(() => script.DoString("return { guid = 'Player-1', level = 30 }").Table);
        ns["addEvent"] = (Action<Table>)recorded.Add;
        return (script, ns, recorded);
    }

    // The first reading is only the baseline; after that, passing a step records it once, with the
    // highest step passed when several were.
    [Fact]
    public void Profession_milestones_post_a_passed_step_once()
    {
        var (script, ns, recorded) = ProfessionScript();
        script.Call(ns.Get("checkProfessions")); // baseline: Mining 140, Herbalism 70
        Assert.Empty(recorded);

        script.DoString("skills = { { 'Mining', 151 }, { 'Herbalism', 230 }, { 'Skinning', 1 } }");
        script.Call(ns.Get("checkProfessions"));
        script.Call(ns.Get("checkProfessions")); // nothing new

        Assert.Equal(["Mining:150:151", "Herbalism:225:230"],
            recorded.Select(e => $"{e.Get("profession").String}:{e.Get("step").Number}:{e.Get("rating").Number}"));
        Assert.Equal("Player-1:profession:Mining:150", recorded[0].Get("id").String);
        Assert.Equal("profession", recorded[0].Get("kind").String);
    }

    // Forever's legacy achievements (flags and categories as in its Achievement tables): a first one is
    // recorded once per name (each comes in two flag variants). Not the level ones (Classes), the
    // profession ones (Tradeskills), hidden ones, ones that aren't legacy, already earned ones, or Retail's.
    [Fact]
    public void Legacy_achievements_are_recorded_once_and_only_the_wanted_ones()
    {
        var (script, ns, recorded) = ProfessionScript();
        ns["addEvent"] = (Action<Table>)(e => { recorded.Add(e); script.DoString("WoWCharacterTrackerDB.events = WoWCharacterTrackerDB.events or {}"); script.Globals.Get("WoWCharacterTrackerDB").Table.Get("events").Table.Append(DynValue.NewTable(e)); });
        script.DoString("""
            achievements = {
              [684] = { 'Conqueror of the Lair', 0x08020000, 15594 },     -- Raids
              [64030] = { 'Conqueror of the Lair', 0x10020000, 15594 },   -- its second variant
              [62045] = { 'Rank 14', 0x08020000, 15597 },                 -- PvP > Ranks
              [100] = { 'Novice Warrior', 0x08020000, 15585 },            -- Classes > Warrior
              [101] = { 'Journeyman Alchemist', 0x08020000, 15587 },      -- Tradeskills > Alchemy
              [64063] = { 'Hidden: Rank 14', 0x08b20404, 15597 },         -- a hidden tracker
              [102] = { 'Explore Dun Morogh', 0, 15596 },                 -- not legacy
            }
            parents = { [15585] = 15568, [15587] = 15586, [15597] = 15595 }
            function GetAchievementInfo(id) local a = achievements[id]; return id, a[1], 0, true, 1, 1, 26, '', a[2] end
            function GetAchievementCategory(id) return achievements[id][3] end
            function GetCategoryInfo(id) return 'x', parents[id] or -1 end
            """);
        foreach (var id in new[] { 684, 64030, 62045, 100, 101, 64063, 102 })
            script.Call(ns.Get("onAchievement"), id, false);
        script.Call(ns.Get("onAchievement"), 62045, true); // already earned on the account

        Assert.Equal(["Conqueror of the Lair:684", "Rank 14:62045"],
            recorded.Select(e => $"{e.Get("achievement").String}:{e.Get("achievementId").Number}"));
        Assert.Equal("achievement", recorded[0].Get("kind").String);

        recorded.Clear();
        ns["IS_RETAIL"] = true;
        script.Call(ns.Get("onAchievement"), 62031, false);
        Assert.Empty(recorded);
    }

    // Classic-style clients: skill and max from the skill list (GetSkillLineInfo's 4th and 7th values).
    // The saved text has both, the max left out when the game gives none.
    [Fact]
    public void Professions_come_with_their_max_skill_from_the_skill_list()
    {
        var (script, ns, _) = ProfessionScript();
        script.DoString("skills = { { 'Mining', 150, 225 }, { 'Herbalism', 75, nil }, { 'Cooking', 10, 75 } }");
        var ranks = script.Call(ns.Get("professionRanks")).Table;
        Assert.Equal(225, ranks.Get(1).Table.Get("max").Number);
        Assert.True(ranks.Get(2).Table.Get("max").IsNil());
        Assert.Equal("Mining 150/225, Herbalism 75", script.Call(ns.Get("professionText")).String);
    }

    // Retail and Forever (not IS_RETAIL): GetProfessions wins over the skill list, which Forever
    // returns without the professions. GetProfessionInfo's 4th value is the max.
    [Fact]
    public void Professions_come_from_GetProfessions_where_it_exists()
    {
        var (script, ns, _) = ProfessionScript();
        script.DoString("""
            skills = {}
            function GetProfessions() return 3, 7 end
            function GetProfessionInfo(i) if i == 3 then return 'Mining', 1, 85, 100 end return 'Skinning', 2, 12, 0 end
            """);
        Assert.Equal("Mining 85/100, Skinning 12", script.Call(ns.Get("professionText")).String);
    }

    // A client with GetProfessions that gives nothing still reads the skill list.
    [Fact]
    public void Professions_fall_back_to_the_skill_list_when_GetProfessions_gives_none()
    {
        var (script, ns, _) = ProfessionScript();
        script.DoString("""
            function GetProfessions() return nil, nil end
            function GetProfessionInfo() return nil end
            """);
        Assert.Equal("Mining 140/150, Herbalism 70/75", script.Call(ns.Get("professionText")).String);
    }

    // Shared.lua's stepPassed (profession and rating milestones): a step counts when the value goes
    // from below it to it or past it. Starting on a step, staying put or going down never counts.
    [Theory]
    [InlineData(199, 200, 200)]  // reaching the step
    [InlineData(150, 200, 200)]  // from the step below
    [InlineData(190, 210, 200)]  // jumping past it
    [InlineData(74, 75, 75)]
    [InlineData(0, 75, 75)]
    [InlineData(140, 310, 300)]  // past several: the highest
    [InlineData(200, 201, 0)]    // already on the step
    [InlineData(200, 200, 0)]
    [InlineData(201, 250, 0)]    // between steps
    [InlineData(199, 199, 0)]
    [InlineData(75, 76, 0)]
    [InlineData(210, 190, 0)]    // going down
    [InlineData(300, 400, 0)]    // past the last step
    public void A_step_counts_only_when_crossed_from_below(int from, int to, int expected)
    {
        var script = new Script();
        var ns = new Table(script);
        script.Call(script.LoadString(File.ReadAllText(AddonFile("Shared.lua"))), "WoWCharacterTracker", ns);
        var step = script.Call(ns.Get("stepPassed"), from, to, script.DoString("return { 75, 150, 200, 300 }"));
        Assert.Equal(expected, step.IsNil() ? 0 : (int)step.Number);
    }

    // The same through the profession check, skill-up by skill-up: one post per step reached,
    // nothing for the skill-ups after it.
    [Fact]
    public void Profession_skill_ups_post_only_when_a_step_is_reached()
    {
        var (script, ns, recorded) = ProfessionScript();
        script.DoString("WoWCharacterTrackerSettings.post.professionSteps = { 200, 300 }");
        foreach (var skill in new[] { 190, 199, 200, 201, 202, 250, 299, 300, 301, 310 })
        {
            script.DoString($"skills = {{ {{ 'Mining', {skill} }} }}");
            script.Call(ns.Get("checkProfessions"));
        }
        Assert.Equal(["200 at 200", "300 at 300"], recorded.Select(e => $"{e.Get("step").Number} at {e.Get("rating").Number}"));
    }

    // Loot remembers whether the item binds when equipped (GetItemInfo's 14th value), for the
    // "Bind on Equip only" rare rule.
    [Theory]
    [InlineData(2, true)]
    [InlineData(1, false)]
    public void Looted_rares_say_whether_they_bind_on_equip(int bindType, bool boe)
    {
        var script = new Script();
        script.DoString($$"""
            LOOT_ITEM_SELF = "You receive loot: %s."
            function time() return 5000 end
            function GetItemInfo(link) return 'Thrash Blade', link, 3, 53, 48, 'Weapon', 'Swords', 1, 'INVTYPE_WEAPON', 0, 0, 2, 7, {{bindType}} end
            """);
        var ns = new Table(script);
        var recorded = new List<Table>();
        ns["say"] = (Action<string>)(_ => { });
        foreach (var file in new[] { "Shared.lua", "Events.lua" })
            script.Call(script.LoadString(File.ReadAllText(AddonFile(file))), "WoWCharacterTracker", ns);
        ns["characterInfo"] = (Func<Table>)(() => script.DoString("return { guid = 'Player-1', level = 50 }").Table);
        ns["addEvent"] = (Action<Table>)recorded.Add;

        script.Call(ns.Get("recordLoot"), "You receive loot: |cff0070dd|Hitem:17705::::::::50:::::|h[Thrash Blade]|h|r.");

        var e = Assert.Single(recorded);
        Assert.Equal(3, e.Get("quality").Number);
        Assert.Equal(boe, e.Get("boe").CastToBool());
    }

    // Ask.lua with a stand-in for the game's frames: offers, then answers. Returns what was recorded.
    static List<Table> Ask(string settings, string eventLua, bool post, bool inCombat = false, List<string>? said = null, string setup = "")
    {
        var script = new Script();
        script.DoString("""
            function time() return 7000 end
            local function frame()
              return setmetatable({}, { __index = function(_, k)
                if k == 'CreateFontString' or k == 'CreateTexture' then return function() return frame() end end
                return function() end
              end })
            end
            CreateFrame = frame
            UIParent = {}
            WoWCharacterTrackerDB = {}
            C_Timer = { After = function() end }
            """);
        script.Globals["InCombatLockdown"] = (Func<bool>)(() => inCombat);
        script.DoString("WoWCharacterTrackerSettings = " + settings);
        var ns = new Table(script);
        script.Globals["ns"] = ns;
        var recorded = new List<Table>();
        ns["say"] = (Action<string>)(line => said?.Add(line));
        foreach (var file in new[] { "Shared.lua", "Announce.lua", "Ask.lua" })
            script.Call(script.LoadString(File.ReadAllText(AddonFile(file))), "WoWCharacterTracker", ns);
        ns["GUILD_CHAT_ON"] = true; // guild lines are off in the addon, their code is still tested
        ns["characterInfo"] = (Func<Table>)(() => script.DoString("return { guid = 'Player-1', level = 50 }").Table);
        ns["addEvent"] = (Action<Table>)recorded.Add;
        script.Call(ns.Get("offerAsk"), script.DoString("return " + eventLua));
        script.DoString(setup);
        script.Call(ns.Get("answerAsk"), post);
        return recorded;
    }

    const string AskAll = "{ post = {}, discord = true, ask = { boss = true, rare = true, epic = true } }";
    const string ABoss = "{ kind = 'boss', boss = 'Rethilgore', midBoss = true, instance = 'Shadowfang Keep', at = 6000 }";

    [Fact]
    public void Clicking_post_records_a_request_carrying_the_moment()
    {
        var e = Assert.Single(Ask(AskAll, ABoss, post: true));
        Assert.Equal("ask", e.Get("kind").String);
        Assert.Equal("boss", e.Get("askedKind").String);
        Assert.Equal("Rethilgore", e.Get("boss").String);
        Assert.Equal(6000, e.Get("at").Number);
        Assert.Equal("Player-1:ask:Rethilgore:6000", e.Get("id").String);
    }

    [Fact]
    public void Skipping_records_nothing() => Assert.Empty(Ask(AskAll, ABoss, post: false));

    // An ignored character gets no box for a mid boss (recordBoss passes the player's GUID), and the
    // chat line only says it was sent when something was: not for an ignored character, not while
    // incognito (turned on after the box showed).
    [Fact]
    public void The_ask_box_only_says_sent_when_it_was()
    {
        const string ignored = "{ post = {}, discord = true, ask = { boss = true }, ignored = { ['Player-1'] = true } }";
        var said = new List<string>();
        Assert.Empty(Ask(ignored, ABoss.Replace("at = 6000", "at = 6000, guid = 'Player-1'"), post: true, said: said));
        Assert.Empty(said);

        Assert.Empty(Ask(AskAll, ABoss, post: true, said: said, setup: "ns.isIgnored = function() return true end"));
        Assert.Empty(said);

        Assert.Single(Ask(AskAll, ABoss, post: true, said: said, setup: "WoWCharacterTrackerDB.incognito = { { from = 0, ['until'] = 9000 } }"));
        Assert.Equal(["Not posted: incognito is on."], said);

        said.Clear();
        Assert.Single(Ask(AskAll, ABoss, post: true, said: said));
        Assert.Equal(["Sent to the app to post."], said);
    }

    // Any moment with Ask first on can be offered (the Sharing table's column), a level-up as itself,
    // max level as maxlevel; a loss never is, and a kind left off isn't.
    [Fact]
    public void More_moments_than_bosses_and_gear_can_be_asked()
    {
        const string asks = "{ post = {}, discord = true, ask = { level = true, maxlevel = true, duel = true } }";
        Assert.Equal("level", Assert.Single(Ask(asks, "{ kind = 'level', level = 23, at = 6000 }", post: true)).Get("askedKind").String);
        Assert.Single(Ask(asks, "{ kind = 'level', level = 60, maxLevel = true, at = 6000 }", post: true));
        Assert.Single(Ask(asks, "{ kind = 'duel', opponent = 'Grimtusk', at = 6000 }", post: true));
        Assert.Empty(Ask(asks, "{ kind = 'duel', opponent = 'Grimtusk', lost = true, at = 6000 }", post: true));
        Assert.Empty(Ask(asks, "{ kind = 'mount', mount = 'Pinto', at = 6000 }", post: true));
    }

    // The box stays 10 seconds, counting down on Skip, then goes away without posting.
    [Fact]
    public void The_post_box_counts_down_from_10_and_goes_away()
    {
        var (script, recorded) = AskBox(AskAll);
        bool Said(string s) => script.DoString($"for _, t in ipairs(texts) do if t == '{s}' then return true end end return false").Boolean;
        Assert.True(Said("Skip (10)"));
        script.DoString("runTimers(clock + 3)");
        Assert.True(Said("Skip (7)"));
        Assert.True(script.DoString("return box.shown").Boolean);
        script.DoString("runTimers(clock + 8)");
        Assert.False(script.DoString("return box.shown").Boolean); // gone after 10 seconds
        Assert.Empty(recorded);
    }

    // How long it stays is an In game setting (askSeconds), 10 when it isn't set.
    [Fact]
    public void The_post_box_stays_as_long_as_the_setting_says()
    {
        var (script, _) = AskBox("{ post = {}, discord = true, ask = { boss = true }, askSeconds = 5 }");
        Assert.True(script.DoString("for _, t in ipairs(texts) do if t == 'Skip (5)' then return true end end return false").Boolean);
        script.DoString("runTimers(clock + 6)");
        Assert.False(script.DoString("return box.shown").Boolean);
    }

    // Ask.lua with frames that remember their text and whether they show, a fake clock, and a boss offered.
    static (Script Script, List<Table> Recorded) AskBox(string settings)
    {
        var script = new Script();
        script.DoString(FakeTimers);
        script.DoString("""
            function time() return 7000 end
            texts = {}
            local function frame()
              local f = { shown = true }
              return setmetatable(f, { __index = function(_, k)
                if k == 'CreateFontString' or k == 'CreateTexture' then return function() return frame() end end
                if k == 'SetText' then return function(s, t) s.text = t; texts[#texts + 1] = t end end
                if k == 'Show' then return function(s) s.shown = true end end
                if k == 'Hide' then return function(s) s.shown = false end end
                return function() end
              end })
            end
            CreateFrame = function() local f = frame(); box = box or f; return f end -- the first frame is the box
            UIParent = {}
            WoWCharacterTrackerDB = {}
            function InCombatLockdown() return false end
            """);
        script.DoString("WoWCharacterTrackerSettings = " + settings);
        var ns = new Table(script);
        script.Globals["ns"] = ns; // Stop asking's test reaches it
        var recorded = new List<Table>();
        ns["say"] = (Action<string>)(_ => { });
        foreach (var file in new[] { "Shared.lua", "Announce.lua", "Ask.lua" })
            script.Call(script.LoadString(File.ReadAllText(AddonFile(file))), "WoWCharacterTracker", ns);
        ns["GUILD_CHAT_ON"] = true; // guild lines are off in the addon, their code is still tested
        ns["addEvent"] = (Action<Table>)recorded.Add;
        script.Call(ns.Get("offerAsk"), script.DoString("return " + ABoss));
        return (script, recorded);
    }

    // Stop asking skips the moment, turns its kind's Ask first off (an In game change the app picks up),
    // drops what's waiting of that kind and says where to turn it back on. Other kinds still ask.
    [Fact]
    public void Stop_asking_turns_that_kind_off()
    {
        var (script, recorded) = AskBox(AskAll);
        var ns = script.Globals.Get("ns").Table;
        var said = new List<string>();
        ns["say"] = (Action<string>)said.Add;
        ns["characterInfo"] = (Func<Table>)(() => script.DoString("return { guid = 'Player-1', level = 50 }").Table);
        script.Call(ns.Get("offerAsk"), script.DoString("return " + ABoss.Replace("Rethilgore", "Razorclaw")));
        script.Call(ns.Get("offerAsk"), script.DoString("return { kind = 'loot', item = 'X', itemId = 1, quality = 3, at = 6000 }"));
        Assert.True(script.DoString("return box.stop.shown").Boolean);

        script.Call(ns.Get("stopAsking"));
        Assert.Empty(recorded);
        Assert.Equal(["Won't ask about boss kills again. Turn it back on in the Sharing tab's Ask first column."], said);
        Assert.Equal(DynValue.Nil, script.DoString("return ns.setting('ask').boss"));
        Assert.True(script.DoString("return ns.setting('ask').rare").Boolean);
        Assert.True(script.DoString("return WoWCharacterTrackerDB.gameSettings.ask.rare").Boolean); // saved for the app

        // The second boss was dropped: the blue item is next, and still asked.
        Assert.True(script.DoString("return box.shown").Boolean);
        script.Call(ns.Get("answerAsk"), true);
        Assert.Equal(3, Assert.Single(recorded).Get("quality").Number);
        said.Clear();

        // A new boss kill gets no box now.
        script.Call(ns.Get("offerAsk"), script.DoString("return " + ABoss));
        script.Call(ns.Get("answerAsk"), true);
        Assert.Single(recorded);
    }

    // Nothing to post to, or switched off: no box, so even an answer records nothing.
    [Theory]
    [InlineData("{ discord = true, ask = { boss = true } }")] // no app
    [InlineData("{ post = {}, discord = false, ask = { boss = true } }")] // no webhook
    [InlineData("{ post = {}, discord = true, ask = {} }")] // not asked for
    public void No_box_without_somewhere_to_post_or_when_off(string settings) => Assert.Empty(Ask(settings, ABoss, post: true));

    [Theory]
    [InlineData("{ kind = 'loot', item = 'X', itemId = 1, quality = 3, at = 6000 }", 1)]
    [InlineData("{ kind = 'loot', item = 'X', itemId = 1, quality = 4, at = 6000 }", 1)]
    [InlineData("{ kind = 'loot', item = 'Recipe', itemId = 1, quality = 3, mat = true, at = 6000 }", 0)] // not gear
    [InlineData("{ kind = 'loot', item = 'X', itemId = 1, quality = 2, at = 6000 }", 0)]
    [InlineData("{ kind = 'mount', mount = 'X', at = 6000 }", 0)]
    public void Only_gear_and_bosses_are_offered(string eventLua, int offered) => Assert.Equal(offered, Ask(AskAll, eventLua, post: true).Count);

    // In combat the box waits, so there's nothing to answer yet.
    [Fact]
    public void The_box_waits_for_combat_to_end() => Assert.Empty(Ask(AskAll, ABoss, post: true, inCombat: true));

    // Guild lines are switched off (Announce.lua GUILD_CHAT_ON) while we find out why the game blocks
    // them: a guild line on in the settings sends nothing and offers no box, the group line still goes.
    [Fact]
    public void Guild_lines_are_off_for_now()
    {
        var (script, _, sent, _) = GuildBox(AskAll, "{ kind = 'level', level = 23, at = 6000 }", guildOn: false);
        script.DoString("runTimers(clock + 3)");
        Assert.Equal(["PARTY: Ding! Level 23."], sent);
        Assert.False(script.DoString("return box ~= nil and box.shown == true").Boolean);
        Assert.Contains("ns.GUILD_CHAT_ON = false", File.ReadAllText(AddonFile("Announce.lua")), StringComparison.Ordinal);
    }

    // Forever blocks guild chat sent from a timer: with GUILD_CHAT_NEEDS_CLICK the guild line waits in
    // the ask box and goes out on Send, while the group line still goes out by itself.
    [Fact]
    public void Guild_lines_wait_for_a_click_where_the_game_needs_one()
    {
        var (script, ns, sent, _) = GuildBox(AskAll, "{ kind = 'level', level = 23, at = 6000 }");
        script.DoString("runTimers(clock + 3)");
        Assert.Equal(["PARTY: Ding! Level 23."], sent);
        Assert.True(script.DoString("return box.shown").Boolean);
        Assert.Equal("Tell your guild?", script.DoString("return box.title.text").String);

        script.Call(ns.Get("answerAsk"), false, true);
        Assert.Equal(["PARTY: Ding! Level 23.", "GUILD: Ding! Level 23."], sent);
    }

    // A moment offered for Discord and guild chat gets one box; Both does both.
    [Fact]
    public void A_moment_for_discord_and_guild_gets_one_box()
    {
        var (script, ns, sent, recorded) = GuildBox(AskAll, ABoss);
        Assert.Equal("Share this?", script.DoString("return box.title.text").String);

        script.Call(ns.Get("answerAsk"), true, true);
        Assert.Equal(["GUILD: Killed Rethilgore in Shadowfang Keep!"], sent);
        Assert.Equal("boss", Assert.Single(recorded).Get("askedKind").String);
        Assert.False(script.DoString("return box.shown").Boolean); // nothing else waiting
    }

    // Left alone, the guild box counts down like the Discord one and goes away without sending.
    [Fact]
    public void The_guild_box_times_out_without_sending()
    {
        var (script, _, sent, _) = GuildBox("{ askSeconds = 5 }", "{ kind = 'level', level = 23, at = 6000 }");
        script.DoString("runTimers(clock + 6)");
        Assert.False(script.DoString("return box.shown").Boolean);
        Assert.Equal(["PARTY: Ding! Level 23."], sent);
    }

    // /wct guildtest offers a test line in the ask box and sends it on Send; "now" sends it straight away.
    [Fact]
    public void The_guild_test_goes_through_the_box_or_straight_out()
    {
        var (script, ns, sent, _) = GuildBox("{}", "{ kind = 'mount', mount = 'X', at = 6000 }"); // no line of its own
        script.DoString("SlashCmdList = {}; function strtrim(s) return (s:gsub('^%s+', ''):gsub('%s+$', '')) end");
        script.Call(script.LoadString(File.ReadAllText(AddonFile("Commands.lua"))), "WoWCharacterTracker", ns);

        script.DoString("SlashCmdList.CHARACTERTRACKER('guildtest')");
        Assert.Empty(sent);
        Assert.Equal("Tell your guild?", script.DoString("return box.title.text").String);
        script.Call(ns.Get("answerAsk"), false, true);
        Assert.Equal(["GUILD: Character Tracker guild chat test, please ignore."], sent);

        script.DoString("SlashCmdList.CHARACTERTRACKER('guildtest now')");
        Assert.Equal(2, sent.Count);
    }

    // A moment recorded as the game does it (LiveGrid.lua: announce, then offerAsk) with guild and
    // group chat on, in a guild and a group, where guild chat needs a click.
    static (Script Script, Table Ns, List<string> Sent, List<Table> Recorded) GuildBox(string settings, string eventLua, bool guildOn = true)
    {
        var sent = new List<string>();
        var script = new Script();
        script.DoString(FakeTimers);
        StubChat(script, (msg, channel) => sent.Add($"{channel}: {msg}"));
        script.DoString("""
            function time() return 7000 end
            local function frame()
              local f = { shown = true }
              return setmetatable(f, { __index = function(_, k)
                if k == 'CreateFontString' or k == 'CreateTexture' then return function() return frame() end end
                if k == 'SetText' then return function(s, t) s.text = t end end
                if k == 'Show' then return function(s) s.shown = true end end
                if k == 'Hide' then return function(s) s.shown = false end end
                return function() end
              end })
            end
            CreateFrame = function() local f = frame(); box = box or f; return f end -- the first frame is the box
            UIParent = {}
            WoWCharacterTrackerDB = {}
            function InCombatLockdown() return false end
            function IsInGuild() return true end
            function IsInGroup() return true end
            """);
        script.DoString("WoWCharacterTrackerSettings = " + settings);
        script.DoString("""
            local s = WoWCharacterTrackerSettings
            s.announce = { guild = true, party = true, kinds = { level = true, boss = true } }
            """);
        var ns = new Table(script);
        var recorded = new List<Table>();
        ns["say"] = (Action<string>)(_ => { });
        foreach (var file in new[] { "Shared.lua", "Announce.lua", "Ask.lua" })
            script.Call(script.LoadString(File.ReadAllText(AddonFile(file))), "WoWCharacterTracker", ns);
        ns["GUILD_CHAT_ON"] = guildOn;
        ns["GUILD_CHAT_NEEDS_CLICK"] = true;
        ns["characterInfo"] = (Func<Table>)(() => script.DoString("return { guid = 'Player-1', level = 50 }").Table);
        ns["addEvent"] = (Action<Table>)recorded.Add;
        var e = script.DoString("return " + eventLua);
        script.Call(ns.Get("announce"), e);
        script.Call(ns.Get("offerAsk"), e);
        return (script, ns, sent, recorded);
    }

    // Events.lua: on a flight or at a good moment, with changed gear or bags, one chat line (no box) that
    // a /reload is only for the app; rare (at most every 4 hours over both, kept in the saved file), only
    // with the app, and nothing when nothing changed. No setting.
    [Fact]
    public void A_flight_says_in_chat_that_a_reload_is_only_for_the_app()
    {
        var script = new Script();
        script.DoString("""
            now = 1000
            function time() return now end
            function UnitOnTaxi() return true end
            WoWCharacterTrackerDB = {}
            WoWCharacterTrackerSettings = { post = {} }
            shown = 0
            function StaticPopup_Show() shown = shown + 1 return {} end
            """);
        var ns = new Table(script);
        foreach (var file in new[] { "Shared.lua", "Events.lua" })
            script.Call(script.LoadString(File.ReadAllText(AddonFile(file))), "WoWCharacterTracker", ns);
        var said = new List<string>();
        var changed = true;
        ns["itemsChanged"] = (Func<bool>)(() => changed);
        ns["say"] = (Action<string>)said.Add;
        void Fly(int at)
        {
            script.DoString($"now = {at}");
            script.Call(ns.Get("onFlightStart"));
            script.Call(ns.Get("onFlightStart")); // the flight map closing too: still one line
            script.Call(ns.Get("onFlightEnd"));
        }

        Fly(1000);
        var line = Assert.Single(said);
        Assert.Contains("/reload", line);
        Assert.Contains("Only for the app", line);
        Assert.Equal(0, script.Globals.Get("shown").Number); // no box
        Fly(2000);
        Assert.Single(said); // within 4 hours
        Assert.Equal(1000, script.DoString("return WoWCharacterTrackerDB.reloadLineAt").Number); // survives a /reload
        script.DoString("now = 3000");
        script.Call(ns.Get("remindReload")); // the bank, a vendor: the same 4 hours
        Assert.Single(said);
        Fly(1000 + 4 * 3600 - 1);
        Assert.Single(said);
        script.Call(ns.Get("remindReload"));
        Assert.Single(said);
        script.DoString($"now = {1000 + 4 * 3600}");
        script.Call(ns.Get("remindReload"));
        Assert.Equal(2, said.Count);
        Assert.Contains("Only for the app", said[1]);
        Fly(1000 + 8 * 3600);
        Assert.Equal(3, said.Count);
        // Without the app nobody reads it.
        script.DoString("WoWCharacterTrackerSettings.post = nil");
        Fly(1000 + 12 * 3600);
        Assert.Equal(3, said.Count);
        script.DoString("WoWCharacterTrackerSettings.post = {}");
        changed = false;
        Fly(100000);
        Assert.Equal(3, said.Count);
    }

    // Shared.lua: a change in game applies right away and carries a time; a later change in the app
    // (Settings.lua inGameAt) wins over it.
    static (Script Script, Table Ns) InGameSettingsScript(string settings)
    {
        var script = new Script();
        script.DoString("function time() return 5000 end\nWoWCharacterTrackerDB = {}\nWoWCharacterTrackerSettings = " + settings);
        var ns = new Table(script);
        script.Call(script.LoadString(File.ReadAllText(AddonFile("Shared.lua"))), "WoWCharacterTracker", ns);
        return (script, ns);
    }

    [Fact]
    public void A_change_in_game_applies_right_away_and_keeps_the_rest()
    {
        var (script, ns) = InGameSettingsScript("{ inGameAt = 100, gridLabel = false, announce = { guild = false, kinds = { level = true } } }");
        script.Call(ns.Get("editSettings"), script.DoString("return function(s) s.announce.guild = true end"));

        var announce = script.Call(ns.Get("setting"), "announce").Table;
        Assert.True(announce.Get("guild").Boolean);
        Assert.True(announce.Get("kinds").Table.Get("level").Boolean);
        Assert.False(script.Call(ns.Get("setting"), "gridLabel").Boolean);
        Assert.Equal(5000, script.DoString("return WoWCharacterTrackerDB.gameSettings.at").Number);
    }

    [Fact]
    public void A_newer_change_in_the_app_wins_over_the_one_in_game()
    {
        var (script, ns) = InGameSettingsScript("{ inGameAt = 100, gridLabel = false }");
        script.Call(ns.Get("editSettings"), script.DoString("return function(s) s.gridLabel = true end"));
        Assert.True(script.Call(ns.Get("setting"), "gridLabel").Boolean);

        script.DoString("WoWCharacterTrackerSettings.inGameAt = 6000");
        Assert.False(script.Call(ns.Get("setting"), "gridLabel").Boolean);
    }

    // A clock behind the app's last change still counts as newer, or the change would do nothing.
    [Fact]
    public void A_change_in_game_is_always_after_the_apps_last_one()
    {
        var (script, ns) = InGameSettingsScript("{ inGameAt = 9000, gridLabel = false }");
        script.Call(ns.Get("editSettings"), script.DoString("return function(s) s.gridLabel = true end"));
        Assert.True(script.Call(ns.Get("setting"), "gridLabel").Boolean);
    }

    // The addon on its own (from an addon site): no app, so no live screenshots for nobody to read,
    // and its bundled settings give guild lines to turn on.
    [Fact]
    public void Without_the_app_the_addon_takes_no_data_screenshots()
    {
        var script = new Script();
        script.DoString("WoWCharacterTrackerDB = { events = {} }\nfunction Screenshot() shots = (shots or 0) + 1 end\nCreateFrame = function() return {} end");
        script.DoString(File.ReadAllText(AddonFile("Settings.lua")));
        var ns = new Table(script);
        foreach (var file in new[] { "Shared.lua", "LiveGrid.lua" })
            script.Call(script.LoadString(File.ReadAllText(AddonFile(file))), "WoWCharacterTracker", ns);

        Assert.False(script.Call(ns.Get("hasApp")).Boolean);
        script.Call(ns.Get("sendLive"), script.DoString("return { kind = 'level', id = 'x' }"));
        Assert.True(script.Globals.Get("shots").IsNil());
        Assert.True(script.DoString("return WoWCharacterTrackerSettings.announce.kinds.level").Boolean);
    }

    // At logout or /reload the next frame never comes: a ding logged then (giveUpWaiting) is saved
    // but starts no grid shot, so the player's screenshot settings are never left changed.
    [Fact]
    public void Nothing_is_sent_live_after_logout_starts()
    {
        var script = new Script();
        script.DoString("""
            WoWCharacterTrackerDB = { events = {} }
            WoWCharacterTrackerSettings = { post = {} }
            function Screenshot() shots = (shots or 0) + 1 end
            function SetCVar() cvars = (cvars or 0) + 1 end
            function GetCVar() return 'png' end
            function InCombatLockdown() return false end
            CreateFrame = function() return {} end
            """);
        var ns = new Table(script);
        foreach (var file in new[] { "Shared.lua", "LiveGrid.lua" })
            script.Call(script.LoadString(File.ReadAllText(AddonFile(file))), "WoWCharacterTracker", ns);

        script.Call(ns.Get("stopShots"));
        script.Call(ns.Get("sendLive"), script.DoString("return { kind = 'level', id = 'x', level = 12 }"));

        Assert.True(script.Globals.Get("shots").IsNil());
        Assert.True(script.Globals.Get("cvars").IsNil());
    }

    // LiveGrid.lua with the app present, a clock (now), timers that run when `wait(seconds)` passes,
    // frames whose OnUpdate is the next frame (`frame()`), and Screenshot counting shots.
    // Ultra HD and Max HD (opt-in): No background's framing at more pixels, never smaller than it.
    // Ultra HD: twice its pixels, at least 512, its two squares stacked within 90% of the screen's
    // height. Max HD: as big as fits, side by side within 90% of the screen's height and width.
    [Theory]
    [InlineData(0, "clearhd", 233)]  // no screen size known: 1080 lines, the preview's 166 units at UI scale 1
    [InlineData(1080, "uhd", 480)]   // 512 wanted, capped to fit
    [InlineData(1440, "uhd", 622)]   // twice the preview's 311
    [InlineData(2160, "clearhd", 467)]
    [InlineData(2160, "uhd", 934)]
    [InlineData(600, "uhd", 264)]    // a small screen: what fits
    [InlineData(0, "maxhd", 625)]    // 16:9 at 1080: the width decides (2 x 625 + the gap of 0.75 x 625 + pads in 90% of 1920)
    [InlineData(1440, "maxhd", 834)]
    [InlineData(2160, "maxhd", 1253)]
    [InlineData(600, "maxhd", 345)]
    public void An_ultra_hd_picture_is_bigger_but_fits_the_screen(int height, string style, int size)
    {
        var (script, ns) = LiveScript();
        if (height > 0) script.DoString($"function GetPhysicalScreenSize() return {height * 16 / 9}, {height} end");
        Assert.Equal(size, (int)script.Call(ns.Get("pictureSize"), style).Number);
        Assert.True(script.Call(ns.Get("isClearStyle"), style).Boolean);
        Assert.False(script.Call(ns.Get("isClearStyle"), "round").Boolean);
        Assert.Equal(style == "maxhd", script.Call(ns.Get("pictureWide"), style).Boolean);
    }

    static (Script Script, Table Ns) LiveScript()
    {
        var script = new Script();
        script.DoString("""
            WoWCharacterTrackerDB = { events = {} }
            WoWCharacterTrackerSettings = { post = {} }
            inCombat, cvars, scripts, timers, now, shots = false, {}, {}, {}, 1000, 0
            function InCombatLockdown() return inCombat end
            function time() return math.floor(now) end
            function date() return '12:00:00' end
            function Screenshot() shots = shots + 1 end
            function SetCVar(name, value) table.insert(cvars, name .. '=' .. value) end
            function GetCVar(name) return name == 'screenshotFormat' and 'png' or '10' end
            C_Timer = { After = function(delay, fn) table.insert(timers, { at = now + delay, fn = fn }) end }
            function wait(seconds)
              local stop = now + seconds
              while true do
                table.sort(timers, function(a, b) return a.at < b.at end)
                local t = timers[1]
                if not t or t.at > stop then break end
                table.remove(timers, 1)
                now = math.max(now, t.at)
                t.fn()
              end
              now = stop
            end
            local function stub()
              return setmetatable({}, { __index = function(_, k)
                if k == 'SetScript' then return function(_, name, fn) scripts[name] = fn end end
                return function() return stub() end
              end })
            end
            CreateFrame = stub
            function frame(elapsed) if scripts.OnUpdate then scripts.OnUpdate(CreateFrame(), elapsed or 0.016) end end
            """);
        var ns = new Table(script);
        ns["doing"] = (Action<string>)(_ => { });
        foreach (var file in new[] { "Shared.lua", "LiveGrid.lua" })
            script.Call(script.LoadString(File.ReadAllText(AddonFile(file))), "WoWCharacterTracker", ns);
        return (script, ns);
    }

    static void SendLive(Script script, Table ns, string kind) =>
        script.Call(ns.Get("sendLive"), script.DoString($"return {{ kind = '{kind}', id = 'x{kind}', level = 12 }}"));

    // A data grid is on screen for the captured frame only: put up unseen (alpha 0) first, shown and
    // captured in one frame, and gone at the start of the next, before the game has written the file.
    // See-through (portraitStyle "clearhd") waits, unseen, for its two models first; a fight starting
    // while they load gets the game's own portrait instead, which (like "round") is on screen a couple
    // of frames before the shot. "none" and "ask" take no picture.
    [Theory]
    [InlineData("round", false)]
    [InlineData("clearhd", false)]
    [InlineData("clearhd", true)]
    [InlineData("uhd", false)]
    [InlineData("uhd", true)]
    [InlineData("maxhd", false)]
    [InlineData("none", false)]
    [InlineData("ask", false)]
    public void A_grid_shows_for_the_captured_frame_only(string style, bool fightStarts)
    {
        var (script, ns) = LiveScript();
        var seeThrough = style is "clearhd" or "uhd" or "maxhd";
        script.DoString($$"""
            WoWCharacterTrackerSettings.portraitStyle = '{{style}}'
            models, portraitTex, frames, shotAlpha = {}, 0, {}, nil
            local function any() return setmetatable({}, { __index = function() return function() return any() end end }) end
            CreateFrame = function(kind, _, parent)
              local f = { shown = false, alpha = 1, owner = parent }
              -- Each model sits in a clipping square of its own, on the box.
              if kind == 'PlayerModel' or kind == 'DressUpModel' then table.insert(models, f) clearBox = rawget(parent, 'owner') or parent end
              if kind == 'Frame' and parent == nil then table.insert(frames, f) end
              return setmetatable(f, { __index = function(_, k)
                if k == 'SetScript' then return function(self, name, fn) if name == 'OnUpdate' then scripts.OnUpdate = fn else rawset(self, name, fn) end end end
                if k == 'Show' then return function(self) rawset(self, 'shown', true) end end
                if k == 'Hide' then return function(self) rawset(self, 'shown', false) end end
                if k == 'SetAlpha' then return function(self, a) rawset(self, 'alpha', a) end end
                if k == 'SetPoint' then return function(self, _, _, _, x, y) rawset(self, 'x', x or 0) rawset(self, 'y', y or 0) end end
                if k == 'GetWidth' then return function() return 100 end end
                if k == 'loaded' or k == 'OnModelLoaded' or k == 'x' or k == 'y' or k == 'side' then return nil end
                return function() return any() end
              end })
            end
            function SetPortraitTexture() portraitTex = portraitTex + 1 return true end
            uiShown = true
            UIParent = { IsShown = function() return uiShown end }
            function SetUIVisibility(shown) uiShown = shown end
            function Screenshot()
              shots = shots + 1 shotAlpha = frames[1] and frames[1].alpha
              shotClearX = clearBox and clearBox.x
              shotUiShown = uiShown
            end
            """);
        SendLive(script, ns, "snapshot");
        script.DoString("wait(3.5)");
        bool GridShown() => script.DoString("return frames[1].shown and frames[1].alpha == 1").Boolean;
        Assert.False(GridShown()); // put up unseen
        if (seeThrough)
        {
            script.DoString("frame() frame()");
            Assert.Equal(0, script.Globals.Get("shots").Number); // the models load, unseen
            Assert.Equal(2, script.DoString("return #models").Number);
            // A model ignores alpha: the box is off the screen while they load (past the side, or for
            // Max HD's side by side squares, below the screen with their top row on it).
            if (style == "maxhd") Assert.Equal(5, script.DoString("return clearBox.y").Number);
            else Assert.True(Math.Abs(script.DoString("return clearBox.x").Number) > 100);
            if (fightStarts) script.DoString("inCombat = true frame()");
            else script.DoString("for _, m in ipairs(models) do m.OnModelLoaded(m) end");
        }
        // A few frames; a see-through shot waits CLEAR_SETTLE (0.5 s) after the models say loaded.
        var seenBefore = 0; // frames the grid was on screen before the shot's
        var hiddenBefore = 0; // frames the interface was hidden before the shot's
        for (var i = 0; i < 60 && script.Globals.Get("shots").Number == 0; i++)
        {
            script.DoString("frame()");
            if (script.Globals.Get("shots").Number == 0 && GridShown()) seenBefore++;
            if (script.Globals.Get("shots").Number == 0 && !script.Globals.Get("uiShown").Boolean) hiddenBefore++;
        }
        Assert.Equal(1, script.Globals.Get("shots").Number);
        Assert.Equal(1, script.Globals.Get("shotAlpha").Number); // seen in the captured frame
        Assert.True(GridShown());
        // The interface is hidden for the see-through picture only, in the shot's own frame.
        var hidesUi = seeThrough && !fightStarts;
        Assert.Equal(!hidesUi, script.Globals.Get("shotUiShown").Boolean);
        Assert.Equal(0, hiddenBefore);
        script.DoString("frame()");
        Assert.False(GridShown()); // gone the next frame, the game hasn't even answered yet
        Assert.True(script.Globals.Get("uiShown").Boolean); // and the interface is back by then
        var round = style == "round" || (seeThrough && fightStarts);
        // The round portrait is on screen a couple of frames first, or the game hasn't drawn it yet
        // and the shot has whatever was behind it; a grid with no picture still goes in one frame.
        if (round) Assert.True(seenBefore >= 2, $"round portrait on screen {seenBefore} frames before the shot");
        else if (!seeThrough) Assert.Equal(0, seenBefore);
        if (seeThrough && !fightStarts)
            Assert.Equal(0, script.Globals.Get("shotClearX").Number); // at its spot in the captured frame
        Assert.Equal(round ? 1 : 0, script.Globals.Get("portraitTex").Number);
    }

    // A scaled-up picture model (Ultra HD, Max HD) has the game's camera further off by its scale,
    // so the framing's move goes as much further: the Max HD picture had the character near the
    // middle while the preview, dragged, had it at the side (2026-12-21).
    [Theory]
    [InlineData(null, 0.1)]
    [InlineData(3.0, 0.3)]
    public void A_scaled_up_picture_model_moves_as_far_as_the_preview(double? grow, double expected)
    {
        var (script, ns) = LiveScript();
        ns["portraitMove"] = script.DoString("return function() return 0.1, 0 end");
        ns["portraitZoom"] = script.DoString("return function() return 0.5 end");
        script.DoString($$"""
            m = { cam = { 0, 0, 0, 1, 0, 0 }, moveScale = {{(grow is { } g ? g.ToString(System.Globalization.CultureInfo.InvariantCulture) : "nil")}} }
            function m:SetPortraitZoom(z) self.cam = { 5 - z, 0, 1, 0, 0, 1 } end
            function m:GetCameraPosition() return self.cam[1], self.cam[2], self.cam[3] end
            function m:GetCameraTarget() return self.cam[4], self.cam[5], self.cam[6] end
            function m:SetCameraPosition(x, y, z) self.cam[1], self.cam[2], self.cam[3] = x, y, z end
            function m:SetCameraTarget(x, y, z) self.cam[4], self.cam[5], self.cam[6] = x, y, z end
            function m:SetPosition() end
            """);
        Assert.True(script.Call(ns.Get("learnCamera"), script.Globals.Get("m")).Boolean);
        Assert.True(script.Call(ns.Get("ownCamera"), script.Globals.Get("m")).Boolean);
        // The camera goes the other way of the move, position and target alike.
        Assert.Equal(-expected, script.DoString("return m.cam[2]").Number, 6);
        Assert.Equal(-expected, script.DoString("return m.cam[5]").Number, 6);
    }

    // Right after login a model's first load often never said it was done: the shot waited the
    // whole CLEAR_WAIT and fell back to the round portrait. A model not loaded yet is loaded again
    // every CLEAR_RELOAD, and the see-through picture goes as soon as that load says so.
    [Fact]
    public void A_model_that_doesnt_load_is_loaded_again()
    {
        var (script, ns) = LiveScript();
        script.DoString("""
            WoWCharacterTrackerSettings.portraitStyle = 'clearhd'
            models, units, frames, portraitTex = {}, 0, {}, 0
            local function any() return setmetatable({}, { __index = function() return function() return any() end end }) end
            CreateFrame = function(kind, _, parent)
              local f = { shown = false, alpha = 1 }
              if kind == 'PlayerModel' or kind == 'DressUpModel' then table.insert(models, f) end
              if kind == 'Frame' and parent == nil then table.insert(frames, f) end
              return setmetatable(f, { __index = function(_, k)
                if k == 'SetScript' then return function(self, name, fn) if name == 'OnUpdate' then scripts.OnUpdate = fn else rawset(self, name, fn) end end end
                if k == 'SetUnit' then return function() units = units + 1 end end
                if k == 'GetWidth' then return function() return 100 end end
                if k == 'loaded' or k == 'OnModelLoaded' or k == 'reloaded' then return nil end
                return function() return any() end
              end })
            end
            function SetPortraitTexture() portraitTex = portraitTex + 1 return true end
            """);
        SendLive(script, ns, "snapshot");
        script.DoString("wait(3.5) frame()");
        Assert.Equal(2, script.DoString("return units").Number); // the first load of the two models
        script.DoString("for i = 1, 50 do frame(0.016) end"); // 0.8 s: no load said done
        Assert.Equal(4, script.DoString("return units").Number); // both loaded again
        script.DoString("for _, m in ipairs(models) do m.OnModelLoaded(m) end");
        script.DoString("for i = 1, 60 do if shots > 0 then break end frame(0.016) end");
        Assert.Equal(1, script.Globals.Get("shots").Number);
        Assert.Equal(0, script.Globals.Get("portraitTex").Number); // the see-through picture, no round fallback
    }

    // The picture goes right after the loading screen, on its own and right away (not after the
    // usual few seconds of batching), and the check-in 15 s later then carries none. With no style
    // picked yet, or Armory, nothing is sent.
    [Theory]
    [InlineData("clearhd", true)]
    [InlineData("uhd", true)]
    [InlineData("round", true)]
    [InlineData("ask", false)]
    [InlineData("none", false)]
    public void The_picture_goes_right_after_login(string style, bool sent)
    {
        var (script, ns) = LiveScript();
        script.DoString($"WoWCharacterTrackerSettings.portraitStyle = '{style}'");
        ns["characterInfo"] = script.DoString("return function() return { guid = 'Player-1-ABC', level = 12 } end");
        ns["playedNow"] = script.DoString("return function() return 5000 end");
        script.Call(ns.Get("sendPortrait"));
        script.DoString("for i = 1, 300 do if shots > 0 then break end frame(0.016) end"); // frames only (past CLEAR_WAIT): no timer ran
        Assert.Equal(sent ? 1 : 0, script.Globals.Get("shots").Number); // no batching wait
        script.Call(ns.Get("onScreenshotEvent"), true);

        script.DoString("snap = { kind = 'snapshot', id = 'snap', guid = 'Player-1-ABC' }");
        script.DoString("wait(1)");
        script.Call(ns.Get("sendLive"), script.Globals.Get("snap"));
        Assert.Equal(sent ? "none" : style, script.DoString("return snap.picture").String);
    }

    // A picture that hid the interface says why in chat, and how to keep it up, once a session; not
    // when the interface wasn't hidden (switch off), and not for one the player asked for (/wct picture,
    // the Picture tab's button): only for one taken automatically.
    [Theory]
    [InlineData(true, false, 1)]
    [InlineData(false, false, 0)]
    [InlineData(true, true, 0)]
    public void A_picture_that_hid_the_interface_says_why_once(bool hidden, bool asked, int lines)
    {
        var (script, ns) = LiveScript();
        var said = new List<string>();
        ns["say"] = (Action<string>)(line => said.Add(line));
        for (var i = 0; i < 2; i++)
        {
            ns["uiHiddenForPicture"] = hidden ? DynValue.True : DynValue.Nil;
            ns["pictureAsked"] = asked ? DynValue.True : DynValue.Nil;
            script.Call(ns.Get("explainHiddenInterface"));
            Assert.True(ns.Get("uiHiddenForPicture").IsNil()); // used up by each picture
        }
        Assert.Equal(lines, said.Count(l => l.Contains("Hide the interface while your picture is taken", StringComparison.Ordinal)));
    }

    // The picture's shot right after login failed (or the game never answered): the check-in
    // carries the picture again, so the session still gets one.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_failed_login_picture_goes_with_the_check_in(bool gameAnswered)
    {
        var (script, ns) = LiveScript();
        script.DoString("WoWCharacterTrackerSettings.portraitStyle = 'round'");
        ns["characterInfo"] = script.DoString("return function() return { guid = 'Player-1-ABC', level = 12 } end");
        ns["playedNow"] = script.DoString("return function() return 5000 end");
        script.Call(ns.Get("sendPortrait"));
        script.DoString("for i = 1, 150 do if shots > 0 then break end frame(0.016) end");
        Assert.Equal(1, script.Globals.Get("shots").Number);
        if (gameAnswered) script.Call(ns.Get("onScreenshotEvent"), false);
        else script.DoString("wait(6)"); // no answer: the shot times out

        script.DoString("snap = { kind = 'snapshot', id = 'snap', guid = 'Player-1-ABC' }");
        script.Call(ns.Get("sendLive"), script.Globals.Get("snap"));
        Assert.Equal("round", script.DoString("return snap.picture").String);
    }

    // The picture's shot failed after the check-in went (the grid waited out a fight): it's sent
    // once more on its own, so the session still gets one.
    [Fact]
    public void A_picture_that_fails_after_the_check_in_is_sent_again()
    {
        var (script, ns) = LiveScript();
        script.DoString("WoWCharacterTrackerSettings.portraitStyle = 'round'");
        ns["characterInfo"] = script.DoString("return function() return { guid = 'Player-1-ABC', level = 12 } end");
        ns["playedNow"] = script.DoString("return function() return 5000 end");
        script.Call(ns.Get("sendPortrait"));
        script.DoString("snap = { kind = 'snapshot', id = 'snap', guid = 'Player-1-ABC' }");
        script.Call(ns.Get("sendLive"), script.Globals.Get("snap"));
        Assert.Equal("none", script.DoString("return snap.picture").String);

        script.DoString("resent = 0");
        ns["sendPortrait"] = script.DoString("return function() resent = resent + 1 end");
        script.Call(ns.Get("portraitShotFailed"));
        script.DoString("wait(6)");
        Assert.Equal(1, script.Globals.Get("resent").Number);
        script.Call(ns.Get("portraitShotFailed")); // only once a session
        script.DoString("wait(6)");
        Assert.Equal(1, script.Globals.Get("resent").Number);
    }

    // Without the portraitStyle setting (Retail, or an older app) no picture of its own is sent at
    // login: the check-in carries it as before, so no extra grid shot is taken. (A new look still
    // sends one: A_new_look_sends_the_portrait_again has no setting either.)
    [Fact]
    public void Without_the_setting_the_check_in_carries_the_picture()
    {
        var (script, ns) = LiveScript();
        ns["characterInfo"] = script.DoString("return function() return { guid = 'Player-1-ABC', level = 12 } end");
        ns["playedNow"] = script.DoString("return function() return 5000 end");
        script.Call(ns.Get("sendPortrait"), true); // the one right after the loading screen
        script.DoString("for i = 1, 150 do frame(0.016) end wait(5)");
        Assert.Equal(0, script.Globals.Get("shots").Number);

        script.DoString("snap = { kind = 'snapshot', id = 'snap', guid = 'Player-1-ABC' }");
        script.Call(ns.Get("sendLive"), script.Globals.Get("snap"));
        Assert.Equal("round", script.DoString("return snap.picture").String);
    }

    // /wct picture and the Settings button take one now, whatever the interval, and say why when
    // they can't (Armory pictures, no style picked yet).
    [Theory]
    [InlineData("clearhd", true)]
    [InlineData("none", false)]
    [InlineData("ask", false)]
    public void A_picture_on_request_goes_now_or_says_why_not(string style, bool sent)
    {
        var (script, ns) = LiveScript();
        var said = new List<string>();
        ns["say"] = (Action<string>)(line => said.Add(line));
        script.DoString($"WoWCharacterTrackerSettings.portraitStyle = '{style}'");
        ns["characterInfo"] = script.DoString("return function() return { guid = 'Player-1-ABC', level = 12 } end");
        ns["playedNow"] = script.DoString("return function() return 5000 end");
        script.Call(ns.Get("takePortraitNow"));
        script.DoString("for i = 1, 300 do if shots > 0 then break end frame(0.016) end");
        Assert.Equal(sent ? 1 : 0, script.Globals.Get("shots").Number);
        Assert.Single(said);
        Assert.Equal(sent, said[0].StartsWith("Taking a new picture", StringComparison.Ordinal));
    }

    // With the countdown on (Picture tab), the login picture is announced first: nothing is taken until
    // it runs out, and the check-in carries none meanwhile.
    [Theory]
    [InlineData("round")]
    [InlineData("clearhd")]
    public void With_the_countdown_the_picture_waits_for_it(string style)
    {
        var (script, ns) = CountdownScript(style);
        script.Call(ns.Get("sendPortrait"), true);
        script.DoString("snap = { kind = 'snapshot', id = 'snap', guid = 'Player-1-ABC' }");
        script.Call(ns.Get("sendLive"), script.Globals.Get("snap"));
        Assert.Equal("none", script.DoString("return snap.picture").String);
        script.DoString("for i = 1, 300 do frame(0.016) end");
        Assert.Equal(1, script.Globals.Get("counted").Number);
        Assert.Equal(0, script.Globals.Get("shots").Number);

        script.Call(ns.Get("sendPortrait"), true, DynValue.Nil, true); // it ran out
        script.DoString("for i = 1, 300 do if shots > 0 then break end frame(0.016) end");
        Assert.Equal(1, script.Globals.Get("shots").Number);
        Assert.Equal(1, script.Globals.Get("counted").Number);
    }

    // Without the app there's no picture, so no countdown to one either.
    [Fact]
    public void No_countdown_when_no_picture_would_go()
    {
        var (script, ns) = CountdownScript("clearhd");
        script.DoString("WoWCharacterTrackerDB.live = false");
        script.Call(ns.Get("sendPortrait"), true);
        Assert.Equal(0, script.Globals.Get("counted").Number);
    }

    // The login came in a fight: the check-in would carry the picture. With the countdown on it
    // carries none, and the countdown starts once the fight is over.
    [Fact]
    public void With_the_countdown_the_check_in_takes_no_picture_unannounced()
    {
        var (script, ns) = CountdownScript("round");
        script.DoString("inCombat = true");
        script.Call(ns.Get("sendPortrait"), true);
        script.DoString("snap = { kind = 'snapshot', id = 'snap', guid = 'Player-1-ABC' }");
        script.Call(ns.Get("sendLive"), script.Globals.Get("snap"));
        Assert.Equal("none", script.DoString("return snap.picture").String);
        script.DoString("wait(4)");
        Assert.Equal(0, script.Globals.Get("counted").Number);
        script.DoString("inCombat = false");
        script.Call(ns.Get("backAlive")); // PLAYER_REGEN_ENABLED
        script.DoString("wait(4)");
        Assert.Equal(1, script.Globals.Get("counted").Number);
    }

    // Not now: a picture the addon wanted is due at the next login even within its interval; one the
    // player asked for is only called off.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Not_now_leaves_the_login_picture_due(bool asked)
    {
        var (script, ns) = CountdownScript("clearhd");
        script.DoString("WoWCharacterTrackerDB.portraitEvery = { ['Player-1-ABC'] = 7 } WoWCharacterTrackerDB.portraitAt = { ['Player-1-ABC'] = time() - 86400 } WoWCharacterTrackerDB.portraitStyleAt = { ['Player-1-ABC'] = 'clearhd' }");
        script.Call(ns.Get("pictureNotNow"), asked);
        script.Call(ns.Get("loginPortrait"));
        Assert.Equal(asked ? 0 : 1, script.Globals.Get("counted").Number);
    }

    static (Script Script, Table Ns) CountdownScript(string style)
    {
        var (script, ns) = LiveScript();
        ns["say"] = (Action<string>)(_ => { });
        script.DoString($"WoWCharacterTrackerSettings.portraitStyle = '{style}' function UnitGUID() return 'Player-1-ABC' end counted = 0");
        ns["characterInfo"] = script.DoString("return function() return { guid = 'Player-1-ABC', level = 12 } end");
        ns["playedNow"] = script.DoString("return function() return 5000 end");
        ns["pictureCountdown"] = script.DoString("return function() return 5 end");
        ns["countDownToPicture"] = script.DoString("return function() counted = counted + 1 end");
        return (script, ns);
    }

    // Dead or a ghost, the game draws the spirit (a night elf's wisp), not the character: no picture
    // is taken then, the check-in carries none, and the one that was due goes once alive again.
    [Fact]
    public void No_picture_of_the_spirit_it_waits_until_alive()
    {
        var (script, ns) = LiveScript();
        var said = new List<string>();
        ns["say"] = (Action<string>)(line => said.Add(line));
        script.DoString("WoWCharacterTrackerSettings.portraitStyle = 'round' dead = true function UnitIsDeadOrGhost() return dead end");
        ns["characterInfo"] = script.DoString("return function() return { guid = 'Player-1-ABC', level = 12 } end");
        ns["playedNow"] = script.DoString("return function() return 5000 end");
        script.Call(ns.Get("sendPortrait"), true); // right after the loading screen
        script.DoString("for i = 1, 150 do frame(0.016) end wait(5)");
        Assert.Equal(0, script.Globals.Get("shots").Number);
        script.DoString("snap = { kind = 'snapshot', id = 'snap', guid = 'Player-1-ABC' }");
        script.Call(ns.Get("sendLive"), script.Globals.Get("snap"));
        Assert.Equal("none", script.DoString("return snap.picture").String);
        script.DoString("wait(10) for i = 1, 150 do frame(0.016) end wait(10)"); // the check-in's grid, without a picture
        script.DoString("shots = 0");
        script.Call(ns.Get("takePortraitNow"));
        Assert.StartsWith("Not while dead", said[^1], StringComparison.Ordinal);

        script.Call(ns.Get("backAlive")); // PLAYER_ALIVE on releasing: still a ghost
        script.DoString("wait(4) for i = 1, 150 do frame(0.016) end");
        Assert.Equal(0, script.Globals.Get("shots").Number);

        script.DoString("dead = false");
        script.Call(ns.Get("backAlive")); // PLAYER_UNGHOST
        script.DoString("wait(4) for i = 1, 150 do if shots > 0 then break end frame(0.016) end");
        Assert.Equal(1, script.Globals.Get("shots").Number);
        Assert.True(ns.Get("pictureAsked").Boolean); // still the one asked for, so chat doesn't say it was automatic
    }

    // A grid that carries the picture and is due while dead (the check-in waited out a fight that
    // ended in a death) waits for the character to be alive again; grids without one still go.
    [Fact]
    public void A_grid_with_the_picture_waits_while_dead()
    {
        var (script, ns) = LiveScript();
        script.DoString("WoWCharacterTrackerSettings.portraitStyle = 'round' dead = false function UnitIsDeadOrGhost() return dead end");
        ns["characterInfo"] = script.DoString("return function() return { guid = 'Player-1-ABC', level = 12 } end");
        ns["playedNow"] = script.DoString("return function() return 5000 end");
        script.DoString("snap = { kind = 'snapshot', id = 'snap', guid = 'Player-1-ABC' }");
        script.Call(ns.Get("sendLive"), script.Globals.Get("snap"));
        Assert.Equal("round", script.DoString("return snap.picture").String);
        script.DoString("dead = true");
        script.DoString("wait(10) for i = 1, 150 do frame(0.016) end");
        Assert.Equal(0, script.Globals.Get("shots").Number);

        script.DoString("dead = false");
        script.Call(ns.Get("backAlive"));
        script.DoString("for i = 1, 150 do if shots > 0 then break end frame(0.016) end");
        Assert.Equal(1, script.Globals.Get("shots").Number);
    }

    // Per character, the login picture can wait some days (portraitEvery): within them the login
    // takes none and the check-in carries none; after them, or without an interval, it goes.
    [Fact]
    public void The_login_picture_waits_for_its_characters_interval()
    {
        var (script, ns) = LiveScript();
        script.DoString("WoWCharacterTrackerSettings.portraitStyle = 'clearhd' function UnitGUID() return 'Player-1-ABC' end");
        ns["characterInfo"] = script.DoString("return function() return { guid = 'Player-1-ABC', level = 12 } end");
        ns["playedNow"] = script.DoString("return function() return 5000 end");
        script.DoString("WoWCharacterTrackerDB.portraitEvery = { ['Player-1-ABC'] = 7 } WoWCharacterTrackerDB.portraitAt = { ['Player-1-ABC'] = time() - 86400 } WoWCharacterTrackerDB.portraitStyleAt = { ['Player-1-ABC'] = 'clearhd' }");
        script.Call(ns.Get("loginPortrait"));
        script.DoString("for i = 1, 300 do if shots > 0 then break end frame(0.016) end");
        Assert.Equal(0, script.Globals.Get("shots").Number);
        script.DoString("snap = { kind = 'snapshot', id = 'snap', guid = 'Player-1-ABC' }");
        script.Call(ns.Get("sendLive"), script.Globals.Get("snap"));
        Assert.Equal("none", script.DoString("return snap.picture").String);

        script.DoString("WoWCharacterTrackerDB.portraitAt['Player-1-ABC'] = time() - 8 * 86400");
        script.Call(ns.Get("loginPortrait"));
        script.DoString("for i = 1, 300 do if shots > 0 then break end frame(0.016) end");
        Assert.Equal(1, script.Globals.Get("shots").Number);
    }

    // Within the interval, a picture kept from another style (Max HD picked since, or one from before
    // styles were remembered) is taken again at login; then it waits for the interval again.
    [Theory]
    [InlineData("'clearhd'")]
    [InlineData("nil")]
    public void The_login_picture_goes_within_the_interval_when_the_style_changed(string kept)
    {
        var (script, ns) = LiveScript();
        script.DoString("WoWCharacterTrackerSettings.portraitStyle = 'maxhd' function UnitGUID() return 'Player-1-ABC' end");
        ns["characterInfo"] = script.DoString("return function() return { guid = 'Player-1-ABC', level = 12 } end");
        ns["playedNow"] = script.DoString("return function() return 5000 end");
        script.DoString($"WoWCharacterTrackerDB.portraitEvery = {{ ['Player-1-ABC'] = 7 }} WoWCharacterTrackerDB.portraitAt = {{ ['Player-1-ABC'] = time() - 86400 }} WoWCharacterTrackerDB.portraitStyleAt = {{ ['Player-1-ABC'] = {kept} }}");
        script.Call(ns.Get("loginPortrait"));
        script.DoString("for i = 1, 300 do if shots > 0 then break end frame(0.016) end");
        Assert.Equal(1, script.Globals.Get("shots").Number);

        script.Call(ns.Get("portraitTaken"), "maxhd");
        Assert.Equal("maxhd", script.DoString("return WoWCharacterTrackerDB.portraitStyleAt['Player-1-ABC']").String);
        script.DoString("shots = 0");
        script.Call(ns.Get("loginPortrait"));
        script.DoString("for i = 1, 300 do if shots > 0 then break end frame(0.016) end");
        Assert.Equal(0, script.Globals.Get("shots").Number);
    }

    // Within the interval, a character the app has no picture of (a new PC, a cleared folder)
    // still takes it at login.
    [Fact]
    public void The_login_picture_goes_within_the_interval_when_the_app_has_none()
    {
        var (script, ns) = LiveScript();
        script.DoString("WoWCharacterTrackerSettings.portraitStyle = 'clearhd' function UnitGUID() return 'Player-1-ABC' end");
        ns["characterInfo"] = script.DoString("return function() return { guid = 'Player-1-ABC', level = 12 } end");
        ns["playedNow"] = script.DoString("return function() return 5000 end");
        ns["portraitSlot"] = script.DoString("return function() return nil end");
        script.DoString("WoWCharacterTrackerDB.portraitEvery = { ['Player-1-ABC'] = 7 } WoWCharacterTrackerDB.portraitAt = { ['Player-1-ABC'] = time() - 86400 } WoWCharacterTrackerDB.portraitStyleAt = { ['Player-1-ABC'] = 'clearhd' }");
        script.Call(ns.Get("loginPortrait"));
        script.DoString("for i = 1, 300 do if shots > 0 then break end frame(0.016) end");
        Assert.Equal(1, script.Globals.Get("shots").Number);
    }

    // The interval holds back only the No background picture: the Round one is small and goes
    // every login.
    [Fact]
    public void The_round_picture_goes_every_login_whatever_the_interval()
    {
        var (script, ns) = LiveScript();
        script.DoString("WoWCharacterTrackerSettings.portraitStyle = 'round' function UnitGUID() return 'Player-1-ABC' end");
        ns["characterInfo"] = script.DoString("return function() return { guid = 'Player-1-ABC', level = 12 } end");
        ns["playedNow"] = script.DoString("return function() return 5000 end");
        script.DoString("WoWCharacterTrackerDB.portraitEvery = { ['Player-1-ABC'] = -1 } WoWCharacterTrackerDB.portraitAt = { ['Player-1-ABC'] = time() - 86400 }");
        script.Call(ns.Get("loginPortrait"));
        script.DoString("for i = 1, 300 do if shots > 0 then break end frame(0.016) end");
        Assert.Equal(1, script.Globals.Get("shots").Number);
    }

    // Never: no picture at login and none with the check-in, even for a character the app has none
    // of. A new look, or new head or shoulders, says in chat how to take one (once in 10 minutes,
    // not before the check-in); /wct picture still takes it.
    [Fact]
    public void Never_takes_no_picture_and_says_how_when_the_look_changes()
    {
        var (script, ns) = LiveScript();
        var said = new List<string>();
        ns["say"] = (Action<string>)(line => said.Add(line));
        script.DoString("WoWCharacterTrackerSettings.portraitStyle = 'clearhd' function UnitGUID() return 'Player-1-ABC' end function UnitRace() return 'Night Elf', 'NightElf' end function UnitSex() return 3 end");
        ns["characterInfo"] = script.DoString("return function() return { guid = 'Player-1-ABC', level = 12 } end");
        ns["playedNow"] = script.DoString("return function() return 5000 end");
        ns["portraitSlot"] = script.DoString("return function() return nil end");
        script.Call(ns.Get("setPortraitEvery"), -1);
        Assert.Equal(-1, ns.Get("portraitEvery").Function.Call().Number);
        script.Call(ns.Get("lookChanged")); // gear put on at login: before the check-in
        Assert.Empty(said);
        script.Call(ns.Get("loginPortrait"));
        script.DoString("for i = 1, 300 do if shots > 0 then break end frame(0.016) end");
        Assert.Equal(0, script.Globals.Get("shots").Number);
        script.DoString("snap = { kind = 'snapshot', id = 'snap', guid = 'Player-1-ABC' }");
        ns["liveEvent"] = script.DoString("return function() return snap end");
        ns["playedNow"] = script.DoString("return function() return 5000 end");
        script.Call(ns.Get("checkIn"));
        Assert.Equal("none", script.DoString("return snap.picture").String);
        script.DoString("wait(10) for i = 1, 300 do frame(0.016) end wait(10)"); // the check-in's grid, without a picture

        script.Call(ns.Get("lookChanged"));
        script.Call(ns.Get("refreshPortrait"), true); // the barbershop, a moment later: no second line
        Assert.Single(said);
        Assert.Contains("/wct picture", said[0], StringComparison.Ordinal);
        script.DoString("wait(5) shots = 0");
        Assert.Equal(0, script.Globals.Get("shots").Number);
        script.DoString("now = now + 601");
        script.Call(ns.Get("lookChanged"));
        Assert.Equal(2, said.Count);
    }

    // A gnome: the portrait camera ended up inside the model (its hat, or its head), so by default
    // it stays further back. Other races get the game's portrait zoom.
    [Theory]
    [InlineData("Gnome", 0.8)]
    [InlineData("Mechagnome", 0.8)]
    [InlineData("Human", 0.85)]
    public void A_gnome_is_pictured_from_further_back(string race, double zoom)
    {
        var (script, ns) = LiveScript();
        script.DoString($"function UnitRace() return '{race}', '{race}' end function UnitGUID() return 'Player-1-ABC' end " +
            "m = { SetPortraitZoom = function(self, z) self.zoom = z end }");
        script.Call(ns.Get("aimPortrait"), script.Globals.Get("m"));
        Assert.Equal(zoom, script.DoString("return m.zoom").Number, 3);
    }

    // The How close slider (Settings > Picture): per character, kept between 0 and 1, and the default
    // isn't saved (a later change of default reaches it).
    [Fact]
    public void The_picture_zoom_is_saved_per_character()
    {
        var (script, ns) = LiveScript();
        script.DoString("me = 'Player-1-ABC' function UnitGUID() return me end function UnitRace() return 'Gnome', 'Gnome' end " +
            "m = { SetPortraitZoom = function(self, z) self.zoom = z end }");
        double Zoom() => ns.Get("portraitZoom").Function.Call().Number;
        script.Call(ns.Get("setPortraitZoom"), 0.65);
        Assert.Equal(0.65, Zoom(), 3);
        script.Call(ns.Get("aimPortrait"), script.Globals.Get("m"));
        Assert.Equal(0.65, script.DoString("return m.zoom").Number, 3);
        script.Call(ns.Get("setPortraitZoom"), -0.3);
        Assert.Equal(0.0, Zoom(), 3); // 0 is the whole body
        script.DoString("me = 'Player-1-DEF' function UnitRace() return 'Human', 'Human' end");
        Assert.Equal(0.85, Zoom(), 3); // another character: its own
        script.Call(ns.Get("setPortraitZoom"), 0.85);
        Assert.True(script.DoString("return WoWCharacterTrackerDB.portraitZoom['Player-1-DEF'] == nil").Boolean);
        script.DoString("me = 'Player-1-ABC' function UnitRace() return 'Gnome', 'Gnome' end");
        script.Call(ns.Get("setPortraitZoom"), DynValue.Nil);
        Assert.Equal(0.8, Zoom(), 3); // back to the default
    }

    // The Pose slider: which frame of the standing animation the picture holds, per character.
    [Fact]
    public void The_picture_pose_picks_the_frozen_frame()
    {
        var (script, ns) = LiveScript();
        script.DoString("function UnitGUID() return 'Player-1-ABC' end " +
            "m = { FreezeAnimation = function(self, a, v, f) self.frame = f end }");
        script.Call(ns.Get("posePortrait"), script.Globals.Get("m"));
        Assert.Equal(0, script.DoString("return m.frame").Number);
        script.Call(ns.Get("setPortraitPose"), 50);
        script.Call(ns.Get("posePortrait"), script.Globals.Get("m"));
        Assert.Equal(1500, script.DoString("return m.frame").Number);
        script.Call(ns.Get("setPortraitPose"), DynValue.Nil);
        Assert.True(script.DoString("return WoWCharacterTrackerDB.portraitPose['Player-1-ABC'] == nil").Boolean);
        // The Animation list: which one the pose is a moment of; an unknown id stays Stand.
        script.DoString("m = { FreezeAnimation = function(self, a, v, f) self.anim = a end }");
        script.Call(ns.Get("setPortraitAnim"), 67);
        script.Call(ns.Get("posePortrait"), script.Globals.Get("m"));
        Assert.Equal(67, script.DoString("return m.anim").Number);
        script.Call(ns.Get("setPortraitAnim"), 9999);
        script.Call(ns.Get("posePortrait"), script.Globals.Get("m"));
        Assert.Equal(0, script.DoString("return m.anim").Number);
    }

    // The Turn slider: which way the character faces, 50 straight at you (not saved), per character.
    [Fact]
    public void The_picture_turn_sets_the_rotation()
    {
        var (script, ns) = LiveScript();
        script.DoString("function UnitGUID() return 'Player-1-ABC' end " +
            "m = { SetRotation = function(self, r) self.r = r end }");
        script.Call(ns.Get("turnPortrait"), script.Globals.Get("m"));
        Assert.Equal(0, script.DoString("return m.r").Number, 3);
        script.Call(ns.Get("setPortraitTurn"), 100);
        script.Call(ns.Get("turnPortrait"), script.Globals.Get("m"));
        Assert.Equal(Math.PI, script.DoString("return m.r").Number, 3); // all the way round to its back
        script.Call(ns.Get("setPortraitTurn"), 50);
        Assert.True(script.DoString("return WoWCharacterTrackerDB.portraitTurn['Player-1-ABC'] == nil").Boolean);
    }

    // Home's card shows the game's close-up (the default zoom), not this character's.
    [Fact]
    public void Home_shows_the_default_close_up()
    {
        var (script, ns) = LiveScript();
        script.DoString("function UnitGUID() return 'Player-1-ABC' end m = { SetPortraitZoom = function(self, z) self.zoom = z end, SetRotation = function() end }");
        script.Call(ns.Get("setPortraitZoom"), 0.4);
        script.Call(ns.Get("framePortrait"), script.Globals.Get("m"));
        Assert.Equal(0.4, script.DoString("return m.zoom").Number, 3);
        script.Call(ns.Get("framePortrait"), script.Globals.Get("m"), true, true); // the Home card: this framing too
        Assert.Equal(0.4, script.DoString("return m.zoom").Number, 3);
        script.Call(ns.Get("setPortraitHomeStandard"), true); // unless standard is picked
        script.Call(ns.Get("framePortrait"), script.Globals.Get("m"), true, true);
        Assert.Equal(1, script.DoString("return m.zoom").Number);
    }

    // A drag's move goes to the model (preview, picture and Home alike), kept in reach.
    [Fact]
    public void A_close_up_move_goes_to_the_model()
    {
        var (script, ns) = LiveScript();
        script.DoString("function UnitGUID() return 'Player-1-ABC' end m = { SetPortraitZoom = function() end, SetRotation = function() end, SetPosition = function(self, x, y, z) self.y, self.z = y, z end }");
        script.Call(ns.Get("setPortraitMove"), 0.5, -9);
        script.Call(ns.Get("framePortrait"), script.Globals.Get("m"));
        Assert.Equal(0.5, script.DoString("return m.y").Number, 3);
        Assert.Equal(-1.5, script.DoString("return m.z").Number, 3);
        script.Call(ns.Get("framePortrait"), script.Globals.Get("m"), true, true); // Home: moved too
        Assert.Equal(0.5, script.DoString("return m.y").Number, 3);
        script.Call(ns.Get("setPortraitMove"), DynValue.Nil);
        Assert.True(script.DoString("return WoWCharacterTrackerDB.portraitMove['Player-1-ABC'] == nil").Boolean);
    }

    // Weapons follow the animation (out for Combat) until Sheathed / Melee / Ranged is picked.
    [Fact]
    public void Weapons_follow_the_animation_until_picked()
    {
        var (script, ns) = LiveScript();
        script.DoString("function UnitGUID() return 'Player-1-ABC' end");
        Assert.Equal("away", ns.Get("portraitWeapons").Function.Call().String);
        script.Call(ns.Get("setPortraitAnim"), 26);
        Assert.Equal("out", ns.Get("portraitWeapons").Function.Call().String);
        script.Call(ns.Get("setPortraitWeapons"), "away");
        Assert.Equal("away", ns.Get("portraitWeapons").Function.Call().String);
        script.Call(ns.Get("setPortraitWeapons"), DynValue.Nil);
        Assert.Equal("out", ns.Get("portraitWeapons").Function.Call().String);
    }

    // The picture and its preview are a DressUpModel (it can draw the weapons), with its camera made
    // custom before ours is set; a client without one that can gets the PlayerModel, Home always.
    [Fact]
    public void The_picture_model_is_one_that_can_draw_weapons()
    {
        var (script, ns) = LiveScript();
        script.DoString("""
            customs = 0
            function CreateFrame(kind)
              local m = { kind = kind, Hide = function() end }
              if kind == 'DressUpModel' and dressOk then
                m.SetSheathed = function(self, away) self.away = away end
                m.MakeCurrentCameraCustom = function() customs = customs + 1 end
                m.SetCameraPosition = function() end
              end
              return m
            end
            dressOk = true
            """);
        Assert.Equal("DressUpModel", script.Call(ns.Get("characterModel"), DynValue.Nil, true).Table.Get("kind").String);
        Assert.Equal("PlayerModel", script.Call(ns.Get("characterModel"), DynValue.Nil).Table.Get("kind").String); // Home
        script.DoString("dressOk = false");
        Assert.Equal("PlayerModel", script.Call(ns.Get("characterModel"), DynValue.Nil, true).Table.Get("kind").String);
        script.DoString("dressOk = true");
        var m = script.Call(ns.Get("characterModel"), DynValue.Nil, true);
        script.Globals["dm"] = m;
        script.DoString("dm.SetPortraitZoom = function() end");
        script.Call(ns.Get("aimPortrait"), m);
        Assert.True(script.DoString("return customs").Number >= 1);
    }

    // The picture waits for the character to stand still, but not on a flight path, which only stops
    // at the end.
    [Fact]
    public void A_flight_path_doesnt_hold_the_picture_back()
    {
        var (script, ns) = LiveScript();
        script.DoString("speed, taxi = 7, false function GetUnitSpeed() return speed end function UnitOnTaxi() return taxi end");
        Assert.True(ns.Get("isMoving").Function.Call().Boolean);
        script.DoString("taxi = true");
        Assert.False(ns.Get("isMoving").Function.Call().Boolean);
    }

    // The Animation list: every id once, and the first ones kept (saved picks stay valid).
    [Fact]
    public void The_animation_list_keeps_its_ids()
    {
        var (script, ns) = LiveScript();
        var ids = new List<double>();
        foreach (var a in ns.Get("PORTRAIT_ANIMS").Table.Values) ids.Add(a.Table.Get(1).Number);
        Assert.Equal(ids.Count, ids.Distinct().Count());
        foreach (var id in new double[] { 0, 26, 17, 60, 66, 67, 68, 69, 70, 74, 75, 82, 84, 113 }) Assert.Contains(id, ids);
        Assert.True(ids.Count >= 40);
    }

    // Ranged: the bow, gun or wand in hand, put there by trying it on in the hand it's held in (a bow
    // in the left), once per load; the ranged animations pick it until weapons are picked, and
    // without a ranged weapon it's melee.
    [Fact]
    public void A_ranged_weapon_goes_in_hand()
    {
        var (script, ns) = LiveScript();
        script.DoString("""
            function UnitGUID() return 'Player-1-ABC' end
            ranged = 'item:gun'
            function GetInventoryItemLink(_, slot) if slot == 18 then return ranged end end
            function GetItemInfoInstant(link) return 1, nil, nil, nil, nil, 2, link == 'item:bow' and 2 or 3 end
            tries, undressed = {}, {}
            m = { dressUp = true,
              SetSheathed = function(self, away) self.away = away end,
              UndressSlot = function(_, slot) table.insert(undressed, slot) end,
              TryOn = function(_, link, hand) table.insert(tries, link .. '@' .. hand) end }
            """);
        Assert.Equal("away", script.Call(ns.Get("portraitWeapons")).String);
        script.Call(ns.Get("setPortraitAnim"), 48); // Combat gun
        Assert.Equal("ranged", script.Call(ns.Get("portraitWeapons")).String);
        script.Call(ns.Get("dressWeapons"), script.Globals.Get("m"));
        Assert.Equal(0, script.DoString("return #tries").Number); // not before the character has loaded
        script.DoString("m.unitLoaded = true");
        script.Call(ns.Get("dressWeapons"), script.Globals.Get("m"));
        script.Call(ns.Get("dressWeapons"), script.Globals.Get("m")); // once per load
        Assert.False(script.DoString("return m.away").Boolean);
        Assert.Equal("item:gun@MAINHANDSLOT", script.DoString("return table.concat(tries, ',')").String);
        Assert.Equal("16,17,18", script.DoString("return table.concat(undressed, ',')").String);
        script.DoString("ranged = 'item:bow' m.rangedOn = nil tries = {}");
        script.Call(ns.Get("dressWeapons"), script.Globals.Get("m"));
        Assert.Equal("item:bow@SECONDARYHANDSLOT", script.DoString("return table.concat(tries, ',')").String);
        script.DoString("ranged = nil");
        Assert.Equal("out", script.Call(ns.Get("portraitWeapons")).String); // nothing ranged: melee
        script.Call(ns.Get("setPortraitWeapons"), "away");
        Assert.Equal("away", script.Call(ns.Get("portraitWeapons")).String);
    }

    // "Same for all characters": one interval for every character, starting from this one's.
    [Fact]
    public void The_interval_can_be_the_same_for_all_characters()
    {
        var (script, ns) = LiveScript();
        script.DoString("me = 'Player-1-ABC' function UnitGUID() return me end");
        script.Call(ns.Get("setPortraitEvery"), 7);
        script.Call(ns.Get("setPortraitEveryShared"), true);
        script.DoString("me = 'Player-1-DEF'");
        Assert.Equal(7, ns.Get("portraitEvery").Function.Call().Number);
        script.Call(ns.Get("setPortraitEvery"), 30);
        script.DoString("me = 'Player-1-ABC'");
        Assert.Equal(30, ns.Get("portraitEvery").Function.Call().Number);
        script.Call(ns.Get("setPortraitEveryShared"), false); // back to each its own
        Assert.Equal(7, ns.Get("portraitEvery").Function.Call().Number);
    }

    // The check-in's portrait is the app's picture until the next login, so a new look mid-session
    // sends it again: a changed sex or race, or anything the barbershop applied. Zoning and the like
    // (the same look) don't, and before the check-in there's nothing to send.
    [Fact]
    public void A_new_look_sends_the_portrait_again()
    {
        var (script, ns) = LiveScript();
        script.DoString("""
            sex = 3
            function UnitSex() return sex end
            function UnitRace() return 'Blood Elf', 'BloodElf' end
            function UnitGUID() return 'Player-1-ABC' end
            sent = {}
            """);
        ns["characterInfo"] = script.DoString("return function() return { guid = 'Player-1-ABC', sex = sex == 2 and 'male' or 'female' } end");
        ns["playedNow"] = script.DoString("return function() return 5000 end");
        ns["sendLive"] = script.DoString("return function(e) table.insert(sent, e.kind) end");
        int Sent() => (int)script.DoString("return #sent").Number;
        DynValue Refresh(bool applied) => script.Call(ns.Get("refreshPortrait"), applied);

        script.DoString("sex = 2");
        Refresh(false);
        script.DoString("wait(4)");
        Assert.Equal(0, Sent()); // the check-in still to come takes it

        script.Call(ns.Get("checkIn"));
        Assert.Equal(1, Sent());
        Refresh(false);
        script.DoString("wait(4)");
        Assert.Equal(1, Sent()); // same look: zoning, a shapeshift

        script.DoString("sex = 3");
        Refresh(false); Refresh(false); // the portrait updates more than once
        script.DoString("wait(4)");
        Assert.Equal(2, Sent());
        Assert.Equal("portrait", script.DoString("return sent[2]").String);

        Refresh(true); // the barbershop: a new face, the same sex
        script.DoString("wait(4)");
        Assert.Equal(3, Sent());
    }

    // Each grid is a screenshot, which holds the game for a moment, so events a few seconds apart
    // (a boss, then its loot) go out as one grid a moment after the last.
    [Fact]
    public void Live_events_close_together_go_in_one_grid()
    {
        var (script, ns) = LiveScript();
        SendLive(script, ns, "boss");
        script.DoString("wait(2)");
        SendLive(script, ns, "loot");
        script.DoString("wait(2.5) frame()");
        Assert.Equal(0, script.Globals.Get("shots").Number); // still waiting: the loot was 2.5 s ago

        script.DoString("wait(1) frame()");
        Assert.Equal(1, script.Globals.Get("shots").Number);
    }

    // Loot right after a boss kill uses the boss's picture (still on its way, or taken a moment
    // ago), so a kill and its drops are one screenshot. Every event is still marked as having one,
    // so the app looks for it. Loot later on, and anything that isn't loot, gets its own.
    [Fact]
    public void Loot_right_after_a_boss_shares_its_screenshot()
    {
        var (script, ns) = LiveScript();
        script.DoString("""
            WoWCharacterTrackerDB.live = false -- no grids: only the events' own screenshots count here
            WoWCharacterTrackerSettings.screenshot = { boss = true, loot = true, level = true }
            """);
        ns["postRules"] = script.DoString("return function() return nil end"); // everything gets posted
        void Add(string kind) => script.Call(ns.Get("addEvent"), script.DoString($"return {{ kind = '{kind}', id = 'x{kind}', level = 12 }}"));
        double Shots() => script.Globals.Get("shots").Number;

        Add("boss");
        script.DoString("wait(0.5)");
        Add("loot"); // the boss's shot is still waiting
        script.DoString("wait(1.2) frame()");
        Assert.Equal(1, Shots());
        Add("loot"); // the boss's shot was just taken
        script.Call(ns.Get("onScreenshotEvent"), true);
        script.DoString("wait(3) frame()");
        Assert.Equal(1, Shots());

        Add("loot"); // seconds later: its own
        script.DoString("wait(0.5) frame()");
        Assert.Equal(2, Shots());
        script.Call(ns.Get("onScreenshotEvent"), true);

        Add("level"); // not loot: its own, even right after a shot
        script.DoString("wait(2.5) frame()");
        Assert.Equal(3, Shots());

        Assert.Equal(5, script.DoString("local n = 0 for _, e in ipairs(WoWCharacterTrackerDB.events) do if e.shot then n = n + 1 end end return n").Number);
    }

    // A steady stream of events (looting a pile of blues) still goes out, at most 10 s after the first.
    [Fact]
    public void A_steady_stream_of_events_goes_out_within_ten_seconds()
    {
        var (script, ns) = LiveScript();
        for (var i = 0; i < 6; i++)
        {
            SendLive(script, ns, "loot");
            script.DoString("wait(2) frame()");
        }
        Assert.Equal(1, script.Globals.Get("shots").Number);
    }

    // Events during a fight wait for its end (no grids in combat) and then all go in one grid.
    [Fact]
    public void Events_in_a_fight_go_out_together_after_it()
    {
        var (script, ns) = LiveScript();
        script.DoString("inCombat = true");
        SendLive(script, ns, "boss");
        script.DoString("wait(30) frame()");
        SendLive(script, ns, "loot");
        script.DoString("wait(30) frame()");
        Assert.Equal(0, script.Globals.Get("shots").Number);

        script.DoString("inCombat = false");
        script.Call(ns.Get("flushLive")); // PLAYER_REGEN_ENABLED
        script.DoString("frame()");
        Assert.Equal(1, script.Globals.Get("shots").Number);
    }

    // The shot log says how long the frame with the screenshot took (the hitch a player feels),
    // whether the game's answer comes before that next frame or after it.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_shot_log_has_the_screenshots_frame_time(bool answerFirst)
    {
        var (script, ns) = LiveScript();
        SendLive(script, ns, "loot");
        script.DoString("wait(3) frame()"); // the shot
        if (answerFirst) script.Call(ns.Get("onScreenshotEvent"), true);
        script.DoString("frame(0.28)"); // the frame it held
        if (!answerFirst) script.Call(ns.Get("onScreenshotEvent"), true);
        Assert.Equal("12:00:00 grid loot ok frame 280ms", script.DoString("return WoWCharacterTrackerDB.shotLog[1]").String);
        Assert.Equal(1, script.DoString("return #WoWCharacterTrackerDB.shotLog").Number);
    }

    // A data grid the game didn't take (it said it failed, or never answered) is taken once more:
    // its events would otherwise only reach the app with the next /reload. Only once, though.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_failed_data_grid_is_taken_again_once(bool gameSaysFailed)
    {
        var (script, ns) = LiveScript();
        SendLive(script, ns, "level");
        script.DoString("wait(3) frame() frame()"); // the shot
        Assert.Equal(1, script.Globals.Get("shots").Number);
        if (gameSaysFailed) script.Call(ns.Get("onScreenshotEvent"), false);
        else script.DoString("wait(6)"); // no answer at all

        script.DoString("wait(2) frame() frame()");
        Assert.Equal(2, script.Globals.Get("shots").Number); // the retry
        if (gameSaysFailed) script.Call(ns.Get("onScreenshotEvent"), false);
        script.DoString("wait(10) frame() frame()");
        Assert.Equal(2, script.Globals.Get("shots").Number); // and no more
        Assert.Equal("12:00:00 grid level FAILED frame 16ms", script.DoString("return WoWCharacterTrackerDB.shotLog[1]").String);
        Assert.Equal("12:00:00 grid level FAILED (retry) frame 16ms", script.DoString("return WoWCharacterTrackerDB.shotLog[2]").String);
    }

    // A grid holds about 3.8 KB: a batch that would outgrow it goes as it is.
    [Fact]
    public void A_batch_too_big_for_one_grid_goes_as_two()
    {
        var (script, ns) = LiveScript();
        var big = new string('a', 2000);
        script.Call(ns.Get("sendLive"), script.DoString($"return {{ kind = 'loot', id = 'a', item = '{big}' }}"));
        script.Call(ns.Get("sendLive"), script.DoString($"return {{ kind = 'loot', id = 'b', item = '{big}' }}"));
        script.DoString("frame()"); // the first, right away
        Assert.Equal(1, script.Globals.Get("shots").Number);

        script.Call(ns.Get("onScreenshotEvent"), true);
        script.DoString("wait(4) frame()");
        Assert.Equal(2, script.Globals.Get("shots").Number);
    }

    // A fight can start between a grid shot and the game's answer. The player's screenshot settings
    // only come back once it's over: no CVar changes in combat.
    [Fact]
    public void A_grid_shot_ending_in_combat_restores_the_settings_after_it()
    {
        var (script, ns) = LiveScript();
        string Cvars() => script.DoString("return table.concat(cvars, ',')").String;

        SendLive(script, ns, "level");
        script.DoString("wait(3) frame()"); // the batch is due, the next frame: the shot
        Assert.Equal(1, script.Globals.Get("shots").Number);
        Assert.Equal("screenshotFormat=jpeg,screenshotQuality=3", Cvars());

        script.DoString("inCombat = true");
        script.Call(ns.Get("onScreenshotEvent"), true);
        script.Call(ns.Get("processShots"));
        Assert.Equal("screenshotFormat=jpeg,screenshotQuality=3", Cvars());

        script.DoString("inCombat = false");
        script.Call(ns.Get("processShots")); // PLAYER_REGEN_ENABLED
        Assert.Equal("screenshotFormat=jpeg,screenshotQuality=3,screenshotFormat=png,screenshotQuality=10", Cvars());
    }

    // A /reload in that fight: the player's settings were saved, and are put back at the next login.
    [Theory]
    [InlineData(false)]
    [InlineData(true)] // logged in while still in the fight
    public void Settings_left_by_a_reload_in_combat_come_back_at_login(bool stillFighting)
    {
        var (script, ns) = LiveScript();
        SendLive(script, ns, "level");
        script.DoString("wait(3) frame() inCombat = true");
        script.Call(ns.Get("onScreenshotEvent"), true);
        var saved = script.DoString("return WoWCharacterTrackerDB.shotCVars").Table;
        Assert.Equal(("png", "10"), (saved.Get("format").String, saved.Get("quality").String));

        var (after, next) = LiveScript();
        after.DoString($"WoWCharacterTrackerDB.shotCVars = {{ format = 'png', quality = '10' }} inCombat = {(stillFighting ? "true" : "false")}");
        string Cvars() => after.DoString("return table.concat(cvars, ',')").String;
        after.Call(next.Get("loadShotSettings"));
        if (stillFighting)
        {
            Assert.Equal("", Cvars());
            after.DoString("inCombat = false");
            after.Call(next.Get("processShots"));
        }
        Assert.Equal("screenshotFormat=png,screenshotQuality=10", Cvars());
        Assert.True(after.DoString("return WoWCharacterTrackerDB.shotCVars").IsNil());
    }

    // Loads Events.lua after the test's own Lua setup; recorded collects what it records.
    static (Script Script, Table Ns, List<Table> Recorded) LoadEvents(string setup)
    {
        var script = new Script();
        script.DoString("LOOT_ITEM_SELF = 'You receive loot: %s'\nfunction time() return now or 5000 end\n" + setup);
        var ns = new Table(script);
        var recorded = new List<Table>();
        ns["say"] = (Action<string>)(_ => { });
        foreach (var file in new[] { "Shared.lua", "Events.lua" })
            script.Call(script.LoadString(File.ReadAllText(AddonFile(file))), "WoWCharacterTracker", ns);
        ns["characterInfo"] = (Func<Table>)(() => script.DoString("return { guid = 'Player-1', level = 50 }").Table);
        ns["addEvent"] = (Action<Table>)recorded.Add;
        return (script, ns, recorded);
    }

    // The party's specs are inspected one at a time: an answer stops that member's 2 s timeout, so the
    // queue moves on once, 1.5 s later; an answer about someone else (the player inspecting by hand)
    // neither counts for the queued member nor moves the queue.
    [Fact]
    public void Party_inspects_go_one_at_a_time_and_only_take_their_own_answer()
    {
        var (script, ns, _) = LoadEvents(FakeTimers + "\n" + """
            asked = {}
            function IsInGroup() return true end
            function IsInRaid() return false end
            function UnitExists(u) return u == 'party1' or u == 'party2' or u == 'party3' end
            function CanInspect() return true end
            function NotifyInspect(u) table.insert(asked, u) end
            function UnitGUID(u) return 'Player-1-' .. u end
            function UnitName(u) return 'Member ' .. u end
            """);
        string Asked() => script.DoString("return table.concat(asked, ',')").String;
        ns["doing"] = (Action<string>)(_ => { });

        script.Call(ns.Get("inspectGroup"));
        script.DoString("runTimers(1001)");
        script.Call(ns.Get("onInspectReady"), "Player-1-party1"); // answered after 1 s
        script.DoString("runTimers(1002.4)");
        Assert.Equal("party1", Asked()); // party1's timeout didn't move on
        script.DoString("runTimers(1002.5)");
        Assert.Equal("party1,party2", Asked());

        script.Call(ns.Get("onInspectReady"), "Player-1-target"); // the player's own inspect
        script.DoString("runTimers(1004.4)");
        Assert.Equal("party1,party2", Asked());
        script.DoString("runTimers(1004.5)"); // party2's own timeout
        Assert.Equal("party1,party2,party3", Asked());
    }

    // Forever's links name the quality ("|cnIQ4:") and a new drop isn't known to the game yet: it gets
    // a second look, and without an answer the quality comes from the link.
    [Fact]
    public void A_new_drop_on_forever_is_kept_with_the_quality_from_its_link()
    {
        var (script, ns, recorded) = LoadEvents("""
            function GetItemInfo() return nil end
            timers = {}
            C_Timer = { After = function(_, fn) table.insert(timers, fn) end }
            """);

        script.Call(ns.Get("recordLoot"), "You receive loot: |cnIQ4:|Hitem:17069::::::::|h[Sul'thraze]|h|r");
        Assert.Empty(recorded);
        script.DoString("timers[1]()");

        Assert.Equal(4, Assert.Single(recorded).Get("quality").Number);
    }

    // During a boss fight the client hands addons secret text, which can't be used at all.
    [Fact]
    public void Secret_chat_text_is_skipped()
    {
        var (script, ns, recorded) = LoadEvents("function issecretvalue() return true end");
        script.Call(ns.Get("recordLoot"), "You receive loot: |cnIQ4:|Hitem:17069::::::::|h[Sul'thraze]|h|r");
        Assert.Empty(recorded);
    }

    const string HardcoreDeath = """
        function GetMoney() return 7 end
        C_Timer = { After = function(_, fn) fn() end }
        """;

    static Table[] Die(string setup, int times = 1)
    {
        var (script, ns, recorded) = LoadEvents(HardcoreDeath + "\n" + setup);
        ns["isHardcore"] = (Func<bool>)(() => true);
        ns["playedNow"] = (Func<int>)(() => 100);
        ns["saveSnapshot"] = (Action)(() => { });
        for (var i = 0; i < times; i++) script.Call(ns.Get("recordDeath"));
        return [.. recorded];
    }

    [Fact]
    public void A_death_names_the_last_attacker_from_the_recap() =>
        Assert.Equal("Clattering Scorpid", Assert.Single(Die("""
            function DeathRecap_HasEvents() return true end
            function DeathRecap_GetEvents() return { { sourceName = 'Young Wolf' }, { sourceName = 'Clattering Scorpid' } } end
            """)).Get("killer").String);

    [Fact]
    public void A_death_to_the_world_says_what_it_was() =>
        Assert.Equal("Falling", Assert.Single(Die("""
            function DeathRecap_HasEvents() return true end
            function DeathRecap_GetEvents() return { { environmentalType = 'FALLING' } } end
            """)).Get("killer").String);

    [Fact]
    public void A_death_without_a_recap_still_counts() =>
        Assert.True(Assert.Single(Die("")).Get("killer").IsNil());

    [Fact]
    public void One_death_firing_twice_is_one_death() => Assert.Single(Die("", times: 2));

    [Fact]
    public void Feign_death_is_no_death() => Assert.Empty(Die("function UnitIsFeignDeath() return true end"));

    // Not hardcore, without the app: a death is a moment only while a guild member's app may post it.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_death_without_the_app_is_kept_for_the_guild(bool guildPosts)
    {
        var (script, ns, recorded) = LoadEvents(HardcoreDeath);
        ns["isHardcore"] = (Func<bool>)(() => false);
        ns["postRules"] = (Func<DynValue>)(() => DynValue.Nil);
        ns["guildPosts"] = new Table(script) { ["on"] = (Func<bool>)(() => guildPosts) };
        script.Call(ns.Get("recordDeath"));
        Assert.Equal(guildPosts ? ["died"] : [], recorded.Select(e => e.Get("kind").String));
    }

    [Fact]
    public void A_death_line_names_the_killer() =>
        Assert.Equal(["GUILD: Fell at level 34 to Hogger. Rest in peace."],
            Announce("{ announce = { guild = true, kinds = { death = true } } }", "{ kind = 'death', level = 34, killer = 'Hogger' }"));

    // Loot that isn't a weapon (class 2) or armor (4) is marked, so a legendary one isn't always
    // posted. An unknown class counts as gear.
    [Theory]
    [InlineData("2", false)]
    [InlineData("4", false)]
    [InlineData("7", true)]
    [InlineData("nil", false)]
    public void Looted_items_that_cant_be_worn_are_marked(string classId, bool mat)
    {
        var script = new Script();
        script.DoString($$"""
            LOOT_ITEM_SELF = "You receive loot: %s."
            function time() return 5000 end
            function GetItemInfo(link) return 'Elementium Bar', link, 5 end
            function GetItemInfoInstant(link) return 17771, 'x', 'y', 'z', 'i', {{classId}}, 0 end
            """);
        var ns = new Table(script);
        var recorded = new List<Table>();
        ns["say"] = (Action<string>)(_ => { });
        foreach (var file in new[] { "Shared.lua", "Events.lua" })
            script.Call(script.LoadString(File.ReadAllText(AddonFile(file))), "WoWCharacterTracker", ns);
        ns["characterInfo"] = (Func<Table>)(() => script.DoString("return { guid = 'Player-1', level = 50 }").Table);
        ns["addEvent"] = (Action<Table>)recorded.Add;

        script.Call(ns.Get("recordLoot"), "You receive loot: |cffff8000|Hitem:17771::::::::50:::::|h[Elementium Bar]|h|r.");

        Assert.Equal(mat, Assert.Single(recorded).Get("mat").CastToBool());
    }

    // Rare and epic crafting materials (Trade Goods 7, Reagent 5) aren't moments; rare and epic gear are.
    [Theory]
    [InlineData(3, "7", false)]
    [InlineData(3, "5", false)]
    [InlineData(3, "4", true)]
    [InlineData(4, "7", false)] // Nexus Crystal
    [InlineData(4, "5", false)]
    [InlineData(4, "2", true)]
    [InlineData(4, "15", true)] // not a crafting material
    public void Rare_reagents_are_not_recorded(int quality, string classId, bool kept)
    {
        var script = new Script();
        script.DoString($$"""
            LOOT_ITEM_SELF = "You receive loot: %s."
            function time() return 5000 end
            function GetItemInfo(link) return 'Thing', link, {{quality}} end
            function GetItemInfoInstant(link) return 12360, 'x', 'y', 'z', 'i', {{classId}}, 0 end
            """);
        var ns = new Table(script);
        var recorded = new List<Table>();
        ns["say"] = (Action<string>)(_ => { });
        foreach (var file in new[] { "Shared.lua", "Events.lua" })
            script.Call(script.LoadString(File.ReadAllText(AddonFile(file))), "WoWCharacterTracker", ns);
        ns["characterInfo"] = (Func<Table>)(() => script.DoString("return { guid = 'Player-1', level = 50 }").Table);
        ns["addEvent"] = (Action<Table>)recorded.Add;

        script.Call(ns.Get("recordLoot"), "You receive loot: |cff0070dd|Hitem:12360::::::::50:::::|h[Thing]|h|r.");

        Assert.Equal(kept ? 1 : 0, recorded.Count);
    }

    // Retail is told by the interface number, not by C_MythicPlus: Forever (16001) has that API too,
    // and must still record end boss kills; Retail (120105) records key runs instead.
    [Theory]
    [InlineData(16001, true)]
    [InlineData(120105, false)]
    public void End_boss_kills_are_recorded_on_forever_but_not_on_retail(int interfaceNumber, bool recorded)
    {
        var script = new Script();
        script.DoString($$"""
            function time() return 5000 end
            function GetBuildInfo() return "x", "1", "Oct 1 2026", {{interfaceNumber}} end
            C_MythicPlus = { GetOwnedKeystoneChallengeMapID = function() return nil end }
            """);
        var ns = new Table(script);
        var events = new List<Table>();
        ns["say"] = (Action<string>)(_ => { });
        ns["recentBosses"] = new Table(script);
        foreach (var file in new[] { "Shared.lua", "Character.lua", "Events.lua" })
            script.Call(script.LoadString(File.ReadAllText(AddonFile(file))), "WoWCharacterTracker", ns);
        ns["characterInfo"] = (Func<Table>)(() => script.DoString("return { guid = 'Player-1', level = 20 }").Table);
        ns["addEvent"] = (Action<Table>)events.Add;

        script.Call(ns.Get("recordBoss"), "Edwin VanCleef");

        Assert.Equal(!recorded, ns.Get("IS_RETAIL").Boolean);
        if (!recorded) { Assert.Empty(events); return; }
        var e = Assert.Single(events);
        Assert.Equal("boss", e.Get("kind").String);
        Assert.Equal("The Deadmines", e.Get("instance").String);
    }

    // The stream's DUNGEON COMPLETE! tells a dungeon from a raid by the zone type the kill is recorded with.
    [Theory]
    [InlineData("party", "dungeon")]
    [InlineData("raid", "raid")]
    public void End_boss_kills_carry_the_zone_type(string instanceType, string zoneType)
    {
        var script = new Script();
        script.DoString($$"""
            function time() return 5000 end
            function GetBuildInfo() return "x", "1", "Oct 1 2026", 16001 end
            function IsInInstance() return true, "{{instanceType}}" end
            function UnitGUID() return "Player-1" end
            """);
        var ns = new Table(script);
        var events = new List<Table>();
        ns["say"] = (Action<string>)(_ => { });
        ns["recentBosses"] = new Table(script);
        foreach (var file in new[] { "Shared.lua", "Character.lua", "Events.lua" })
            script.Call(script.LoadString(File.ReadAllText(AddonFile(file))), "WoWCharacterTracker", ns);
        ns["addEvent"] = (Action<Table>)events.Add;

        script.Call(ns.Get("recordBoss"), "Edwin VanCleef");

        Assert.Equal(zoneType, Assert.Single(events).Get("zoneType").String);
    }

    // In a raid every boss kill is a moment (Highlights, friends, the post), the ones before the last
    // marked midBoss; in a dungeon a boss before the end boss still isn't one.
    [Theory]
    [InlineData("raid", "Chillhowl", true, true)]
    [InlineData("raid", "Sonya Darkhallow", true, false)]
    [InlineData("party", "Rhahk'Zor", false, false)]
    public void Every_raid_boss_is_a_moment(string instanceType, string boss, bool recorded, bool midBoss)
    {
        var script = new Script();
        script.DoString($$"""
            function time() return 5000 end
            function GetBuildInfo() return "x", "1", "Oct 1 2026", 16001 end
            function IsInInstance() return true, "{{instanceType}}" end
            function UnitGUID() return "Player-1" end
            """);
        var ns = new Table(script);
        var events = new List<Table>();
        var said = new List<string>();
        ns["say"] = (Action<string>)said.Add;
        ns["recentBosses"] = new Table(script);
        foreach (var file in new[] { "Shared.lua", "Character.lua", "Events.lua" })
            script.Call(script.LoadString(File.ReadAllText(AddonFile(file))), "WoWCharacterTracker", ns);
        ns["addEvent"] = (Action<Table>)events.Add;
        ns["offerAsk"] = (Action<Table>)(_ => { });

        script.Call(ns.Get("recordBoss"), boss);

        if (!recorded) { Assert.Empty(events); return; }
        var e = Assert.Single(events);
        Assert.Equal("boss", e.Get("kind").String);
        Assert.Equal(boss, e.Get("boss").String);
        Assert.Equal(midBoss, e.Get("midBoss").Boolean);
        Assert.Equal(midBoss ? $"Raid boss down: {boss}." : $"End boss down: {boss}.", Assert.Single(said));
    }

    [Fact]
    public void Nothing_for_losses_kinds_left_out_or_no_channel()
    {
        Assert.Empty(Announce(GuildOnly, "{ kind = 'duel', opponent = 'Grimtusk', lost = true }"));
        Assert.Empty(Announce(GuildOnly, "{ kind = 'mount', mount = 'Swift Palomino' }"));
        Assert.Empty(Announce("{ announce = { guild = false, party = false, kinds = { level = true } } }", "{ kind = 'level', level = 5 }"));
        Assert.Empty(Announce("{ }", "{ kind = 'level', level = 5 }")); // Settings.lua from an older app
    }

    // /wct note: the note comes from the Settings.lua the app writes (quotes, new lines and "|" kept
    // as text), the box remembers open/locked, and a locked box lets clicks through.
    [Fact]
    public void The_note_box_shows_the_characters_note_from_the_apps_settings()
    {
        var dir = Path.Combine(Path.GetTempPath(), "wct-note-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(dir, "Interface", "AddOns", "WoWCharacterTracker"));
        try
        {
            GameNote[] notes = [new("Player-1", "Farm \"Sul'thraze\"\nthen | the bank", 1000), new("Player-2", "Other", 1000)];
            WoWCharacterTracker.Services.AddonInstaller.WriteSettings(dir, new FlavorSettings(), notes);
            var script = new Script();
            script.DoString(File.ReadAllText(Path.Combine(dir, "Interface", "AddOns", "WoWCharacterTracker", "Settings.lua")));
            script.DoString("""
                WoWCharacterTrackerDB = {}
                function UnitGUID() return "Player-1" end
                function UnitName() return "Ronnie" end
                UIParent = {}
                -- Any frame method does nothing, except the ones the box reads back.
                local function widget()
                  local w = { shown = false }
                  return setmetatable(w, { __index = function(_, k)
                    if k:sub(1, 1) == k:sub(1, 1):lower() then return nil end -- fields, not methods
                    if k == "Show" then return function(s) s.shown = true end end
                    if k == "Hide" then return function(s) s.shown = false end end
                    if k == "IsShown" then return function(s) return s.shown end end
                    if k == "SetText" then return function(s, t) s.text = t end end
                    if k == "EnableMouse" then return function(s, on) s.mouse = on end end
                    if k == "SetColorTexture" then return function(s, r, g, b, a) s.alpha = a end end
                    if k == "GetStringHeight" then return function() return 40 end end
                    if k == "IsMouseOver" then return function() return mouseOver end end
                    if k == "SetShown" then return function(s, on) s.shown = on end end
                    if k == "SetScript" then return function(s, ev, f) rawset(s, "on" .. ev, f) end end
                    if k == "CreateTexture" or k == "CreateFontString" then return function() return widget() end end
                    return function() end
                  end })
                end
                local frames = {}
                function CreateFrame() local f = widget(); frames[#frames + 1] = f; return f end
                -- The box is the first frame, its X the second.
                function WoWCharacterTrackerNoteBoxButtonsShown() return frames[2].shown end
                function WoWCharacterTrackerNoteBoxTick() frames[1].onOnUpdate(frames[1], 1) end
                """);
            var ns = new Table(script);
            ns["say"] = (Action<string>)(_ => { });
            foreach (var file in new[] { "Shared.lua", "NoteBox.lua" })
                script.Call(script.LoadString(File.ReadAllText(AddonFile(file))), "WoWCharacterTracker", ns);

            script.Call(ns.Get("toggleNoteBox"));
            // Buttons hidden until the mouse is over the box, or always shown with the option off.
            Assert.False(script.DoString("return WoWCharacterTrackerNoteBoxButtonsShown()").Boolean);
            script.DoString("mouseOver = true");
            script.DoString("WoWCharacterTrackerNoteBoxTick()");
            Assert.True(script.DoString("return WoWCharacterTrackerNoteBoxButtonsShown()").Boolean);
            script.DoString("mouseOver = false");
            script.Call(ns.Get("setNoteButtonsOnHover"), false);
            Assert.True(script.DoString("return WoWCharacterTrackerNoteBoxButtonsShown()").Boolean);
            Assert.Equal("Farm \"Sul'thraze\"\nthen || the bank", script.Call(ns.Get("currentNote")).String);

            // Edited in game later: that one wins, until the app writes a newer one.
            script.DoString("function time() return 2000 end");
            script.Call(ns.Get("saveNote"), "Edited in game");
            Assert.Equal("Edited in game", script.Call(ns.Get("currentNote")).String);
            script.DoString("WoWCharacterTrackerSettings.notes['Player-1'] = { text = 'From the app', at = 3000 }");
            Assert.Equal("From the app", script.Call(ns.Get("currentNote")).String);
            Assert.True(script.DoString("return WoWCharacterTrackerDB.noteBox.shown").Boolean);

            script.Call(ns.Get("lockNoteBox"), true);
            Assert.True(script.DoString("return WoWCharacterTrackerDB.noteBox.locked").Boolean);
            Assert.Equal(0.6, script.Call(ns.Get("noteAlpha")).Number); // until set in the options
            script.Call(ns.Get("setNoteAlpha"), 0.25);
            Assert.Equal(0.25, script.DoString("return WoWCharacterTrackerDB.noteBox.alpha").Number);

            script.Call(ns.Get("toggleNoteBox"));
            Assert.False(script.DoString("return WoWCharacterTrackerDB.noteBox.shown").Boolean);
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    // Options.lua registers a short page under the game's AddOns options; the window's App tab
    // lists what the app set (from the Settings.lua it writes) and Chat shows its guild switch.
    [Fact]
    public void The_options_page_registers_and_the_window_lists_the_apps_settings()
    {
        var dir = Path.Combine(Path.GetTempPath(), "wct-options-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(dir, "Interface", "AddOns", "WoWCharacterTracker"));
        try
        {
            WoWCharacterTracker.Services.AddonInstaller.WriteSettings(dir, new FlavorSettings { AnnounceParty = true, PostBosses = true });
            var script = new Script();
            script.DoString(File.ReadAllText(Path.Combine(dir, "Interface", "AddOns", "WoWCharacterTracker", "Settings.lua")));
            script.DoString("""
                WoWCharacterTrackerDB = { live = false }
                UIParent = {}
                frames, texts = {}, {}
                registered = nil
                function time() return 1000 end -- the Sharing tab asks whether incognito is on
                Settings = {
                  RegisterCanvasLayoutCategory = function(frame, name) return { name = name, GetID = function() return 1 end } end,
                  RegisterAddOnCategory = function(c) registered = c.name end,
                }
                local function widget()
                  local w = { scripts = {} }
                  return setmetatable(w, { __index = function(_, k)
                    if k:sub(1, 1) == k:sub(1, 1):lower() then return nil end -- fields, not methods
                    if k == "SetScript" then return function(s, ev, f) s.scripts[ev] = f end end
                    if k == "SetText" then return function(s, t) s.text = t; texts[#texts + 1] = t end end
                    if k == "SetChecked" then return function(s, v) s.checked = v end end
                    if k == "CreateTexture" or k == "CreateFontString" then return function() return widget() end end
                    return function() end
                  end })
                end
                function CreateFrame() local f = widget(); frames[#frames + 1] = f; return f end
                function UnitGUID() return 'Player-1' end
                """);
            var ns = new Table(script);
            ns["say"] = (Action<string>)(_ => { });
            foreach (var file in new[] { "Shared.lua", "Leveling.lua", "FriendData.lua", "Comms.lua", "Friends.lua", "FriendMap.lua", "NoteBox.lua", "Ui.lua", "Shell.lua", "Window.lua", "Options.lua" })
                script.Call(script.LoadString(File.ReadAllText(AddonFile(file))), "WoWCharacterTracker", ns);

            Assert.Equal("WoW Character Tracker", script.DoString("return registered").String);
            script.DoString("frames[1].scripts.OnShow(frames[1])");
            Assert.Equal(2, script.DoString("return #frames").Number); // the panel and its button, the window not built yet

            script.Call(ns.Get("openWindow"), "app");
            Assert.Contains("Sharing tab", script.DoString("return texts[#texts]").String);
            var before = (int)script.DoString("return #frames").Number;
            script.Call(ns.Get("openWindow"), "chat"); // now the Sharing tab
            // Group chat is on in Settings.lua, and so are the three filters (Bind on Equip only, first kill
            // only, end boss in the run's post); then what friends get, at its defaults: sharing, this character, new characters and seven
            // categories (gear, talents, location, professions, reputations, highlights, level times); and friends on your map.
            Assert.Equal(4 + 10 + 1, script.DoString($"local n = 0; for i = {before + 1}, #frames do if frames[i].checked then n = n + 1 end end; return n").Number);
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    // In game page, Keep everything: Settings.lua tells the addon not to trim its saved history.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Keep_all_history_reaches_the_addon(bool keepAll)
    {
        var dir = Path.Combine(Path.GetTempPath(), "wct-history-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(dir, "Interface", "AddOns", "WoWCharacterTracker"));
        try
        {
            WoWCharacterTracker.Services.AddonInstaller.WriteSettings(dir, new FlavorSettings { KeepAllHistory = keepAll });
            var script = new Script();
            script.DoString(File.ReadAllText(Path.Combine(dir, "Interface", "AddOns", "WoWCharacterTracker", "Settings.lua")));
            var ns = new Table(script);
            script.Call(script.LoadString(File.ReadAllText(AddonFile("Shared.lua"))), "WoWCharacterTracker", ns);
            Assert.Equal(keepAll, script.Call(ns.Get("setting"), "keepAllHistory").CastToBool());
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    // Inventory.lua's scanGearEffects over stubbed tooltips: head and legs are tier (the legs a
    // catalysted piece, which the game's tooltip counts all the same), the chest has an Equip line.
    [Fact]
    public void Set_bonuses_and_effects_come_from_the_gear_tooltips()
    {
        var script = new Script();
        script.DoString("""
            -- As the game shows it: active bonuses without their count, others with it, per spec on tier.
            local set = { "|cffffd100Baleful Grave-Knight's Battlegear (2/5)|r", "  Baleful Grave-Knight's Casque",
              "|cff00ff00Set: Heart Strike deals 10% more damage.|r", "(2) Set Frost: Remorseless Winter hits harder.",
              "(4) Set Blood: Your Bone Shield lasts longer.", "Sets the item level: not a bonus." }
            function GetBuildInfo() return "12.0.5", "1", "", 120005 end -- Retail: tier bonuses by spec
            function GetSpecialization() return 1 end
            function GetSpecializationInfo() return 250, "Blood" end
            local tips = {
              [1] = { "Baleful Grave-Knight's Casque", "Item Level 321", unpack(set) },
              [5] = { "Plain Breastplate", "Enchanted: Crystalline Radiance |A:Professions-ChatIcon-Quality-Tier3:20:20|a",
                "Equip: Your attacks have a chance to heal you." },
              [7] = { "Catalysted Greaves", unpack(set) },
            }
            function GetInventoryItemID(_, slot) return tips[slot] and (1000 + slot) or nil end
            function GetInventoryItemLink(_, slot) return slot == 5 and "|cffffffff|Hitem:1005:7980::::::::80:::::|h[Plain Breastplate]|h|r" or nil end
            C_TooltipInfo = { GetInventoryItem = function(_, slot)
              local lines = {}
              for i, t in ipairs(tips[slot] or {}) do lines[i] = { leftText = t } end
              return { lines = lines }
            end }
            """);
        var ns = new Table(script);
        foreach (var file in new[] { "Shared.lua", "Character.lua", "Inventory.lua" })
            script.Call(script.LoadString(File.ReadAllText(AddonFile(file))), "WoWCharacterTracker", ns);
        var result = script.Call(ns.Get("scanGearEffects")).Tuple;
        Assert.Equal("Baleful Grave-Knight's Battlegear~2~5~0~Heart Strike deals 10% more damage.\n"
            + "Baleful Grave-Knight's Battlegear~2~5~4~Your Bone Shield lasts longer.", result[0].String);
        Assert.Equal("5~1005~Equip: Your attacks have a chance to heal you.", result[1].String);
        Assert.Equal("5~1005~Crystalline Radiance~7980", result[2].String); // the enchant id from the item link
    }

    // A boss kill and its loot record several moments within seconds: the talents are read once for
    // them, not per moment, and read fresh again after a few seconds or when they change.
    [Fact]
    public void Moments_close_together_read_the_talents_once()
    {
        var script = new Script();
        script.DoString("""
            now = 100
            function GetTime() return now end
            function UnitGUID() return "Player-1" end
            """);
        var ns = new Table(script);
        foreach (var file in new[] { "Shared.lua", "Character.lua" })
            script.Call(script.LoadString(File.ReadAllText(AddonFile(file))), "WoWCharacterTracker", ns);
        script.Globals["ns"] = ns;
        var reads = script.DoString("""
            local reads = 0
            ns.getTalents = function(skipPicks) reads = reads + 1; return "Arms " .. reads, "Arms" end
            local out = {}
            out[1] = ns.characterInfo(true).talents
            now = 105; out[2] = ns.characterInfo(true).talents   -- the loot off the boss
            ns.talentsChanged(); out[3] = ns.characterInfo(true).talents  -- a talent changed
            now = 116; out[4] = ns.characterInfo(true).talents   -- 11 s later
            ns.characterInfo(); ns.characterInfo()                -- snapshots always read them
            return reads, table.concat(out, ",")
            """).Tuple;
        Assert.Equal(5, reads[0].Number);
        Assert.Equal("Arms 1,Arms 1,Arms 2,Arms 3", reads[1].String);
    }

    // ns.trimEvents: the newest 300 loot, duels and battlegrounds per character stay, in order; level-ups,
    // boss kills and other characters' events aren't touched.
    [Fact]
    public void Saved_events_keep_the_newest_300_loot_duels_and_battlegrounds_per_character()
    {
        var script = new Script();
        var ns = new Table(script);
        script.Call(script.LoadString(File.ReadAllText(AddonFile("Shared.lua"))), "WoWCharacterTracker", ns);
        script.Globals["trim"] = ns.Get("trimEvents");
        var result = script.DoString("""
            local events = {}
            local function add(guid, kind, at) events[#events + 1] = { guid = guid, kind = kind, at = at } end
            for i = 1, 350 do add("A", "loot", i) end
            for i = 1, 310 do add("A", "duel", 1000 + i) end
            for i = 1, 20 do add("A", "level", 2000 + i) end
            for i = 1, 400 do add("A", "boss", 3000 + i) end
            for i = 1, 5 do add("B", "loot", 4000 + i) end
            add("A", "loot", 5000) -- the newest loot
            local removed = trim(events)
            local count, inOrder, oldestLoot = {}, true, nil
            for i, e in ipairs(events) do
              local key = e.guid .. e.kind
              count[key] = (count[key] or 0) + 1
              if i > 1 and e.at < events[i - 1].at then inOrder = false end
              if e.guid == "A" and e.kind == "loot" and not oldestLoot then oldestLoot = e.at end
            end
            return removed, count.Aloot, count.Aduel, count.Alevel, count.Aboss, count.Bloot, inOrder, oldestLoot, trim(events)
            """).Tuple;
        Assert.Equal(51 + 10, result[0].Number); // 351 loot and 310 duels down to 300 each
        Assert.Equal(300, result[1].Number);
        Assert.Equal(300, result[2].Number);
        Assert.Equal(20, result[3].Number);
        Assert.Equal(400, result[4].Number); // boss kills are all kept
        Assert.Equal(5, result[5].Number);
        Assert.True(result[6].Boolean);
        Assert.Equal(52, result[7].Number); // loot 1-51 went, the newest stayed
        Assert.Equal(0, result[8].Number); // nothing more to trim the next time
    }

    // ns.saveSnapshot at logout, where the game reports 0 of 0 XP: the saved bar stays, but only one
    // from the same level; a fresh level's 0 XP with a real bar is saved as it is. A lower level with
    // that 0 of 0 bar (seen on Forever as level 1) keeps the saved level.
    [Theory]
    [InlineData(11, 0, 0, 11, 3000, 7600)] // logout: keep the bar
    [InlineData(12, 0, 0, 12, 0, 0)] // dinged since: the old level's bar doesn't carry over
    [InlineData(11, 0, 7600, 11, 0, 7600)] // just dinged: 0 XP is real
    [InlineData(1, 0, 0, 11, 3000, 7600)] // logout read level 1: keep level and bar
    public void Logout_keeps_the_level_and_xp_bar(int level, int xp, int xpMax, int savedLevel, int savedXp, int savedXpMax)
    {
        var script = new Script();
        script.DoString("""
            function time() return 1000 end
            function date() return '2026-11-09' end
            function UnitGUID() return "Player-1" end
            WoWCharacterTrackerDB = { xpTable = {}, chars = { ["Player-1"] = { level = 11, xp = 3000, xpMax = 7600 } } }
            """);
        var ns = new Table(script);
        ns["doing"] = (Action<string>)(_ => { });
        foreach (var file in new[] { "Shared.lua", "Character.lua", "Today.lua" })
            script.Call(script.LoadString(File.ReadAllText(AddonFile(file))), "WoWCharacterTracker", ns);
        ns["playedNow"] = (Func<double>)(() => 5000);
        ns["characterInfo"] = (Func<Table>)(() => script.DoString($"return {{ guid = 'Player-1', level = {level}, xp = {xp}, xpMax = {xpMax} }}").Table);

        script.Call(ns.Get("saveSnapshot"));

        var saved = script.DoString("return WoWCharacterTrackerDB.chars['Player-1']").Table;
        Assert.Equal(savedLevel, saved.Get("level").Number);
        Assert.Equal(savedXp, saved.Get("xp").Number);
        Assert.Equal(savedXpMax, saved.Get("xpMax").Number);
    }

    // ns.debounce: many calls while it waits are one run, and it can run again after.
    [Fact]
    public void Debounce_runs_once_for_a_burst()
    {
        var script = new Script();
        script.DoString("""
            timers, runs = {}, 0
            C_Timer = { After = function(_, fn) timers[#timers + 1] = fn end }
            """);
        var ns = new Table(script);
        script.Call(script.LoadString(File.ReadAllText(AddonFile("Shared.lua"))), "WoWCharacterTracker", ns);
        script.Globals["soon"] = script.Call(ns.Get("debounce"), 3, script.DoString("return function() runs = runs + 1 end"));
        script.DoString("for _ = 1, 19 do soon() end"); // a whole equipment set
        Assert.Equal(1, script.DoString("return #timers").Number);
        script.DoString("timers[1]()");
        Assert.Equal(1, script.DoString("return runs").Number);
        script.DoString("soon()");
        Assert.Equal(2, script.DoString("return #timers").Number);
    }

    // Bag changes while looting don't read the gear's tooltips again: only new gear (another link) or
    // a new spec does, plus one more read a minute after it, in case a tooltip wasn't loaded yet.
    [Fact]
    public void Gear_tooltips_are_only_read_again_when_the_gear_changes()
    {
        var script = new Script();
        script.DoString("""
            now, reads, chest = 1000, 0, "|Hitem:1005:7980|h"
            function time() return now end
            function UnitGUID() return "Player-1" end
            function InCombatLockdown() return false end
            function GetInventoryItemID(_, slot) return slot == 5 and 1005 or nil end
            function GetInventoryItemLink(_, slot) return slot == 5 and chest or nil end
            C_TooltipInfo = { GetInventoryItem = function() reads = reads + 1; return { lines = { { leftText = "Equip: Heals." } } } end }
            WoWCharacterTrackerDB = {}
            """);
        var ns = new Table(script);
        ns["doing"] = (Action<string>)(_ => { });
        foreach (var file in new[] { "Shared.lua", "Character.lua", "Inventory.lua" })
            script.Call(script.LoadString(File.ReadAllText(AddonFile(file))), "WoWCharacterTracker", ns);
        double Reads() => script.Globals.Get("reads").Number;

        script.Call(ns.Get("scanInventory"));
        Assert.Equal(1, Reads());
        script.DoString("now = now + 10");
        script.Call(ns.Get("scanInventory")); // looting: same gear
        Assert.Equal(1, Reads());
        script.DoString("chest = '|Hitem:1005:9999|h'"); // a new enchant
        script.Call(ns.Get("scanInventory"));
        Assert.Equal(2, Reads());
        script.DoString("now = now + 60");
        script.Call(ns.Get("scanInventory")); // the one read again
        Assert.Equal(3, Reads());
        script.DoString("now = now + 3600");
        script.Call(ns.Get("scanInventory")); // then not again while the gear stays
        Assert.Equal(3, Reads());
        Assert.Equal("5~1005~Equip: Heals.", script.DoString("return WoWCharacterTrackerDB.items['Player-1'].effects").String);
    }

    // Inventory.lua's scanEquipSets over a stubbed C_EquipmentSet: where each piece is comes from the
    // location's bits (bank and bag items carry the player bit too), or the game's sentinels.
    [Fact]
    public void Equipment_sets_are_saved_with_where_each_piece_is()
    {
        var script = new Script();
        script.DoString("""
            local PLAYER, BAGS, BANK = 0x00100000, 0x00200000, 0x00400000
            function GetInventoryItemID(_, slot) return slot == 1 and 1001 or nil end
            C_EquipmentSet = {
              GetEquipmentSetIDs = function() return { 3, 7 } end,
              GetEquipmentSetInfo = function(id)
                if id == 3 then return "ret", 134400, 3, true end
                return "prot\nline", 132624, 7, false
              end,
              GetItemIDs = function(id)
                if id == 3 then return { [1] = 1001, [4] = 1 } end
                return { [1] = 2001, [5] = 2005, [16] = 2016, [17] = 2017, [18] = 0 }
              end,
              GetItemLocations = function(id)
                if id == 3 then return { [1] = PLAYER + 1, [4] = 1 } end
                return { [1] = PLAYER + BAGS + 2 * 256 + 4, [5] = PLAYER + BANK + 12, [16] = PLAYER + BANK + BAGS + 6 * 256 + 1, [17] = -1, [18] = 0 }
              end,
            }
            """);
        var ns = new Table(script);
        foreach (var file in new[] { "Shared.lua", "Inventory.lua" })
            script.Call(script.LoadString(File.ReadAllText(AddonFile(file))), "WoWCharacterTracker", ns);
        Assert.Equal("134400~1~1:1001:equipped,4:0:ignored~ret\n"
            + "132624~0~1:2001:bags,5:2005:bank,16:2016:bank,17:2017:missing,18:0:empty~prot line",
            script.Call(ns.Get("scanEquipSets")).String);

        script.DoString("C_EquipmentSet = nil");
        Assert.True(script.Call(ns.Get("scanEquipSets")).IsNil()); // keeps what the saved file had
    }

    // Events.lua's level times with a clock, timers that run on demand, and a game that may or may
    // not answer /played. Recorded events also go into the saved list, like ns.addEvent does.
    static (Script Script, Table Ns, List<Table> Recorded) LevelScript(string setup = "")
    {
        var (script, ns, recorded) = LoadEvents("""
            now = 5000
            function UnitGUID() return 'Player-1' end
            function UnitLevel() return level or 1 end
            function GetMaxPlayerLevel() return 60 end
            function RequestTimePlayed() end
            function date() return '12:00:00 ' end
            timers = {}
            C_Timer = { After = function(delay, fn) table.insert(timers, { at = now + delay, fn = fn }) end }
            function runTimers()
              table.sort(timers, function(a, b) return a.at < b.at end)
              local due = timers
              timers = {}
              for _, t in ipairs(due) do now = math.max(now, t.at); t.fn() end
            end
            WoWCharacterTrackerDB = { events = {}, start = {}, startLevel = {}, logoutPlayed = {}, chars = {} }
            """ + "\n" + setup);
        var characterInfo = ns.Get("characterInfo");
        script.Call(script.LoadString(File.ReadAllText(AddonFile("Character.lua"))), "WoWCharacterTracker", ns); // ns.playedNow
        ns["characterInfo"] = characterInfo;
        ns["doing"] = (Action<string>)(_ => { });
        ns["saveSnapshot"] = (Action)(() => { });
        ns["addEvent"] = (Action<Table>)(e =>
        {
            recorded.Add(e);
            script.DoString("return WoWCharacterTrackerDB.events").Table.Append(DynValue.NewTable(e));
        });
        return (script, ns, recorded);
    }

    static string Levels(List<Table> recorded) =>
        string.Join(",", recorded.Where(e => e.Get("kind").String == "level").Select(e => (int)e.Get("level").Number));

    static string AllLevels => string.Join(",", Enumerable.Range(2, 59));

    // Every ding from 1-2 to 59-60 is logged once, even when the game never answers the addon's
    // /played requests and there's no played time to start from (the addon installed mid-level).
    [Fact]
    public void Every_ding_is_logged_without_any_played_answer()
    {
        var (script, ns, recorded) = LevelScript();
        for (var level = 2; level <= 60; level++)
        {
            script.DoString($"level = {level}");
            script.Call(ns.Get("onLevelUp"), level);
            script.DoString("runTimers()");
        }

        Assert.Equal(AllLevels, Levels(recorded));
        Assert.True(recorded[^1].Get("maxLevel").Boolean);
    }

    // With the played time known (from the last logout), every ding is timed right away, and the
    // game's answers afterwards don't log any level twice.
    [Fact]
    public void Every_ding_is_timed_once_when_the_played_time_is_known()
    {
        var (script, ns, recorded) = LevelScript();
        script.Call(ns.Get("onLogin")); // a brand new character: played starts at 0
        for (var level = 2; level <= 60; level++)
        {
            script.DoString($"level = {level}; now = now + 600");
            script.Call(ns.Get("onLevelUp"), level);
            script.Call(ns.Get("onTimePlayed"), script.DoString("return now - 5000").Number, 0);
            script.DoString("runTimers()");
        }

        Assert.Equal(AllLevels, Levels(recorded));
        Assert.All(recorded, e => Assert.False(e.Get("seconds").IsNil()));
    }

    // Two dings before the game answers /played and with no played time to start from (a quest burst
    // right after login): both levels are logged, the first isn't lost when the second comes.
    [Fact]
    public void Two_quick_dings_without_a_played_time_both_get_logged()
    {
        var (script, ns, recorded) = LevelScript("level = 24");
        script.Call(ns.Get("onLevelUp"), 24);
        script.DoString("now = now + 10; level = 25");
        script.Call(ns.Get("onLevelUp"), 25);
        script.DoString("runTimers()");

        Assert.Equal("24,25", Levels(recorded));
    }

    // A /reload or logout right after a ding, before the game answered: the ding is still saved.
    [Fact]
    public void A_ding_right_before_logout_is_logged()
    {
        var (script, ns, recorded) = LevelScript("level = 23");
        script.Call(ns.Get("onLevelUp"), 23);
        script.Call(ns.Get("onLogout"));
        script.DoString("runTimers()");

        Assert.Equal("23", Levels(recorded));
    }

    // Installing the addon on a character that has been level 2 for a while: its first /played
    // answer doesn't log a ding that happened long ago.
    [Fact]
    public void An_old_level_2_is_not_logged_as_a_new_ding()
    {
        var (script, ns, recorded) = LevelScript("level = 2");
        script.Call(ns.Get("onTimePlayed"), 3600, 1200);
        Assert.Empty(recorded);
    }

    // Two different mounts close together both count; a mount item and then learning it is one.
    [Fact]
    public void Each_new_mount_counts_but_an_item_and_its_learning_are_one()
    {
        var (script, ns, recorded) = LoadEvents("");
        script.Call(ns.Get("recordMount"), "Reins of the Black Wolf", 5665);
        script.Call(ns.Get("recordMount"), "Black Wolf", DynValue.Nil, 580); // learned from those reins
        script.DoString("now = 5030");
        script.Call(ns.Get("recordMount"), "Swift Brown Ram", 18786);
        script.Call(ns.Get("recordMount"), "Swift Brown Ram", 18786); // the same one reported twice

        Assert.Equal(["Reins of the Black Wolf", "Swift Brown Ram"], recorded.Select(e => e.Get("mount").String));
    }

    // Class mounts are learned as spells (trainer or quest), with no item: they count as new mounts,
    // named without "Summon". The mount journal reporting the same spell (Retail) doesn't count twice,
    // and other spells learned are nothing.
    [Fact]
    public void Learning_a_class_mount_counts_once_and_other_spells_dont()
    {
        var (script, ns, recorded) = LoadEvents("""
            names = { [5784] = 'Summon Felsteed', [1296534] = 'Summon Forsaken Charger', [133] = 'Fireball' }
            C_Spell = { GetSpellName = function(id) return names[id] end }
            """);
        script.Call(ns.Get("onSpellLearned"), 5784);
        script.Call(ns.Get("recordMount"), "Felsteed", DynValue.Nil, 5784); // the mount journal on Retail
        script.Call(ns.Get("onSpellLearned"), 133);
        script.DoString("now = 5300");
        script.Call(ns.Get("onSpellLearned"), 1296534); // an undead paladin's charger on Forever

        Assert.Equal(["Felsteed", "Forsaken Charger"], recorded.Select(e => e.Get("mount").String));
        Assert.Equal(5784, recorded[0].Get("spellId").Number);
    }

    // Shared.lua's formatPattern: the game's loot and duel strings as patterns, with arguments in
    // the order the string numbers them, and everything else matched literally.
    [Theory]
    [InlineData("You receive loot: %s.", "You receive loot: |Hitem:1|h[Box]|h.", "1=|Hitem:1|h[Box]|h")]
    [InlineData("You receive loot: %sx%d.", "You receive loot: |Hitem:2|h[Ore x]|hx12.", "1=|Hitem:2|h[Ore x]|h,2=12")]
    [InlineData("%1$s has defeated %2$s in a duel", "Zeb has defeated Ola in a duel", "1=Zeb,2=Ola")]
    [InlineData("%2$s has fled from %1$s in a duel", "Ola has fled from Zeb in a duel", "2=Ola,1=Zeb")]
    [InlineData("50% (%s) done", "50% (half) done", "1=half")]
    [InlineData("You receive loot: %s.", "You receive loot: [Box]!", "")]
    public void Game_format_strings_become_patterns(string fmt, string text, string expected)
    {
        var script = new Script();
        var ns = new Table(script);
        script.Call(script.LoadString(File.ReadAllText(AddonFile("Shared.lua"))), "WoWCharacterTracker", ns);
        script.Globals["ns"] = ns;
        script.Globals["FMT"] = fmt;
        script.Globals["TEXT"] = text;
        var got = script.DoString("""
            local p, order = ns.formatPattern(FMT)
            local caps, out = { TEXT:match(p) }, {}
            if #caps == 0 then return "" end
            for k, n in ipairs(order) do out[#out + 1] = n .. "=" .. caps[k] end
            return table.concat(out, ",")
            """);
        Assert.Equal(expected, got.String);
    }

    // ns.hasEvent keeps an index of saved ids: new events are found, and a shorter (trimmed) list is read again.
    [Fact]
    public void Saved_event_ids_are_found_as_the_list_grows_and_shrinks()
    {
        var script = new Script();
        script.DoString("WoWCharacterTrackerDB = { events = { { id = 'a' } } }");
        var ns = new Table(script);
        script.Call(script.LoadString(File.ReadAllText(AddonFile("Shared.lua"))), "WoWCharacterTracker", ns);
        bool Has(string id) => script.Call(ns.Get("hasEvent"), id).Boolean;

        Assert.True(Has("a"));
        Assert.False(Has("b"));
        script.DoString("table.insert(WoWCharacterTrackerDB.events, { id = 'b' })");
        Assert.True(Has("b"));
        script.DoString("WoWCharacterTrackerDB.events = { { id = 'c' } }");
        Assert.False(Has("a"));
        Assert.True(Has("c"));
    }

    // Forever has no specs: even with the Retail spec functions there, talents come from its trait
    // tree and no role is kept. (Retail is told apart by its interface number, never by an API.)
    [Fact]
    public void Forever_never_takes_the_retail_spec_path()
    {
        var script = new Script();
        script.DoString("""
            function GetBuildInfo() return "1.60.1", "1", "", 16001 end
            function GetSpecialization() return 1 end
            function GetSpecializationInfo() return 1, "Damage" end
            function GetSpecializationRole() return "DAMAGER" end
            """);
        var ns = new Table(script);
        script.Call(script.LoadString(File.ReadAllText(AddonFile("Shared.lua"))), "WoWCharacterTracker", ns);
        script.Call(script.LoadString(File.ReadAllText(AddonFile("Character.lua"))), "WoWCharacterTracker", ns);

        Assert.False(ns.Get("IS_RETAIL").Boolean);
        Assert.True(script.Call(ns.Get("specName")).IsNil());
        script.Globals["ns"] = ns;
        Assert.True(script.DoString("return (ns.getTalents()) == nil").Boolean); // no trait tree stubbed: nothing, not the Retail split
    }

    // The Forever hunter tree as the game lays it out (column x: node count), with one stray node far
    // right. It's not a fourth tree: the three get their names and the top one is the spec.
    [Fact]
    public void Forever_hunter_stray_node_is_not_a_fourth_tree()
    {
        var script = new Script();
        script.DoString("""
            function GetBuildInfo() return "1.60.1", "1", "", 16001 end
            function UnitClass() return "Hunter", "HUNTER" end
            local columns = { [1020] = 4, [1620] = 5, [2220] = 5, [2820] = 2, [5020] = 4, [5620] = 5, [6220] = 5,
              [6820] = 3, [9080] = 4, [9680] = 6, [10280] = 6, [10880] = 2, [102800] = 1 }
            local nodes, ids = {}, {}
            for x, count in pairs(columns) do
              for y = 1, count do
                ids[#ids + 1] = #ids + 1
                nodes[#ids] = { posX = x, posY = y * 600, ranksPurchased = (x == 1020 or x == 5020) and 1 or 0, maxRanks = 5 }
              end
            end
            C_ClassTalents = { GetActiveConfigID = function() return 1 end }
            C_Traits = {
              GetConfigInfo = function() return { treeIDs = { 7 } } end,
              GetTreeNodes = function() return ids end,
              GetNodeInfo = function(_, id) return nodes[id] end,
            }
            """);
        var ns = new Table(script);
        script.Call(script.LoadString(File.ReadAllText(AddonFile("Shared.lua"))), "WoWCharacterTracker", ns);
        script.Call(script.LoadString(File.ReadAllText(AddonFile("Character.lua"))), "WoWCharacterTracker", ns);
        script.Globals["ns"] = ns;

        var result = script.DoString("local t, spec = ns.getTalents(true) return t .. '|' .. spec").String;

        Assert.Equal("Beast Mastery 4 / Marksmanship 4 / Survival 0|Beast Mastery", result);
    }

    // Forever dual spec: each spec group has its own config, learned while it's active. Until both
    // were seen there's no other build; after a swap the other group's build is read from its config.
    [Fact]
    public void Forever_dual_spec_reads_the_inactive_build_once_both_were_seen()
    {
        var script = new Script();
        script.DoString("""
            function GetBuildInfo() return "1.60.1", "1", "", 16001 end
            function UnitClass() return "Warrior", "WARRIOR" end
            activeGroup = 1
            local configOf = { 10, 20 }
            -- Three trees of two columns; config 10 is all Protection, config 20 all Arms.
            local xs = { 1000, 1600, 5000, 5600, 9000, 9600 }
            local ids = { 1, 2, 3, 4, 5, 6 }
            local function ranks(config, id) if config == 10 then return id >= 5 and 5 or 0 end return id <= 2 and 3 or 0 end
            C_SpecializationInfo = { GetActiveSpecGroup = function() return activeGroup end }
            C_ClassTalents = { GetActiveConfigID = function() return configOf[activeGroup] end }
            C_Traits = {
              GetConfigInfo = function() return { treeIDs = { 7 } } end,
              GetTreeNodes = function() return ids end,
              GetNodeInfo = function(config, id) return { posX = xs[id], posY = 600, ranksPurchased = ranks(config, id), maxRanks = 5 } end,
            }
            """);
        var ns = new Table(script);
        script.Call(script.LoadString(File.ReadAllText(AddonFile("Shared.lua"))), "WoWCharacterTracker", ns);
        script.Call(script.LoadString(File.ReadAllText(AddonFile("Character.lua"))), "WoWCharacterTracker", ns);
        script.Globals["ns"] = ns;

        var first = script.DoString("""
            known, other = ns.dualSpec(nil)
            return tostring(known[1]) .. '/' .. tostring(known[2]) .. '|' .. tostring(other)
            """).String;
        var swapped = script.DoString("""
            activeGroup = 2
            known, other = ns.dualSpec(known)
            return tostring(known[1]) .. '/' .. tostring(known[2]) .. '|' .. other.group .. '|' .. other.talents .. '|' .. other.spec .. '|' .. other.talentCalc
            """).String;

        Assert.Equal("10/nil|nil", first);
        Assert.Equal("10/20|1|Arms 0 / Fury 0 / Protection 10|Protection|--55", swapped);
    }

    // Retail has spec groups too, but no dual spec builds to track.
    [Fact]
    public void Retail_has_no_dual_spec()
    {
        var script = new Script();
        script.DoString("""
            function GetBuildInfo() return "12.0.5", "1", "", 120005 end
            C_SpecializationInfo = { GetActiveSpecGroup = function() return 1 end }
            """);
        var ns = new Table(script);
        script.Call(script.LoadString(File.ReadAllText(AddonFile("Shared.lua"))), "WoWCharacterTracker", ns);
        script.Call(script.LoadString(File.ReadAllText(AddonFile("Character.lua"))), "WoWCharacterTracker", ns);

        Assert.True(script.Call(ns.Get("dualSpec"), DynValue.Nil).IsNil());
    }

    // A setting changed in game by an older version, which didn't keep this key: the app's value counts.
    [Fact]
    public void A_setting_missing_from_the_in_game_change_comes_from_the_app()
    {
        var (script, ns) = InGameSettingsScript("{ inGameAt = 100, keepAllHistory = true }");
        script.DoString("WoWCharacterTrackerDB.gameSettings = { at = 200, gridLabel = false }");

        Assert.True(script.Call(ns.Get("setting"), "keepAllHistory").Boolean);
        Assert.False(script.Call(ns.Get("setting"), "gridLabel").Boolean);
    }

    // 0 copper is saved as it is (all spent), except at logout where the game reports 0 for everyone.
    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 4200)]
    public void Zero_money_is_kept_except_at_logout(bool atLogout, int saved)
    {
        var script = new Script();
        script.DoString("""
            function time() return 1000 end
            function date() return '2026-11-09' end
            function UnitGUID() return "Player-1" end
            WoWCharacterTrackerDB = { xpTable = {}, chars = { ["Player-1"] = { level = 11, money = 4200 } } }
            """);
        var ns = new Table(script);
        ns["doing"] = (Action<string>)(_ => { });
        foreach (var file in new[] { "Shared.lua", "Character.lua", "Today.lua" })
            script.Call(script.LoadString(File.ReadAllText(AddonFile(file))), "WoWCharacterTracker", ns);
        ns["playedNow"] = (Func<double>)(() => 5000);
        ns["characterInfo"] = (Func<Table>)(() => script.DoString("return { guid = 'Player-1', level = 11, money = 0 }").Table);

        script.Call(ns.Get("saveSnapshot"), atLogout);

        Assert.Equal(saved, script.DoString("return WoWCharacterTrackerDB.chars['Player-1'].money").Number);
    }

    // Gathering (Today.lua): a name the game didn't have at the first cast is looked up again, and a
    // node's loot of ore or herbs counts it when no gathering cast goes with it, once per node.
    [Fact]
    public void Gathering_counts_veins_and_herbs_once_per_node()
    {
        var script = new Script();
        script.DoString("""
            t, names, loot, source = 100, {}, {}, nil
            function GetTime() return t end
            function date(f) return f == "%Y-%m-%d" and '2026-11-25' or '12:00:00' end
            function UnitGUID() return "Player-1" end
            C_Spell = { GetSpellName = function(id) return names[id] end }
            function GetLootSourceInfo() return source end
            function GetNumLootItems() return #loot end
            function GetLootSlotLink(i) return loot[i] end
            C_Item = { GetItemInfoInstant = function(link)
              local id = tonumber(link:match("item:(%d+)"))
              if id == 2770 then return id, nil, nil, nil, nil, 7, 7 end -- Copper Ore
              if id == 765 then return id, nil, nil, nil, nil, 7, 9 end -- Silverleaf
              return id, nil, nil, nil, nil, 0, 0
            end }
            WoWCharacterTrackerDB = {}
            """);
        var ns = new Table(script);
        foreach (var file in new[] { "Shared.lua", "Today.lua" })
            script.Call(script.LoadString(File.ReadAllText(AddonFile(file))), "WoWCharacterTracker", ns);
        double Today(string key) => script.DoString($"local d = WoWCharacterTrackerDB.today['Player-1'] return d and d.{key} or 0").Number;
        void Cast(int id) => script.Call(ns.Get("onSpellcast"), "player", "cast", id);
        void Loot()
        {
            script.Call(ns.Get("onGatherLoot")); // LOOT_READY
            script.Call(ns.Get("onGatherLoot")); // LOOT_OPENED
            script.Call(ns.Get("onGatherLootClosed"));
        }

        // A vein with no cast that says so: its ore counts it, the same vein's next loot doesn't.
        script.DoString("source, loot = 'GameObject-0-1-1-1-1813-A', { '|Hitem:2770|h' }");
        Loot();
        Loot();
        Assert.Equal(1, Today("ore"));

        // The game had no names at the first skinning cast, then had them: the next one counts.
        script.DoString("t = t + 10; source, loot = 'Creature-0-1-1-1-2-B', { '|Hitem:2318|h' }");
        Cast(8613);
        Loot();
        Assert.Equal(0, Today("skins"));
        script.DoString("names = { [2366] = 'Herb Gathering', [2575] = 'Mining', [8613] = 'Skinning', [10248] = 'Mining' }; t = t + 10; source = 'Creature-0-1-1-1-2-C'");
        Cast(8613);
        Loot();
        Assert.Equal(1, Today("skins"));

        // A herb: the cast first, then its loot, counted once although the loot alone would say so too.
        script.DoString("t = t + 10; source, loot = 'GameObject-0-1-1-1-1617-D', { '|Hitem:765|h' }");
        Cast(2366);
        Loot();
        Assert.Equal(1, Today("herbs"));
        Assert.Equal(1, Today("ore"));
        Assert.NotEqual(0, script.Call(ns.Get("gatherTrace")).Table.Length);
    }

    // Fast auto-loot: the window may only be readable at LOOT_READY, never open, or be empty at once.
    [Fact]
    public void Gathering_counts_right_with_fast_auto_loot_and_reloads()
    {
        var script = new Script();
        script.DoString("""
            t, loot, source, fishing = 100, {}, nil, false
            function GetTime() return t end
            function date(f) return f == "%Y-%m-%d" and '2026-11-25' or '12:00:00' end
            function UnitGUID() return "Player-1" end
            C_Spell = { GetSpellName = function(id) return ({ [2366] = 'Herb Gathering', [2575] = 'Mining', [8613] = 'Skinning' })[id] end }
            function GetLootSourceInfo() return source end
            function GetNumLootItems() return #loot end
            function GetLootSlotLink(i) return loot[i] end
            function IsFishingLoot() return fishing end
            C_Item = { GetItemInfoInstant = function(link)
              if link == 'ore' then return 1, nil, nil, nil, nil, 7, 7 end
              if link == 'herb' then return 2, nil, nil, nil, nil, 7, 9 end
              return 3, nil, nil, nil, nil, 0, 0
            end }
            WoWCharacterTrackerDB = {}
            """);
        Table ns = null!;
        void Load()
        {
            ns = new Table(script);
            foreach (var file in new[] { "Shared.lua", "Today.lua" })
                script.Call(script.LoadString(File.ReadAllText(AddonFile(file))), "WoWCharacterTracker", ns);
        }
        double Today(string key) => script.DoString($"local d = WoWCharacterTrackerDB.today['Player-1'] return d and d.{key} or 0").Number;
        void Cast(int id)
        {
            script.DoString("t = t + 3");
            script.Call(ns.Get("onSpellcast"), "player", "cast", id);
        }
        void Event(string source, string loot)
        {
            script.DoString($"source, loot = {source}, {loot}");
            script.Call(ns.Get("onGatherLoot"));
        }
        void Closed() => script.Call(ns.Get("onGatherLootClosed"));
        Load();

        // LOOT_READY only, the window never opens: every vein counts, and one mined in three hits once.
        foreach (var vein in new[] { "A", "B", "B", "B" })
        {
            Cast(2575);
            Event($"'GameObject-{vein}'", "{ 'ore' }");
            Closed();
        }
        Assert.Equal(2, Today("ore"));

        // Halfway through a vein, /reload: still the same vein.
        Load();
        Cast(2575);
        Event("'GameObject-B'", "{ 'ore' }");
        Closed();
        Assert.Equal(2, Today("ore"));

        // LOOT_OPENED after the window emptied and closed doesn't count it again.
        Cast(2366);
        Event("'GameObject-C'", "{ 'herb' }");
        Closed();
        Event("nil", "{}");
        Assert.Equal(1, Today("herbs"));

        // A window that never says its source: hits right after each other are one vein, a later one isn't.
        for (var hit = 0; hit < 3; hit++)
        {
            Cast(2575);
            Event("nil", "{}");
            Event("nil", "{}");
            Closed();
        }
        Assert.Equal(3, Today("ore"));
        script.DoString("t = t + 60");
        Cast(2575);
        Event("nil", "{}");
        Closed();
        Assert.Equal(4, Today("ore"));

        // No window at all, then a mob looted: the mob isn't the vein. One that holds ore (mined) is.
        Cast(2575);
        script.DoString("t = t + 2");
        Event("'Creature-D'", "{ 'cloth' }");
        Closed();
        Assert.Equal(4, Today("ore"));
        script.DoString("t = t + 60");
        Cast(2575);
        Event("'Creature-E'", "{ 'ore' }");
        Closed();
        Assert.Equal(5, Today("ore"));

        // A corpse looted, then skinned: the skin counts, once.
        script.DoString("t = t + 60");
        Event("'Creature-F'", "{ 'cloth' }");
        Closed();
        Cast(8613);
        Event("'Creature-F'", "{ 'leather' }");
        Event("'Creature-F'", "{ 'leather' }");
        Closed();
        Assert.Equal(1, Today("skins"));

        // A catch counts once for LOOT_READY and LOOT_OPENED together.
        script.DoString("t, fishing = t + 60, true");
        Event("'GameObject-G'", "{ 'fish' }");
        Event("nil", "{}");
        Closed();
        Assert.Equal(1, Today("fish"));

        // The next day starts over, and the finished day doesn't keep its nodes.
        script.DoString("fishing = false; t = t + 60; function date(f) return f == '%Y-%m-%d' and '2026-11-26' or '12:00:00' end");
        Cast(2575);
        Event("'GameObject-H'", "{ 'ore' }");
        Assert.Equal(1, Today("ore"));
        Assert.True(script.DoString("return WoWCharacterTrackerDB.days['Player-1']['2026-11-25'].nodes == nil").Boolean);
    }
}
