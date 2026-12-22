namespace WoWCharacterTracker.ViewModels;

sealed class WebhookRow(WebhookInfo info, bool isActive, bool isExpanded,
    IReadOnlyList<ToggleOption> games, IReadOnlyList<ToggleOption> rulesets, IReadOnlyList<ToggleOption> tags,
    IReadOnlyList<ToggleOption> moments, IReadOnlyList<WebhookPreset> presets) : Observable
{
    public WebhookInfo Info { get; } = info;
    public string Name => Info.Name;
    public bool IsActive { get; } = isActive;

    // The options panel: which games this webhook posts for, which Forever rulesets, and which
    // character tags (none picked = every character).
    public IReadOnlyList<ToggleOption> Games { get; } = games;
    public IReadOnlyList<ToggleOption> Rulesets { get; } = rulesets;
    public IReadOnlyList<ToggleOption> Tags { get; } = tags;
    public bool HasTags => Tags.Count > 0;
    // Which moments it posts (none picked = everything the game's Sharing table posts).
    public IReadOnlyList<ToggleOption> Moments { get; } = moments;
    public IReadOnlyList<WebhookPreset> Presets { get; } = presets;

    // Joined with a group's code: removing it is leaving the group, and only its own maker shares it on.
    public bool IsGroup => Info.Group is not null;
    public string MomentsTitle => IsGroup ? "MOMENTS" : "MOMENTS (NONE PICKED = ALL)";
    public string RemoveTip => IsGroup ? "Leave this group" : "Remove this webhook";
    public string RemoveQuestion => IsGroup ? "Leave this group? What it turned on for you goes off again." : "Remove this webhook?";
    public string RemoveText => IsGroup ? "Leave" : "Remove";

    GroupShareForm? share;
    public GroupShareForm? Share { get => share; set { if (Set(ref share, value)) Raise(nameof(IsSharing)); } }
    public bool IsSharing => Share is not null;

    bool isExpanded = isExpanded;
    public bool IsExpanded { get => isExpanded; set => Set(ref isExpanded, value); }

    // "Retail, Forever (Hardcore)" when collapsed, so the options show without opening them.
    public string Summary
    {
        get
        {
            var on = Games.Where(g => g.IsOn).Select(g => g.Name).ToList();
            if (on.Count == 0) return "Not posting anywhere";
            var rules = Rulesets.Where(r => r.IsOn).Select(r => r.Name).ToList();
            var forever = Flavors.Forever.Name;
            if (on.Contains(forever) && rules.Count < Rulesets.Count)
                on[on.IndexOf(forever)] = $"{forever} ({(rules.Count == 0 ? "no rulesets" : string.Join(", ", rules))})";
            var tagged = Tags.Where(t => t.IsOn).Select(t => t.Name).ToList();
            var picked = Moments.Where(m => m.IsOn).Select(m => m.Name).ToList();
            if (Info.Group?.Guild is { } guild) tagged.Add($"<{guild}>");
            return (IsGroup ? "Group. " : "") + "Posts for " + string.Join(", ", on) + (tagged.Count > 0 ? $", only {string.Join(", ", tagged)}" : "")
                + (IsGroup && picked.Count == 0 ? ". No moments picked" : picked.Count > 0 ? $". Only {(picked.Count <= 3 ? string.Join(", ", picked) : $"{picked.Count} moments")}" : "")
                + (Info.Offer is { } offer ? $". Offered to <{offer.Guild}> in game" : "")
                + (Info.HelpsGuild && CanHelpGuild ? ". Also posts for members without the app" : "");
        }
    }

    bool isEditing;
    public bool IsEditing { get => isEditing; set => Set(ref isEditing, value); }

    string editName = info.Name;
    public string EditName { get => editName; set => Set(ref editName, value); }

    public void NameChanged() => Raise(nameof(Name));
    public void OfferChanged()
    {
        Raise(nameof(Summary));
        Raise(nameof(CanHelpGuild));
        Raise(nameof(HelpsGuild));
    }

    // Posting for guild members without the app (GuildPosts), for a group that has a guild.
    public Action? HelpChanged { get; init; }
    public bool CanHelpGuild => Info.HelpedGuild is not null;
    public bool HelpsGuild
    {
        get => Info.HelpsGuild;
        set
        {
            if (Info.HelpsGuild == value) return;
            Info.HelpsGuild = value;
            Raise(nameof(HelpsGuild));
            HelpChanged?.Invoke();
        }
    }

    // The trash button asks first, right in the row.
    bool confirmRemove;
    public bool ConfirmRemove { get => confirmRemove; set => Set(ref confirmRemove, value); }

    // https://discord.com/.../1234/AbCdE...WxYz
    public string Masked
    {
        get
        {
            try
            {
                var uri = new Uri(Info.Url);
                var parts = uri.AbsolutePath.TrimEnd('/').Split('/');
                var token = parts[^1];
                var id = parts[^2];
                return token.Length > 9
                    ? $"{uri.Scheme}://{uri.Host}/.../{id}/{token[..5]}...{token[^4..]}"
                    : $"{uri.Scheme}://{uri.Host}/.../{id}/...";
            }
            catch (Exception) { return Info.Url.Length > 30 ? Info.Url[..30] + "..." : Info.Url; }
        }
    }
}

// A one-click pick of a webhook's moments (Moments.WebhookPresets). IsOn: the chips match it now.
sealed record WebhookPreset(string Name, System.Windows.Input.ICommand Command, bool IsOn);
