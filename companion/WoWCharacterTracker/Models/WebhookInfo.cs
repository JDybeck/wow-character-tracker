using System.Text.Json.Serialization;

namespace WoWCharacterTracker.Models;

// The lists are replaced, never changed in place, since the tracker's posting thread reads them
// (Config.WebhooksFor) while the webhook's options are clicked.
class WebhookInfo
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "";
    public string Url { get; set; } = "";

    // Forever rulesets this webhook gets posts for. Null means all of them.
    public IReadOnlyList<string>? ForeverRulesets { get; set; }

    public static readonly string[] AllRulesets = ["Normal", "Hardcore", "Self-found"];

    // Character tags this webhook posts for. Null or empty means every character ("standard").
    public IReadOnlyList<string>? Tags { get; set; }

    // The moments this webhook posts (Moments keys, plus Moments.Recap). Null or empty means all of
    // them: what each game's Sharing table turns on. A moment that's off there isn't posted anywhere.
    public IReadOnlyList<string>? Moments { get; set; }

    // Set for a webhook that came with a group's code (Config.JoinGroup). Its Moments are always spelled
    // out: none picked there means none, not all.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public GroupInfo? Group { get; set; }

    // Offered to guild members in the game (Share as a group; the addon's GuildSetup.lua hands it over).
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public GroupOffer? Offer { get; set; }

    // Also posts for the guild's members who don't have the app (GuildPosts). Only for a guild's
    // webhook: a group, offered in the game or joined, that is kept to one guild's characters.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool HelpsGuild { get; set; }

    [JsonIgnore]
    public string? HelpedGuild => (Offer?.Code.Guild ?? Group?.Guild) is { Length: > 0 } guild ? guild : null;
    // What the group posts: the offer's list for its maker, whose own posts there may be more.
    [JsonIgnore]
    public IReadOnlyList<string> HelpedMoments => Offer?.Code.Moments ?? Moments ?? [];
    public bool HelpsIn(Flavor flavor) => HelpsGuild && HelpedGuild is not null && (Offer?.Code.Game ?? Group?.Game) == flavor.Key;

    public bool AcceptsMoment(string? key) => key is null || (Moments is not { Count: > 0 } ? Group is null : Moments.Contains(key));

    // A group can be for one guild's characters only. A guild that isn't known yet isn't that one.
    public bool AcceptsGuild(string? guild) =>
        Group?.Guild is not { Length: > 0 } only || string.Equals(only, guild, StringComparison.OrdinalIgnoreCase);

    public bool AcceptsTags(IReadOnlyCollection<string> characterTags) =>
        Tags is not { Count: > 0 } || Tags.Any(characterTags.Contains);

    // A character can be both hardcore and self-found ("Hardcore, Self-found"); either one counts.
    public bool AcceptsRuleset(string ruleset, bool hardcore)
    {
        if (ForeverRulesets is null) return true;
        if (ruleset.Length == 0) ruleset = hardcore ? "Hardcore" : "Normal";
        return ruleset.Split(", ").Any(ForeverRulesets.Contains);
    }
}

// The group a webhook was joined through. Id: the sharer's webhook, the same in a later code of theirs.
// Name: what they called it (the player can rename the webhook). Guild: only its characters post, null = all.
sealed record GroupInfo(string Id, string Name, string Game, string? Guild);


// A group offered in the game: its code as it was when offered, and the guild whose members can ask for it.
sealed record GroupOffer(GroupCode Code, string Guild);
