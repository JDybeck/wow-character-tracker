using MoonSharp.Interpreter;

namespace WoWCharacterTracker.Tests;

// Home's TODAY row: the addon's counters (Today.lua) and the ranking, the same in Lua and C#.
public class TodayStatsTests
{
    static readonly DateTime Now = new(2026, 11, 9, 15, 0, 0);
    static long At(int hour) => new DateTimeOffset(Now.Date.AddHours(hour)).ToUnixTimeSeconds();

    static (Script Script, Table Ns) Load()
    {
        var script = new Script();
        script.DoString("""
            WoWCharacterTrackerDB = {}
            clock = 100
            lootSource = 'GameObject-0-1-1-1-1-1'
            fishing = false
            function date() return '2026-11-09' end
            function UnitGUID() return 'Player-1-0000000A' end
            function GetTime() return clock end
            function IsFishingLoot() return fishing end
            function GetLootSourceInfo() return lootSource end
            local names = { [2366] = 'Herb Gathering', [2575] = 'Mining', [8613] = 'Skinning', [2576] = 'Mining', [133] = 'Fireball' }
            C_Spell = { GetSpellName = function(id) return names[id] end }
            """);
        var ns = new Table(script);
        foreach (var file in new[] { "Shared.lua", "Today.lua" })
            script.Call(script.LoadString(File.ReadAllText(AddonLuaTests.AddonFile(file))), "WoWCharacterTracker", ns);
        script.Globals["ns"] = ns;
        return (script, ns);
    }

    [Fact]
    public void A_vein_mined_twice_counts_once_and_other_casts_dont_count()
    {
        var (script, _) = Load();
        script.DoString("""
            ns.onSpellcast('player', 'c1', 2576) ns.onGatherLoot()            -- a vein
            clock = 110 ns.onSpellcast('player', 'c2', 2576) ns.onGatherLoot() -- the same vein again
            clock = 120 lootSource = 'GameObject-0-1-1-1-1-2'
            ns.onGatherLoot() ns.onSpellcast('player', 'c3', 2366)            -- a herb, loot seen first
            clock = 130 ns.onSpellcast('player', 'c4', 133) ns.onGatherLoot() -- a fireball and a mob's loot
            ns.onSpellcast('party1', 'c5', 2366)                              -- someone else
            clock = 150 fishing = true lootSource = 'GameObject-0-1-1-1-1-3' ns.onGatherLoot() ns.onGatherLootClosed()
            clock = 170 lootSource = 'GameObject-0-1-1-1-1-4' ns.onGatherLoot() ns.onGatherLootClosed() -- two fish
            ns.todayCount('quests')
            """);
        var t = script.DoString("return WoWCharacterTrackerDB.today['Player-1-0000000A']").Table;
        Assert.Equal((1, 1, 0, 2, 1), ((int)t.Get("ore").Number, (int)t.Get("herbs").Number, (int)t.Get("skins").CastToNumber().GetValueOrDefault(),
            (int)t.Get("fish").Number, (int)t.Get("quests").Number));
    }

    [Fact]
    public void A_new_day_starts_over_and_the_first_snapshot_is_the_start()
    {
        var (script, _) = Load();
        script.DoString("""
            WoWCharacterTrackerDB.today = { ['Player-1-0000000A'] = { day = '2026-11-08', quests = 9, ilvlStart = 20 } }
            ns.todaySnapshot({ guid = 'Player-1-0000000A', ilvl = 30, money = 5000 })
            ns.todaySnapshot({ guid = 'Player-1-0000000A', ilvl = 32.5, money = 25000 })
            """);
        var t = script.DoString("return WoWCharacterTrackerDB.today['Player-1-0000000A']").Table;
        Assert.True(t.Get("quests").IsNil());
        Assert.Equal((30.0, 32.5, 5000.0, 25000.0), (t.Get("ilvlStart").Number, t.Get("ilvl").Number, t.Get("moneyStart").Number, t.Get("money").Number));
    }

