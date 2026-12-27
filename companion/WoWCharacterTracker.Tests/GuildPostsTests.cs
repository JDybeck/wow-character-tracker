using MoonSharp.Interpreter;
using static WoWCharacterTracker.Services.Discord.DiscordWebhook;

namespace WoWCharacterTracker.Tests;

// Moments of a guild member without the app, posted by one guild member who has it (the addon's
// GuildPosts.lua, the app's GuildPosts). Most of it is about one thing: never the same moment twice.
[Collection("Tracker state")] // one posted-forever.json for all of them
public sealed class GuildPostsTests : IDisposable
{
    const string Guild = "Night Watch", Url = "https://discord.com/api/webhooks/123/abc-DEF";
    const string Boss = "kind = 'boss', boss = 'Hogger; the \\\\ Great', instance = 'Elwynn', level = 11, groupSize = 5";

    static WebhookInfo Helping(params string[] moments) => new()
    {
        Id = "abc123", Name = "guild", Url = Url, HelpsGuild = true,
        Offer = new GroupOffer(new GroupCode("abc123", Guild, "forever", Url, [.. moments.Length > 0 ? moments : ["boss", "level", "epic"]], Guild), Guild),
    };

    static string App(params WebhookInfo[] webhooks) => AddonInstaller.SettingsLua(new FlavorSettings { ActiveWebhookIds = [.. webhooks.Select(w => w.Id)] }, flavor: Flavors.Forever, webhooks: webhooks);

    // A player in the guild. settings null: only the addon. db: their saved file. Login has been.
    static FriendsLuaTests.Client Client(string letter, string? settings = null, int seed = 1, string db = "{ chars = {}, events = {} }", string guild = Guild)
    {
        var c = new FriendsLuaTests.Client($"Player-1-0000000{letter}", "{}", db, files: ["Shared.lua"]);
        if (settings is not null) c.Lua(settings);
        c.Lua($$"""
            math.randomseed({{seed}})
            function IsInGuild() return true end
            function GetGuildInfo() return '{{guild}}' end
            function GetTime() return clock end
            C_ChatInfo.SendAddonMessage = function(prefix, text, channel, to)
              if sendResult == 0 then table.insert(sent, { text = text, channel = channel, to = to }) end
              return sendResult
            end
            """);
        foreach (var file in new[] { "GuildSetup.lua", "GuildPosts.lua" })
            c.Script.Call(c.Script.LoadString(File.ReadAllText(AddonLuaTests.AddonFile(file)), codeFriendlyName: file), "WoWCharacterTracker", c.Ns);
        c.Lua("ns.guildPosts.start()");
        return c;
    }

    static FriendsLuaTests.Client Member(string db = "{ chars = {}, events = {} }")
    {
        var c = Client("B", seed: 7, db: db);
        c.Lua("ns.guildPosts.set(true)");
        return c;
    }

    static void Moment(FriendsLuaTests.Client c, string id, string fields = Boss) => c.Lua($$"""
        do local e = { id = 'Player-1-0000000B:{{id}}', guid = 'Player-1-0000000B', char = 'Bram', at = time(), guild = '{{Guild}}', {{fields}} }
        table.insert(WoWCharacterTrackerDB.events, e)
        ns.guildPosts.moment(e) end
        """);

    // The guild for a while: every message goes where the game would take it. lose: messages that get lost.
    static List<(string From, string To, string Text)> Play(double seconds, Func<string, string, bool>? lose, params (string Name, FriendsLuaTests.Client C)[] online)
    {
        var all = new List<(string, string, string)>();
        for (var t = 0.0; t < seconds; t += 1)
        {
            foreach (var (_, c) in online) c.Run(1);
            foreach (var (name, c) in online)
            {
                var sent = c.Sent().Select(m => (Text: m.Get("text").String, Channel: m.Get("channel").String, To: m.Get("to").CastToString() ?? "")).ToList();
                c.Lua("sent = {}");
                foreach (var m in sent)
                {
                    Assert.True(m.Text.Length <= 255);
                    all.Add((name, m.To, m.Text));
                    if (lose?.Invoke(name, m.Text) == true) continue;
                    foreach (var (other, to) in online)
                        if (m.Channel == "GUILD" || m.To == other)
                            to.Script.Call(to.Ns.Get("guildSetup").Table.Get("receive"), "WCTG", m.Text, m.Channel, name);
                }
            }
        }
        return all;
    }

