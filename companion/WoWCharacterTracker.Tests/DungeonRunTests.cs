using MoonSharp.Interpreter;
using WoWCharacterTracker.Services.Discord;
using WoWCharacterTracker.Services.LiveChannel;

namespace WoWCharacterTracker.Tests;

// Dungeon runs summed up in one post (Runs.lua and the app's "run" events).
public class DungeonRunTests
{
    // A dungeon with one party member (a tank), a clock (now) and the app's "Dungeon runs" on. (No stack
    // variants of the loot lines: MoonSharp's matcher gives up on them with item links, the game's Lua doesn't.)
    const string Dungeon = """
        now = 5000
        function time() return now end
        LOOT_ITEM_SELF = 'You receive loot: %s.'
        LOOT_ITEM = '%s receives loot: %s.'
        WoWCharacterTrackerSettings = { post = { run = true, boss = true, epic = true, rare = true } }
        WoWCharacterTrackerDB = { events = {} }
        where = 'The Deadmines'
        function UnitGUID() return 'Player-1' end
        function IsInInstance() if where then return true, 'party' end return false, 'none' end
        function GetInstanceInfo() return where end
        function IsInGroup() return true end
        function GetNumGroupMembers() return 2 end
        function UnitExists(u) return u == 'party1' end
        function UnitName() return 'Tanky' end
        function UnitClass() return 'Warrior', 'WARRIOR' end
        function UnitRace() return 'Dwarf' end
        function UnitLevel() return 20 end
        function UnitGroupRolesAssigned() return 'TANK' end
        function GetItemInfo(link) return nil, nil, tonumber(link:match('cnIQ(%d)')) end
        function CreateFrame() return { SetScript = function() end } end
        timers = {}
        C_Timer = { After = function(_, fn) table.insert(timers, fn) end }
        """;

    static (Script Script, Table Ns, List<Table> Recorded) Load(string setup = "")
    {
        var script = new Script();
        script.DoString(Dungeon + "\n" + setup);
        var ns = new Table(script);
        var recorded = new List<Table>();
        ns["say"] = (Action<string>)(_ => { });
        ns["recentBosses"] = new Table(script);
        foreach (var file in new[] { "Shared.lua", "LiveGrid.lua", "Events.lua", "Runs.lua" })
            script.Call(script.LoadString(File.ReadAllText(AddonLuaTests.AddonFile(file))), "WoWCharacterTracker", ns);
        ns["characterInfo"] = (Func<Table>)(() => script.DoString("return { guid = 'Player-1', level = 20 }").Table);
        ns["addEvent"] = (Action<Table>)recorded.Add;
        return (script, ns, recorded);
    }

    static Table RunOf(List<Table> recorded) => Assert.Single(recorded, e => e.Get("kind").String == "run");

