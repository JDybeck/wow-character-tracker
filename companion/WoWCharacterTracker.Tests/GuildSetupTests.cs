using MoonSharp.Interpreter;

namespace WoWCharacterTracker.Tests;

// A group's setup handed over in the game (the addon's GuildSetup.lua), from the leader's app to the
// member's: the offer in Settings.lua, the addon messages between two clients, and the code in the saved file.
public class GuildSetupTests
{
    const string Url = "https://discord.com/api/webhooks/123/abc-DEF";
    static readonly GroupCode Code = new("abc123", "Night Watch", "forever", Url, ["boss", "died", "level", "mount"], "Night Watch");

    static WebhookInfo Offered() => new() { Id = "abc123", Name = "guild", Url = Url, Offer = new GroupOffer(Code, "Night Watch") };

    static string Settings(params WebhookInfo[] webhooks) =>
        AddonInstaller.SettingsLua(new FlavorSettings(), flavor: Flavors.Forever, webhooks: webhooks);

    // A client in a guild, with the addon messages it sends in `sent`.
    static FriendsLuaTests.Client Client(string settings, string guild = "Night Watch", int seed = 1)
    {
        var c = new FriendsLuaTests.Client("Player-1-0000000A", "{}", files: ["Shared.lua"]);
        c.Lua(settings);
        c.Lua($$"""
            math.randomseed({{seed}})
            function IsInGuild() return {{(guild.Length > 0 ? "true" : "false")}} end
            function GetGuildInfo() return '{{guild}}' end
            function GetTime() return clock end
            C_ChatInfo.SendAddonMessage = function(prefix, text, channel, to)
              if sendResult == 0 then table.insert(sent, { text = text, channel = channel, to = to }) end
              return sendResult
            end
            """);
        c.Script.Call(c.Script.LoadString(File.ReadAllText(AddonLuaTests.AddonFile("GuildSetup.lua"))), "WoWCharacterTracker", c.Ns);
        return c;
    }

    // Hands everything `from` sent to the others, as the game would, and empties it.
    static List<string> Deliver(FriendsLuaTests.Client from, string name, params FriendsLuaTests.Client[] to)
    {
        var texts = new List<string>();
        foreach (var m in from.Sent())
        {
            texts.Add($"{m.Get("channel").String} {m.Get("to").CastToString()} {m.Get("text").String}");
            Assert.True(m.Get("text").String.Length <= 255);
            foreach (var c in to) Receive(c, m.Get("text").String, m.Get("channel").String, name);
        }
        from.Lua("sent = {}");
        return texts;
    }

    static void Receive(FriendsLuaTests.Client c, string text, string channel, string from) =>
        c.Script.Call(c.Ns.Get("guildSetup").Table.Get("receive"), "WCTG", text, channel, from);

    static string? Waiting(FriendsLuaTests.Client c) => c.Lua("return WoWCharacterTrackerDB.groupCode and WoWCharacterTrackerDB.groupCode.code").String;

    // The member looks, sees the offer and asks. Returns what the leader sent back.
    static List<string> LookAndAsk(FriendsLuaTests.Client leader, FriendsLuaTests.Client member)
    {
        member.Lua("ns.guildSetup.look()");
        Deliver(member, "Bram-Realm", leader);
        leader.Run(5);
        var offer = Deliver(leader, "Aria-Realm", member, leader); // the guild's channel comes back to the sender too
        Assert.DoesNotContain(offer, t => t.Contains("WCTG1:"));
        member.Lua("ns.guildSetup.ask(ns.guildSetup.offers()[1])");
        Deliver(member, "Bram-Realm", leader, member);
        leader.Run(30);
        return Deliver(leader, "Aria-Realm", member);
    }