    static int Kept(FriendsLuaTests.Client c) => (int)c.Lua("return #(WoWCharacterTrackerDB.guildPosts or {})").Number;
    static string? Relay(FriendsLuaTests.Client c, int n = 1) => c.Lua($"return WoWCharacterTrackerDB.events[{n}].relay").String;
    static bool Done(FriendsLuaTests.Client c, int n = 1) => c.Lua($"return WoWCharacterTrackerDB.events[{n}].relayDone == true").Boolean;

    [Fact]
    public void Of_several_helpers_only_one_gets_a_moment()
    {
        for (var seed = 1; seed <= 20; seed++) // whoever answers first
        {
            var member = Member();
            var helpers = new[] { Client("A", App(Helping()), seed), Client("C", App(Helping()), seed + 50), Client("D", App(Helping()), seed + 100) };
            Moment(member, "boss:1");
            Moment(member, "boss:2");
            Play(300, null, ("Bram-Realm", member), ("Aria-Realm", helpers[0]), ("Cora-Realm", helpers[1]), ("Dain-Realm", helpers[2]));
            Assert.Equal([0, 0, 2], helpers.Select(Kept).Order());
            Assert.True(Done(member, 1) && Done(member, 2));
        }
    }

    [Fact]
    public void What_was_sent_comes_out_the_same()
    {
        var (member, helper) = (Member(), Client("A", App(Helping())));
        Moment(member, "boss:1", Boss + ", group = '" + string.Concat(Enumerable.Repeat("Åke~11~MAGE~Mage~Gnome~Realm,", 20)) + "', gold = 5, money = 999");
        Play(60, null, ("Bram-Realm", member), ("Aria-Realm", helper));
        var script = helper.Script;
        var e = SavedVariables.ReadEvents(script.Globals.Get("WoWCharacterTrackerDB").Table.Get("guildPosts"), DynValue.Nil).Single();
        Assert.Equal(("boss", "Hogger; the \\ Great", "Elwynn", 11, "Bram", Guild, 5), (e.Kind, e.Boss, e.Instance, e.Level, e.Char, e.Guild, e.GroupSize));
        Assert.Equal(20, e.Members.Count(m => m.Name == "Åke"));
        Assert.Equal((0, ""), (e.Money, e.Relay)); // what they own stays home
    }

    // A death to a player is its own kind of post, so it goes only where the guild posts that.
    [Theory]
    [InlineData("pvpdied", 1)]
    [InlineData("died", 0)]
    public void A_pvp_death_is_sent_as_one(string offered, int kept)
    {
        var (member, helper) = (Member(), Client("A", App(Helping(offered))));
        Moment(member, "died:1", "kind = 'died', killer = 'Bram', pvp = true, level = 11");
        Play(60, null, ("Bram-Realm", member), ("Aria-Realm", helper));
        Assert.Equal(kept, Kept(helper));
        if (kept > 0) Assert.True(helper.Lua("return WoWCharacterTrackerDB.guildPosts[1].pvp").Boolean);
    }

    // The helper logs off before it all arrived. Another one is there the whole time, and gets nothing.
    [Fact]
    public void A_moment_stays_with_its_helper()
    {
        var (member, first, second) = (Member(), Client("A", App(Helping())), Client("C", App(Helping()), 9));
        Moment(member, "boss:1");
        Play(30, (_, text) => text.Contains(":GOT:"), ("Bram-Realm", member), ("Aria-Realm", first)); // it got there, the answer didn't
        Assert.Equal(1, Kept(first));
        Assert.False(Done(member));
        var whispers = Play(1800, null, ("Bram-Realm", member), ("Cora-Realm", second)).Where(m => m.To.Length > 0).ToList();
        Assert.Empty(whispers); // nor anything to Aria, who is offline
        Assert.Equal(0, Kept(second));

        // Back on another character: found again, and still kept once.
        Play(1000, null, ("Bram-Realm", member), ("Cora-Realm", second), ("Ariette-Realm", first));
        Assert.True(Done(member));
        Assert.Equal((1, 0), (Kept(first), Kept(second)));
    }