    [Fact]
    public void A_cleared_dungeon_is_one_run_with_its_bosses_party_and_loot()
    {
        var (script, ns, recorded) = Load();
        script.Call(ns.Get("checkRun")); // the loading screen into the dungeon
        script.DoString("now = 5600");
        script.Call(ns.Get("recordBoss"), "Rhahk'Zor");
        script.Call(ns.Get("runLoot"), "Tanky receives loot: |cnIQ3:|Hitem:872::::::::|h[Rockslicer]|h|r.");
        script.Call(ns.Get("runLoot"), "Tanky receives loot: |cnIQ1:|Hitem:2589::::::::|h[Linen Cloth]|h|r."); // too plain
        script.DoString("now = 7000");
        script.Call(ns.Get("recordBoss"), "Edwin VanCleef");
        var loot = "You receive loot: |cnIQ4:|Hitem:5191::::::::|h[Cruel Barb]|h|r.";
        script.Call(ns.Get("recordLoot"), loot);
        script.Call(ns.Get("runLoot"), loot);
        Assert.DoesNotContain(recorded, e => e.Get("kind").String == "run");

        script.DoString("where = nil now = 7200");
        script.Call(ns.Get("checkRun")); // out after the end boss: done

        var run = RunOf(recorded);
        Assert.Equal("The Deadmines", run.Get("instance").String);
        Assert.Equal(2000, run.Get("seconds").Number); // in to the end boss
        Assert.Equal("Rhahk'Zor^Edwin VanCleef", run.Get("bosses").String);
        Assert.Equal("Tanky~872~3~Rockslicer^~5191~4~Cruel Barb", run.Get("drops").String);
        Assert.True(run.Get("cleared").Boolean);
        Assert.Equal("Tanky~20~WARRIOR~Warrior~Dwarf~~~TANK", run.Get("group").String);
        Assert.Equal(2, run.Get("groupSize").Number);
        Assert.Equal("Player-1:run:5000", run.Get("id").String);

        // The end boss and the loot belong to the run. The loot waits for its post; the end boss only
        // when the app says so (filters.endBossInRun, which these older settings don't have).
        var boss = Assert.Single(recorded, e => e.Get("kind").String == "boss");
        var drop = Assert.Single(recorded, e => e.Get("kind").String == "loot");
        Assert.Equal(5000, boss.Get("run").Number);
        Assert.Equal(5000, drop.Get("run").Number);
        Assert.True(script.Call(ns.Get("wanted"), boss).Boolean);
        Assert.False(script.Call(ns.Get("wanted"), drop).Boolean);
        Assert.True(script.Call(ns.Get("wanted"), run).Boolean);
        Assert.True(boss.Get("raid").IsNil());

        script.DoString("WoWCharacterTrackerSettings.filters = { endBossInRun = true }"); // the app's default
        Assert.False(script.Call(ns.Get("wanted"), boss).Boolean);
    }

    // Quest items (class 12, or bound to a quest: bind type 4), like a boss's head for a weekly quest,
    // aren't loot: not in the run's drops and not recorded, whoever got them, even when followed.
    [Theory]
    [InlineData("12", "nil")]
    [InlineData("nil", "4")]
    public void Quest_items_are_not_loot(string classId, string bindType)
    {
        var (script, ns, recorded) = Load($$"""
            function GetItemInfoInstant(link) if link:find('item:9999:') then return 9999, 'x', 'y', 'z', 'i', {{classId}}, 0 end return 872, 'x', 'y', 'z', 'i', 2, 0 end
            function GetItemInfo(link)
              local bind = link:find('item:9999:') and {{bindType}} or 1
              return nil, nil, tonumber(link:match('cnIQ(%d)')), nil, nil, nil, nil, nil, nil, nil, nil, nil, nil, bind
            end
            """);
        ns["isFollowed"] = (Func<DynValue, bool>)(_ => true);
        script.Call(ns.Get("checkRun"));
        script.Call(ns.Get("recordBoss"), "Rhahk'Zor");
        script.Call(ns.Get("runLoot"), "Tanky receives loot: |cnIQ4:|Hitem:9999::::::::|h[Head of Rhahk'Zor]|h|r.");
        script.Call(ns.Get("runLoot"), "Tanky receives loot: |cnIQ3:|Hitem:872::::::::|h[Rockslicer]|h|r.");
        var head = "You receive loot: |cnIQ4:|Hitem:9999::::::::|h[Head of Rhahk'Zor]|h|r.";
        script.Call(ns.Get("recordLoot"), head);
        script.Call(ns.Get("runLoot"), head);
        script.DoString("now = 7000");
        script.Call(ns.Get("recordBoss"), "Edwin VanCleef");
        script.DoString("where = nil now = 7200");
        script.Call(ns.Get("checkRun"));

        Assert.Equal("Tanky~872~3~Rockslicer", RunOf(recorded).Get("drops").String);
        Assert.DoesNotContain(recorded, e => e.Get("kind").String == "loot");
    }