    // Each change in gold adds to the day's spent or earned, so buying a mount and selling loot
    // both show; the first gold seen in a session is only where counting starts.
    [Fact]
    public void Gold_spent_and_earned_count_each_change()
    {
        var (script, _) = Load();
        script.DoString("""
            gold = 5000000
            function GetMoney() return gold end
            ns.todaySnapshot({ guid = 'Player-1-0000000A', money = gold }) -- logging in: 500g
            gold = 5600000 ns.todayMoney()                                  -- +60g
            gold = 1000000 ns.todayMoney()                                  -- a 460g mount
            ns.todaySnapshot({ guid = 'Player-1-0000000A', money = gold })  -- a snapshot with the same gold
            gold = 1250000 ns.todayMoney()                                  -- +25g
            """);
        var t = script.DoString("return WoWCharacterTrackerDB.today['Player-1-0000000A']").Table;
        Assert.Equal((4600000.0, 850000.0, 5000000.0, 1250000.0),
            (t.Get("spent").Number, t.Get("earned").Number, t.Get("moneyStart").Number, t.Get("money").Number));

        var day = Assert.Single(WoWCharacterTracker.Services.SavedVariables.ReadDays(script.DoString("return { ['Player-1-0000000A'] = { ['2026-11-09'] = WoWCharacterTrackerDB.today['Player-1-0000000A'] } }")));
        Assert.Equal((4600000L, 850000L), (day.Spent, day.Earned));
    }

    // Gold mailed to your own bank character, or taken from a mail it sent, is a transfer: neither
    // spent nor earned. Mail to or from anyone else still is.
    [Fact]
    public void Gold_mailed_between_your_own_characters_is_neither_spent_nor_earned()
    {
        var (script, _) = Load();
        script.DoString("""
            WoWCharacterTrackerDB.chars = { ['Player-1-0000000B'] = { char = 'Bank' } }
            gold, sendMoney = 5000000, 0
            inbox = { { 'Bank', 200000 }, { 'Stranger', 50000 } }
            function GetMoney() return gold end
            function GetSendMailMoney() return sendMoney end
            function SendMail() end
            function TakeInboxMoney() end
            function GetInboxHeaderInfo(i) return nil, nil, inbox[i][1], 'subject', inbox[i][2] end
            function hooksecurefunc(name, after)
              local before = _G[name]
              _G[name] = function(...) before(...) after(...) end
            end
            ns.todayWatchMail()
            ns.todaySnapshot({ guid = 'Player-1-0000000A', money = gold })
            sendMoney = 1000000 SendMail('bank-Realm', 'gold', '')   -- 100g to your bank
            gold = 3999970 ns.todayMoney()                           -- and 30c postage
            sendMoney = 100000 SendMail('Stranger', 'gold', '')      -- 10g to someone else
            gold = 3899940 ns.todayMoney()
            TakeInboxMoney(1) gold = 4099940 ns.todayMoney()         -- 20g back from the bank
            TakeInboxMoney(2) gold = 4149940 ns.todayMoney()         -- 5g from someone else
            """);
        var t = script.DoString("return WoWCharacterTrackerDB.today['Player-1-0000000A']").Table;
        Assert.Equal((1000000.0, 200000.0, 100060.0, 50000.0),
            (t.Get("toAlts").Number, t.Get("fromAlts").Number, t.Get("spent").Number, t.Get("earned").Number));
    }

    // The finished day is kept for the Stats page (the newest 8 per character), and the app reads it.
    [Fact]
    public void A_finished_day_is_kept_and_read_by_the_app()
    {
        var (script, _) = Load();
        script.DoString("""
            WoWCharacterTrackerDB.days = { ['Player-1-0000000A'] = {} }
            for d = 1, 8 do WoWCharacterTrackerDB.days['Player-1-0000000A'][string.format('2026-10-%02d', d)] = { day = string.format('2026-10-%02d', d), quests = 1 } end
            WoWCharacterTrackerDB.today = { ['Player-1-0000000A'] = { day = '2026-11-08', quests = 9, herbs = 3 } }
            ns.todayCount('quests')
            recent = ns.recentDays('Player-1-0000000A')
            """);
        Assert.True(script.DoString("return WoWCharacterTrackerDB.days['Player-1-0000000A']['2026-10-01']").IsNil()); // the oldest of 9 goes
        Assert.Equal(9, script.DoString("return WoWCharacterTrackerDB.days['Player-1-0000000A']['2026-11-08'].quests").Number);
        Assert.Equal(1, script.DoString("return WoWCharacterTrackerDB.today['Player-1-0000000A'].quests").Number);
        Assert.Equal(9, script.DoString("return #recent").Number); // 8 kept and today

        var days = WoWCharacterTracker.Services.SavedVariables.ReadDays(script.DoString("return WoWCharacterTrackerDB.days"));
        Assert.Equal(8, days.Count);
        Assert.Contains(days, d => d is { Day: "2026-11-08", Quests: 9, Herbs: 3, Guid: "Player-1-0000000A" });
    }

