namespace WoWCharacterTracker.Tests;

// Share as a group / Join a group: one code with the webhook and what it posts, and the promise that
// joining changes nothing for the player's own webhooks.
public class GroupCodeTests
{
    const string Url = "https://discord.com/api/webhooks/123/abc-DEF";
    static readonly Flavor Game = Flavors.Forever;

    static GroupCode Code(string id = "leader", string url = Url, string? guild = null, params string[] moments) =>
        new(id, "The Guild", Game.Key, url, moments.Length > 0 ? moments : ["boss", "died"], guild);

    // A player with a webhook of their own, posting bosses but not deaths.
    static (Config Config, WebhookInfo Own) Player()
    {
        var config = new Config();
        var own = new WebhookInfo { Name = "own", Url = "https://discord.com/api/webhooks/9/own" };
        config.AddWebhook(own);
        (config.For(Game).PostBosses, config.For(Game).PostDied) = (true, false);
        return (config, own);
    }

    static Entry Death => new() { Id = "d", Kind = "died", Guid = "g", At = 5 };

    static List<string> Gets(Config config, Entry e, string? guild = null)
    {
        var s = config.For(Game);
        if (!s.Wants(e, [])) return [];
        return [.. config.WebhooksFor(Game, e.Guid, e.Ruleset, false, Moments.KeyOf(e), guild).Where(w => s.WantsFor(w, e, [])).Select(w => w.Name)];
    }

    [Fact]
    public void A_code_survives_the_trip_also_with_chat_around_it()
    {
        var code = Code(guild: "Night Watch") with { Rulesets = ["Hardcore"] };
        var (back, problem) = GroupCode.Import("here you go: " + code.Export() + " have fun");
        Assert.Null(problem);
        Assert.Equal((code.Id, code.Name, code.Url, code.Guild), (back!.Id, back.Name, back.Url, back.Guild));
        Assert.Equal(["boss", "died"], back.Moments);
        Assert.Equal(["Hardcore"], back.Rulesets);
    }

    [Theory]
    [InlineData("hello", "isn't a group's code")]
    [InlineData("WCT1:abc", "isn't a group's code")] // a settings code
    [InlineData("WCTG1:abc", "damaged")]
    public void What_isnt_a_group_code_says_so(string text, string why) => Assert.Contains(why, GroupCode.Import(text).Problem);

    [Fact]
    public void A_code_is_checked_before_it_is_used()
    {
        Assert.Contains("Discord link", GroupCode.Import((Code() with { Url = "https://example.com/x" }).Export()).Problem);
        Assert.Contains("no moments", GroupCode.Import((Code() with { Moments = ["nonsense"] }).Export()).Problem);
        Assert.Contains("doesn't know", GroupCode.Import((Code() with { Game = "tbc" }).Export()).Problem);
        Assert.Equal("a b", GroupCode.Import((Code() with { Name = " a\n b " }).Export()).Code!.Name);
    }

    [Fact]
    public void A_group_code_pasted_as_settings_points_to_the_right_place() =>
        Assert.Contains("Join a group", PostingCode.Import(Code().Export(), new()).Problem);

    [Fact]
    public void Joining_turns_a_moment_on_for_the_group_only()
    {
        var (config, _) = Player();
        config.JoinGroup(Code(), Game, ["boss", "died"]);

        Assert.True(config.For(Game).PostDied); // so the addon records them
        Assert.Equal(["The Guild"], Gets(config, Death));
        Assert.Equal(["own", "The Guild"], Gets(config, new() { Id = "b", Kind = "boss", Boss = "Hogger", Guid = "g", At = 5 }));
        Assert.Contains("only for your group", Moments.Rule(Moments.All.First(m => m.Key == "died"), config.For(Game)));
    }

    // The Test buttons follow the real posts.
    [Fact]
    public void A_test_of_a_group_only_moment_skips_the_own_webhook()
    {
        var (config, own) = Player();
        var group = config.JoinGroup(Code(), Game, ["boss", "died"]);
        var s = config.For(Game);
        Assert.Equal((false, true), (s.PostsTo(own, "died"), s.PostsTo(group, "died")));
        Assert.Equal((true, true), (s.PostsTo(own, "boss"), s.PostsTo(group, "boss")));
        Assert.Equal((true, false), (s.PostsTo(own, "mount"), s.PostsTo(group, "mount")));
    }