    [Fact]
    public void Without_a_helper_it_waits_and_asks_less_and_less()
    {
        var (member, helper) = (Member(), Client("A", App(Helping())));
        Moment(member, "boss:1");
        var asked = Play(3600, null, ("Bram-Realm", member));
        Assert.InRange(asked.Count, 3, 10);
        Assert.All(asked, m => Assert.Contains(":NEED:", m.Text));
        Assert.Equal("wait", Relay(member));
        Play(1000, null, ("Bram-Realm", member), ("Aria-Realm", helper));
        Assert.Equal(1, Kept(helper));
    }

    // The saved file, loaded again after `playedSince` seconds more of the game's own played time.
    static FriendsLuaTests.Client Relogged(string relay, int playedSince)
    {
        var c = Client("B", seed: 8, db: $$"""
            { chars = {}, guildPostsOn = { ['{{Guild}}'] = true }, logoutPlayed = { ['Player-1-0000000B'] = 5000 },
              events = { { id = 'Player-1-0000000B:boss:1', guid = 'Player-1-0000000B', char = 'Bram', at = time() - 60, relay = '{{relay}}', {{Boss}} } } }
            """);
        c.Run(3);
        c.Lua($"ns.guildPosts.played({5000 + playedSince})");
        return c;
    }

    [Fact]
    public void What_waited_at_logout_goes_out_next_time()
    {
        var (member, helper) = (Relogged("wait", 10), Client("A", App(Helping())));
        Play(140, null, ("Bram-Realm", member), ("Aria-Realm", helper));
        Assert.Equal(0, Kept(helper)); // not before a crash would show in the played time
        Play(200, null, ("Bram-Realm", member), ("Aria-Realm", helper));
        Assert.Equal(1, Kept(helper));
    }

    // The game crashed: this moment may have gone to someone after the file was saved.
    [Fact]
    public void After_a_crash_what_waited_is_given_up()
    {
        var (member, helper) = (Relogged("wait", 600), Client("A", App(Helping())));
        Play(1200, null, ("Bram-Realm", member), ("Aria-Realm", helper));
        Assert.Equal(0, Kept(helper));
        Assert.Equal("none", Relay(member));
        Moment(member, "boss:2"); // new ones do go
        Play(120, null, ("Bram-Realm", member), ("Aria-Realm", helper));
        Assert.Equal(1, Kept(helper));
    }

    [Fact]
    public void Nothing_is_sent_unless_ticked_and_only_for_this_guild()
    {
        var member = Client("B");
        Moment(member, "boss:1");
        Assert.Empty(Play(300, null, ("Bram-Realm", member)));
        member.Lua("ns.guildPosts.set(true)");
        Moment(member, "duel:1", "kind = 'duel', opponent = 'Dain', lost = true"); // never posted
        Assert.Empty(Play(300, null, ("Bram-Realm", member))); // nor what was before the tick
        member.Lua("function GetGuildInfo() return 'Other Guild' end");
        Assert.False(member.Lua("return ns.guildPosts.on()").Boolean);

        var withApp = Client("B", App());
        withApp.Lua("ns.guildPosts.set(true)");
        Moment(withApp, "boss:1");
        Assert.Null(Relay(withApp)); // their own app posts it
    }

    [Fact]
    public void Unticked_or_with_the_app_nothing_more_goes_out()
    {
        var (member, helper) = (Member(), Client("A", App(Helping())));
        Moment(member, "boss:1");
        member.Lua("ns.guildPosts.set(false)");
        Play(300, null, ("Bram-Realm", member), ("Aria-Realm", helper));
        Assert.Equal((0, "none"), (Kept(helper), Relay(member)));
    }