    // Repeatable, daily and weekly quests would count the same quest again, so they don't count.
    [Fact]
    public void Repeatable_quests_dont_count()
    {
        var (script, _) = Load();
        script.DoString("""
            repeatable = { [200] = true }
            C_QuestLog = { IsRepeatableQuest = function(id) return repeatable[id] == true end }
            ns.onQuestTurnedIn(100)
            ns.onQuestTurnedIn(200)
            daily = true
            function QuestIsDaily() return daily end
            ns.onQuestTurnedIn(300)
            daily = false
            C_QuestLog.IsRepeatableQuest = function() error('not now') end -- a failing check still counts it
            ns.onQuestTurnedIn(400)
            """);
        Assert.Equal(2, script.DoString("return WoWCharacterTrackerDB.today['Player-1-0000000A'].quests").Number);
    }

    // Only stats above 0, in the same order and wording both sides; one of a count is singular.
    [Fact]
    public void The_addon_and_the_app_rank_today_the_same()
    {
        var (script, _) = Load();
        script.DoString($$"""
            events = {
              { kind = 'level', at = {{At(10)}} }, { kind = 'level', at = {{At(11)}} },
              { kind = 'loot', quality = 4, at = {{At(12)}} },
              { kind = 'level', at = {{At(-5)}} }, -- yesterday
            }
            today = {
              a = { day = '2026-11-09', ilvlStart = 30, ilvl = 32.5, moneyStart = 10000, money = 135000, quests = 7, herbs = 3 },
              b = { day = '2026-11-09', ore = 2, moneyStart = 50000, money = 10000 }, -- spent: takes off a's gold
              c = { day = '2026-11-08', quests = 50 },
            }
            stats = ns.todayStats(events, today, '2026-11-09', {{At(0)}}, false)
            out = {}
            for _, s in ipairs(stats) do out[#out + 1] = ns.todayValue(s) .. ' ' .. s.name end
            """);
        var lua = script.DoString("return table.concat(out, ', ')").String;

        var events = new List<Entry>
        {
            new() { Id = "1", Kind = "level", At = At(10) }, new() { Id = "2", Kind = "level", At = At(11) },
            new() { Id = "3", Kind = "loot", Quality = 4, At = At(12) }, new() { Id = "4", Kind = "level", At = At(-5) },
        };
        var days = new List<DayTotals>
        {
            new("a", "2026-11-09", 30, 32.5, 10000, 135000, 7, 3, 0, 0, 0),
            new("b", "2026-11-09", 0, 0, 50000, 10000, 0, 0, 2, 0, 0),
            new("c", "2026-11-08", 0, 0, 0, 0, 50, 0, 0, 0, 0),
        };
        var app = string.Join(", ", TodayStats.Build(events, days, new HashSet<string>(), keys: false, Now).Select(s => $"{s.Value} {s.What}"));

        Assert.Equal("2 levels, 1 epic, +2.5 item level, 7 quests, +8 gold, 3 herbs, 2 veins", lua);
        Assert.Equal(lua, app);
    }

