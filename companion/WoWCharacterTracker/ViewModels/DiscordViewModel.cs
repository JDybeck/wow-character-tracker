using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;

namespace WoWCharacterTracker.ViewModels;

// The Discord panel: the webhook list (on or off per game tab), each webhook's options, renaming,
// removing, adding a new one, and Send test.
sealed class DiscordViewModel : Observable
{
    readonly MainViewModel main;
    Config Config => main.Config;

    public DiscordViewModel(MainViewModel main)
    {
        this.main = main;
        TestWebhookCommand = new RelayCommand(_ => SendTestAsync(),
            _ => main.SelectedFlavor is { } tab && Config.ActiveWebhooks(tab.Flavor).Count > 0);
        ToggleAddWebhookCommand = new RelayCommand(_ => { ShowAddWebhook = !ShowAddWebhook; ShowJoinGroup = false; AddWebhookError = ""; });
        ToggleJoinGroupCommand = new RelayCommand(_ => { ShowJoinGroup = !ShowJoinGroup; ShowAddWebhook = false; });
        JoinGroupCommand = new RelayCommand(_ => JoinGroupAsync(), _ => Joining is not null);
        ShareGroupCommand = new RelayCommand(p =>
        {
            if (p is WebhookRow row && main.SelectedFlavor is { } tab) row.Share = row.Share is null ? new GroupShareForm(row.Info, tab, () => Offered(row)) : null;
        });
        LookAtSentGroupCommand = new RelayCommand(_ => LookAtSentGroup());
        SaveWebhookCommand = new RelayCommand(_ => SaveWebhookAsync());
        SelectWebhookCommand = new RelayCommand(p => SelectWebhook((WebhookRow)p!));
        AskRemoveWebhookCommand = new RelayCommand(p => ((WebhookRow)p!).ConfirmRemove = true);
        CancelRemoveWebhookCommand = new RelayCommand(p => ((WebhookRow)p!).ConfirmRemove = false);
        RemoveWebhookCommand = new RelayCommand(p => RemoveWebhook((WebhookRow)p!));
        RenameWebhookCommand = new RelayCommand(p => StartRename((WebhookRow)p!));
        SaveRenameCommand = new RelayCommand(p => SaveRename((WebhookRow)p!));
        CancelRenameCommand = new RelayCommand(p => ((WebhookRow)p!).IsEditing = false);
        ToggleWebhookOptionsCommand = new RelayCommand(p => ((WebhookRow)p!).IsExpanded = !((WebhookRow)p!).IsExpanded);
    }

    public ObservableCollection<WebhookRow> Webhooks { get; } = [];
    public bool HasWebhooks => Webhooks.Count > 0;
    public string TabName => main.SelectedFlavor?.Name ?? "";

    bool showAddWebhook;
    public bool ShowAddWebhook { get => showAddWebhook; set { if (Set(ref showAddWebhook, value)) Raise(nameof(ShowWebhookHelp)); } }

    // The "what's a webhook" line with its "?" steps: before the first one, and whenever one is being added.
    public bool ShowWebhookHelp => !HasWebhooks || ShowAddWebhook;
    string newWebhookName = "";
    public string NewWebhookName { get => newWebhookName; set => Set(ref newWebhookName, value); }
    string newWebhookUrl = "";
    public string NewWebhookUrl { get => newWebhookUrl; set => Set(ref newWebhookUrl, value); }
    string addWebhookError = "";
    public string AddWebhookError { get => addWebhookError; set => Set(ref addWebhookError, value); }

    // --- Join a group (Services/GroupCode) ---

    bool showJoinGroup;
    public bool ShowJoinGroup { get => showJoinGroup; set { if (Set(ref showJoinGroup, value)) GroupCodeText = ""; } }

    // The pasted code is read as soon as it's in the box: what it does shows right away.
    string groupCodeText = "";
    public string GroupCodeText { get => groupCodeText; set { if (Set(ref groupCodeText, value)) ReadGroupCode(); } }
    string joinError = "";
    public string JoinError { get => joinError; private set => Set(ref joinError, value); }
    GroupPreview? joining;
    public GroupPreview? Joining { get => joining; private set { if (Set(ref joining, value)) Raise(nameof(HasJoining)); } }
    public bool HasJoining => Joining is not null;

    void ReadGroupCode()
    {
        (Joining, JoinError) = (null, "");
        if (string.IsNullOrWhiteSpace(GroupCodeText)) return;
        var (code, problem) = GroupCode.Import(GroupCodeText);
        if (code is null) { JoinError = problem!; return; }
        if (Config.Webhooks.Any(w => w.Id == code.Id)) { JoinError = "This is your own group's code. It's for the others."; return; }
        if (main.FlavorTabs.FirstOrDefault(t => t.Flavor.Key == code.Game) is not { IsOn: true } tab)
        {
            JoinError = $"This group is for {Flavors.All.First(f => f.Key == code.Game).Name}, which is off in the app. Turn it on first.";
            return;
        }
        Joining = new GroupPreview(code, tab, Config.JoinedAs(code) is not null);
    }