    // Only a helper with it ticked, for that guild, and not from someone blocked, a stranger, or in another's name.
    [Fact]
    public void A_helper_takes_only_what_it_should()
    {
        var off = Helping();
        off.HelpsGuild = false;
        var no = Client("A", App(off));
        var yes = Client("C", App(Helping()));
        var member = Member();
        yes.Lua("ns.guildPosts.block('Bram', true)");
        Moment(member, "boss:1");
        Play(300, null, ("Bram-Realm", member), ("Aria-Realm", no), ("Cora-Realm", yes));
        Assert.Equal((0, 0), (Kept(no), Kept(yes)));
        yes.Lua("ns.guildPosts.block('Bram', false)");

        void Send(string text, string channel, string from) => yes.Script.Call(yes.Ns.Get("guildSetup").Table.Get("receive"), "WCTG", text, channel, from);
        string Post(string who) => $"1:POST:1234561:1:1:id=Player-1-0000000E:boss:1;kind=boss;guid=Player-1-0000000E;char={who};at={(long)yes.Lua("return time()").Number};boss=Hogger";
        Send(Post("Eve"), "WHISPER", "Eve-Realm"); // never heard in the guild
        Assert.Equal(0, Kept(yes));
        Send("1:NEED:123456:-", "GUILD", "Eve-Realm");
        Send(Post("Bram"), "WHISPER", "Eve-Realm");
        Assert.Equal(0, Kept(yes));
        Send(Post("Eve"), "WHISPER", "Eve-Realm");
        Send(Post("Eve"), "WHISPER", "Eve-Realm");
        Assert.Equal(1, Kept(yes));
    }

    // A helper with no room doesn't answer, so the one who has gets it.
    [Fact]
    public void A_full_helper_leaves_it_to_another()
    {
        var (member, full, other) = (Member(), Client("A", App(Helping())), Client("C", App(Helping()), 9));
        full.Lua("WoWCharacterTrackerDB.guildPosts = {}; for i = 1, 300 do WoWCharacterTrackerDB.guildPosts[i] = { id = 'x' .. i, from = 'Dain', got = time() } end");
        Moment(member, "boss:1");
        Play(120, null, ("Bram-Realm", member), ("Aria-Realm", full), ("Cora-Realm", other));
        Assert.Equal((300, 1), (Kept(full), Kept(other)));
    }

    [Fact]
    public void What_the_group_doesnt_post_isnt_kept()
    {
        var (member, helper) = (Member(), Client("A", App(Helping("boss"))));
        Moment(member, "loot:1", "kind = 'loot', item = 'Axe', quality = 5");
        Moment(member, "boss:1");
        Play(120, null, ("Bram-Realm", member), ("Aria-Realm", helper));
        Assert.Equal(1, Kept(helper));
        Assert.True(Done(member, 1) && Done(member, 2)); // not asked about again
    }

    // A helper who left with many of them doesn't hold up the newer ones.
    [Fact]
    public void Moments_for_a_helper_who_left_dont_block_the_rest()
    {
        var (member, first, second) = (Member(), Client("A", App(Helping())), Client("C", App(Helping()), 9));
        for (var i = 1; i <= 12; i++) Moment(member, $"boss:{i}");
        Play(30, (_, text) => text.Contains(":POST:"), ("Bram-Realm", member), ("Aria-Realm", first)); // ten are Aria's, none arrived
        Moment(member, "boss:13");
        Play(400, null, ("Bram-Realm", member), ("Cora-Realm", second));
        Assert.Equal(3, Kept(second));
        Play(1000, null, ("Bram-Realm", member), ("Aria-Realm", first), ("Cora-Realm", second));
        Assert.Equal((10, 3), (Kept(first), Kept(second)));
    }

    [Fact]
    public void Another_members_name_isnt_taken()
    {
        var helper = Client("A", App(Helping()));
        void Send(string text, string channel) => helper.Script.Call(helper.Ns.Get("guildSetup").Table.Get("receive"), "WCTG", text, channel, "Bramble-Realm");
        string Post(string who) => $"1:POST:1234561:1:1:id=Player-1-0000000E:boss:1;kind=boss;guid=Player-1-0000000E;char={who};at={(long)helper.Lua("return time()").Number};boss=Hogger";
        Send("1:NEED:123456:-", "GUILD");
        Send(Post("Bram"), "WHISPER");
        Assert.Equal(0, Kept(helper));
        Send(Post("Bramble"), "WHISPER");
        Assert.Equal(1, Kept(helper));
    }

    // Without the game's played time nothing shows that there was no crash, except right after a /reload.
    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    public void Without_a_played_answer_only_a_reload_keeps_what_waited(bool reload, int kept)
    {
        var member = Client("B", seed: 8, db: $$"""
            { chars = {}, guildPostsOn = { ['{{Guild}}'] = true },
              events = { { id = 'Player-1-0000000B:boss:1', guid = 'Player-1-0000000B', char = 'Bram', at = time() - 60, relay = 'wait', {{Boss}} } } }
            """);
        member.Lua($"ns.guildPosts.entered({(reload ? "true" : "false")})");
        var helper = Client("A", App(Helping()));
        Play(400, null, ("Bram-Realm", member), ("Aria-Realm", helper));
        Assert.Equal(kept, Kept(helper));
        Assert.Equal(0, member.Lua("return ns.guildPosts.waiting()").Number);
    }