    // A raid is a run too, even with Dungeon runs off: every boss in it, one summary post at the end
    // under Boss kills (a boss killed before isn't posted on its own with First kill only). Its loot
    // isn't held for the run, and the group is the raid's size, as no names are listed for a raid.
    [Fact]
    public void A_raid_gets_one_summary_with_every_boss()
    {
        var (script, ns, recorded) = Load("""
            WoWCharacterTrackerSettings = { post = { run = false, boss = true, epic = true } }
            where = 'Hyjal Summit'
            function IsInInstance() if where then return true, 'raid' end return false, 'none' end
            function IsInRaid() return true end
            function GetNumGroupMembers() return 20 end
            """);
        script.Call(ns.Get("checkRun"));
        script.DoString("now = 5600");
        script.Call(ns.Get("recordBoss"), "Council of Thorns");
        var loot = "You receive loot: |cnIQ4:|Hitem:5191::::::::|h[Cruel Barb]|h|r.";
        script.Call(ns.Get("recordLoot"), loot);
        script.Call(ns.Get("runLoot"), loot);
        script.DoString("now = 7000");
        script.Call(ns.Get("recordBoss"), "The Wild King");
        script.DoString("where = nil now = 7200");
        script.Call(ns.Get("checkRun"));

        var run = RunOf(recorded);
        Assert.True(run.Get("raid").Boolean);
        Assert.True(run.Get("cleared").Boolean);
        Assert.Equal("Council of Thorns^The Wild King", run.Get("bosses").String);
        Assert.Equal(20, run.Get("groupSize").Number);
        Assert.True(script.Call(ns.Get("wanted"), run).Boolean);

        var bosses = recorded.Where(e => e.Get("kind").String == "boss").ToList();
        Assert.Equal(2, bosses.Count);
        Assert.True(bosses[0].Get("midBoss").Boolean);
        Assert.True(bosses[1].Get("raid").Boolean); // the raid's end boss: not held for the summary
        var drop = Assert.Single(recorded, e => e.Get("kind").String == "loot");
        Assert.True(drop.Get("run").IsNil()); // posts on its own
        Assert.True(script.Call(ns.Get("wanted"), drop).Boolean);

        var settings = new WoWCharacterTracker.Models.FlavorSettings { PostBosses = true, PostRuns = false };
        var summary = new WoWCharacterTracker.Models.Entry { Kind = "run", Raid = true, Bosses = "Council of Thorns^The Wild King", Instance = "Hyjal Summit", GroupSize = 20 };
        Assert.True(settings.Wants(summary));
        Assert.False(new WoWCharacterTracker.Models.FlavorSettings { PostBosses = false, PostRuns = true }.Wants(summary));
    }

    [Fact]
    public void A_corpse_run_is_still_the_same_run()
    {
        var (script, ns, recorded) = Load("dead = false function UnitIsDeadOrGhost() return dead end");
        script.Call(ns.Get("checkRun"));
        script.Call(ns.Get("recordBoss"), "Rhahk'Zor");
        script.DoString("where = nil dead = true now = 5300");
        script.Call(ns.Get("checkRun")); // released and ran back as a ghost
        script.DoString("where = 'The Deadmines' dead = false now = 5500");
        script.Call(ns.Get("checkRun"));
        script.Call(ns.Get("recordBoss"), "Edwin VanCleef");
        script.DoString("where = nil now = 5600");
        script.Call(ns.Get("checkRun")); // out after the end boss: done

        Assert.Equal("Rhahk'Zor^Edwin VanCleef", RunOf(recorded).Get("bosses").String);
    }

