using WoWCharacterTracker.Services.Discord;

namespace WoWCharacterTracker.Tests;

public class RealmTextTests
{
    [Theory]
    [InlineData("eu", "CAMWOW EU5 Realm 6 PvP", "EU · PvP")]
    [InlineData("eu", "CAMWOW EU5 Realm 2 Normal", "EU · Normal")]
    [InlineData("eu", "CAMWOWEU5Realm1RPPvP", "EU · RP-PvP")]
    [InlineData("eu", "Tarren Mill", "EU · Tarren Mill")]
    [InlineData("eu", "Some Realm PvP", "EU · Some Realm PvP")] // not Forever's naming: kept whole
    [InlineData("", "Firemaw", "Firemaw")]
    [InlineData("us", "", "")]
    public void Forever_realms_show_their_type(string region, string realm, string expected) =>
        Assert.Equal(expected, Realms.Label(region, realm));

    // Forever's client stopped giving the realm name: characters seen since have "" and get the
    // realm seen before on the same server (the GUID's number), so "EU · PvP" stays under the name.
    [Fact]
    public void A_character_without_a_realm_gets_the_one_seen_on_its_server()
    {
        Assert.Equal("CAMWOW EU5 Realm 6 PvP", Realms.Of("Player-96948-04643EB4", "CAMWOW EU5 Realm 6 PvP"));
        Assert.Equal("CAMWOW EU5 Realm 6 PvP", Realms.Of("Player-96948-0065F3EA", ""));
        Assert.Equal("EU · PvP", Realms.Label("eu", Realms.Of("Player-96948-016EC15A", "")));
        Assert.Equal("", Realms.Of("Player-96999-016EC15A", "")); // nothing seen there: nothing made up
        Assert.Equal("", Realms.Of("Test-Zeb", ""));
    }

    [Fact]
    public void A_friends_realm_never_replaces_one_seen_on_our_own_characters()
    {
        Realms.Of("Player-96950-0065F3EA", "CAMWOW EU5 Realm 4 PvP");
        Assert.Equal("Something else", Realms.Of("Player-96950-00000001", "Something else", fromFriend: true));
        Assert.Equal("CAMWOW EU5 Realm 4 PvP", Realms.Of("Player-96950-00000002", ""));
        Realms.Of("Player-96951-00000001", "CAMWOW EU5 Realm 2 Normal", fromFriend: true); // new server: learned
        Assert.Equal("CAMWOW EU5 Realm 2 Normal", Realms.Of("Player-96951-0065F3EA", ""));
    }

    [Fact]
    public void Events_and_rows_without_a_realm_get_it_from_the_same_server()
    {
        Entry.From(k => k switch { "id" => "Player-96952-01:1", "guid" => "Player-96952-01", "realm" => "CAMWOW EU5 Realm 6 PvP", _ => "" }, _ => 0);
        var e = Entry.From(k => k switch { "id" => "Player-96952-02:1", "guid" => "Player-96952-02", _ => "" }, _ => 0);
        Assert.Equal("CAMWOW EU5 Realm 6 PvP", e.Realm);
    }
}

public class TalentLinkTests
{
    [Fact]
    public void Forever_link_has_wowheads_v2_prefix()
    {
        // The code Wowhead's own "Copy talents" gives for 16 points in Retribution.
        Assert.Equal("https://www.wowhead.com/forever/talent-calc/paladin/v2--05203021201",
            Wowhead.ForeverTalentUrl("PALADIN", "--05203021201"));
    }

    [Fact]
    public void No_code_opens_the_empty_calculator()
    {
        Assert.Equal("https://www.wowhead.com/forever/talent-calc/warrior", Wowhead.ForeverTalentUrl("WARRIOR", ""));
    }
}

public class WowheadCacheTests
{
    const string Html = "<table><tr><td><b class=\"q4\">Magic Broom</b></td></tr></table>";

    [Fact]
    public void Cache_keeps_the_html_unescaped_and_leaves_the_text_out()
    {
        var json = Wowhead.SerializeCache(new() { ["item/33176"] = new("Magic Broom", "inv_misc_broom", 4, "", Html) });
        Assert.Contains("<b class=\\\"q4\\\">", json);
        Assert.DoesNotContain("\\u003C", json);
    }

    [Fact]
    public void Old_files_drop_the_text_when_there_is_html()
    {
        var old = """{"item/1":{"Name":"A","Icon":"a","Quality":3,"Tooltip":"A text","Html":"<b>A</b>"},"item/2":{"Name":"B","Icon":"b","Quality":2,"Tooltip":"B text","Html":null}}""";
        var cache = Wowhead.DeserializeCache(old);
        Assert.Equal("", cache["item/1"].Tooltip);
        Assert.Equal("<b>A</b>", cache["item/1"].Html);
        Assert.Equal("B text", cache["item/2"].Tooltip); // nothing to make it again from
    }
}

// The one table of WoW colors: Wowhead's c1-c13 are the classes in the game's id order.
public class GameColorsTests
{
    [Fact]
    public void Wowhead_classes_and_qualities_match_the_game()
    {
        Assert.Equal(0xC69B6D, GameColors.Wowhead["c1"]); // Warrior
        Assert.Equal(GameColors.Class("PALADIN"), GameColors.Wowhead["c2"]);
        Assert.Equal(GameColors.Class("evoker"), GameColors.Wowhead["c13"]); // any letter case
        Assert.Equal("#A335EE", GameColors.QualityHex(4));
        Assert.Equal(0xA335EE, GameColors.Wowhead["q4"]);
        Assert.Null(GameColors.Quality(-1));
        Assert.Null(GameColors.Class("NOTACLASS"));
    }
}

public class MountPostTests
{
    static readonly Entry Learned = new() { Kind = "mount", Char = "Snubbe", Mount = "Brown Horse", SpellId = 458, Level = 20 };

    // A mount from an item is known by the item, one learned straight into the journal by its spell.
    [Fact]
    public void Mount_is_known_by_its_item_else_its_spell()
    {
        Assert.Equal(("item", 5864), EventEmbeds.WowheadThing(Learned with { ItemId = 5864 }));
        Assert.Equal(("spell", 458), EventEmbeds.WowheadThing(Learned));
        Assert.Null(EventEmbeds.WowheadThing(Learned with { SpellId = 0 }));
        Assert.Null(EventEmbeds.WowheadThing(Learned with { Kind = "level" }));
    }

    [Fact]
    public void Learned_mount_links_its_spell_and_leaves_the_name_to_the_picture()
    {
        var embeds = new EventEmbeds(Flavors.Retail);
        Assert.Equal("https://www.wowhead.com/spell=458", embeds.Build(Learned, isTest: false)["url"]);
        Assert.Contains("[Brown Horse](https://www.wowhead.com/spell=458)", (string)embeds.Build(Learned, isTest: false)["description"]);
        Assert.DoesNotContain("Brown Horse", (string)embeds.Build(Learned, isTest: false, itemPicture: true)["description"]);
    }

    [Fact]
    public void Spell_id_comes_through_the_live_channel()
    {
        var e = WoWCharacterTracker.Services.LiveChannel.Payload.Parse("i=:mount:1;g=1403-0A1B2C3D;k=mount;w=Brown Horse;sp=458")!;
        Assert.Equal(458, e.SpellId);
    }
}