    [Fact]
    public void A_member_asks_and_gets_the_leaders_code()
    {
        var leader = Client(Settings(Offered()), seed: 1);
        var member = Client(Settings(), seed: 2);
        var code = LookAndAsk(leader, member);

        Assert.True(code.Count > 1); // in parts
        Assert.All(code, t => Assert.StartsWith("WHISPER Bram-Realm ", t)); // the link only goes to who asked
        var (back, problem) = GroupCode.Import(Waiting(member)!);
        Assert.Null(problem);
        Assert.Equal((Code.Id, Code.Url, Code.Guild), (back!.Id, back.Url, back.Guild));
        Assert.Equal("Bram", leader.Lua("return ns.guildSetup.gaveTo()").String);
        Assert.Equal("Aria", member.Lua("return WoWCharacterTrackerDB.groupCode.from").String);
        Assert.Empty(member.Said());
    }

    // An offer is for one guild: the same player on a character in another one offers nothing.
    [Theory]
    [InlineData("Other Guild")]
    [InlineData("")]
    public void Another_guild_gets_nothing(string guild)
    {
        var leader = Client(Settings(Offered()), guild);
        Receive(leader, "1:LOOK:", "GUILD", "Bram-Realm");
        leader.Run(60);
        Assert.Empty(leader.Sent());
    }

    // Only the guild's channel shows that someone is in the guild.
    [Fact]
    public void Asking_by_whisper_gets_nothing()
    {
        var leader = Client(Settings(Offered()));
        Receive(leader, "1:LOOK:", "GUILD", "Bram-Realm");
        leader.Run(5);
        var token = leader.Sent()[0].Get("text").String.Split(':')[2];
        leader.Lua("sent = {}");
        Receive(leader, $"1:ASK:{token}", "WHISPER", "Stranger-Realm");
        leader.Run(30);
        Assert.Empty(leader.Sent());
        Receive(leader, $"1:ASK:{token}", "GUILD", "Bram-Realm");
        leader.Run(10);
        var once = leader.Sent().Count;
        Assert.True(once > 0);
        Receive(leader, $"1:ASK:{token}", "GUILD", "Bram-Realm"); // again right away
        leader.Run(20);
        Assert.Equal(once, leader.Sent().Count);
    }

    // Two groups from one leader, one right after the other, and asking again after no answer.
    [Fact]
    public void Each_offer_can_be_asked_for_and_asked_again()
    {
        var second = Offered();
        (second.Id, second.Offer) = ("def456", new GroupOffer(Code with { Id = "def456" }, "Night Watch"));
        var leader = Client(Settings(Offered(), second));
        Receive(leader, "1:LOOK:", "GUILD", "Bram-Realm");
        leader.Run(5);
        var token = leader.Sent()[0].Get("text").String.Split(':')[2][..6];
        int Ask(int offer)
        {
            leader.Lua("sent = {}");
            Receive(leader, $"1:ASK:{token}{offer}", "GUILD", "Bram-Realm");
            leader.Run(10);
            return leader.Sent().Count;
        }
        Assert.True(Ask(1) > 0);
        Assert.True(Ask(2) > 0);
        Assert.Equal(0, Ask(1));
        leader.Run(20);
        Assert.True(Ask(1) > 0);
        Assert.Equal("Bram", leader.Lua("return ns.guildSetup.gaveTo()").String);
    }

    // A code nobody asked for, or from someone else, isn't kept.
    [Fact]
    public void Only_the_asked_player_can_send_a_code()
    {
        var member = Client(Settings());
        const string code = "1:CODE:5000001:1:1:WCTG1:AAAA";
        Receive(member, code, "WHISPER", "Aria-Realm");
        Assert.Null(Waiting(member));
        Receive(member, "1:OFFER:5000001:abc:Night Watch", "GUILD", "Aria-Realm");
        member.Lua("ns.guildSetup.ask(ns.guildSetup.offers()[1])");
        Receive(member, code, "WHISPER", "Mallory-Realm");
        Receive(member, code, "GUILD", "Aria-Realm");
        Assert.Null(Waiting(member));
        Receive(member, code, "WHISPER", "Aria"); // the realm left out
        Assert.Equal("WCTG1:AAAA", Waiting(member));
    }