    // Sunken Temple: the party kills the end boss (Shade of Eranikus) and then goes on to the Avatar
    // of Hakkar and Atal'alarion. That's still one run, posted once on leaving, not a cleared run a
    // few minutes after the end boss and then a second run for the rest.
    [Fact]
    public void Bosses_after_the_end_boss_are_the_same_run()
    {
        var (script, ns, recorded) = Load("where = 'Sunken Temple'");
        script.Call(ns.Get("checkRun"));
        script.DoString("now = 6000");
        script.Call(ns.Get("recordBoss"), "Shade of Eranikus");
        script.DoString("now = 6400");
        foreach (var t in script.DoString("local copy = {} for i, t in ipairs(timers) do copy[i] = t end return copy").Table.Values)
            script.Call(t); // every timer due so far
        script.DoString("now = 7000");
        script.Call(ns.Get("recordBoss"), "Avatar of Hakkar");
        script.Call(ns.Get("runLoot"), "Tanky receives loot: |cnIQ3:|Hitem:10843::::::::|h[Featherskin Cape]|h|r.");
        script.DoString("now = 7600");
        script.Call(ns.Get("recordBoss"), "Atal'alarion");
        Assert.DoesNotContain(recorded, e => e.Get("kind").String == "run");

        script.DoString("where = nil now = 7700");
        script.Call(ns.Get("checkRun")); // out: posted right away

        var run = RunOf(recorded);
        Assert.Equal("Shade of Eranikus^Avatar of Hakkar^Atal'alarion", run.Get("bosses").String);
        Assert.Equal("Tanky~10843~3~Featherskin Cape", run.Get("drops").String);
        Assert.True(run.Get("cleared").Boolean);
        Assert.Equal(1000, run.Get("seconds").Number); // in to the end boss
    }

    [Fact]
    public void A_quiet_while_inside_after_the_end_boss_ends_the_run_without_starting_another()
    {
        var (script, ns, recorded) = Load();
        script.Call(ns.Get("checkRun"));
        script.Call(ns.Get("recordBoss"), "Edwin VanCleef");
        script.DoString("now = 5600");
        script.Call(ns.Get("checkRun")); // a loading screen-free check, still inside: not yet
        Assert.DoesNotContain(recorded, e => e.Get("kind").String == "run");

        script.DoString("now = 5901");
        script.DoString("timers[#timers]()");
        Assert.Single(recorded, e => e.Get("kind").String == "run");
        Assert.True(script.DoString("return WoWCharacterTrackerDB.runs['Player-1'] == nil").Boolean);

        script.Call(ns.Get("checkRun")); // a /reload, still inside: no second run for this visit
        Assert.True(script.DoString("return WoWCharacterTrackerDB.runs['Player-1'] == nil").Boolean);
        script.DoString("where = nil");
        script.Call(ns.Get("checkRun"));
        script.DoString("where = 'The Deadmines' now = 9000");
        script.Call(ns.Get("checkRun")); // the next visit is a new run
        Assert.False(script.DoString("return WoWCharacterTrackerDB.runs['Player-1'] == nil").Boolean);
    }

    [Fact]
    public void Logging_out_inside_ends_a_cleared_run_once_its_loot_is_done()
    {
        var (script, ns, recorded) = Load();
        script.Call(ns.Get("checkRun"));
        script.Call(ns.Get("recordBoss"), "Edwin VanCleef");
        script.DoString("now = 5060");
        script.Call(ns.Get("checkRun"), true); // a /reload right after the kill: goes on
        Assert.DoesNotContain(recorded, e => e.Get("kind").String == "run");
        script.DoString("now = 5200");
        script.Call(ns.Get("checkRun"), true);
        Assert.Single(recorded, e => e.Get("kind").String == "run");
    }

    [Fact]
    public void Dying_after_the_end_boss_and_running_back_is_the_same_run()
    {
        var (script, ns, recorded) = Load("dead = false function UnitIsDeadOrGhost() return dead end where = 'Sunken Temple'");
        script.Call(ns.Get("checkRun"));
        script.Call(ns.Get("recordBoss"), "Shade of Eranikus");
        script.DoString("where = nil dead = true now = 5300");
        script.Call(ns.Get("checkRun")); // released: a ghost outside
        Assert.DoesNotContain(recorded, e => e.Get("kind").String == "run");
        script.DoString("where = 'Sunken Temple' dead = false now = 5500");
        script.Call(ns.Get("checkRun"));
        script.Call(ns.Get("recordBoss"), "Avatar of Hakkar");
        script.DoString("where = nil now = 5600");
        script.Call(ns.Get("checkRun"));

        Assert.Equal("Shade of Eranikus^Avatar of Hakkar", RunOf(recorded).Get("bosses").String);
    }

