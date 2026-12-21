namespace WoWCharacterTracker.Tests;

public class DiscordPausedTests
{
    static Entry Level(int level) => new() { Kind = "level", Guid = "g1", Level = level, At = 1 };

    [Fact]
    public void Paused_tab_wants_nothing()
    {
        var s = Flavors.Forever.Defaults();
        Assert.True(s.Wants(Level(30), []));
        s.DiscordPaused = true;
        Assert.False(s.Wants(Level(30), []));
        Assert.False(s.Wants(new Entry { Kind = "loot", Guid = "g1", Quality = 5, At = 1 }, []));
    }
}

// A milestone posts only on a step set on the Sharing page, whatever step the addon recorded: a game
// still running on Settings.lua from before the change (or the addon's defaults) records 75 Skinning.
public class MilestoneStepTests
{
    static Entry Profession(int step) => new() { Kind = "profession", Guid = "g1", Profession = "Skinning", Step = step, Rating = step, At = 1 };

    [Fact]
    public void Profession_steps_not_set_are_not_posted()
    {
        var s = Flavors.Forever.Defaults();
        s.ProfessionSteps = [150, 225, 300];
        Assert.False(s.Wants(Profession(75), []));
        Assert.True(s.Wants(Profession(150), []));
        Assert.True(s.Wants(Profession(0), [])); // no step from an older addon: posts as before
        s.PostProfessions = false;
        Assert.False(s.Wants(Profession(150), []));
    }

    [Fact]
    public void Rating_steps_not_set_are_not_posted()
    {
        var s = Flavors.Forever.Defaults();
        s.PostMPlus = s.PostPvp = true;
        s.MPlusSteps = [2500];
        s.PvpSteps = [1800];
        Assert.False(s.Wants(new Entry { Kind = "mplus", Guid = "g1", Step = 2000, Rating = 2010, At = 1 }, []));
        Assert.True(s.Wants(new Entry { Kind = "mplus", Guid = "g1", Step = 2500, Rating = 2510, At = 1 }, []));
        Assert.False(s.Wants(new Entry { Kind = "pvp", Guid = "g1", Step = 1600, Rating = 1610, At = 1 }, []));
        Assert.True(s.Wants(new Entry { Kind = "pvp", Guid = "g1", Step = 1800, Rating = 1805, At = 1 }, []));
    }
}

public class HomeFeedTests
{
    [Fact]
    public void Level_ups_get_a_line_with_how_long_they_took()
    {
        var row = HighlightRow.From(new Entry { Kind = "level", Level = 40, Seconds = 3600 + 12 * 60, At = 1 });
        Assert.Equal("Reached level 40", row.Text);
        Assert.Equal("Took 1h 12m", row.Detail);
        Assert.Equal("Reached max level 60", HighlightRow.From(new Entry { Kind = "level", Level = 60, MaxLevel = true, At = 1 }).Text);
    }

    // Your own run of level-ups is one row with a row per level; posting a level marks it, and the
    // run says Posted once every level went.
    [Fact]
    public void A_run_of_your_level_ups_is_posted_level_by_level()
    {
        var snap = Snapshot.Of(new Entry { Guid = "Player-1-A", Char = "Aria", Realm = "Realm", Level = 6, At = 30 });
        var lookup = new GameLookup(Flavors.Forever, () => { });
        var aria = CharacterRow.Build(new TrackerData([], [snap]), Flavors.Forever, lookup).Single();
        List<Entry> run = new[] { 6, 5 }.Select(l => new Entry { Id = $"Player-1-A:{l}", Kind = "level", Guid = "Player-1-A", Level = l, Seconds = 600, At = 20 + l }).ToList();
        var levels = run.Select(e => new MomentRow(HighlightRow.From(e), aria, false)).ToList();
        var home = new HomeViewModel(Flavors.Forever, lookup);
        home.Feed.Add(new MomentRow(HighlightRow.From(run[0]), aria, false, run, levels));

        var row = home.Feed[0];
        Assert.True(row.HasMoments);
        Assert.Equal("reached levels ", row.Verb.TrimStart());
        Assert.Equal("5 to 6", row.Subject);
        Assert.StartsWith("Level 6  ·  took 10m", row.MomentsTip, StringComparison.Ordinal);
        Assert.Equal("Level 5", levels[1].MomentName);

        home.MarkPosted("Player-1-A:5");
        Assert.True(levels[1].Posted);
        Assert.False(levels[0].Posted || row.Posted);
        home.MarkPosted("Player-1-A:6");
        Assert.True(row.Posted);
    }