    [Fact]
    public void No_answer_says_so_and_can_be_tried_again()
    {
        var member = Client(Settings());
        Receive(member, "1:OFFER:5000001:abc:Night Watch", "GUILD", "Aria-Realm");
        member.Lua("ns.guildSetup.ask(ns.guildSetup.offers()[1])");
        member.Run(60);
        Assert.True(member.Lua("return ns.guildSetup.asking()").IsNil());
        Assert.Contains("Aria didn't answer", member.Lua("return ns.guildSetup.problem()").String);
    }

    // The game can turn a message down (its allowance, a boss fight): it goes a bit later.
    [Fact]
    public void A_turned_down_message_is_sent_again()
    {
        var member = Client(Settings());
        member.Lua("sendResult = 3; ns.guildSetup.look()");
        Assert.Empty(member.Sent());
        member.Lua("sendResult = 0");
        member.Run(10);
        Assert.Single(member.Sent());
    }

    // Answered in the app: the link doesn't stay in the saved file.
    [Fact]
    public void An_answered_code_goes_from_the_saved_file()
    {
        var db = "WoWCharacterTrackerDB.groupCode = { code = 'WCTG1:AAAA', name = 'x', from = 'Aria', guild = 'g', at = 500 }; ns.guildSetup.forgetHandled()";
        var open = Client(AddonInstaller.SettingsLua(new FlavorSettings { GroupCodeAt = 499 }, flavor: Flavors.Forever));
        open.Lua(db);
        Assert.NotNull(Waiting(open));
        var done = Client(AddonInstaller.SettingsLua(new FlavorSettings { GroupCodeAt = 500 }, flavor: Flavors.Forever));
        done.Lua(db);
        Assert.Null(Waiting(done));
    }

    [Fact]
    public void The_app_reads_the_code_from_the_saved_file()
    {
        var script = new Script();
        var read = SavedVariables.ReadGroupCode(script.DoString("return { code = 'WCTG1:AAAA', name = 'Night Watch', from = 'Aria', guild = 'g', at = 500 }"));
        Assert.Equal(new GameGroupCode("WCTG1:AAAA", "Night Watch", "Aria", "g", 500), read);
        Assert.Null(SavedVariables.ReadGroupCode(script.DoString("return { name = 'x', at = 500 }")));
        Assert.Null(SavedVariables.ReadGroupCode(DynValue.Nil));
    }

    // Settings.lua: only this game's offers, and the groups joined.
    [Fact]
    public void Settings_have_this_games_offers_and_the_joined_groups()
    {
        var other = Offered();
        other.Offer = new GroupOffer(Code with { Game = "retail" }, "Night Watch");
        var joined = new WebhookInfo { Group = new GroupInfo("theirs", "Pals", "forever", null) };
        var c = Client(Settings(other, joined));
        Assert.Equal(0, c.Lua("return #ns.guildSetup.mine()").Number);
        Assert.True(c.Lua("return ns.guildSetup.joined('theirs')").Boolean);
        Assert.False(c.Lua("return ns.guildSetup.joined('abc123')").Boolean);
        Assert.DoesNotContain("WCTG1:", Settings(other, joined));
    }

    // Joining another's group with the webhook you offered yourself ends your offer: a group's row can't.
    [Fact]
    public void Joining_a_group_ends_your_own_offer_of_that_webhook()
    {
        var config = new Config { Webhooks = [Offered()] };
        var w = config.JoinGroup(Code with { Id = "theirs" }, Flavors.Forever, ["boss"]);
        Assert.Same(w, Assert.Single(config.Webhooks));
        Assert.Null(w.Offer);
    }

    [Fact]
    public void An_offer_survives_the_config_file()
    {
        var back = System.Text.Json.JsonSerializer.Deserialize<WebhookInfo>(System.Text.Json.JsonSerializer.Serialize(Offered()))!;
        Assert.Equal(Code.Export(), back.Offer!.Code.Export());
        Assert.DoesNotContain("Offer", System.Text.Json.JsonSerializer.Serialize(new WebhookInfo()));
    }
}