    [Fact]
    public void Leaving_without_the_end_boss_ends_the_run_after_a_while()
    {
        var (script, ns, recorded) = Load();
        script.Call(ns.Get("checkRun"));
        script.Call(ns.Get("recordBoss"), "Rhahk'Zor");
        script.DoString("where = nil now = 5100");
        script.Call(ns.Get("checkRun"));
        Assert.DoesNotContain(recorded, e => e.Get("kind").String == "run");

        script.DoString("now = 6100");
        script.DoString("timers[#timers]()");
        var run = RunOf(recorded);
        Assert.True(run.Get("cleared").IsNil());
        Assert.False(script.Call(ns.Get("wanted"), run).Boolean); // one boss and no loot: not worth a post
    }

    [Fact]
    public void Nothing_is_tracked_with_runs_off()
    {
        var (script, ns, recorded) = Load("WoWCharacterTrackerSettings.post.run = false");
        script.Call(ns.Get("checkRun"));
        script.Call(ns.Get("recordBoss"), "Edwin VanCleef");
        Assert.True(Assert.Single(recorded).Get("run").IsNil());
        Assert.True(script.DoString("return WoWCharacterTrackerDB.runs['Player-1'] == nil").Boolean);
    }

    [Fact]
    public void A_run_reads_from_the_live_channel()
    {
        var e = Payload.Parse("i=:run:5000;g=1403-0A1B2C3D;k=run;n=Zeb;I=The Deadmines;d=2000;cl=1;bs=Rhahk'Zor^Edwin VanCleef;dr=Tanky~872~3~Rockslicer^~5191~4~Cruel Barb;P=Tanky~20~WARRIOR~Warrior~Dwarf~~~TANK")!;
        Assert.True(e.Cleared);
        Assert.Equal(["Rhahk'Zor", "Edwin VanCleef"], e.BossList);
        Assert.Equal([new RunDrop("Tanky", 872, 3, "Rockslicer"), new RunDrop("", 5191, 4, "Cruel Barb")], e.DropList);
        Assert.Equal("TANK", Assert.Single(e.Members).Role);
    }

    // With runs on, a run's loot waits for its post (legendaries still post on their own), and so
    // does its end boss unless "End boss in the dungeon run's post" is off. A raid's bosses post on
    // their own. The addon's wanted() agrees.
    [Theory]
    [InlineData("boss", 0, 5000, true, false, false, false)]
    [InlineData("boss", 0, 5000, false, false, false, true)]
    [InlineData("boss", 0, 0, true, false, false, true)]
    [InlineData("boss", 0, 5000, true, true, false, true)]  // a raid's end boss
    [InlineData("boss", 0, 5000, true, true, true, true)]   // a raid's boss before the last
    [InlineData("loot", 4, 5000, true, false, false, false)]
    [InlineData("loot", 4, 5000, false, false, false, false)]
    [InlineData("loot", 4, 0, true, false, false, true)]
    [InlineData("loot", 5, 5000, true, false, false, true)]
    public void A_runs_loot_and_end_boss_wait_for_its_post(string kind, int quality, long run, bool endBossInRun, bool raid, bool midBoss, bool posted)
    {
        var s = new FlavorSettings { PostRuns = true, PostBosses = true, PostEpic = true, FirstBossKillOnly = false, RunTakesEndBoss = endBossInRun };
        var e = new Entry { Kind = kind, Level = 20, Quality = quality, Run = run, Raid = raid, MidBoss = midBoss };
        Assert.Equal(posted, s.Wants(e));
        Assert.Equal(posted, SharedRulesTests.AddonWants(s, e));
    }