    // Friends on Home: each friend once (their newest character), the one seen last first.
    [Fact]
    public void Friends_are_each_friend_once_latest_seen_first()
    {
        var now = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);
        CharacterRow Friend(string guid, string tag, int minutesAgo)
        {
            var snap = Snapshot.Of(new Entry { Guid = guid, Char = guid, Realm = "Firemaw", Level = 40, At = now.AddMinutes(-minutesAgo).ToUnixTimeSeconds() });
            var row = CharacterRow.Build(new TrackerData([], [snap]), Flavors.Forever, new GameLookup(Flavors.Forever, () => { })).Single();
            row.FriendTag = tag;
            return row;
        }
        List<CharacterRow> all = [Friend("a1", "Ann#1", 50), Friend("a2", "Ann#1", 5), Friend("b1", "Bob#2", 20), Friend("c1", "Cid#3", 4000)];
        Assert.Equal(["a2", "b1", "c1"], HomeViewModel.LatestFriends(all, 6).Select(r => r.Guid));
        Assert.Equal(["a2", "b1"], HomeViewModel.LatestFriends(all, 2).Select(r => r.Guid));
    }

    [Fact]
    public void Sent_ids_are_the_events_posted_to_a_webhook()
    {
        var sent = Tracker.SentIdsOf(["a", "b@hook1", "b@hook2", "c@hook1"]);
        Assert.Equal(["b", "c"], sent.Order());
    }
}

public class PageMatchTests
{
    [Theory]
    [InlineData("items", "characters|items|professions|followed", true)]
    [InlineData("sharing", "sharing", true)]
    [InlineData("friends", "characters|items", false)]
    [InlineData(null, "characters", false)]
    public void A_tab_can_cover_several_pages(string? page, string tab, bool expected) =>
        Assert.Equal(expected, WoWCharacterTracker.Ui.PageMatch.Matches(page, tab));
}

public class MomentsTests
{
    [Fact]
    public void Every_announce_and_ask_kind_has_a_row()
    {
        string[] announced = ["level", "maxlevel", "boss", "keyrun", "loot", "rare", "followed", "mount", "duel", "makgora", "bg", "profession", "achievement", "reputation", "weekly", "mplus", "pvp", "death"];
        Assert.Equal(announced.Order(), Moments.All.Select(m => m.Announce).OfType<string>().Order());
        // The defaults (boss, rare, epic) are among the moments that can be asked about.
        Assert.Subset(Moments.All.Select(m => m.Ask).OfType<string>().ToHashSet(), FlavorSettings.AllAskKinds.ToHashSet());
        Assert.Equal(["followed"], Moments.All.Where(m => m.Ask is null).Select(m => m.Key).Where(k => k is not ("run" or "died" or "pvpdied")));
    }

    // A config from before legacy achievements, on any preset, is still that preset once the new row
    // takes the profession row's choices (ConfigStore.Load).
    [Theory]
    [InlineData(SharingPresets.Quiet)]
    [InlineData(SharingPresets.Normal)]
    [InlineData(SharingPresets.Everything)]
    public void Old_configs_keep_their_preset_when_legacy_achievements_come(string preset)
    {
        var s = new FlavorSettings();
        SharingPresets.Apply(s, Flavors.Forever, preset);
        // As an older app saved it: nothing about achievements, the post switch at its default.
        s.PostAchievements = true;
        s.Screenshot.Remove("achievement");
        s.PostScreenshot.Remove("achievement");
        s.AnnounceKinds.Remove("achievement");
        s.AnnouncePartyKinds?.Remove("achievement");
        s.AskKinds?.Remove("achievement");

        s.TakeAchievementsFromProfessions();

        Assert.Equal(preset, SharingPresets.Detect(s, Flavors.Forever));
        Assert.True(s.HasAchievements);
    }

