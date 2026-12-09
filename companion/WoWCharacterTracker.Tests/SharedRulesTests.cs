using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows.Media;
using MoonSharp.Interpreter;
using WoWCharacterTracker.Services.LiveChannel;
using WoWCharacterTracker.Services.Streaming;

namespace WoWCharacterTracker.Tests;

// Rules that live in one place in the app, and the ones the addon has to keep the same in Lua.
public class SharedRulesTests
{
    internal static string AddonFile(string name)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "addon", "WoWCharacterTracker"))) dir = dir.Parent;
        return File.ReadAllText(Path.Combine(dir!.FullName, "addon", "WoWCharacterTracker", name));
    }

    // The live channel's one-letter keys: the addon's SHORT and the app's Payload.ShortKeys.
    [Fact]
    public void Short_keys_match_the_addon()
    {
        var block = Regex.Match(AddonFile("LiveGrid.lua"), @"local SHORT = \{(.*?)\n\}", RegexOptions.Singleline).Groups[1].Value;
        var lua = Regex.Matches(block, @"(\w+) = ""(\w+)""").ToDictionary(m => m.Groups[2].Value, m => m.Groups[1].Value);
        Assert.NotEmpty(lua);
        Assert.Equal(lua.OrderBy(p => p.Key), Payload.ShortKeys.OrderBy(p => p.Key));
    }

    // Friends' highlight lines: each kind's fields, in order, the same in FriendData.lua and FriendData.cs.
    [Fact]
    public void Highlight_fields_match_the_addon()
    {
        var block = Regex.Match(AddonFile("FriendData.lua"), @"local HIGHLIGHT_FIELDS = \{(.*?)\n\}", RegexOptions.Singleline).Groups[1].Value;
        var lua = Regex.Matches(block, @"(\w+) = \{([^}]*)\}").ToDictionary(
            m => m.Groups[1].Value, m => string.Join(",", Regex.Matches(m.Groups[2].Value, @"""(\w+)""").Select(f => f.Groups[1].Value)));
        Assert.NotEmpty(lua);
        Assert.Equal(lua.OrderBy(p => p.Key), FriendData.HighlightFields.ToDictionary(p => p.Key, p => string.Join(",", p.Value)).OrderBy(p => p.Key));
    }

    // The faction the addon recorded wins; older data (no faction) goes by the race, and races both
    // sides can play stay unknown.
    [Theory]
    [InlineData("Horde", "Pandaren", "Horde")]
    [InlineData("Alliance", "Dracthyr", "Alliance")]
    [InlineData("", "NightElf", "Alliance")]
    [InlineData("", "Scourge", "Horde")]
    [InlineData("Neutral", "Pandaren", "")]
    [InlineData("", "Earthen", "")]
    [InlineData("", "", "")]
    public void Faction_comes_from_the_addon_else_the_race(string recorded, string raceFile, string expected)
    {
        Assert.Equal(expected, Factions.Of(recorded, raceFile));
    }

    // Forever's Skyborne have one race file for both sides; the race's name tells them apart.
    [Theory]
    [InlineData("Skyborne", "High Order Skyborne", "Alliance")]
    [InlineData("Skyborne", "Windshaper Skyborne", "Horde")]
    [InlineData("Skyborne", "Himmelsgeborener des Hohen Ordens", "")] // another language: wait for the recorded faction
    public void Skyborne_side_comes_from_the_race_name(string raceFile, string race, string expected)
    {
        Assert.Equal(expected, Factions.Of("", raceFile, race));
    }

    [Fact]
    public void Live_check_ins_and_rows_carry_the_faction()
    {
        var e = Payload.Parse("i=:snapshot:1;g=1403-0A1B2C3D;k=snapshot;E=Pandaren;fa=Horde")!;
        Assert.Equal("Horde", e.Faction);
        Assert.Equal("Horde", Snapshot.Of(e).Faction);
        var row = CharacterRow.Build(new TrackerData([], [Snapshot.Of(e)]), Flavors.Retail, new GameLookup(Flavors.Retail, () => { })).Single();
        Assert.Equal("Horde", row.Faction);
    }

    // Whether an event gets posted: the addon's wanted() (what it sends live and screenshots) and the
    // app's FlavorSettings.Wants, for the same settings.
    [Theory]
    [InlineData("level", 10, 0, false, false)]
    [InlineData("level", 11, 0, false, false)]
    [InlineData("level", 31, 0, false, false)]
    [InlineData("level", 33, 0, true, false)]
    [InlineData("loot", 20, 3, false, false)]
    [InlineData("loot", 20, 4, false, false)]
    [InlineData("loot", 20, 5, false, false)]
    [InlineData("mount", 20, 0, false, false)]
    [InlineData("boss", 20, 0, false, false)]
    [InlineData("death", 20, 0, false, false)]
    [InlineData("duel", 20, 0, false, false)]
    [InlineData("duel", 20, 0, false, true)]
    [InlineData("makgora", 20, 0, false, true)]
    [InlineData("bg", 20, 0, false, false)]
    [InlineData("bg", 20, 0, false, true)]
    [InlineData("profession", 20, 0, false, false)]
    [InlineData("achievement", 20, 0, false, false)]
    [InlineData("reputation", 20, 0, false, false)]
    [InlineData("weekly", 60, 2, false, false)]
    [InlineData("mplus", 70, 0, false, false)]
    [InlineData("pvp", 70, 0, false, false)]
    public void Addon_and_app_agree_on_what_is_posted(string kind, int level, int quality, bool maxLevel, bool lost)
    {
        foreach (var settings in new[]
        {
            Flavors.Forever.Defaults(), Flavors.Retail.Defaults(),
            new FlavorSettings { PostDuels = true, PostRare = true, PostMaxLevel = false, PostBattlegrounds = true, PostProfessions = false, PostAchievements = false, PostReputations = false, PostWeekly = false },
        })
        {
            foreach (var boe in new[] { false, true })
            {
                var e = new Entry { Kind = kind, Level = level, Quality = quality, MaxLevel = maxLevel, Lost = lost, Boe = boe };
                Assert.Equal(settings.Wants(e), AddonWants(settings, e));
            }
        }
    }

    // Profession steps per game: Forever has the Classic rank caps, Retail only its max of 100.
    // The steps reach the addon through Settings.lua.
    [Fact]
    public void Profession_steps_follow_the_game()
    {
        Assert.Equal([75, 150, 225, 300], Flavors.Forever.Defaults().ProfessionSteps);
        Assert.Equal([100], Flavors.Retail.Defaults().ProfessionSteps);

        var dir = Path.Combine(Path.GetTempPath(), "wct-steps-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(dir, "Interface", "AddOns", "WoWCharacterTracker"));
        try
        {
            AddonInstaller.WriteSettings(dir, Flavors.Retail.Defaults());
            Assert.Contains("professionSteps = { 100 }", File.ReadAllText(Path.Combine(dir, "Interface", "AddOns", "WoWCharacterTracker", "Settings.lua")));
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    // Rare loot with "Bind on Equip only": world drops that bind when equipped, not the dungeon blues.
    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]
    [InlineData(false, false, true)]
    public void Rares_can_be_limited_to_bind_on_equip(bool boeOnly, bool boe, bool posted)
    {
        var s = new FlavorSettings { PostRare = true, RareBoeOnly = boeOnly };
        var e = new Entry { Kind = "loot", Level = 30, Quality = 3, Boe = boe };
        Assert.Equal(posted, s.Wants(e));
        Assert.Equal(posted, AddonWants(s, e));
    }

    // Legendary gear is always posted, legendary materials never, also with epics and rares on.
    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void Legendaries_are_only_always_posted_when_they_can_be_worn(bool mat, bool posted)
    {
        var s = new FlavorSettings { PostRare = true, PostEpic = true };
        var e = new Entry { Kind = "loot", Level = 60, Quality = 5, Mat = mat };
        Assert.Equal(posted, s.Wants(e));
        Assert.Equal(posted, AddonWants(s, e));
        Assert.Equal(posted, StreamSnapshot.AlertFor(e) is not null);
    }

    [Fact]
    public void A_followed_legendary_material_still_posts()
    {
        var s = new FlavorSettings { FollowedItems = [new(17771, "Elementium Bar")] };
        var e = new Entry { Kind = "loot", Level = 60, Quality = 5, Mat = true, ItemId = 17771 };
        Assert.True(s.Wants(e));
        Assert.True(AddonWants(s, e));
        Assert.Equal("followed", StreamSnapshot.AlertFor(e with { Item = "Elementium Bar", Followed = true })!.Kind);
    }

    // Mythic+ runs: from the lowest key level, and with "Timed only" just the keys beaten in time.
    [Theory]
    [InlineData(9, 1, false, false)]
    [InlineData(10, 0, false, true)]
    [InlineData(10, 0, true, false)]
    [InlineData(15, 2, true, true)]
    public void Addon_and_app_agree_on_which_key_runs_are_posted(int keyLevel, int upgrades, bool timedOnly, bool posted)
    {
        var s = new FlavorSettings { KeyRunMinLevel = 10, KeyRunTimedOnly = timedOnly };
        var e = new Entry { Kind = "keyrun", Level = 90, KeyLevel = keyLevel, Upgrades = upgrades };
        Assert.Equal(posted, s.Wants(e));
        Assert.Equal(posted, AddonWants(s, e));
        s.PostKeyRuns = false;
        Assert.False(AddonWants(s, e));
    }

    // Level steps and Bind on Equip only changed in game apply in the addon right away, before the app has them.
    [Fact]
    public void Filters_changed_in_game_decide_what_the_addon_sends()
    {
        var s = new FlavorSettings { LevelSplit = 30, LevelEveryBefore = 5, LevelEveryAfter = 1, PostRare = true, RareBoeOnly = true };
        var ding = new Entry { Kind = "level", Level = 12 };
        var blue = new Entry { Kind = "loot", Level = 20, Quality = 3 };
        Assert.False(AddonWants(s, ding));
        Assert.False(AddonWants(s, blue));
        const string inGame = "WoWCharacterTrackerDB.gameSettings = { at = 5, filters = { split = 30, before = 2, after = 1, rareBoe = false } }";
        Assert.True(AddonWants(s, ding, inGame));
        Assert.True(AddonWants(s, blue, inGame));
    }

    // Discord boxes changed in the addon's Sharing table: the addon posts by them right away, and the
    // app agrees once it has taken the change.
    [Fact]
    public void Discord_boxes_changed_in_game_decide_what_is_posted()
    {
        var s = new FlavorSettings { PostMounts = false, PostEpic = true, PostLevels = true };
        var mount = new Entry { Kind = "mount", Level = 20 };
        var epic = new Entry { Kind = "loot", Level = 20, Quality = 4 };
        var ding = new Entry { Kind = "level", Level = 20 };
        const string inGame = "WoWCharacterTrackerDB.gameSettings = { at = 5, posts = { mount = true, epic = false, level = false } }";
        Assert.True(AddonWants(s, mount, inGame));
        Assert.False(AddonWants(s, epic, inGame));
        Assert.False(AddonWants(s, ding, inGame));
        Assert.False(AddonWants(s, mount)); // the app's own until then

        var game = SavedVariables.ReadInGame(new Script().DoString("return { at = 5, posts = { mount = true, epic = false, level = false } }"));
        Assert.True(s.TakeInGame(game));
        Assert.True(s.Wants(mount));
        Assert.False(s.Wants(epic));
        Assert.False(s.Wants(ding));
    }

    // Runs LiveGrid.lua's wanted() through ns.addEvent with the Settings.lua the app would write.
    // lua: run before loading, to set up the saved file.
    internal static bool AddonWants(FlavorSettings s, Entry e, string lua = "")
    {
        var dir = Path.Combine(Path.GetTempPath(), "wct-wanted-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(dir, "Interface", "AddOns", "WoWCharacterTracker"));
        try
        {
            AddonInstaller.WriteSettings(dir, s);
            var script = new Script();
            script.DoString(File.ReadAllText(Path.Combine(dir, "Interface", "AddOns", "WoWCharacterTracker", "Settings.lua")));
            script.DoString("WoWCharacterTrackerDB = { events = {}, live = false } function CreateFrame() return { SetScript = function() end } end Screenshot = nil " + lua);
            var ns = new Table(script);
            foreach (var file in new[] { "Shared.lua", "LiveGrid.lua" })
                script.Call(script.LoadString(AddonFile(file)), "WoWCharacterTracker", ns);
            var ev = script.DoString($"return {{ kind = '{e.Kind}', level = {e.Level}, quality = {e.Quality}, maxLevel = {(e.MaxLevel ? "true" : "nil")}, lost = {(e.Lost ? "true" : "nil")}, boe = {(e.Boe ? "true" : "nil")}, mat = {(e.Mat ? "true" : "nil")}, keyLevel = {e.KeyLevel}, upgrades = {e.Upgrades}, itemId = {e.ItemId}, run = {(e.Run > 0 ? e.Run.ToString(CultureInfo.InvariantCulture) : "nil")}, cleared = {(e.Cleared ? "true" : "nil")}, pvp = {(e.Pvp ? "true" : "nil")}, drops = [[{e.Drops}]] }}");
            return script.Call(ns.Get("wanted"), ev).Boolean;
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [Fact]
    public void Only_a_characters_first_kill_of_a_boss_is_posted()
    {
        var s = new FlavorSettings { PostBosses = true };
        Entry Kill(string guid, string boss, long at) => new() { Kind = "boss", Guid = guid, Boss = boss, At = at };
        var first = Kill("a", "Ragnaros", 100);
        var again = Kill("a", "Ragnaros", 200);
        List<Entry> history = [first, again, Kill("b", "Ragnaros", 150), Kill("a", "Onyxia", 50)];

        Assert.True(s.Wants(first, history));
        Assert.False(s.Wants(again, history));
        Assert.True(s.Wants(Kill("b", "Ragnaros", 150), history)); // another character's first
        s.FirstBossKillOnly = false;
        Assert.True(s.Wants(again, history));
    }

    // Deaths of characters that aren't hardcore: PvP ones go by their own row, in the app and the addon.
    [Theory]
    [InlineData(false, false, false, false)]
    [InlineData(true, false, false, true)]
    [InlineData(true, false, true, false)]
    [InlineData(false, true, true, true)]
    [InlineData(false, true, false, false)]
    public void Other_deaths_post_by_their_rows(bool died, bool pvpDied, bool pvp, bool posted)
    {
        var s = new FlavorSettings { PostDied = died, PostPvpDied = pvpDied };
        var e = new Entry { Kind = "died", Level = 20, Pvp = pvp };
        Assert.Equal(posted, s.Wants(e));
        Assert.Equal(posted, AddonWants(s, e));
    }

    // Deaths and PvP deaths have a screenshot box each: ticking one leaves the other as it was.
    [Fact]
    public void Deaths_and_pvp_deaths_have_their_own_screenshot_box()
    {
        var died = Moments.All.Single(m => m.Key == "died");
        var pvpDied = Moments.All.Single(m => m.Key == "pvpdied");
        Assert.NotEqual(died.Shot, pvpDied.Shot);
        Assert.Contains(pvpDied.Shot, EventKinds.ShotKinds);
        Assert.Equal("pvpdied", Moments.ShotOf(new Entry { Kind = "died", Pvp = true }));
        Assert.Equal("died", Moments.ShotOf(new Entry { Kind = "died" }));
        Assert.Equal("loot", Moments.ShotOf(new Entry { Kind = "loot", Quality = 4 }));

        var s = new FlavorSettings();
        s.SetShot(died.Shot!, true);
        Assert.True(s.Shoots("died"));
        Assert.False(s.Shoots("pvpdied"));
        s.SetShot(pvpDied.Shot!, true);
        s.SetShot(died.Shot!, false);
        Assert.False(s.Shoots("died"));
        Assert.True(s.Shoots("pvpdied"));
    }

    // Configs from before keep what the shared box said, for both rows.
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public void Pvp_death_screenshots_start_like_the_death_box(bool shot, bool attach)
    {
        var s = new FlavorSettings
        {
            Screenshot = new() { ["died"] = shot, ["level"] = true },
            PostScreenshot = new() { ["died"] = attach },
        };
        s.TakePvpDiedShotFromDied();
        Assert.True(s.HasPvpDiedShot);
        Assert.Equal(shot, s.Shoots("pvpdied"));
        Assert.Equal(shot && attach, s.PostsShot("pvpdied"));
        Assert.Equal(s.Shoots("died"), s.Shoots("pvpdied"));

        var fresh = new FlavorSettings(); // no "died" box yet: both stay off
        fresh.TakePvpDiedShotFromDied();
        Assert.False(fresh.Shoots("pvpdied"));
    }

    // The addon screenshots a death by the same box as the app; with Settings.lua from an app before
    // the split (no pvpdied), a PvP death still goes by "died".
    [Theory]
    [InlineData(false, false, "died")]
    [InlineData(true, false, "pvpdied")]
    [InlineData(true, true, "died")]
    public void The_addon_picks_the_death_screenshot_box_like_the_app(bool pvp, bool oldSettings, string expected)
    {
        var s = new FlavorSettings();
        s.SetShot("died", true);
        var dir = Path.Combine(Path.GetTempPath(), "wct-shot-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(dir, "Interface", "AddOns", "WoWCharacterTracker"));
        try
        {
            AddonInstaller.WriteSettings(dir, s);
            var settings = File.ReadAllText(Path.Combine(dir, "Interface", "AddOns", "WoWCharacterTracker", "Settings.lua"));
            Assert.Contains("pvpdied = false", settings);
            var script = new Script();
            script.DoString(settings);
            if (oldSettings) script.DoString("WoWCharacterTrackerSettings.screenshot.pvpdied = nil");
            script.DoString("WoWCharacterTrackerDB = { events = {}, live = false } function CreateFrame() return { SetScript = function() end } end Screenshot = nil");
            var ns = new Table(script);
            foreach (var file in new[] { "Shared.lua", "LiveGrid.lua" })
                script.Call(script.LoadString(AddonFile(file)), "WoWCharacterTracker", ns);
            var ev = script.DoString($"return {{ kind = 'died', level = 20, pvp = {(pvp ? "true" : "nil")} }}");
            Assert.Equal(expected, script.Call(ns.Get("shotKind"), ev).String);
            if (!oldSettings) Assert.Equal(Moments.ShotOf(new Entry { Kind = "died", Pvp = pvp }), expected);
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [Fact]
    public void Moments_name_the_row_an_event_belongs_to()
    {
        Assert.Equal("maxlevel", Moments.KeyOf(new Entry { Kind = "level", MaxLevel = true }));
        Assert.Equal("level", Moments.KeyOf(new Entry { Kind = "level" }));
        Assert.Equal("rare", Moments.KeyOf(new Entry { Kind = "loot", Quality = 3 }));
        Assert.Equal("epic", Moments.KeyOf(new Entry { Kind = "loot", Quality = 5 }));
        Assert.Equal("followed", Moments.KeyOf(new Entry { Kind = "loot", Quality = 3, Followed = true }));
        Assert.Equal("pvpdied", Moments.KeyOf(new Entry { Kind = "died", Pvp = true }));
        Assert.Equal("died", Moments.KeyOf(new Entry { Kind = "died" }));
        Assert.Equal("boss", Moments.KeyOf(new Entry { Kind = "ask", AskedKind = "boss" }));
        Assert.Null(Moments.KeyOf(new Entry { Kind = "test" }));
        // Every row's key is a moment KeyOf can give (the webhook chips match real events).
        Assert.All(Moments.WebhookPresets.SelectMany(p => p.Keys ?? []), k => Assert.Contains(k, Moments.WebhookChoices.Select(c => c.Key)));
    }

    [Fact]
    public void Webhooks_can_take_only_some_moments()
    {
        var config = new Config();
        var all = new WebhookInfo { Name = "all" };
        var deaths = new WebhookInfo { Name = "deaths", Moments = ["death", "died"] };
        config.Webhooks.AddRange([all, deaths]);
        foreach (var w in config.Webhooks) config.SetActive(Flavors.Forever, w, true);

        Assert.Equal(["all", "deaths"], config.WebhooksFor(Flavors.Forever, "x", "Normal", false, "died").Select(w => w.Name));
        Assert.Equal(["all"], config.WebhooksFor(Flavors.Forever, "x", "Normal", false, "pvpdied").Select(w => w.Name));
        Assert.Equal(["all"], config.WebhooksFor(Flavors.Forever, "x", "Normal", false, "epic").Select(w => w.Name));
        Assert.Equal(["all", "deaths"], config.WebhooksFor(Flavors.Forever, "x", "Normal", false).Select(w => w.Name)); // not a moment: everyone
        Assert.False(deaths.AcceptsMoment(Moments.Recap));
    }

    [Fact]
    public void Everything_leaves_other_deaths_off()
    {
        var s = new FlavorSettings();
        SharingPresets.Apply(s, Flavors.Forever, SharingPresets.Everything);
        Assert.False(s.PostDied);
        Assert.False(s.PostPvpDied);
        Assert.True(s.PostDeaths);
    }

    [Fact]
    public void Webhooks_follow_rulesets_and_tags()
    {
        var config = new Config();
        var all = new WebhookInfo { Name = "all" };
        var hardcore = new WebhookInfo { Name = "hc", ForeverRulesets = ["Hardcore"] };
        var mains = new WebhookInfo { Name = "mains", Tags = ["Main"] };
        config.Webhooks.AddRange([all, hardcore, mains]);
        foreach (var w in config.Webhooks) { config.SetActive(Flavors.Forever, w, true); config.SetActive(Flavors.Retail, w, true); }
        config.CharacterTags["main"] = ["Main"];

        Assert.Equal(["all", "hc"], config.WebhooksFor(Flavors.Forever, "alt", "", hardcore: true).Select(w => w.Name));
        Assert.Equal(["all", "mains"], config.WebhooksFor(Flavors.Forever, "main", "Normal", hardcore: false).Select(w => w.Name));
        Assert.Equal(["all", "hc", "mains"], config.WebhooksFor(Flavors.Retail, "main", "", hardcore: false).Select(w => w.Name)); // no rulesets on Retail
    }

    [Fact]
    public void Console_line_is_the_highlight_with_the_name()
    {
        Assert.Equal("Zeb killed Edwin VanCleef (The Deadmines)", Tracker.Describe(new Entry { Kind = "boss", Char = "Zeb", Boss = "Edwin VanCleef", Instance = "The Deadmines" }));
        Assert.Equal("Zeb won a duel against Grimtusk", Tracker.Describe(new Entry { Kind = "duel", Char = "Zeb", Opponent = "Grimtusk" }));
        Assert.Equal("Zeb dinged level 12 in 18m 4s", Tracker.Describe(new Entry { Kind = "level", Char = "Zeb", Level = 12, Seconds = 18 * 60 + 4 }));
    }

    [Fact]
    public void Kinds_only_with_ratings_are_left_out_elsewhere()
    {
        Assert.False(EventKinds.OfferedIn("mplus", Flavors.Forever.HasRatings));
        Assert.True(EventKinds.OfferedIn("mplus", Flavors.Retail.HasRatings));
        Assert.True(EventKinds.OfferedIn("legendary", hasRatings: false)); // an alert kind, not an event kind
        Assert.True(EventKinds.OfferedIn("legendary", hasRatings: true));
        // Retail swaps end boss kills for Mythic+ runs.
        Assert.True(EventKinds.OfferedIn("boss", Flavors.Forever.HasRatings));
        Assert.False(EventKinds.OfferedIn("boss", Flavors.Retail.HasRatings));
        Assert.False(EventKinds.OfferedIn("death", Flavors.Retail.HasRatings));
        Assert.False(EventKinds.OfferedIn("makgora", Flavors.Retail.HasRatings));
        Assert.True(EventKinds.OfferedIn("death", Flavors.Forever.HasRatings));
        Assert.True(EventKinds.OfferedIn("makgora", Flavors.Forever.HasRatings));
        Assert.False(EventKinds.OfferedIn("keyrun", Flavors.Forever.HasRatings));
        Assert.True(EventKinds.OfferedIn("keyrun", Flavors.Retail.HasRatings));
    }

    // The group on a highlight: each name in its class color, then the spec, or the class for groups
    // recorded before the addon knew specs.
    [Fact]
    public void Group_members_show_their_spec_when_known()
    {
        var e = new Entry { Group = "Dreadus~90~DEMONHUNTER~Demon Hunter~Night Elf~ArgentDawn~Havoc,Renniz~90~PRIEST~Priest~Troll~Stormscale" };
        var parts = GroupPart.Of(e.Members);
        Assert.Equal(["With Dreadus (90 Havoc),", "Renniz (90 Priest)"], parts.Select(p => p.Lead + p.Name + p.Rest));
        Assert.Equal(Color.FromRgb(0xA3, 0x30, 0xC9), parts[0].Brush.Color);
    }

    [Fact]
    public void Key_runs_read_from_the_live_channel_and_say_how_they_went()
    {
        var e = Payload.Parse("i=:keyrun:503:1000;g=1403-0A1B2C3D;k=keyrun;n=Zeb;I=Ara-Kara%2C City of Echoes;kl=12;ku=2;d=1601;T=2847")!;
        Assert.Equal((12, 2, 1601L, 2847), (e.KeyLevel, e.Upgrades, e.Seconds, e.Rating));
        Assert.Equal("Zeb timed +12 Ara-Kara, City of Echoes (+2)", Tracker.Describe(e));
        Assert.Equal("Zeb finished +12 Ara-Kara, City of Echoes (over time)", Tracker.Describe(e with { Upgrades = 0 }));
        Assert.Equal("26:41", Format.Clock(1601));
        Assert.Equal("1:02:09", Format.Clock(3729));
        Assert.Equal("TIMED!", StreamSnapshot.AlertFor(e)!.Title);
        Assert.Null(StreamSnapshot.AlertFor(e with { Upgrades = 0 }));
    }
}