    // Gold reads as a signed number and what it is: gold, or silver under one gold. No "g" or "s".
    [Theory]
    [InlineData(9850, "+98 silver")]
    [InlineData(10000, "+1 gold")]
    [InlineData(125000, "+12 gold")]
    [InlineData(12345678, "+1,234 gold")]
    [InlineData(-9850, "-98 silver")]
    [InlineData(-125000, "-12 gold")]
    [InlineData(-12345678, "-1,234 gold")]
    public void Gold_today_is_signed_gold_or_silver(double copper, string shown)
    {
        var (script, _) = Load();
        var v = copper.ToString(System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal(shown, script.DoString($"return ns.todayValue({{ key = 'gold', value = {v} }}) .. ' ' .. ns.todayName('gold', {v}, false)").String);
        Assert.Equal(shown, $"{TodayStats.Value("gold", copper)} {TodayStats.Name("gold", copper, keys: false)}");
    }

    // Gold is the day's net: spent 300 and made 280 reads -20 gold, in the addon and the app.
    [Fact]
    public void A_day_that_spent_more_than_it_made_shows_minus()
    {
        var (script, _) = Load();
        script.DoString("""
            stats = ns.todayStats({}, { a = { day = '2026-11-09', moneyStart = 5000000, money = 4800000 } }, '2026-11-09', 0, false)
            out = {}
            for _, s in ipairs(stats) do out[#out + 1] = ns.todayValue(s) .. ' ' .. s.name end
            """);
        var lua = script.DoString("return table.concat(out, ', ')").String;
        var app = string.Join(", ", TodayStats.Build([], [new("a", "2026-11-09", 0, 0, 5000000, 4800000, 0, 0, 0, 0, 0)],
            new HashSet<string>(), keys: false, Now).Select(s => $"{s.Value} {s.What}"));

        Assert.Equal("-20 gold", lua);
        Assert.Equal(lua, app);
    }

    // No zeros: a quiet day lists only what happened, and nothing at all when nothing did.
    [Fact]
    public void A_quiet_day_shows_no_zeros()
    {
        var stats = TodayStats.Build([], [new("a", "2026-11-09", 0, 0, 0, 0, 2, 0, 0, 0, 0)], new HashSet<string>(), keys: true, Now);
        Assert.Equal(["2 quests"], stats.Select(s => $"{s.Value} {s.What}"));
        Assert.Empty(TodayStats.Build([], [], new HashSet<string>(), keys: true, Now));

        var (script, _) = Load();
        Assert.Equal(0, script.DoString($"return #ns.todayStats({{}}, {{}}, '2026-11-09', {At(0)}, false)").Number);
    }

    [Theory]
    [InlineData("skins", 1, false, "skin")]
    [InlineData("bosses", 1, false, "boss")]
    [InlineData("bosses", 1, true, "key")]
    [InlineData("bosses", 2, true, "keys")]
    [InlineData("levels", 1, false, "level")]
    [InlineData("fish", 1, false, "fish")]
    [InlineData("ilvl", 1, false, "item level")]
    public void One_of_a_count_is_singular_both_sides(string key, double value, bool retail, string name)
    {
        var (script, _) = Load();
        Assert.Equal(name, script.DoString($"return ns.todayName('{key}', {value}, {(retail ? "true" : "false")})").String);
        Assert.Equal(name, TodayStats.Name(key, value, retail));
    }

    [Fact]
    public void One_character_counts_only_its_own_day()
    {
        var events = new List<Entry>
        {
            new() { Id = "1", Guid = "a", Kind = "level", At = At(10) }, new() { Id = "2", Guid = "b", Kind = "level", At = At(11) },
            new() { Id = "3", Guid = "b", Kind = "level", At = At(12) }, new() { Id = "4", Guid = "c", Kind = "level", At = At(-5) }, // c: yesterday
        };
        var days = new List<DayTotals> { new("a", "2026-11-09", 0, 0, 0, 0, 3, 0, 0, 0, 0), new("b", "2026-11-09", 0, 0, 0, 0, 5, 0, 0, 0, 0) };
        string Text(string? guid) => string.Join(", ", TodayStats.Build(events, days, new HashSet<string>(), keys: false, Now, guid).Take(2).Select(s => $"{s.Value} {s.What}"));

        Assert.Equal("1 level, 3 quests", Text("a"));
        Assert.Equal("3 levels, 8 quests", Text(null));
    }

    // Each character that did something today, with only what it did; logging in alone (the day
    // counters start with the same item level and gold) doesn't count.
    [Fact]
    public void Each_character_lists_only_what_it_did_today()
    {
        var events = new List<Entry> { new() { Id = "1", Guid = "druid", Kind = "level", At = At(10) } };
        var days = new List<DayTotals>
        {
            new("druid", "2026-11-09", 40, 40, 100, 100, 4, 12, 0, 0, 0),
            new("alt", "2026-11-09", 30, 30, 5000, 5000, 0, 0, 0, 0, 0), // logged in, nothing else
        };
        var done = TodayStats.ByCharacter(events, days, new HashSet<string>(), keys: false, Now);
        Assert.Equal(["druid"], done.Keys);
        Assert.Equal("1 level, 4 quests, 12 herbs", string.Join(", ", done["druid"].Select(s => $"{s.Value} {s.What}")));
    }

    [Fact]
    public void The_saved_days_are_read()
    {
        var script = new Script();
        var days = SavedVariables.ReadToday(script.DoString("return { ['Player-1-A'] = { day = '2026-11-09', ilvl = 31.5, money = 99, herbs = 4 }, bad = 5 }"));
        var d = Assert.Single(days);
        Assert.Equal(("Player-1-A", "2026-11-09", 31.5, 99L, 4), (d.Guid, d.Day, d.Ilvl, d.Money, d.Herbs));
    }
}