    // A raid's last boss recorded by an addon before raid=true: no Raid flag, but a raid's group, so
    // it still posts on its own.
    [Fact]
    public void An_older_raids_last_boss_still_posts_on_its_own()
    {
        var s = new FlavorSettings { PostRuns = true, PostBosses = true, FirstBossKillOnly = false, RunTakesEndBoss = true };
        var e = new Entry { Kind = "boss", Level = 60, Run = 5000, GroupSize = 25 };
        Assert.True(s.Wants(e));
        Assert.True(SharedRulesTests.AddonWants(s, e));
        Assert.False(s.Wants(e with { GroupSize = 5 }));
        Assert.False(SharedRulesTests.AddonWants(s, e with { GroupSize = 5 }));
    }

    // Without Dungeon runs posted, the end boss posts on its own whatever the switch says.
    [Fact]
    public void Without_run_posts_the_end_boss_posts_on_its_own()
    {
        var s = new FlavorSettings { PostRuns = false, PostBosses = true, FirstBossKillOnly = false, RunTakesEndBoss = true };
        var e = new Entry { Kind = "boss", Level = 20, Run = 5000 };
        Assert.True(s.Wants(e));
        Assert.True(SharedRulesTests.AddonWants(s, e));
    }

    [Theory]
    [InlineData(true, "", true)]
    [InlineData(false, "~5191~4~Cruel Barb", true)]
    [InlineData(false, "", false)]
    public void Runs_post_when_cleared_or_with_loot(bool cleared, string drops, bool posted)
    {
        var s = new FlavorSettings { PostRuns = true };
        var e = new Entry { Kind = "run", Level = 20, Cleared = cleared, Drops = drops };
        Assert.Equal(posted, s.Wants(e));
        Assert.Equal(posted, SharedRulesTests.AddonWants(s, e));
        s.PostRuns = false;
        Assert.False(s.Wants(e));
        Assert.False(SharedRulesTests.AddonWants(s, e));
    }

    [Fact]
    public void The_post_lists_the_bosses_the_party_with_roles_and_who_got_what()
    {
        var e = new Entry
        {
            Kind = "run", Char = "Zeb", Level = 20, Race = "Human", Class = "Priest", ClassFile = "PRIEST", Role = "HEALER",
            Instance = "The Deadmines", Seconds = 2000, Cleared = true, Bosses = "Rhahk'Zor^Edwin VanCleef",
            Drops = "Tanky~872~3~Rockslicer^~5191~4~Cruel Barb", Group = "Tanky~20~WARRIOR~Warrior~Dwarf~~~TANK", GroupSize = 2,
        };
        var embed = new EventEmbeds(Flavors.Forever).Build(e, isTest: false);
        Assert.Equal("Zeb cleared The Deadmines!", embed["title"]);
        var text = (string)embed["description"];
        Assert.Contains("Cleared in **33m 20s**, 2 bosses down.", text);
        Assert.Contains("Rhahk'Zor, Edwin VanCleef", text);
        Assert.Contains("\U0001F6E1️ Tanky, 20 Dwarf Warrior", text);
        Assert.Contains("\U0001F49A Zeb, 20 Human Priest", text);
        Assert.Contains("Tanky: [Rockslicer](https://www.wowhead.com/forever/item=872)", text);
        Assert.Contains("Zeb: [Cruel Barb](https://www.wowhead.com/forever/item=5191)", text);
    }

    [Fact]
    public void A_spec_that_only_repeats_the_class_is_left_out()
    {
        var e = new Entry
        {
            Kind = "run", Char = "Zeb", Level = 60, Race = "Human", Class = "Warrior", ClassFile = "WARRIOR", Spec = "Protection", Role = "TANK",
            Instance = "The Deadmines", Cleared = true, Bosses = "Edwin VanCleef",
            Group = "Leafy~60~DRUID~Druid~Night Elf~~Druid~HEALER", GroupSize = 2,
        };
        var text = (string)new EventEmbeds(Flavors.Forever).Build(e, isTest: false)["description"];
        Assert.Contains("\U0001F49A Leafy, 60 Night Elf Druid", text);
        Assert.DoesNotContain("Druid Druid", text);
        Assert.Contains("Zeb, 60 Human Protection Warrior", text);
    }
}