    // Runs trade a dungeon's loot and end boss posts for one: only the group gets that trade.
    [Fact]
    public void Runs_for_the_group_keep_the_own_loot_and_boss_posts()
    {
        var (config, _) = Player();
        var s = config.For(Game);
        (s.PostRuns, s.PostEpic) = (false, true);
        config.JoinGroup(Code(moments: ["boss", "epic", "run"]), Game, ["boss", "epic", "run"]);
        Assert.Equal(["own"], Gets(config, new() { Id = "l", Kind = "loot", Quality = 4, Run = 7, Guid = "g", At = 5 }));
        Assert.Equal(["own"], Gets(config, new() { Id = "b", Kind = "boss", Boss = "Hogger", Run = 7, GroupSize = 5, Guid = "g", At = 5 }));
        Assert.Equal(["The Guild"], Gets(config, new() { Id = "r", Kind = "run", Cleared = true, Run = 7, Guid = "g", At = 6 }));
    }

    // Legendaries always post, also when epic loot is only on for the group.
    [Fact]
    public void A_legendary_still_reaches_the_own_webhook()
    {
        var (config, _) = Player();
        config.For(Game).PostEpic = false;
        config.JoinGroup(Code(moments: "epic"), Game, ["epic"]);
        Assert.Equal(["The Guild"], Gets(config, new() { Id = "e", Kind = "loot", Quality = 4, Guid = "g", At = 5 }));
        Assert.Equal(["own", "The Guild"], Gets(config, new() { Id = "e", Kind = "loot", Quality = 5, Guid = "g", At = 5 }));
    }

    [Fact]
    public void Leaving_puts_back_what_joining_turned_on()
    {
        var (config, _) = Player();
        var w = config.JoinGroup(Code(), Game, ["boss", "died"]);
        config.RemoveWebhook(w);
        Assert.False(config.For(Game).PostDied);
        Assert.True(config.For(Game).PostBosses); // was on before
        Assert.Null(config.For(Game).GroupOnly);
        Assert.Equal(["own"], config.ActiveWebhooks(Game).Select(x => x.Name));
    }

    [Fact]
    public void A_moment_another_group_wants_too_stays_on_when_leaving_one()
    {
        var (config, _) = Player();
        var first = config.JoinGroup(Code(), Game, ["died"]);
        config.JoinGroup(Code("other", Url + "2") with { Name = "Friends" }, Game, ["died"]);
        config.RemoveWebhook(first);
        Assert.Equal(["Friends"], Gets(config, Death));
    }

    // The player's own click in the Sharing table wins: from then on it posts everywhere.
    [Fact]
    public void Turning_the_moment_on_yourself_makes_it_yours()
    {
        var (config, _) = Player();
        var w = config.JoinGroup(Code(), Game, ["died"]);
        var row = new SharingRow(Moments.All.First(m => m.Key == "died"), config.For(Game), () => [], () => { }, () => { }, () => { });
        row.Post = false;
        row.Post = true;
        Assert.Equal(["own", "The Guild"], Gets(config, Death));
        config.RemoveWebhook(w);
        Assert.True(config.For(Game).PostDied);
    }

    [Fact]
    public void Only_characters_in_the_guild_post()
    {
        var (config, _) = Player();
        config.JoinGroup(Code(guild: "Night Watch"), Game, ["died"]);
        Assert.Equal(["The Guild"], Gets(config, Death, "night watch"));
        Assert.Empty(Gets(config, Death, "Other"));
        Assert.Empty(Gets(config, Death, "")); // left it
        Assert.Empty(Gets(config, Death)); // not known yet
    }

    // A new code from the same group (a replaced webhook) takes the old one's place.
    [Fact]
    public void A_new_code_replaces_the_old_link_instead_of_adding_a_second()
    {
        var (config, _) = Player();
        var w = config.JoinGroup(Code(), Game, ["boss", "died"]);
        Assert.Same(w, config.JoinGroup(Code("new-webhook", Url + "2"), Game, ["boss"]));
        Assert.Equal(Url + "2", w.Url);
        Assert.Equal(2, config.Webhooks.Count);
        Assert.False(config.For(Game).PostDied); // no longer wanted
    }

    // Without a choice of its own a game posts to the first webhook, which must not become the group's.
    [Fact]
    public void Joining_first_thing_posts_only_for_the_groups_game()
    {
        var config = new Config();
        config.JoinGroup(Code(), Game, ["boss"]);
        Assert.Single(config.ActiveWebhooks(Game));
        Assert.Empty(config.ActiveWebhooks(Flavors.Retail));
    }

    [Fact]
    public void A_group_with_nothing_picked_posts_nothing()
    {
        var (config, _) = Player();
        config.JoinGroup(Code(), Game, ["boss"]).Moments = [];
        Assert.Equal(["own"], Gets(config, new() { Id = "b", Kind = "boss", Boss = "Hogger", Guid = "g", At = 5 }));
    }

    [Fact]
    public void A_config_without_groups_is_saved_as_before()
    {
        var (config, _) = Player();
        var json = System.Text.Json.JsonSerializer.Serialize(config);
        Assert.DoesNotContain("GroupOnly", json);
        Assert.DoesNotContain("\"Group\"", json);
    }
}
