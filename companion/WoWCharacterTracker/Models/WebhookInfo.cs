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

    public bool AcceptsMoment(string? key) => key is null || Moments is not { Count: > 0 } || Moments.Contains(key);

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