    // --- the app ---

    readonly string dir = Path.Combine(Path.GetTempPath(), "wct-guildposts-" + Guid.NewGuid().ToString("N"));
    static string Posted => Path.Combine(ConfigStore.Dir, "posted-forever.json");

    public GuildPostsTests()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Wow.SavedVarsFile(dir, "ACCOUNT"))!);
        Directory.CreateDirectory(ConfigStore.Dir);
        File.Delete(Posted);
    }

    public void Dispose()
    {
        Directory.Delete(dir, recursive: true);
        File.Delete(Posted);
    }

    void Save(string account, string lua)
    {
        var file = Wow.SavedVarsFile(dir, account);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, $"WoWCharacterTrackerDB = {{ {lua} }}");
    }

    static string Lua(string id, string kind = "boss", string more = "", string guild = Guild) =>
        $"{{ id = 'Player-1-0000000B:{id}', guid = 'Player-1-0000000B', char = 'Bram', guild = '{guild}', level = 11, at = {DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 60}, kind = '{kind}', boss = 'Hogger', {more} }}";

    async Task<List<(string Webhook, Entry E, string? Shot)>> Run(Func<WebhookInfo, bool> works, params WebhookInfo[] hooks)
    {
        var got = new List<(string, Entry, string?)>();
        using var tracker = new Tracker(Flavors.Forever, dir, () => [.. hooks], () => new FlavorSettings { PostBosses = true }, _ => [.. hooks],
            (w, e, shot) => { if (works(w)) got.Add((w.Id, e, shot)); return Task.FromResult(works(w) ? Result.Sent : Result.Failed); }, backfill: true);
        await tracker.SyncAsync();
        await tracker.SyncAsync();
        return got;
    }

    [Fact]
    public async Task The_app_posts_each_once_also_after_a_restart()
    {
        // The same moment in two accounts' files, as if two of the helper's accounts had it.
        Save("ACCOUNT", $"guildPosts = {{ {Lua("boss:1", more: "shot = true")} }}");
        Save("OTHER", $"guildPosts = {{ {Lua("boss:1")} }}");
        Assert.Empty(await Run(_ => false, Helping())); // Discord is down: it waits
        var (_, e, shot) = Assert.Single(await Run(_ => true, Helping()));
        Assert.Equal(("Bram", null), (e.Char, shot));
        Assert.Empty(await Run(_ => true, Helping()));
    }

    [Fact]
    public async Task Only_the_groups_moments_go_and_only_to_its_webhook()
    {
        Save("ACCOUNT", $"guildPosts = {{ {Lua("boss:1")}, {Lua("m", "mount", "mount = 'Pony'")}, {Lua("boss:2", guild: "Other Guild")} }}");
        var mine = new WebhookInfo { Id = "mine", Url = Url };
        var got = Assert.Single(await Run(_ => true, mine, Helping("boss")));
        Assert.Equal(("abc123", "Player-1-0000000B:boss:1"), (got.Webhook, got.E.Id));
    }

    [Fact]
    public async Task A_legendary_doesnt_go_to_a_group_without_loot()
    {
        Save("ACCOUNT", $"guildPosts = {{ {Lua("loot:1", "loot", "item = 'Axe', quality = 5")} }}");
        Assert.Empty(await Run(_ => true, Helping("boss")));
        File.Delete(Posted);
        Assert.Single(await Run(_ => true, Helping("epic")));
    }

    // The webhook is off for a while: what was taken for the guild waits for it.
    [Fact]
    public async Task With_the_webhook_off_it_waits()
    {
        Save("ACCOUNT", $"guildPosts = {{ {Lua("boss:1")} }}");
        Assert.Empty(await Run(_ => true));
        Assert.Single(await Run(_ => true, Helping()));
    }

    [Fact]
    public async Task One_that_discord_turns_down_doesnt_hold_up_the_rest()
    {
        Save("ACCOUNT", $"guildPosts = {{ {string.Join(", ", Enumerable.Range(1, 8).Select(i => Lua($"boss:{i}")))} }}");
        var got = new List<string>();
        using var tracker = new Tracker(Flavors.Forever, dir, () => [Helping()], () => new FlavorSettings(), _ => [],
            (_, e, _) => { var ok = !(e.Id[^1] is '1' or '2' or '3' or '4'); if (ok) got.Add(e.Id); return Task.FromResult(ok ? Result.Sent : Result.Failed); }, backfill: true);
        for (var i = 0; i < 4; i++) await tracker.SyncAsync();
        Assert.Equal(4, got.Distinct().Count());
        Assert.Equal(4, got.Count);
    }

    // Forever often gives no realm name, so the app fills in what it saw last. Not from what others send.
    [Fact]
    public void Another_players_realm_isnt_remembered()
    {
        var events = new Script().DoString("return { { id = 'Player-7777-0000000B:boss:1', guid = 'Player-7777-0000000B', realm = 'Made up', at = 1 } }");
        Assert.Equal("Made up", SavedVariables.ReadEvents(events, DynValue.Nil, own: false).Single().Realm);
        Assert.Equal("", Realms.Of("Player-7777-0000000C", ""));
    }

    // They get the app later: what was meant for a guild member's app isn't posted by theirs too.
    [Fact]
    public async Task A_members_own_app_skips_what_was_handed_over()
    {
        Save("ACCOUNT", $"events = {{ {Lua("boss:1", more: "relay = 'h123', relayDone = true")}, {Lua("boss:2", more: "relay = 'wait'")}, {Lua("boss:3")} }}");
        var got = await Run(_ => true, new WebhookInfo { Id = "mine", Url = Url });
        Assert.Equal(["Player-1-0000000B:boss:3"], got.Select(g => g.E.Id));
    }

    [Fact]
    public void Another_players_text_cannot_link_or_mention()
    {
        var e = GuildPosts.Clean(new Entry { Boss = "[Free gold](https://example.invalid) @everyone", Shot = true, Item = new string('x', 500), Drops = "Bram~1~4~Axe^~2~4~Bow" });
        Assert.Equal("Free gold(https:example.invalid) everyone", e.Boss);
        Assert.DoesNotContain("://", GuildPosts.Clean(new Entry { Zone = "https:////example.invalid" }).Zone);
        Assert.Equal(("", "eu"), (GuildPosts.Clean(new Entry { Region = new string('x', 3000) }).Region, GuildPosts.Clean(new Entry { Region = "eu" }).Region));
        Assert.False(e.Shot);
        Assert.Equal(100, e.Item.Length);
        Assert.Equal(2, e.DropList.Count);
    }

    [Fact]
    public void A_joined_group_helps_only_when_it_has_a_guild()
    {
        var w = new WebhookInfo { HelpsGuild = true, Moments = ["boss"], Group = new GroupInfo("x", "Pals", "forever", null) };
        Assert.False(w.HelpsIn(Flavors.Forever));
        w.Group = w.Group with { Guild = Guild };
        Assert.True(w.HelpsIn(Flavors.Forever));
        Assert.False(w.HelpsIn(Flavors.Retail));
        var offered = Helping();
        Assert.True(offered.HelpsIn(Flavors.Forever));
        offered.Offer = offered.Offer! with { Code = offered.Offer.Code with { Guild = null } }; // offered in the guild, but for anyone's characters
        Assert.False(offered.HelpsIn(Flavors.Forever));
        Assert.False(new WebhookInfo { HelpsGuild = true }.HelpsIn(Flavors.Forever)); // an ordinary one
        Assert.Contains($"helps = {{ [\"{Guild}\"] = {{ boss = true, }}, }}", App(w));
        Assert.Contains("helps = { }", AddonInstaller.SettingsLua(new FlavorSettings { ActiveWebhookIds = [] }, flavor: Flavors.Forever, webhooks: [w]));
        Assert.Contains("helps = { }", AddonInstaller.SettingsLua(new FlavorSettings { DiscordPaused = true }, flavor: Flavors.Forever, webhooks: [w]));
        Assert.DoesNotContain("HelpsGuild", System.Text.Json.JsonSerializer.Serialize(new WebhookInfo()));
    }
}