    // The notice's Look at it: the Join form with the code a guild member's addon sent.
    void LookAtSentGroup()
    {
        if (main.SelectedFlavor is not { SentGroup: { } sent } tab) return;
        main.Page = "sharing";
        tab.OpenPlace = "discord";
        (ShowAddWebhook, ShowJoinGroup) = (false, true);
        GroupCodeText = sent.Code;
    }

    // Offered in the game or posting for members, or not any more: the addon hears it on the next /reload.
    void Offered(WebhookRow row)
    {
        main.SaveConfig();
        row.OfferChanged();
        foreach (var tab in main.FlavorTabs) tab.NotesChanged(hint: tab == main.SelectedFlavor);
    }

    async Task JoinGroupAsync()
    {
        if (Joining is not { } group) return;
        JoinError = "";
        var picked = group.Picked;
        if (picked.Count == 0) { JoinError = "Pick at least one moment."; return; }
        var (discordName, problem) = await DiscordWebhook.CheckAsync(group.Code.Url);
        if (Joining != group) return; // cancelled, or another code pasted meanwhile
        if (discordName is null) { JoinError = problem + " Ask the group for a new code if it stays like this."; return; }

        var info = Config.JoinGroup(group.Code, group.Tab.Flavor, picked);
        main.SaveConfig();
        if (group.Tab.SentGroup?.Code == GroupCodeText) group.Tab.AnsweredSentGroup();
        ShowJoinGroup = false;
        Refresh();
        group.Tab.PostingReplaced(); // moments may have been turned on
        foreach (var tab in main.FlavorTabs) tab.NotesChanged(hint: false); // Settings.lua says whether there's a webhook
        Log.Success($"[{group.Tab.Name}] {(group.Replaces ? "Updated" : "Joined")} the group \"{info.Name}\".");
        main.CheckDiscordAll();
    }

    public ICommand ToggleJoinGroupCommand { get; }
    public ICommand JoinGroupCommand { get; }
    public ICommand ShareGroupCommand { get; }
    public ICommand LookAtSentGroupCommand { get; }
    public ICommand TestWebhookCommand { get; }
    public ICommand ToggleAddWebhookCommand { get; }
    public ICommand SaveWebhookCommand { get; }
    public ICommand SelectWebhookCommand { get; }
    public ICommand AskRemoveWebhookCommand { get; }
    public ICommand CancelRemoveWebhookCommand { get; }
    public ICommand RemoveWebhookCommand { get; }
    public ICommand RenameWebhookCommand { get; }
    public ICommand SaveRenameCommand { get; }
    public ICommand CancelRenameCommand { get; }
    public ICommand ToggleWebhookOptionsCommand { get; }

    // Rebuilds the rows from the config, keeping open option panels open.
    public void Refresh()
    {
        var expanded = Webhooks.Where(w => w.IsExpanded).Select(w => w.Info.Id).ToHashSet();
        Webhooks.Clear();
        foreach (var w in Config.Webhooks)
        {
            var games = main.FlavorTabs.Select(t => new ToggleOption(t.Name, Config.IsActive(t.Flavor, w), on =>
            {
                Config.SetActive(t.Flavor, w, on);
                OptionsChanged();
            })).ToList();
            var rulesets = WebhookInfo.AllRulesets.Select(r => new ToggleOption(r, w.ForeverRulesets?.Contains(r) ?? true, on =>
            {
                var picked = Config.Toggled(w.ForeverRulesets ?? WebhookInfo.AllRulesets, r, on);
                w.ForeverRulesets = picked.Count == WebhookInfo.AllRulesets.Length ? null : picked; // all again
                OptionsChanged();
            })).ToList();
            var tags = Config.Tags.Select(tag => new ToggleOption(tag, w.Tags?.Contains(tag) ?? false, on =>
            {
                var picked = Config.Toggled(w.Tags, tag, on);
                w.Tags = picked.Count == 0 ? null : picked; // none: back to every character
                OptionsChanged();
            })).ToList();
            // The moments the tracked games have (and the weekly recap); none picked = all of them.
            var offered = main.FlavorTabs.SelectMany(t => Moments.For(t.Flavor)).Select(m => m.Key).Append(Moments.Recap).ToHashSet();
            var moments = Moments.WebhookChoices.Where(c => offered.Contains(c.Key)).Select(c => new ToggleOption(c.Name, w.Moments?.Contains(c.Key) ?? false, on =>
            {
                var picked = Config.Toggled(w.Moments, c.Key, on);
                w.Moments = picked.Count == 0 && w.Group is null ? null : picked; // none: back to every moment (a group: none at all)
                if (w.Moments is null) Log.Warn($"\"{w.Name}\" has no moments picked now, so it posts every moment again.");
                OptionsChanged();
            }) { Key = c.Key }).ToList();
            // Presets set the chips in one click (keys no tracked game has are left out).
            var presets = Moments.WebhookPresets.Select(p => new WebhookPreset(p.Name, new RelayCommand(_ =>
            {
                List<string>? picked = p.Keys is null ? null : [.. p.Keys.Where(offered.Contains)];
                w.Moments = picked is { Count: > 0 } ? picked : null;
                OptionsChanged();
            }), p.Keys is null ? w.Moments is not { Count: > 0 } : w.Moments is { } m && m.ToHashSet().SetEquals(p.Keys.Where(offered.Contains)))).ToList();
            var active = main.SelectedFlavor is { } tab && Config.IsActive(tab.Flavor, w);
            WebhookRow row = null!;
            row = new WebhookRow(w, active, expanded.Contains(w.Id), games, rulesets, tags, moments, presets) { HelpChanged = () => Offered(row) };
            Webhooks.Add(row);
        }
        Raise(nameof(HasWebhooks));
        Raise(nameof(ShowWebhookHelp));
        Raise(nameof(TabName));
        CommandManager.InvalidateRequerySuggested();
    }

