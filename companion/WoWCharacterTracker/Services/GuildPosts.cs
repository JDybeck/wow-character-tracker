using System.Text.RegularExpressions;

namespace WoWCharacterTracker.Services;

// Moments of guild members without the app, which this player's app posts for them (the addon's
// GuildPosts.lua brings them, SavedVariables reads them). They go only to the guild's own webhooks that
// have it ticked, by the moments that group posts, and never count as this player's characters.
static partial class GuildPosts
{
    // A member stops trying after 7 days and the addon forgets after 14, so nothing older is news.
    static readonly TimeSpan Newest = TimeSpan.FromDays(14);

    public static bool Takes(WebhookInfo w, Flavor flavor, FlavorSettings settings, Entry e, IEnumerable<Entry> history) =>
        w.HelpsIn(flavor) && string.Equals(w.HelpedGuild, e.Guild, StringComparison.OrdinalIgnoreCase)
        && (!flavor.HasRulesets || w.AcceptsRuleset(e.Ruleset, e.Hardcore))
        && w.HelpedMoments.Contains(KeyOf(e)) // Wants says yes to any legendary
        && settings.ForGuild(w.HelpedMoments).Wants(e, history);

    // One of this guild's webhooks is there but off, or Discord is paused: the moment waits for it.
    public static bool Waits(IEnumerable<WebhookInfo> active, Flavor flavor, FlavorSettings settings, Entry e) =>
        settings.DiscordPaused || !active.Any(w => w.HelpsIn(flavor) && string.Equals(w.HelpedGuild, e.Guild, StringComparison.OrdinalIgnoreCase));

    // The group's moment it counts as. A raid's summary goes with Boss kills, as in the Sharing table.
    static string KeyOf(Entry e) => e.Kind == "run" && e.Raid ? "boss" : Moments.KeyOf(e) ?? "";

    public static bool TooOld(Entry e) => DateTimeOffset.UtcNow - DateTimeOffset.FromUnixTimeSeconds(e.At) > Newest;

    // It's another player's text in a post made here: no links or mentions, nothing endless, no screenshot.
    public static Entry Clean(Entry e) => e with
    {
        Char = Text(e.Char), Surname = Text(e.Surname), Realm = Text(e.Realm), Zone = Text(e.Zone), Spec = Text(e.Spec),
        Class = Text(e.Class), Race = Text(e.Race), Professions = Text(e.Professions, 200), Ruleset = Text(e.Ruleset),
        Boss = Text(e.Boss), Instance = Text(e.Instance), Item = Text(e.Item), Killer = Text(e.Killer), Mount = Text(e.Mount),
        Opponent = Text(e.Opponent), OpponentInfo = Text(e.OpponentInfo), Bracket = Text(e.Bracket), Profession = Text(e.Profession),
        Achievement = Text(e.Achievement), Reputation = Text(e.Reputation), Quest = Text(e.Quest), Bag = Text(e.Bag),
        Extras = Text(e.Extras, 600), Bosses = Text(e.Bosses, 1000), Group = Text(e.Group, 4000), Drops = Text(e.Drops, 4000),
        Region = e.Region is "eu" or "us" or "kr" or "tw" or "cn" ? e.Region : "", ExtraIds = Text(e.ExtraIds, 200),
        ClassFile = Text(e.ClassFile), RaceFile = Text(e.RaceFile), Faction = Text(e.Faction), Role = Text(e.Role), ZoneType = Text(e.ZoneType),
        Shot = false,
    };

    static string Text(string s, int most = 100)
    {
        s = Slashes().Replace(Unsafe().Replace(s, ""), ":");
        return s.Length <= most ? s : s[..most];
    }

    // What makes a link, a mention or code in Discord. Not ~ and ^, which are between the parts of a list.
    [GeneratedRegex(@"[\[\]@<>`\p{Cc}]")]
    private static partial Regex Unsafe();

    // Every slash after a colon: taking out only "://" would turn ":////" into a new one.
    [GeneratedRegex(":/{2,}")]
    private static partial Regex Slashes();
}