public class RatingTests
{
    [Theory]
    [InlineData(2850, "2~1850,7~2100", "Mythic+ 2850, 3v3 1850, Solo Shuffle 2100")]
    [InlineData(0, "9~1650,1~1720,4~1900", "2v2 1720, RBG 1900, Blitz 1650")] // the game's bracket order
    [InlineData(3100, "", "Mythic+ 3100")]
    [InlineData(0, "2~0,3~1500,x~5,7", "")] // zeros, unknown brackets and broken parts
    [InlineData(0, "", "")]
    public void Ratings_text(int score, string pvp, string expected) => Assert.Equal(expected, Format.RatingsText(score, pvp));

    // Gold reads the same on a Swedish PC as everywhere else (the stream card used Windows' language).
    [Fact]
    public void Gold_is_written_the_same_whatever_the_language()
    {
        var before = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = new("sv-SE");
        try
        {
            Assert.Equal("12,345g", Format.Gold(123_456_789));
            Assert.Equal("12,345g 67s 89c", Format.Money(123_456_789));
            Assert.Equal("5s 3c", Format.Money(503));
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = before; }
    }

    [Fact]
    public void Release_notes_read_as_plain_text_in_the_banner() =>
        Assert.Equal("• Notes in game: type /wct note.\n      ◦ Lock it.\n\nComes with the addon.",
            Format.ReleaseNotes("- **Notes in game**: type `/wct note`.\r\n  - Lock it.\r\n\r\nComes with the addon.\r\n"));

    [Fact]
    public void Release_notes_leave_out_the_release_page_part_and_show_links_as_text()
    {
        Assert.Equal("• A fix with a guide.", Format.ReleaseNotes(
            "- A fix with a [guide](https://example.com/a).\r\n\r\n<!-- release-page: the app leaves this out -->\r\n**Which file?** Pick one."));
        Assert.Equal("• A fix.", Format.ReleaseNotes("- A fix.\r\n\r\n**Which file?** Pick one."));
    }

    [Fact]
    public void Release_notes_show_section_headings_as_plain_lines() =>
        Assert.Equal("New\n\n• A thing", Format.ReleaseNotes("### New\r\n\r\n- A thing\r\n"));

    [Fact]
    public void Changelog_splits_versions_groups_and_feature_names()
    {
        var versions = Changelog.Parse("# Changelog\r\n\r\nAbout this file.\r\n\r\n## v2.0.0\r\n\r\nBig one, /reload.\r\n\r\n### New\r\n\r\n- **Notes**: type `/wct note`.\r\n  - Lock it.\r\n\r\n### Fixes and tweaks\r\n\r\n- Fixed **this**.\r\n\r\n## v1.0.0\r\n\r\n- Old style line.\r\n");

        Assert.Equal(["v2.0.0", "v1.0.0"], versions.Select(v => v.Name));
        var latest = versions[0];
        Assert.Equal("Big one, /reload.", latest.Intro);
        Assert.True(latest.Groups[0].IsNew);
        Assert.False(latest.Groups[1].IsNew);
        Assert.Equal(new ChangelogItem("Notes", ": type /wct note.", false), latest.Groups[0].Items[0]);
        Assert.Equal(new ChangelogItem("", "Lock it.", true), latest.Groups[0].Items[1]);
        Assert.Equal(new ChangelogItem("", "Fixed this.", false), latest.Groups[1].Items[0]);
        Assert.Equal("Old style line.", versions[1].Groups[0].Items[0].Text);
    }

    // The addon has its own version: the same one is left alone whatever version the app is.
    [Theory]
    [InlineData(null, "0.31.1", null)]
    [InlineData("0.31.1", "0.31.1", 0)]
    [InlineData("0.31.0", "0.31.1", -1)]
    [InlineData("0.32.0", "0.31.1", 1)]
    [InlineData("?", "0.31.1", -1)]
    [InlineData("0.31", "0.31.0", 0)]
    public void Addon_versions_compare(string? installed, string bundled, int? expected)
    {
        var result = AddonInstaller.Compare(installed, bundled);
        Assert.Equal(expected, result is null ? null : Math.Sign(result.Value));
    }

    // Only when turned on, only a build that can replace itself, never while a game runs, one try per version.
    [Theory]
    [InlineData(true, true, false, false, true)]
    [InlineData(false, true, false, false, false)]
    [InlineData(true, false, false, false, false)]
    [InlineData(true, true, true, false, false)]
    [InlineData(true, true, false, true, false)]
    public void An_update_installs_by_itself_only_when_allowed(bool optedIn, bool canInstall, bool gameRunning, bool tried, bool expected) =>
        Assert.Equal(expected, Updater.ShouldAutoInstall(optedIn, canInstall, gameRunning, tried));

    // The real file: What's new shows this version first, and every section keeps the two groups.
    [Fact]
    public void The_built_in_changelog_starts_at_this_version_and_uses_the_groups()
    {
        var all = Changelog.Recent(int.MaxValue);
        Assert.Equal($"v{Updater.Current}", all[0].Name);
        Assert.Equal(3, Changelog.Recent(3).Count);
        Assert.All(all, v =>
        {
            Assert.NotEmpty(v.Groups);
            Assert.All(v.Groups, g => Assert.Contains(g.Title, new[] { Changelog.NewTitle, Changelog.FixesTitle }));
        });
    }

    // A note edited in game replaces the app's only when it's newer; clearing counts as an edit.
    [Fact]
    public void The_newer_note_wins()
    {
        var config = new Config();
        config.SetNote("P-1", "From the app", 1000);
        Assert.False(config.TakeNewerNote(new GameNote("P-1", "Old game edit", 900)));
        Assert.True(config.TakeNewerNote(new GameNote("P-1", "", 1100)));
        Assert.Equal("", config.NoteOf("P-1"));
        Assert.Equal([new GameNote("P-1", "", 1100)], config.Notes().ToList()); // the clear still reaches the game
    }

    static InGameSettings GameChange(long at) => new(at, true, false, ["level"], ["death"], ["boss"], "BOTTOMLEFT", false, true, AskSeconds: 30);

    // In game settings changed in game replace the app's only when that was the newest change.
    [Fact]
    public void The_newest_in_game_settings_win()
    {
        var s = new FlavorSettings { InGameAt = 1000, AnnounceGuild = false };
        Assert.False(s.TakeInGame(null));
        Assert.False(s.TakeInGame(GameChange(1000)));
        Assert.False(s.AnnounceGuild);

        Assert.True(s.TakeInGame(GameChange(1100)));
        Assert.Equal(1100, s.InGameAt);
        Assert.True(s.AnnounceGuild);
        Assert.Equal(["level"], s.AnnounceKinds);
        Assert.Equal(["death"], s.AnnouncePartyKinds);
        Assert.Equal(["boss"], s.AskKinds);
        Assert.Equal("BOTTOMLEFT", s.GridCorner);
        Assert.False(s.GridLabel);
        Assert.True(s.KeepAllHistory);
        Assert.Equal(30, s.AskSeconds);
    }