    void OptionsChanged()
    {
        main.SaveConfig();
        // Rebuild after the click has finished, so the chip being clicked isn't replaced mid-click.
        Application.Current.Dispatcher.BeginInvoke(() =>
        {
            Refresh();
            main.CheckDiscordAll();
        });
    }

    async Task SaveWebhookAsync()
    {
        AddWebhookError = "";
        var url = NewWebhookUrl.Trim();
        if (!DiscordWebhook.LooksLikeWebhook(url))
        {
            AddWebhookError = "That doesn't look like a webhook link. It starts with https://discord.com/api/webhooks/";
            return;
        }

        var (discordName, problem) = await DiscordWebhook.CheckAsync(url);
        if (discordName is null)
        {
            AddWebhookError = problem!;
            return;
        }

        var info = new WebhookInfo { Name = NewWebhookName.Trim() is { Length: > 0 } n ? n : discordName, Url = url };
        Config.AddWebhook(info);
        // On for this tab, and for any tab that has nothing to post to yet.
        foreach (var tab in main.FlavorTabs)
            if (tab == main.SelectedFlavor || Config.ActiveWebhooks(tab.Flavor).Count == 0)
                Config.SetActive(tab.Flavor, info, true);
        main.SaveConfig();
        Refresh();
        foreach (var tab in main.FlavorTabs) tab.NotesChanged(hint: false); // Settings.lua says whether there's a webhook

        NewWebhookName = "";
        NewWebhookUrl = "";
        ShowAddWebhook = false;
        Log.Success($"Added webhook \"{info.Name}\". Use Send test to see a post.");
        await Task.WhenAll(main.FlavorTabs.Select(t => t.CheckDiscordAsync()));
        foreach (var tab in main.FlavorTabs)
            if (tab.Tracker is not null) await tab.Tracker.SyncAsync(); // post anything that was waiting
    }

    // Clicking a webhook turns it on or off for the tab you're on.
    void SelectWebhook(WebhookRow row)
    {
        if (main.SelectedFlavor is not { } tab || row.IsEditing) return;
        var on = !row.IsActive;
        Config.SetActive(tab.Flavor, row.Info, on);
        main.SaveConfig();
        Refresh();
        tab.NotesChanged(hint: false); // Settings.lua says whether there's a webhook
        Log.Info($"[{tab.Name}] " + (on ? $"Now also posting to \"{row.Name}\"." : $"Stopped posting to \"{row.Name}\"."));
        _ = tab.CheckDiscordAsync();
    }

    void StartRename(WebhookRow row)
    {
        foreach (var w in Webhooks) w.IsEditing = false;
        row.EditName = row.Name;
        row.IsEditing = true;
    }

    void SaveRename(WebhookRow row)
    {
        var name = row.EditName.Trim();
        row.IsEditing = false;
        if (name.Length == 0 || name == row.Info.Name) return;
        var old = row.Info.Name;
        row.Info.Name = name;
        main.SaveConfig();
        row.NameChanged();
        Log.Info($"Renamed webhook \"{old}\" to \"{name}\".");
        main.CheckDiscordAll(); // the Discord card shows the name
    }

    void RemoveWebhook(WebhookRow row)
    {
        var onlyForGroups = main.FlavorTabs.Where(t => t.Settings.GroupOnly is not null).ToList();
        Config.RemoveWebhook(row.Info);
        main.SaveConfig();
        Refresh();
        foreach (var tab in onlyForGroups) tab.PostingReplaced(); // what was on for the group may be off again
        foreach (var tab in main.FlavorTabs) tab.NotesChanged(hint: false); // it's no longer offered or joined in the game either
        Log.Info(row.IsGroup ? $"Left the group \"{row.Name}\"." : $"Removed webhook \"{row.Name}\".");
        main.CheckDiscordAll();
    }

    async Task SendTestAsync()
    {
        if (main.SelectedFlavor is not { } tab) return;
        foreach (var w in Config.ActiveWebhooks(tab.Flavor))
            if (await main.PosterFor(tab, w).PostAsync(tab.SampleEntry("test"), isTest: true) == Services.Discord.DiscordWebhook.Result.Sent)
                Log.Success($"[{tab.Name}] Test post sent to \"{w.Name}\". Check your Discord channel.");
    }
}
