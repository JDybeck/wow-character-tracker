using System.Windows.Input;

namespace WoWCharacterTracker.ViewModels;

// "Share as a group" in a webhook's options: picks what the group posts and copies its code.
sealed class GroupShareForm : Observable
{
    readonly WebhookInfo webhook;
    readonly FlavorViewModel tab;

    public GroupShareForm(WebhookInfo webhook, FlavorViewModel tab)
    {
        (this.webhook, this.tab) = (webhook, tab);
        name = webhook.Name;
        Moments = Chips([.. Models.Moments.For(tab.Flavor)], m => m.GetPost(tab.Settings) && webhook.AcceptsMoment(m.Key));
        Guild = tab.OwnCharacters.FirstOrDefault(c => c.HasGuild)?.Guild;
        CopyCommand = new RelayCommand(_ => Copy());
    }

    internal static IReadOnlyList<ToggleOption> Chips(IReadOnlyList<Moment> moments, Func<Moment, bool> on) =>
        [.. moments.Select(m => new ToggleOption(m.Name, on(m), _ => { }, m.Tip) { Key = m.Key })];

    internal static List<string> Picked(IEnumerable<ToggleOption> chips) => [.. chips.Where(c => c.IsOn).Select(c => c.Key!)];

    string name;
    public string Name { get => name; set => Set(ref name, value); }
    public string Game => tab.Name;
    public IReadOnlyList<ToggleOption> Moments { get; }

    // The guild of the character played last, to keep the group to its characters.
    public string? Guild { get; }
    public bool HasGuild => Guild is not null;
    public string GuildText => $"Only post characters in <{Guild}>";
    bool onlyGuild = true;
    public bool OnlyGuild { get => onlyGuild; set => Set(ref onlyGuild, value); }

    string status = "";
    public string Status { get => status; private set => Set(ref status, value); }
    public ICommand CopyCommand { get; }

    internal GroupCode Code() => new(webhook.Id, Name.Trim() is { Length: > 0 } n ? n : webhook.Name, tab.Flavor.Key, webhook.Url,
        Picked(Moments), HasGuild && OnlyGuild ? Guild : null, tab.Flavor.HasRulesets ? webhook.ForeverRulesets : null);

    void Copy()
    {
        var code = Code();
        Status = code.Moments.Count == 0 ? "Pick at least one moment first."
            : ClipboardText.TrySet(code.Export()) ? "Copied. Others click Join a group under Discord and paste it."
            : "The clipboard was busy, so nothing was copied. Try again.";
    }
}

// What a pasted group code would do, shown before joining. Nothing changes until Join is clicked.
sealed class GroupPreview
{
    public GroupPreview(GroupCode code, FlavorViewModel tab, bool replaces)
    {
        (Code, Tab, Replaces) = (code, tab, replaces);
        var wanted = Moments.For(tab.Flavor).Where(m => code.Moments.Contains(m.Key)).ToList();
        Already = GroupShareForm.Chips([.. wanted.Where(m => m.GetPost(tab.Settings))], _ => true);
        TurnsOn = GroupShareForm.Chips([.. wanted.Where(m => !m.GetPost(tab.Settings))], _ => true);
    }

    public GroupCode Code { get; }
    public FlavorViewModel Tab { get; }
    public bool Replaces { get; }

    public string Title => Replaces ? $"Update \"{Code.Name}\"" : $"Join \"{Code.Name}\"";
    public string JoinText => Replaces ? "Update" : "Join";

    public string Who
    {
        get
        {
            var rulesets = Code.Rulesets is { } r ? $" on {string.Join(" and ", r)}" : "";
            if (Code.Guild is not { } guild) return $"Posts your {Tab.Name} characters{rulesets} to the group's Discord channel.";
            var mine = Tab.OwnCharacters.Where(c => string.Equals(c.Guild, guild, StringComparison.OrdinalIgnoreCase)).Select(c => c.Name).ToList();
            var now = mine.Count switch
            {
                0 => "None of yours is in it right now.",
                <= 4 => $"Right now that's {string.Join(", ", mine)}.",
                _ => $"Right now that's {mine.Count} of yours.",
            };
            return $"Posts only your {Tab.Name} characters in <{guild}>{rulesets} to the group's Discord channel. {now}";
        }
    }

    // The moments you post already, and the ones that are off for you and would be turned on for the group only.
    public IReadOnlyList<ToggleOption> Already { get; }
    public IReadOnlyList<ToggleOption> TurnsOn { get; }
    public bool HasAlready => Already.Count > 0;
    public bool HasTurnsOn => TurnsOn.Count > 0;
    public List<string> Picked => GroupShareForm.Picked([.. Already, .. TurnsOn]);
}