    // The picture style: No background ("clearhd") until another is picked (only where the app uses
    // an in-game portrait; a config from before with no pick gets it too), a pick made in game is
    // taken, and the game's "ask" (from an older addon, copied along with another change made in
    // game) never undoes a pick.
    [Fact]
    public void The_portrait_style_is_no_background_until_picked_and_synced_both_ways()
    {
        var s = new FlavorSettings();
        Assert.Contains("portraitStyle = \"clearhd\",", AddonInstaller.SettingsLua(s, flavor: Flavors.Forever));
        Assert.Equal("clearhd", System.Text.Json.JsonSerializer.Deserialize<FlavorSettings>("{\"PortraitStyle\":null}")!.PortraitStyle);
        Assert.Equal("round", System.Text.Json.JsonSerializer.Deserialize<FlavorSettings>("{\"PortraitStyle\":\"round\"}")!.PortraitStyle);
        Assert.Contains("portraitStyle = \"clearhd\",", AddonInstaller.SettingsLua(s, flavor: Flavors.Retail)); // Retail takes pictures in game too

        Assert.True(s.TakeInGame(GameChange(100) with { PortraitStyle = "uhd" }));
        Assert.Equal("uhd", s.PortraitStyle);
        Assert.Contains("portraitStyle = \"uhd\",", AddonInstaller.SettingsLua(s, flavor: Flavors.Forever));
        Assert.True(s.TakeInGame(GameChange(200) with { PortraitStyle = "ask" }));
        Assert.Equal("uhd", s.PortraitStyle);
        Assert.True(s.TakeInGame(GameChange(300) with { PortraitStyle = "none" }));
        Assert.Equal("none", s.PortraitStyle);
    }