    // The same for reputation milestones, which take the profession row's choices too.
    [Theory]
    [InlineData(SharingPresets.Quiet)]
    [InlineData(SharingPresets.Normal)]
    [InlineData(SharingPresets.Everything)]
    public void Old_configs_keep_their_preset_when_reputation_milestones_come(string preset)
    {
        foreach (var flavor in new[] { Flavors.Forever, Flavors.Retail })
        {
            var s = new FlavorSettings();
            SharingPresets.Apply(s, flavor, preset);
            s.PostReputations = true;
            s.Screenshot.Remove("reputation");
            s.PostScreenshot.Remove("reputation");
            s.AnnounceKinds.Remove("reputation");
            s.AnnouncePartyKinds?.Remove("reputation");
            s.AskKinds?.Remove("reputation");

            s.TakeReputationsFromProfessions();

            Assert.Equal(preset, SharingPresets.Detect(s, flavor));
            Assert.True(s.HasReputations);
        }
    }

    // Deaths that aren't hardcore came later and are off on every preset: a config saved before them
    // (no screenshot box for "died") keeps its preset.
    [Theory]
    [InlineData(SharingPresets.Quiet)]
    [InlineData(SharingPresets.Normal)]
    [InlineData(SharingPresets.Everything)]
    public void Old_configs_keep_their_preset_when_other_deaths_come(string preset)
    {
        foreach (var flavor in new[] { Flavors.Forever, Flavors.Retail })
        {
            var s = new FlavorSettings();
            SharingPresets.Apply(s, flavor, preset);
            s.Screenshot.Remove("died");
            s.PostScreenshot.Remove("died");

            Assert.Equal(preset, SharingPresets.Detect(s, flavor));
        }
    }

