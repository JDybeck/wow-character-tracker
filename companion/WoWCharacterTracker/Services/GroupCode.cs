namespace WoWCharacterTracker.Services;

// A guild's or a group of friends' Discord setup as one line of text, made on a webhook ("Share as a
// group") and used with "Join a group": the webhook, which moments it posts, for which game and,
// if wanted, only for one guild's characters. The link is in it, readable to whoever has the code, so
// the code is never logged and the form says to hand it over in private.
sealed record GroupCode(string Id, string Name, string Game, string Url, IReadOnlyList<string> Moments, string? Guild = null, IReadOnlyList<string>? Rulesets = null)
{
    public const string Prefix = "WCTG1:";
    const int MaxName = 60;

    public string Export() => ShareCode.Encode(Prefix, this);

    // The code in the text, checked, or null with a reason.
    public static (GroupCode? Code, string? Problem) Import(string text)
    {
        if (!ShareCode.Has(Prefix, text)) return (null, $"That isn't a group's code. Codes start with {Prefix}");
        if (ShareCode.Decode<GroupCode>(Prefix, text) is not { Id.Length: > 0, Url: not null, Moments: not null } c)
            return (null, "The group's code is damaged. Copy it again, the whole line.");
        if (!DiscordWebhook.LooksLikeWebhook(c.Url)) return (null, "The group's code has no working Discord link in it. Ask for a new one.");
        if (Flavors.All.FirstOrDefault(f => f.Key == c.Game) is not { } flavor) return (null, "The group's code is for a game this version of the app doesn't know.");

        var moments = Models.Moments.For(flavor).Select(m => m.Key).Where(c.Moments.Contains).ToList();
        if (moments.Count == 0) return (null, "The group's code has no moments in it. Ask for a new one.");
        var rulesets = c.Rulesets is null ? null : WebhookInfo.AllRulesets.Where(c.Rulesets.Contains).ToList();
        return (c with
        {
            Name = Clean(c.Name) is { Length: > 0 } name ? name : "Group",
            Url = c.Url.Trim(),
            Moments = moments,
            Guild = Clean(c.Guild) is { Length: > 0 } guild ? guild : null,
            Rulesets = rulesets is { Count: > 0 } some && some.Count < WebhookInfo.AllRulesets.Length ? some : null,
        }, null);
    }

    static string Clean(string? s)
    {
        var line = new string([.. (s ?? "").Where(ch => !char.IsControl(ch))]).Trim();
        return line.Length > MaxName ? line[..MaxName] : line;
    }
}