    // How long the in-game post box stays: 10 seconds unless changed, written to Settings.lua for the addon.
    [Fact]
    public void The_post_box_time_is_10_seconds_and_reaches_the_addon()
    {
        Assert.Equal(10, new FlavorSettings().AskSeconds);
        var dir = Path.Combine(Path.GetTempPath(), "wct-askseconds-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(dir, "Interface", "AddOns", "WoWCharacterTracker"));
        try
        {
            AddonInstaller.WriteSettings(dir, new FlavorSettings { AskSeconds = 15 });
            Assert.Contains("askSeconds = 15,", File.ReadAllText(Path.Combine(dir, "Interface", "AddOns", "WoWCharacterTracker", "Settings.lua")));
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    // A newer app version found by the update check: the addon says so in chat on a login, never on
    // a /reload, and says nothing without one.
    [Fact]
    public void An_app_update_is_said_in_chat_on_login_only()
    {
        var dir = Path.Combine(Path.GetTempPath(), "wct-appupdate-" + Guid.NewGuid().ToString("N"));
        var settings = Path.Combine(dir, "Interface", "AddOns", "WoWCharacterTracker", "Settings.lua");
        Directory.CreateDirectory(Path.GetDirectoryName(settings)!);
        try
        {
            string Said(Version? update, bool login)
            {
                AddonInstaller.WriteSettings(dir, new FlavorSettings(), appUpdate: update);
                var script = new MoonSharp.Interpreter.Script();
                script.DoString("C_Timer = { After = function(_, fn) fn() end }");
                script.DoString(File.ReadAllText(settings));
                var said = "";
                var ns = new MoonSharp.Interpreter.Table(script) { ["say"] = (Action<string>)(s => said += s) };
                script.Call(script.LoadString(File.ReadAllText(AddonLuaTests.AddonFile("Shared.lua"))), "WoWCharacterTracker", ns);
                script.Call(ns.Get("sayAppUpdate"), login);
                return said;
            }

            Assert.StartsWith("Version 0.37.0 of the app is out.", Said(new Version(0, 37, 0), login: true));
            Assert.Contains("appUpdate = \"0.37.0\",", File.ReadAllText(settings));
            Assert.Equal("", Said(new Version(0, 37, 0), login: false)); // a /reload
            Assert.Equal("", Said(null, login: true));
            Assert.DoesNotContain("appUpdate", File.ReadAllText(settings));
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [Fact]
    public void In_game_settings_are_read_from_the_saved_file()
    {
        var script = new MoonSharp.Interpreter.Script();
        var read = SavedVariables.ReadInGame(script.DoString("""
            return { at = 1234, announce = { guild = true, kinds = { level = true, boss = true }, partyKinds = { death = true } },
              ask = { rare = true }, gridCorner = 'TOPRIGHT', keepAllHistory = true, askSeconds = 15 }
            """));

        Assert.NotNull(read);
        Assert.Equal(1234, read.At);
        Assert.True(read.AnnounceGuild);
        Assert.False(read.AnnounceParty);
        Assert.NotNull(read.AnnounceKinds);
        Assert.Equal(["boss", "level"], read.AnnounceKinds.Order());
        Assert.Equal(["death"], read.AnnouncePartyKinds);
        Assert.Equal(["rare"], read.AskKinds);
        Assert.Null(read.GridLabel);
        Assert.Equal("TOPRIGHT", read.GridCorner);
        Assert.True(read.KeepAllHistory);
        Assert.Equal(15, read.AskSeconds);
        Assert.Null(SavedVariables.ReadInGame(MoonSharp.Interpreter.DynValue.Nil));
    }

    // The level steps and filters, changed on the addon's Sharing tab, come back to the app and out again.
    [Fact]
    public void Level_steps_and_filters_changed_in_game_reach_the_app()
    {
        var s = new FlavorSettings { InGameAt = 1000 };
        var read = SavedVariables.ReadInGame(new MoonSharp.Interpreter.Script().DoString(
            "return { at = 1100, filters = { split = 20, before = 2, after = 500, rareBoe = false } }"));
        Assert.True(s.TakeInGame(read));
        Assert.Equal((20, 2, 100), (s.LevelSplit, s.LevelEveryBefore, s.LevelEveryAfter)); // clamped like the app's boxes
        Assert.False(s.RareBoeOnly);
        Assert.True(s.FirstBossKillOnly); // not in the change: the app's stays

        var dir = Path.Combine(Path.GetTempPath(), "wct-filters-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(dir, "Interface", "AddOns", "WoWCharacterTracker"));
        try
        {
            AddonInstaller.WriteSettings(dir, s);
            Assert.Contains("filters = { split = 20, before = 2, after = 100, rareBoe = false, firstKill = true, endBossInRun = true }",
                File.ReadAllText(Path.Combine(dir, "Interface", "AddOns", "WoWCharacterTracker", "Settings.lua")));
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    // Hide chat / the whole interface in screenshots: set in the addon's Settings > Advanced too, and
    // taken from the game like the other In game settings; a change without them leaves the app's.
    [Fact]
    public void Hiding_the_interface_in_screenshots_comes_from_the_game_too()
    {
        var s = new FlavorSettings { InGameAt = 1000 };
        Assert.True(s.HideChatInShots);
        Assert.False(s.HideUiInShots);
        Assert.True(s.TakeInGame(SavedVariables.ReadInGame(new MoonSharp.Interpreter.Script().DoString("return { at = 1100, hideChat = false, hideUI = true }"))));
        Assert.False(s.HideChatInShots);
        Assert.True(s.HideUiInShots);
        Assert.True(s.TakeInGame(SavedVariables.ReadInGame(new MoonSharp.Interpreter.Script().DoString("return { at = 1200, gridLabel = false }"))));
        Assert.True(s.HideUiInShots); // not in the change: stays
        // The character picture hides the interface unless that's turned off.
        Assert.True(new FlavorSettings().PictureHidesUi);
        Assert.True(s.TakeInGame(SavedVariables.ReadInGame(new MoonSharp.Interpreter.Script().DoString("return { at = 1300, pictureHideUI = false }"))));
        Assert.False(s.PictureHidesUi);
        Assert.Contains("pictureHideUI = false,", AddonInstaller.SettingsLua(s, flavor: Flavors.Forever));
    }

    // Map distances: auto unless picked, taken from the game (a bad value is auto), written for the addon.
    [Fact]
    public void The_distance_unit_goes_both_ways()
    {
        var s = new FlavorSettings { InGameAt = 1000 };
        Assert.Equal("auto", s.DistanceUnit);
        Assert.True(s.TakeInGame(SavedVariables.ReadInGame(new MoonSharp.Interpreter.Script().DoString("return { at = 1100, distanceUnit = 'yards' }"))));
        Assert.Equal("yards", s.DistanceUnit);
        Assert.True(s.TakeInGame(SavedVariables.ReadInGame(new MoonSharp.Interpreter.Script().DoString("return { at = 1200, gridLabel = false }"))));
        Assert.Equal("yards", s.DistanceUnit); // not in the change: stays
        Assert.True(s.TakeInGame(SavedVariables.ReadInGame(new MoonSharp.Interpreter.Script().DoString("return { at = 1300, distanceUnit = 'furlongs' }"))));
        Assert.Equal("auto", s.DistanceUnit);

        var dir = Path.Combine(Path.GetTempPath(), "wct-distance-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(dir, "Interface", "AddOns", "WoWCharacterTracker"));
        try
        {
            AddonInstaller.WriteSettings(dir, new FlavorSettings { DistanceUnit = "meters" });
            Assert.Contains("distanceUnit = \"meters\",", File.ReadAllText(Path.Combine(dir, "Interface", "AddOns", "WoWCharacterTracker", "Settings.lua")));
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    // A change from an older addon that didn't keep every setting: the ones it has win, the rest stay.
    [Fact]
    public void Settings_missing_from_the_in_game_change_keep_the_apps_values()
    {
        var s = new FlavorSettings { InGameAt = 1000, KeepAllHistory = true, AskKinds = ["epic"], GridCorner = "BOTTOMRIGHT", AnnouncePartyKinds = ["boss"] };
        Assert.True(s.TakeInGame(new InGameSettings(1100, true, false, ["level"], null, null, null, null, null)));

        Assert.True(s.AnnounceGuild);
        Assert.Equal(["boss"], s.AnnouncePartyKinds);
        Assert.True(s.KeepAllHistory);
        Assert.Equal(["epic"], s.AskKinds);
        Assert.Equal("BOTTOMRIGHT", s.GridCorner);
    }

    // Ignore tracking: an In game setting both ways, and nothing of that character is posted.
    [Fact]
    public void An_ignored_character_is_never_posted_and_the_setting_goes_both_ways()
    {
        var s = new FlavorSettings { InGameAt = 1000, PostLevels = true, LevelSplit = 0 };
        var ding = new Entry { Id = "a", Guid = "Player-1-0000000A", Kind = "level", Level = 10 };
        Assert.True(s.Wants(ding, []));

        var read = SavedVariables.ReadInGame(new MoonSharp.Interpreter.Script().DoString(
            "return { at = 1100, ignored = { ['Player-1-0000000A'] = true, ['Player-1-0000000B'] = false } }"));
        Assert.Equal(["Player-1-0000000A"], read!.Ignored);
        Assert.True(s.TakeInGame(read));
        Assert.False(s.Wants(ding, []));
        Assert.True(s.Wants(ding with { Guid = "Player-1-0000000B" }, []));

        // A change from an older addon without the setting keeps the app's.
        Assert.True(s.TakeInGame(new InGameSettings(1200, true, false, ["level"], null, null, null, null, null)));
        Assert.Contains("Player-1-0000000A", s.Ignored);

        var dir = Path.Combine(Path.GetTempPath(), "wct-ignored-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(dir, "Interface", "AddOns", "WoWCharacterTracker"));
        try
        {
            AddonInstaller.WriteSettings(dir, s);
            Assert.Contains("ignored = { [\"Player-1-0000000A\"] = true, },", File.ReadAllText(Path.Combine(dir, "Interface", "AddOns", "WoWCharacterTracker", "Settings.lua")));
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    // Clicking Post in game: always wanted, whatever the rules say, and posted as the moment it carries.
    [Fact]
    public void A_request_to_post_is_posted_as_its_moment()
    {
        var ask = new Entry { Id = "x", Kind = "ask", AskedKind = "boss", Boss = "Rethilgore", MidBoss = true };
        Assert.True(new FlavorSettings { PostBosses = false }.Wants(ask));
        Assert.True(ask.IsAsk);
        Assert.Equal("boss", ask.Moment.Kind);
        Assert.False(ask.Moment.IsAsk);
    }

    // Asking is on by default where moments are rare enough, and old configs get their game's.
    [Fact]
    public void Asking_defaults_differ_per_game()
    {
        Assert.Equal(["rare", "epic"], Flavors.Forever.Defaults().AskKinds); // bosses asked 3 to 5 times a dungeon
        Assert.Empty(Flavors.Retail.Defaults().AskKinds!);
    }

    // Forever configs from before stop asking about bosses once; a boss box ticked after that stays.
    [Fact]
    public void Old_configs_stop_asking_about_bosses_once()
    {
        var s = new FlavorSettings { AskKinds = ["boss", "rare", "level"] };
        s.StopAskingAboutBosses();
        Assert.Equal(["rare", "level"], s.AskKinds);
        Assert.True(s.HasQuietAsk);
    }

    [Fact]
    public void Notes_edited_in_game_are_read_from_the_saved_file()
    {
        var file = Path.Combine(Path.GetTempPath(), "wct-notes-" + Guid.NewGuid().ToString("N") + ".lua");
        File.WriteAllText(file, "WoWCharacterTrackerDB = { notes = { [\"Player-1\"] = { text = \"a || b\\nc\", at = 1234 } } }");
        try { Assert.Equal([new GameNote("Player-1", "a | b\nc", 1234)], SavedVariables.Read(file).Notes); }
        finally { File.Delete(file); }
    }

    [Fact]
    public void Every_rating_has_an_icon()
    {
        var all = Format.Ratings(1, "1~1,2~1,4~1,7~1,9~1");
        Assert.Equal(6, all.Count);
        Assert.All(all, r => Assert.True(Wowhead.RatingIcons.ContainsKey(r.Name), r.Name));
    }

    [Fact]
    public void Live_check_ins_carry_the_ratings()
    {
        var e = WoWCharacterTracker.Services.LiveChannel.Payload.Parse("i=:snapshot:1;g=1403-0A1B2C3D;k=snapshot;j=2850;pr=2~1850,7~2100")!;
        Assert.Equal((2850, "2~1850,7~2100"), (e.MplusScore, e.PvpRatings));
    }
}

public class OpponentTests
{
    [Theory]
    [InlineData("21~WARRIOR~Warrior~Orc", "level 21 Orc Warrior")]
    [InlineData("??~ROGUE~Rogue~Gnome", "level ?? Gnome Rogue")]
    [InlineData("~~~", "")]
    [InlineData("", "")]
    public void Opponent_text(string info, string expected)
    {
        Assert.Equal(expected, new Entry { OpponentInfo = info }.OpponentText);
    }

    [Fact]
    public void Opponent_info_comes_from_the_saved_field()
    {
        var fields = new Dictionary<string, string> { ["id"] = "x", ["kind"] = "duel", ["opponent"] = "Grimtusk", ["opponentInfo"] = "30~MAGE~Mage~Troll" };
        var e = Entry.From(k => fields.GetValueOrDefault(k, ""), _ => 0);
        Assert.Equal("level 30 Troll Mage", e.OpponentText);
    }
}

public class ItemKindTests
{
    [Theory]
    [InlineData(2, "gear")]
    [InlineData(4, "gear")]
    [InlineData(0, "consumable")]
    [InlineData(5, "trade")]
    [InlineData(7, "trade")]
    [InlineData(12, "quest")]
    [InlineData(15, "other")]
    [InlineData(-1, "other")] // not classed yet and no tooltip
    public void Item_class_picks_the_type_chip(int classId, string kind)
    {
        Assert.Equal(kind, new ItemInfo(1, "") { ClassId = classId }.Kind);
    }

    [Theory]
    [InlineData("DEATHKNIGHT", "Frost", "spell_deathknight_frostpresence")]
    [InlineData("MAGE", "Frost", "spell_frost_frostbolt02")]
    [InlineData("DRUID", "Feral Combat", "ability_druid_catform")] // Forever's tree name
    [InlineData("DEMONHUNTER", "Devourer", "classicon_demonhunter_void")]
    [InlineData("WARRIOR", "", null)]
    [InlineData("WARRIOR", "Gladiator", null)] // unknown: the row falls back to the class icon
    public void Spec_icons_go_by_class_and_spec(string classFile, string spec, string? icon) =>
        Assert.Equal(icon, SpecIcons.Of(classFile, spec));

    // No spec (or one without an icon): the class's own icon beside the class, its name as the hover.
    [Theory]
    [InlineData("Fire", "https://wow.zamimg.com/images/wow/icons/medium/spell_fire_firebolt02.jpg", "Fire")]
    [InlineData("", "https://wow.zamimg.com/images/wow/icons/medium/classicon_mage.jpg", "Mage")]
    [InlineData("Spellblade", "https://wow.zamimg.com/images/wow/icons/medium/classicon_mage.jpg", "Spellblade")]
    public void Without_a_spec_icon_the_row_shows_the_class_icon(string spec, string url, string tipStart)
    {
        var row = CharacterRow.Build(new TrackerData([], [new Snapshot("Player-1-0000000B", "Sample", "Realm", 20, "Mage", "MAGE", "Gnome", "Gnome", "male",
            spec, "", 0, 0, "", "", "", 0, false, "Normal")]), Flavors.Forever, new GameLookup(Flavors.Forever, () => { })).Single();
        Assert.Equal(url, row.SpecIconUrl);
        Assert.StartsWith(tipStart, row.SpecIconTip, StringComparison.Ordinal);
    }

    // The set part of Wowhead's tooltip for a Retail tier piece and a weapon set piece, as Wowhead sends it.
    const string TierHtml = "<br /><br /><span class=\"q\"><a href=\"/item-set=2055/x\" class=\"q\">Baleful Grave-Knight's Crucible</a> (0/5)</span>"
        + "<div class=\"q0 indent\"><span><a href=\"/item=271477/x\">Baleful Grave-Knight's Breastplate</a></span><br /></div><br />"
        + "<span class=\"q0\"><span>(2) Set Blood: <a href=\"/spell=1\">When you Death Strike...</a></span><br />"
        + "<span>(2) Set Frost: <a href=\"/spell=2\">Each time Remorseless Winter...</a></span><br />"
        + "<span>(4) Set Blood: <a href=\"/spell=3\">When consuming Blood Debt...</a></span><br />"
        + "<span>(4) Set Frost: <a href=\"/spell=4\">Remorseless Winter deals...</a></span><br /></span>";
    const string WeaponSetHtml = "<span class=\"q\"><a href=\"/item-set=2070/x\" class=\"q\">Bite of Zul'jan</a> (0/3)</span>"
        + "<div class=\"q0 indent\"><span><a href=\"/item=270173/x\">Zul'jin's Guillotine Technique</a></span><br /></div><br />"
        + "<span class=\"q0\"><span>(2) Set : <a href=\"/spell=5\">Perfect your Guillotine technique...</a></span></span>";

    [Fact]
    public void Wowhead_gives_the_pieces_each_bonus_needs_for_the_spec()
    {
        Assert.Equal([2, 4], SetBonuses.Counts(TierHtml, "Baleful Grave-Knight's Crucible", "Blood"));
        Assert.Equal([2], SetBonuses.Counts(WeaponSetHtml, "Bite of Zul'jan", "Blood"));
        Assert.Empty(SetBonuses.Counts(WeaponSetHtml, "Baleful Grave-Knight's Crucible", "Blood")); // another set
    }

    [Fact]
    public void Active_bonuses_get_their_counts_by_position()
    {
        // The game: both active, so no counts shown (0), or an older scan's wrong guess (5, 5).
        Assert.Equal([2, 4], SetBonuses.Needs([0, 0], [2, 4]));
        Assert.Equal([2, 4], SetBonuses.Needs([5, 5], [2, 4]));
        Assert.Equal([2], SetBonuses.Needs([3], [2]));
        Assert.Equal([0, 4], SetBonuses.Needs([0, 4], [2])); // they don't line up: keep the game's
    }

    [Fact]
    public void Saved_set_lines_group_into_sets_with_active_bonuses()
    {
        var set = Assert.Single(Inventory.ParseSets("Battlegear~3~5~4~Four.\nBattlegear~3~5~2~Two, with a ~ in it.\nbroken line"));
        Assert.Equal(("Battlegear", 3, 5), (set.Name, set.Have, set.Max));
        Assert.Equal([4, 2], set.Bonuses.Select(b => b.Need)); // as saved: the game's order
        Assert.Equal("Two, with a ~ in it.", set.Bonuses[1].Text);
        Assert.Equal([false, true], set.Bonuses.Select(b => b.IsActive(set.Have)));
        Assert.True(new SetBonus(0, "active, count not shown").IsActive(1));
        Assert.Equal(new GearEffect(7, 271473, "Equip: Something."), Assert.Single(Inventory.ParseEffects("7~271473~Equip: Something.\nx~y~z")));
    }

    [Fact]
    public void Tooltip_lines_lose_grammar_codes_and_get_their_line_breaks_back()
    {
        Assert.Equal("Use: Bite for 20 sec.\nWhile the hunger persists. (1 Min 30 Sec Cooldown)",
            Format.TooltipLine("Use: Bite for 20 sec.    While the hunger persists. (1 |4Min:Min; 30 |4Sec:Sec; Cooldown)"));
        Assert.Equal("2 charges, 1 charge", Format.TooltipLine("2 |4charge:charges;, 1 |4charge:charges;"));
    }

    [Fact]
    public void Effects_of_one_item_share_a_row()
    {
        var inv = new Inventory("g", [new ItemSlot(Inventory.Equipped, 13, 5, 1)], [], new Dictionary<int, int>(), [], new Dictionary<int, int>(), 1, 0)
        {
            Effects = Inventory.ParseEffects("13~5~Equip: One.\n13~5~Use: Two.\n14~6~Equip: Three."),
            Enchants = Inventory.ParseEnchants("13~5~Enchant Ring - Nature's Fury~7346"),
        };
        var gear = CharacterGear.From(inv, new GameLookup(Flavors.Retail, () => { }), Flavors.Retail, "WARRIOR");
        Assert.Equal(["Equip: One.\nUse: Two.", "Equip: Three."], gear.Effects.Select(e => e.Text));
        Assert.False(gear.ShowsCatalystNote); // no sets
        // Enchants go under the item in its slot, not in a list of their own.
        var ring = gear.Right.Single(c => c.Item?.ItemId == 5);
        Assert.Equal("Nature's Fury", ring.Enchant);
        Assert.NotNull(ring.EnchantInfo);
        Assert.All(gear.Left, c => Assert.False(c.HasEnchant));
    }

    [Fact]
    public void Saved_equipment_sets_keep_their_items_and_a_name_with_a_tilde()
    {
        var sets = Inventory.ParseEquipmentSets("134400~1~1:100:equipped,4:0:ignored,7:0:empty~ret\n"
            + "132624~0~5:200:bags,16:300:missing,x:1:bank~prot ~ tank\nbroken line\n0~0~~");
        Assert.Equal(2, sets.Count);
        Assert.Equal(("ret", 134400, true), (sets[0].Name, sets[0].Icon, sets[0].IsEquipped));
        Assert.Equal([new EquipmentSetItem(1, 100, "equipped"), new EquipmentSetItem(4, 0, "ignored"), new EquipmentSetItem(7, 0, "empty")], sets[0].Items);
        Assert.Equal("prot ~ tank", sets[1].Name);
        Assert.False(sets[1].IsEquipped);
        Assert.Equal([5, 16], sets[1].Items.Select(i => i.Slot)); // the broken piece is left out
        Assert.Empty(Inventory.ParseEquipmentSets(""));
    }

    [Fact]
    public void A_set_piece_the_game_lost_is_found_in_the_last_seen_bank()
    {
        var inv = new Inventory("g", [], [new ItemSlot(0, 1, 7, 1)], new Dictionary<int, int>(), [new ItemSlot(-1, 3, 8, 1)], new Dictionary<int, int>(), 1, 1);
        Assert.Equal("bags", inv.PlaceOf(new EquipmentSetItem(1, 7, "missing")));
        Assert.Equal("bank", inv.PlaceOf(new EquipmentSetItem(1, 8, "missing")));
        Assert.Equal("missing", inv.PlaceOf(new EquipmentSetItem(1, 9, "missing")));
        Assert.Equal("equipped", inv.PlaceOf(new EquipmentSetItem(1, 8, "equipped"))); // the game's word wins otherwise
    }

    [Fact]
    public void Picking_an_equipment_set_shows_its_pieces_and_where_they_are()
    {
        var inv = new Inventory("g", [new ItemSlot(Inventory.Equipped, 1, 100, 1), new ItemSlot(Inventory.Equipped, 4, 50, 1), new ItemSlot(Inventory.Equipped, 11, 60, 1)],
            [], new Dictionary<int, int>(), [new ItemSlot(-1, 1, 300, 1)], new Dictionary<int, int>(), 1, 1)
        {
            Enchants = Inventory.ParseEnchants("1~100~Stamina +2~41"),
            EquipmentSets = Inventory.ParseEquipmentSets("1~1~1:100:equipped,4:0:ignored,11:0:empty~ret\n2~0~1:200:bags,16:300:missing,17:400:missing~prot"),
        };
        var gear = CharacterGear.From(inv, new GameLookup(Flavors.Forever, () => { }), Flavors.Forever, "PALADIN");
        Assert.True(gear.HasChoices);
        Assert.Equal(["Current gear", "ret", "prot"], gear.Choices.Select(c => c.Name));
        Assert.Equal([false, true, false], gear.Choices.Select(c => c.IsEquipped));
        Assert.True(gear.Choices[0].IsSelected); // the worn gear first
        Assert.Equal(60, gear.Right.Single(c => c.SlotName == "Finger" && !c.IsEmpty).Item!.ItemId);

        gear.Show(gear.Choices[1]);
        Assert.Equal([false, true, false], gear.Choices.Select(c => c.IsSelected));
        var head = gear.Left.Single(c => c.SlotName == "Head");
        Assert.Equal((100, "", "Stamina +2"), (head.Item!.ItemId, head.Place, head.Enchant));
        var shirt = gear.Left.Single(c => c.SlotName == "Shirt");
        Assert.Equal((50, "not in set"), (shirt.Item!.ItemId, shirt.PlaceNote)); // ignored: what's worn stays
        Assert.All(gear.Right.Where(c => c.SlotName == "Finger"), c => Assert.True(c.IsEmpty)); // the set empties the slot

        gear.Show(gear.Choices[2]);
        head = gear.Left.Single(c => c.SlotName == "Head");
        Assert.Equal((200, "in bags", true, ""), (head.Item!.ItemId, head.PlaceNote, head.IsAway, head.Enchant)); // the enchant is on the worn one
        var weapons = gear.Bottom.Take(2).ToList();
        Assert.Equal(("in bank", false), (weapons[0].PlaceNote, weapons[0].IsMissing)); // found in the last bank visit
        Assert.Equal(("not found", true), (weapons[1].PlaceNote, weapons[1].IsMissing));
    }

    [Fact]
    public void No_equipment_sets_means_no_set_chips() =>
        Assert.False(CharacterGear.From(new Inventory("g", [], [], new Dictionary<int, int>(), [], new Dictionary<int, int>(), 1, 0),
            new GameLookup(Flavors.Forever, () => { }), Flavors.Forever, "PALADIN").HasChoices);

    [Fact]
    public void Saved_enchant_lines_carry_their_id()
    {
        Assert.Equal(
            [new GearEnchant(5, 279869, "Stamina +2", 41), new GearEnchant(11, 240949, "Enchant Ring - Nature's Fury", 0)],
            Inventory.ParseEnchants("5~279869~Stamina +2~41\n11~240949~Enchant Ring - Nature's Fury")); // the second as saved before 0.24.1
    }

    [Fact]
    public async Task Classic_enchants_are_found_by_id_without_asking_Wowhead()
    {
        // Forever only shows the stats ("+4 All Stats"), so the id has to do it: 1891 is Enchant Chest - Greater Stats.
        Assert.Equal(20025, Enchants.SpellFor(1891, Flavors.Forever));
        Assert.Equal(("spell", 20025), await Enchants.FindAsync(1891, "+4 All Stats", Flavors.Forever));
        Assert.Null(Enchants.SpellFor(0, Flavors.Forever));
        Assert.Null(Enchants.SpellFor(999999, Flavors.Forever));
    }

    [Fact]
    public void Each_game_reads_enchant_ids_with_its_own_map()
    {
        // Forever renumbered some: its 805 is Minor Impact (7745), Classic's (and Retail's) is Greater Striking (13943).
        Assert.Equal(7745, Enchants.SpellFor(805, Flavors.Forever));
        Assert.Equal(13943, Enchants.SpellFor(805, Flavors.Retail));
    }

    [Fact]
    public void Enchants_are_found_on_Wowhead_by_their_exact_name()
    {
        const string json = """
            {"results":[
              {"type":3,"id":256752,"name":"Formula: Enchant Ring - Nature's Fury"},
              {"type":6,"id":1236080,"name":"Enchant Ring - Nature's Fury"},
              {"type":3,"id":243987,"name":"Enchant Ring - Nature's Fury"}]}
            """;
        Assert.Equal(("item", 243987), Wowhead.PickByName(json, "Enchant Ring - Nature's Fury")); // the scroll beats the spell
        Assert.Equal(("spell", 326805), Wowhead.PickByName("""{"results":[{"type":6,"id":326805,"name":"Rune of Sanguination"}]}""", "Rune of Sanguination"));
        Assert.Null(Wowhead.PickByName("""{"results":[{"type":3,"id":1,"name":"Something else"}]}""", "+4 All Stats"));
        Assert.Null(Wowhead.PickByName("""{"search":"x"}""", "x"));
    }

    [Theory]
    [InlineData("Enchant Helm - Empowered Blessing of Speed", "Empowered Blessing of Speed")]
    [InlineData("Enchant Weapon - Rune of Sanguination - extra", "Rune of Sanguination - extra")]
    [InlineData("+41 Agility/Strength & +115 Stamina", "+41 Agility/Strength & +115 Stamina")]
    [InlineData("Rune of Sanguination", "Rune of Sanguination")]
    public void Enchant_names_lose_the_slot_prefix(string saved, string shown) => Assert.Equal(shown, Format.EnchantName(saved));

    [Fact]
    public void Saved_enchants_lose_the_games_color_codes()
    {
        var enchants = Inventory.ParseEnchants("15~244020~|cnIQ4:Ancient Hash'ey Battle Art: Falco Strikes|r~7655\n5~1~|cff00ff00+4 All Stats|r");
        Assert.Equal("Ancient Hash'ey Battle Art: Falco Strikes", enchants[0].Text);
        Assert.Equal(7655, enchants[0].EnchantId);
        Assert.Equal("+4 All Stats", enchants[1].Text);
        Assert.Equal("Use: Heal  now", Format.GameText("Use: Heal |A:star:0:0|a now"));
    }
}

public class PlaceTests
{
    [Theory]
    [InlineData("The Deadmines", "dungeon", "Dungeon")]
    [InlineData("Molten Core", "raid", "Raid")]
    [InlineData("Warsong Gulch", "pvp", "Battleground")]
    [InlineData("Ironforge", "rest", "City")]
    [InlineData("Orgrimmar", "", "City")]          // from before zone types: capitals are still known
    [InlineData("Goldshire", "rest", "Town")]
    [InlineData("Elwynn Forest", "zone", "Zone")]
    public void Zone_kind(string zone, string type, string expected)
    {
        Assert.Equal(expected, Places.Of(zone, type)?.Name);
    }

    [Fact]
    public void Unknown_type_has_no_kind()
    {
        Assert.Null(Places.Of("Elwynn Forest", ""));
    }

    [Fact]
    public void Every_stat_the_addon_sends_has_an_icon()
    {
        foreach (var stat in new[] { "Strength", "Agility", "Stamina", "Intellect", "Spirit", "Armor", "Attack Power", "Spell Power", "Crit", "Haste", "Mastery", "Versatility" })
            Assert.True(Wowhead.StatIcons.ContainsKey(stat), stat);
    }
}

public class DiscordCreditTests
{
    [Fact]
    public void Credit_goes_after_the_main_embeds_footer_without_changing_the_original()
    {
        var footer = new { text = "Forever" };
        var main = new Dictionary<string, object> { ["description"] = "Zeb just dinged level 40.", ["footer"] = footer };
        var shot = new Dictionary<string, object> { ["image"] = new { url = "attachment://shot.jpg" } };
        var sent = Services.Discord.DiscordWebhook.WithCredit([main, shot]);

        var sentFooter = Assert.IsType<Dictionary<string, string>>(sent[0]["footer"]);
        Assert.Equal("Forever • WoW Character Tracker", sentFooter["text"]);
        Assert.Equal(Services.Discord.DiscordWebhook.LogoUrl, sentFooter["icon_url"]);
        Assert.Equal("Zeb just dinged level 40.", sent[0]["description"]);
        Assert.Same(shot, sent[1]);
        Assert.Same(footer, main["footer"]); // the same embed goes to every webhook
    }

    [Fact]
    public void Credit_alone_when_there_is_no_footer()
    {
        var sent = Services.Discord.DiscordWebhook.WithCredit([new Dictionary<string, object>()]);
        var footer = Assert.IsType<Dictionary<string, string>>(sent[0]["footer"]);
        Assert.Equal(Services.Discord.DiscordWebhook.Credit, footer["text"]);
    }

    [Fact]
    public void Webhook_test_says_test_message_not_a_ding()
    {
        var e = ViewModels.SampleEvents.For("test", Flavors.Forever, null, []);
        var embed = new Services.Discord.EventEmbeds(Flavors.Forever).Build(e, isTest: true);
        Assert.Equal("Testy sent a test message.", embed["title"]);
    }
}
public class OldConfigTests
{
    // The setup checks' placement is gone (they sit across the top now): an old config with it still loads.
    [Fact]
    public void Old_setup_placement_is_ignored() =>
        Assert.False(System.Text.Json.JsonSerializer.Deserialize<Config>("{\"SetupPlacement\":\"top\",\"Animations\":false}")!.Animations);
}

public class IntroTests
{
    // The tour opens by itself for a new install (no webhook, or no game folder yet), never once
    // it's been finished or closed with "Don't show again", and not for people updating (both set).
    [Theory]
    [InlineData(false, false, false, true)]  // brand new
    [InlineData(true, false, false, true)]   // webhook but no folder yet
    [InlineData(false, true, false, true)]   // folder found, no webhook
    [InlineData(true, true, false, false)]   // set up already (an update)
    [InlineData(false, false, true, false)]  // tour done
    public void Tour_opens_for_new_installs(bool webhook, bool folder, bool done, bool expected)
    {
        var config = new Config { IntroDone = done };
        if (webhook) config.AddWebhook(new WebhookInfo { Name = "Guild", Url = "https://discord.com/api/webhooks/1/x" });
        if (folder) config.Flavors["retail"] = new FlavorSettings { Path = @"C:\Games\World of Warcraft\_retail_" };
        Assert.Equal(expected, config.WantsIntro);
    }

    // The setup helper's steps, in order; the view shows each step's part by its key.
    [Fact]
    public void Setup_goes_games_addon_discord_sharing_game_done() =>
        Assert.Equal(["games", "addon", "discord", "sharing", "game", "done"], IntroViewModel.Steps.Select(s => s.Key));

    // Skip is for the steps that set something up; the ones that only tell have Next.
    [Fact]
    public void Only_the_steps_without_points_can_be_skipped() =>
        Assert.Equal(["game", "done"], IntroViewModel.Steps.Where(s => s.Points.Count > 0).Select(s => s.Key));

    // (Closing saves the config, which other tests write too, so only opening is checked here.)
    [Fact]
    public void Setup_opens_at_the_step_asked_for()
    {
        var main = new MainViewModel(backfill: false, justUpdated: false);
        main.Intro.OpenAt("discord");
        Assert.True(main.Intro.IsOpen);
        Assert.Equal("discord", main.Intro.Step.Key);
        Assert.Equal(["done", "done", "open", "", "", ""], main.Intro.Progress);
    }

    // A binding that reads a command again (every Raise("")) gets the same one, not a new command
    // with a new RequerySuggested subscription each time.
    // (Not on MainViewModel: one built in a test sends every later log line to the UI, which fails on Linux.)
    [Fact]
    public void Commands_are_built_once()
    {
        var today = new TodaySection("Today");
        Assert.Same(today.ToggleCommand, today.ToggleCommand);
    }
}

// The Leveling tab's time-to-max estimate (Forever) from the saved XP bar.
public class LevelingEstimateTests
{
    // Levels 2 to 11, ten minutes each.
    static readonly List<Entry> Dings = [.. Enumerable.Range(2, 10).Select(l => new Entry { Kind = "level", Guid = "Player-1", Level = l, Seconds = 600, At = 1000 + l })];

    static Snapshot Saved(int level, long xp, long xpMax) => new("Player-1", "Zeb", "Realm", level, "Warrior", "WARRIOR", "Orc", "Orc", "male",
        "", "", 0, 0, "", "", "", 5000, false, "Normal", Xp: xp, XpMax: xpMax, MaxLevel: 60);

    static string Estimate(Snapshot saved) =>
        CharacterRow.Build(new TrackerData(Dings, [saved]), Flavors.Forever, new GameLookup(Flavors.Forever, () => { })).Single().Leveling.EstimateText;

    [Fact]
    public void A_saved_bar_gives_an_estimate_but_zeros_from_a_logout_give_none()
    {
        Assert.StartsWith("About ", Estimate(Saved(11, 3000, 7600)));
        Assert.Equal("", Estimate(Saved(11, 0, 0))); // what the addon saved at logout before it kept the old bar
    }

    // Dinged since the saved file was written: the old level's bar doesn't count for the new level.
    [Fact]
    public void A_bar_from_an_earlier_level_counts_the_whole_level()
    {
        var stale = CharacterLeveling.From(Dings, 11, Saved(10, 7068, 7600), new Dictionary<int, long>(), estimate: true).EstimateText;
        var whole = CharacterLeveling.From(Dings, 11, Saved(11, 0, 0), new Dictionary<int, long>(), estimate: true).EstimateText;
        Assert.StartsWith("About ", stale);
        Assert.Equal(whole, stale);
    }

    // The chart ends with a paler bar for the level being played: played since the last ding, or the
    // time the addon saved (a friend's); none at max level.
    [Fact]
    public void The_chart_has_a_bar_for_the_level_being_played()
    {
        static IReadOnlyList<LevelBar> Bars(List<Entry> dings, Snapshot saved) =>
            CharacterRow.Build(new TrackerData(dings, [saved]), Flavors.Forever, new GameLookup(Flavors.Forever, () => { })).Single().Leveling.Bars;
        List<Entry> played = [.. Dings.Select(d => d.Level == 11 ? new Entry { Kind = "level", Guid = "Player-1", Level = 11, Seconds = 600, At = 1011, Played = 6000 } : d)];
        var bars = Bars(played, Saved(11, 3000, 7600) with { Played = 6300 });
        Assert.Equal(11, bars.Count);
        Assert.Equal((12, true, "11 to 12 so far: 5m 0s"), (bars[^1].Level, bars[^1].Current, bars[^1].Tooltip));

        var shared = Bars(Dings, Saved(11, 3000, 7600) with { LevelTime = 900 }); // a friend's, no played at the ding
        Assert.Equal("11 to 12 so far: 15m 0s", shared[^1].Tooltip);
        Assert.Equal(70, shared[^1].Height); // the tallest bar now

        Assert.DoesNotContain(Bars(Dings, Saved(60, 0, 0) with { LevelTime = 900 }), b => b.Current); // max level
    }
}

// Where a clicked character's row goes while its details unfold (RowOpening).
public class RowOpeningTests
{
    [Theory]
    [InlineData(200, 90, 600, 200)]  // room for it: it stays under the mouse
    [InlineData(200, 500, 600, 100)] // up just as far as its details need
    [InlineData(200, 900, 600, 0)]   // taller than the list: its name at the top, never above it
    [InlineData(-20, 90, 600, -20)]  // half out of view, and it fits: no jump
    public void The_clicked_row_stays_in_sight(double clickedAt, double height, double view, double place) =>
        Assert.Equal(place, Ui.RowOpening.Place(clickedAt, height, view));
}

// Reading `dotnet --list-runtimes` for the Settings check that offers the lite exe.
public class DotNetRuntimeTests
{
    [Fact]
    public void Finds_the_desktop_runtime_and_nothing_else()
    {
        Assert.Equal([new Version(10, 0, 15)], DotNetRuntime.Parse(@"Microsoft.WindowsDesktop.App 10.0.15 [C:\Program Files\dotnet\shared\Microsoft.WindowsDesktop.App]"));
        Assert.Equal([new Version(10, 0, 0)], DotNetRuntime.Parse("Microsoft.WindowsDesktop.App 10.0.0-rc.2.25502.107 [C:\\x]\r"));
        Assert.Empty(DotNetRuntime.Parse(@"Microsoft.NETCore.App 10.0.15 [C:\Program Files\dotnet\shared\Microsoft.NETCore.App]"));
        Assert.Empty(DotNetRuntime.Parse(""));
    }
}

// No meaningless data: what isn't known is left out (its cell or line hidden), never shown as "?" or "-".
public class UnknownValuesTests
{
    static CharacterRow Row(TrackerData data) =>
        CharacterRow.Build(data, Flavors.Forever, new GameLookup(Flavors.Forever, () => { })).Single();

    static void NoPlaceholders(CharacterRow row)
    {
        string[] texts = [row.Name, row.Initial, row.ItemLevelText, row.MoneyText ?? "", row.PlayedText, row.LastSeenText,
            row.TalentsText, row.ZoneText, row.LevelLine, .. row.Levels.SelectMany(l => new[] { l.LevelText, l.Took, l.Zone, l.When })];
        Assert.All(texts, t => Assert.False(t.Trim() is "?" or "-" || t.EndsWith(" · ", StringComparison.Ordinal), $"\"{t}\""));
    }

    // Known only from a ding the addon couldn't time: no zone, gold, played, item level or talents.
    [Fact]
    public void An_unknown_time_gold_or_zone_shows_no_placeholder()
    {
        var ding = new Entry { Id = "d", Kind = "level", Guid = "Player-1-0000000A", Char = "Character A", Level = 12, At = 1_700_000_000 };
        var row = Row(new TrackerData([ding], []));

        NoPlaceholders(row);
        Assert.Equal("", row.Levels.Single().Took); // the level row stays: it still says when
        Assert.False(row.HasItemLevel);
        Assert.False(row.HasZone);
    }

    // A saved character with nothing filled in, not even a name or when it was seen.
    [Fact]
    public void A_character_with_no_name_or_last_seen_shows_no_placeholder() =>
        NoPlaceholders(Row(new TrackerData([], [new Snapshot("Player-1-0000000B", "", "Realm", 10, "Warrior", "WARRIOR", "Orc", "Orc", "male",
            "", "", 0, 0, "", "", "", 0, false, "Normal")])));
}