    // The lowest standing that posts goes to the addon with the post rules, and shows under the row's name.
    [Fact]
    public void The_reputation_standing_reaches_the_addon_and_the_table()
    {
        var s = new FlavorSettings();
        var row = Moments.All.Single(m => m.Key == "reputation");
        Assert.Equal("Exalted", Moments.Rule(row, s));
        s.ReputationFrom = 6;
        Assert.Equal("Honored and up", Moments.Rule(row, s));

        var dir = Path.Combine(Path.GetTempPath(), "wct-rep-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(dir, "Interface", "AddOns", "WoWCharacterTracker"));
        try
        {
            AddonInstaller.WriteSettings(dir, s);
            var lua = File.ReadAllText(Path.Combine(dir, "Interface", "AddOns", "WoWCharacterTracker", "Settings.lua"));
            Assert.Contains("reputation = true, reputationFrom = 6,", lua);
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    // The same for the weekly satchel, which takes the legacy achievement row's choices.
    [Theory]
    [InlineData(SharingPresets.Quiet)]
    [InlineData(SharingPresets.Normal)]
    [InlineData(SharingPresets.Everything)]
    public void Old_configs_keep_their_preset_when_the_weekly_satchel_comes(string preset)
    {
        var s = new FlavorSettings();
        SharingPresets.Apply(s, Flavors.Forever, preset);
        s.PostWeekly = true;
        s.Screenshot.Remove("weekly");
        s.PostScreenshot.Remove("weekly");
        s.AnnounceKinds.Remove("weekly");
        s.AnnouncePartyKinds?.Remove("weekly");
        s.AskKinds?.Remove("weekly");

        s.TakeWeeklyFromAchievements();

        Assert.Equal(preset, SharingPresets.Detect(s, Flavors.Forever));
        Assert.True(s.HasWeekly);
    }

    [Fact]
    public void Every_shot_kind_is_in_the_table() =>
        Assert.Equal(EventKinds.ShotKinds.Order(), Moments.All.Select(m => m.Shot).OfType<string>().Distinct().Order());

    [Fact]
    public void Every_alert_is_a_stream_alert_kind() =>
        Assert.All(Moments.All.Select(m => m.Alert).OfType<string>(), a => Assert.Contains(a, StreamOptions.AllAlertKinds));

    [Fact]
    public void Games_get_their_own_rows()
    {
        var forever = Moments.For(Flavors.Forever).Select(m => m.Key).ToList();
        var retail = Moments.For(Flavors.Retail).Select(m => m.Key).ToList();
        Assert.Contains("boss", forever);
        Assert.Contains("death", forever);
        Assert.DoesNotContain("keyrun", forever);
        Assert.Contains("keyrun", retail);
        Assert.Contains("mplus", retail);
        Assert.DoesNotContain("makgora", retail);
    }

    [Fact]
    public void Post_column_reads_and_writes_the_settings_field()
    {
        var s = new FlavorSettings();
        var epic = Moments.All.Single(m => m.Key == "epic");
        epic.SetPost(s, true);
        Assert.True(s.PostEpic);
        Assert.True(epic.GetPost(s));
    }

    [Fact]
    public void Every_row_can_be_tested() =>
        Assert.All(Moments.All, m => Assert.False(string.IsNullOrEmpty(m.Test)));

    [Fact]
    public void Level_rule_reads_like_a_sentence()
    {
        var s = Flavors.Forever.Defaults();
        Assert.Equal("every 5 to 30, then every level", Moments.Rule(Moments.All[0], s));
        (s.LevelEveryBefore, s.LevelEveryAfter) = (1, 1);
        Assert.Equal("every level", Moments.Rule(Moments.All[0], s));
    }
}

public class SharingRowTests
{
    static SharingRow Row(string key, FlavorSettings s, Action? inGame = null, List<string>? alerts = null) =>
        new(Moments.All.Single(m => m.Key == key), s, () => alerts ?? [], () => { }, inGame ?? (() => { }), () => { });

    [Fact]
    public void Guild_box_edits_the_announce_list_and_marks_in_game_changed()
    {
        var s = Flavors.Forever.Defaults();
        s.AnnounceKinds = [];
        var inGame = 0;
        var row = Row("mount", s, () => inGame++);
        row.Guild = true;
        Assert.Contains("mount", s.AnnounceKinds);
        Assert.Equal(1, inGame);
        Assert.False(row.Group);
    }

    [Fact]
    public void Group_box_starts_from_the_guild_list_in_old_configs()
    {
        var s = new FlavorSettings { AnnounceKinds = ["level", "mount"], AnnouncePartyKinds = null };
        var row = Row("level", s);
        Assert.True(row.Group);
        row.Group = false;
        Assert.Equal(["mount"], s.AnnouncePartyKinds);
        Assert.Contains("level", s.AnnounceKinds);
    }

    [Fact]
    public void Shot_box_shoots_and_attaches()
    {
        var s = new FlavorSettings();
        var row = Row("boss", s);
        row.Shot = true;
        Assert.True(s.PostsShot("boss"));
    }

    [Fact]
    public void Alert_box_edits_the_stream_list()
    {
        List<string> alerts = [];
        Row("duel", new FlavorSettings(), alerts: alerts).Alert = true;
        Assert.Equal(["duel"], alerts);
    }

    [Fact]
    public void Rows_without_a_column_say_so()
    {
        var rare = Row("rare", new FlavorSettings());
        Assert.True(rare.HasShot); // loot's, shared with epic
        Assert.True(rare.HasAnnounce); // its own chat switch
        Assert.True(rare.HasAsk);
        Assert.False(Row("followed", new FlavorSettings()).HasAsk); // always posted when Discord is on
        Assert.False(Row("followed", new FlavorSettings()).HasShot); // loot or a mount: no one kind to shoot
    }

    // Max level is a level-up and rare loot is loot: their screenshot box is that event's, so ticking
    // one ticks the other.
    [Fact]
    public void Same_event_rows_share_their_screenshot()
    {
        var s = new FlavorSettings();
        Row("maxlevel", s).Shot = true;
        Assert.True(Row("level", s).Shot);
        Row("rare", s).Shot = true;
        Assert.True(Row("epic", s).Shot);
    }
}

public class SharingPresetsTests
{
    public static TheoryData<string, string> Cases()
    {
        var data = new TheoryData<string, string>();
        foreach (var f in Flavors.All)
            foreach (var p in SharingPresets.Keys) data.Add(f.Key, p);
        return data;
    }

    static Flavor F(string key) => Flavors.All.Single(f => f.Key == key);

    [Theory, MemberData(nameof(Cases))]
    public void Applied_preset_is_detected(string flavor, string preset)
    {
        var s = F(flavor).Defaults();
        SharingPresets.Apply(s, F(flavor), preset);
        Assert.Equal(preset, SharingPresets.Detect(s, F(flavor)));
    }

    [Theory, MemberData(nameof(Cases))]
    public void Preset_leaves_personal_settings_alone(string flavor, string preset)
    {
        var s = F(flavor).Defaults();
        s.ActiveWebhookIds = ["a"];
        s.AnnounceGuild = true;
        s.DiscordPaused = true;
        s.NameStyle = "first";
        s.FollowedItems = [new FollowedItem(19019, "Thunderfury")];
        s.Ignored = ["g"];
        s.Path = "x";
        SharingPresets.Apply(s, F(flavor), preset);
        Assert.Equal(["a"], s.ActiveWebhookIds);
        Assert.True(s.AnnounceGuild);
        Assert.True(s.DiscordPaused);
        Assert.Equal("first", s.NameStyle);
        Assert.Single(s.FollowedItems);
        Assert.Contains("g", s.Ignored);
        Assert.Equal("x", s.Path);
    }

    [Fact]
    public void Retail_presets_never_turn_on_forever_kinds()
    {
        foreach (var p in SharingPresets.Keys)
        {
            var s = Flavors.Retail.Defaults();
            SharingPresets.Apply(s, Flavors.Retail, p);
            Assert.False(s.PostBosses || s.PostDeaths || s.PostMakgora);
            Assert.Empty(s.AskKinds!);
            Assert.DoesNotContain("boss", s.AnnounceKinds);
        }
    }

    [Fact]
    public void The_game_defaults_are_normal()
    {
        foreach (var f in Flavors.All)
        {
            var s = f.Defaults();
            Assert.Equal(SharingPresets.Normal, SharingPresets.Detect(s, f));
        }
    }

    [Fact]
    public void A_mix_is_custom()
    {
        var s = Flavors.Forever.Defaults();
        SharingPresets.Apply(s, Flavors.Forever, SharingPresets.Quiet);
        s.PostDuels = true;
        Assert.Equal(SharingPresets.Custom, SharingPresets.Detect(s, Flavors.Forever));
    }

    // A preset picked in the addon window comes back in gameSettings and is applied on sync.
    [Fact]
    public void A_preset_picked_in_game_is_read_and_applied()
    {
        var game = SavedVariables.ReadInGame(new MoonSharp.Interpreter.Script().DoString("return { at = 5, preset = 'quiet' }"));
        Assert.Equal("quiet", game!.Preset);

        var s = Flavors.Forever.Defaults();
        Assert.True(SharingPresets.TakeFromGame(s, Flavors.Forever, game.Preset));
        Assert.Equal(SharingPresets.Quiet, SharingPresets.Detect(s, Flavors.Forever));
        Assert.False(SharingPresets.TakeFromGame(s, Flavors.Forever, "quiet")); // already so
        Assert.False(SharingPresets.TakeFromGame(s, Flavors.Forever, "custom")); // not something to apply
        Assert.False(SharingPresets.TakeFromGame(s, Flavors.Forever, null)); // an older addon
    }

    // A change made in game comes with the preset the addon last saw: taking it never puts that
    // preset back over the change (seen with the level steps on 0.41.1).
    [Fact]
    public void A_change_in_game_isnt_undone_by_the_preset_it_came_with()
    {
        var s = Flavors.Forever.Defaults();
        SharingPresets.Apply(s, Flavors.Forever, SharingPresets.Normal);
        var game = SavedVariables.ReadInGame(new MoonSharp.Interpreter.Script().DoString(
            "return { at = 5, preset = 'normal', filters = { split = 30, before = 2, after = 1, rareBoe = true, firstKill = true } }"));
        Assert.True(SharingPresets.TakeInGame(s, Flavors.Forever, game, out var applied));
        Assert.Null(applied);
        Assert.Equal(2, s.LevelEveryBefore);

        // A different one picked in game by an addon that can't apply it itself still goes in.
        var picked = SavedVariables.ReadInGame(new MoonSharp.Interpreter.Script().DoString("return { at = 6, preset = 'quiet' }"));
        Assert.True(SharingPresets.TakeInGame(s, Flavors.Forever, picked, out applied));
        Assert.Equal(SharingPresets.Quiet, applied);
    }

    // The Discord and screenshot boxes changed in the addon's Sharing tab come back in gameSettings.
    [Fact]
    public void Discord_and_screenshot_boxes_changed_in_game_are_taken()
    {
        var s = Flavors.Forever.Defaults();
        var game = SavedVariables.ReadInGame(new MoonSharp.Interpreter.Script().DoString(
            "return { at = 5, posts = { epic = false, duel = true, level = false }, screenshot = { mount = true, loot = false } }"));
        Assert.True(s.TakeInGame(game));
        Assert.False(s.PostEpic);
        Assert.True(s.PostDuels);
        Assert.False(s.PostLevels);
        Assert.True(s.Shoots("mount") && s.PostsShot("mount"));
        Assert.False(s.Shoots("loot"));
    }

    [Fact]
    public void Settings_lua_says_which_preset_matches()
    {
        var dir = Path.Combine(Path.GetTempPath(), "wct-preset-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(AddonInstaller.TargetDir(dir));
        try
        {
            AddonInstaller.WriteSettings(dir, Flavors.Forever.Defaults(), preset: SharingPresets.Normal);
            Assert.Contains("preset = \"normal\",", File.ReadAllText(Path.Combine(AddonInstaller.TargetDir(dir), "Settings.lua")));
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [Fact]
    public void Everything_posts_every_level()
    {
        var s = Flavors.Forever.Defaults();
        SharingPresets.Apply(s, Flavors.Forever, SharingPresets.Everything);
        Assert.All(Enumerable.Range(2, 59), l => Assert.True(s.LevelWanted(l)));
    }

    [Fact]
    public void Quiet_posts_every_tenth_level()
    {
        var s = Flavors.Forever.Defaults();
        SharingPresets.Apply(s, Flavors.Forever, SharingPresets.Quiet);
        Assert.True(s.LevelWanted(20));
        Assert.False(s.LevelWanted(25));
        Assert.True(s.PostEpic);
        Assert.False(s.PostMounts);
    }
}

public class AccountGoldTests
{
    static CharacterRow Row(string guid, long money)
    {
        var snap = Snapshot.Of(new Entry { Guid = guid, Char = guid, Realm = "Firemaw", Level = 40, Money = money, At = 1_800_000_000 });
        return CharacterRow.Build(new TrackerData([], [snap]), Flavors.Forever, new GameLookup(Flavors.Forever, () => { })).Single();
    }

    // Like the addon: the Gold tile's label adds up every character's gold.
    [Fact]
    public void Gold_label_is_the_account_total()
    {
        var hero = Row("a", 4_980_000);
        List<CharacterRow> rows = [hero, Row("b", 120_000_000), Row("c", 0)];
        Assert.Equal("12,498g account", HomeViewModel.AccountGold(rows, hero));
    }

    [Fact]
    public void Gold_label_is_plain_with_no_other_gold()
    {
        var hero = Row("a", 4_980_000);
        Assert.Equal("Gold", HomeViewModel.AccountGold([hero, Row("c", 0)], hero));
        Assert.Equal("Gold", HomeViewModel.AccountGold([], null));
    }

    [Fact]
    public void Test_characters_stay_out_of_a_real_total()
    {
        var hero = Row("a", 10_000);
        Assert.Equal("Gold", HomeViewModel.AccountGold([hero, Row(TestCharacters.GuidPrefix + "x", 50_000_000)], hero));
    }
}
