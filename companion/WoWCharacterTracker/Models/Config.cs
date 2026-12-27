using System.Text.Json.Serialization;

namespace WoWCharacterTracker.Models;

// Settings remembered between runs, in %LOCALAPPDATA%\WoWCharacterTracker\config.json (loaded and
// saved by Services/ConfigStore).
class Config
{
    // Webhooks, CharacterTags (and each tab's ActiveWebhookIds, each webhook's own lists) are replaced,
    // never changed in place: the tracker's posting thread picks webhooks from them (WebhooksFor) while
    // the UI changes them, and a list changed mid-read failed that sync until the next one.
    public IReadOnlyList<WebhookInfo> Webhooks { get; set; } = [];
    public Dictionary<string, FlavorSettings> Flavors { get; set; } = [];
    public string? SelectedFlavor { get; set; }

    // Tags the user made ("Main", "Alts", "Guild"...), and which characters (by GUID) have which.
    public List<string> Tags { get; set; } = [];
    public IReadOnlyDictionary<string, IReadOnlyList<string>> CharacterTags { get; set; } = new Dictionary<string, IReadOnlyList<string>>();

    // The user's own notes per character (by GUID), written on the character's Notes tab or in game,
    // and when each was last written (unix seconds; kept for a cleared note too, so clearing wins).
    public Dictionary<string, string> CharacterNotes { get; set; } = [];
    public Dictionary<string, long> CharacterNotesAt { get; set; } = [];

    public string NoteOf(string guid) => CharacterNotes.TryGetValue(guid, out var n) ? n : "";

    public void SetNote(string guid, string text, long at)
    {
        if (string.IsNullOrWhiteSpace(text)) CharacterNotes.Remove(guid);
        else CharacterNotes[guid] = text;
        CharacterNotesAt[guid] = at;
    }

    // A note from the game counts only when it was written after the app's.
    public bool TakeNewerNote(GameNote note)
    {
        if (note.At <= CharacterNotesAt.GetValueOrDefault(note.Guid)) return false;
        SetNote(note.Guid, note.Text, note.At);
        return true;
    }

    public IEnumerable<GameNote> Notes() =>
        CharacterNotes.Keys.Union(CharacterNotesAt.Keys).Select(g => new GameNote(g, NoteOf(g), CharacterNotesAt.GetValueOrDefault(g)));

    public IReadOnlyCollection<string> TagsOf(string guid) =>
        CharacterTags.TryGetValue(guid, out var t) ? t : [];

    // Puts the tag on the character or takes it off (a character with no tags left is dropped).
    public void SetTag(string guid, string tag, bool on) =>
        CharacterTags = WithTags(CharacterTags, guid, Toggled(TagsOf(guid), tag, on));

    // "Delete this tag everywhere": the tag, every character's and every webhook's.
    // A webhook that posted only by this tag is turned off: with no tags it would post for every
    // character. Returns those webhooks' names.
    public IReadOnlyList<string> DeleteTag(string tag)
    {
        var only = OnlyBy(tag);
        foreach (var w in only)
            foreach (var f in Models.Flavors.All.Where(f => IsActive(f, w)).ToList()) SetActive(f, w, false);
        Tags.Remove(tag);
        CharacterTags = CharacterTags
            .Select(kv => (kv.Key, Tags: (IReadOnlyList<string>)[.. kv.Value.Where(t => t != tag)]))
            .Where(c => c.Tags.Count > 0)
            .ToDictionary(c => c.Key, c => c.Tags);
        foreach (var w in Webhooks.Where(w => w.Tags is not null)) w.Tags = [.. w.Tags!.Where(t => t != tag)];
        return [.. only.Select(w => w.Name.Length > 0 ? w.Name : "(no name)")];
    }

    // The webhooks that are on and post for this tag alone.
    public List<WebhookInfo> OnlyBy(string tag) =>
        [.. Webhooks.Where(w => w.Tags is { Count: > 0 } tags && tags.All(t => t == tag) && Models.Flavors.All.Any(f => IsActive(f, w)))];

    // A removed character's tags are forgotten (Data page, stress test cleanup).
    public void ForgetTags(string guid)
    {
        if (CharacterTags.ContainsKey(guid)) CharacterTags = WithTags(CharacterTags, guid, []);
    }

    static Dictionary<string, IReadOnlyList<string>> WithTags(IReadOnlyDictionary<string, IReadOnlyList<string>> all, string guid, IReadOnlyList<string> tags)
    {
        var copy = all.ToDictionary();
        if (tags.Count == 0) copy.Remove(guid); else copy[guid] = tags;
        return copy;
    }

    // A copy of the list without the key, and with it at the end when on (the order a click gives).
    public static List<string> Toggled(IEnumerable<string>? list, string key, bool on) =>
        [.. (list ?? []).Where(k => k != key), .. on ? [key] : Array.Empty<string>()];

    // Open with World of Warcraft: a tray icon starts at login and opens the window when WoW starts.
    // Null until the app has run once; it then turns this on.
    public bool? OpenWithWow { get; set; }

    // With Open with World of Warcraft on: hide the window again when the game closes.
    public bool HideWhenGameCloses { get; set; } = true;

    // Install a found update by itself (when no game runs). Off until the user turns it on.
    public bool AutoUpdate { get; set; }

    // Parts of the character card (Post to Discord) the user turned off. Guild is off unless picked.
    public List<string> CardHidden { get; set; } = ["guild"];

    // Games the user turned off (flavor keys): not looked for, not read, no addon installed or
    // updated there. Their tab stays, with a way to turn them back on.
    public List<string> TurnedOff { get; set; } = [];
    public bool IsOn(Flavor flavor) => !TurnedOff.Contains(flavor.Key);

    // Slides, fades and the tab orb (Ui/Motion). Off: everything switches instantly.
    public bool Animations { get; set; } = true;

    // The friends' moments' share of the Home feed card's height (under your own moments), set by
    // dragging the line between them (HomePage). Kept between 0.15 and 0.85.
    public double FriendFeedShare { get; set; } = 0.5;

    // The console stays open next to the rail instead of sliding out on hover.
    public bool ConsolePinned { get; set; }

    // The first-run tour (ViewModels/IntroViewModel) was finished or closed with "Don't show again".
    public bool IntroDone { get; set; }

    // The tour opens by itself only while the app looks new: no webhook yet, or no game folder picked.
    // People updating from an older version have both, so they don't get it pushed at them.
    public bool WantsIntro => !IntroDone && (Webhooks.Count == 0 || !Flavors.Values.Any(f => !string.IsNullOrEmpty(f.Path)));

    // Stream overlay (a localhost page for OBS) and stream text files, off until turned on.
    public bool StreamEnabled { get; set; }
    public int StreamPort { get; set; } = 8721;
    // Allow from LAN: the overlay also answers other PCs on the local network (OBS on a streaming PC).
    public bool StreamAllowLan { get; set; }
    public StreamOptions StreamOptions { get; set; } = new();

    // The color theme picked per game tab (flavor key -> Theme option key); missing = the game's default.
    public Dictionary<string, string> Themes { get; set; } = [];
    // Class colors on top of the theme (Ui/ClassPalette), on unless turned off, per game tab like the theme (flavor keys).
    public List<string> ClassColorsOff { get; set; } = [];

    // How the character list is sorted, per game tab (flavor key -> "key:asc"/"key:desc", ViewModels/CharacterSort).
    public Dictionary<string, string> CharacterSort { get; set; } = [];
    // Battle.net friends: nicknames by BattleTag (all games; the addon gets them as Settings.lua
    // friendNames with friendNameAt), and friends' characters hidden on the Friends page (by GUID, only here).
    // Like notes, a nickname set in game wins when it's newer (FriendNicknamesAt, also kept for a cleared one).
    public Dictionary<string, string> FriendNicknames { get; set; } = [];
    public Dictionary<string, long> FriendNicknamesAt { get; set; } = [];
    public HashSet<string> HiddenFriendCharacters { get; set; } = [];
    // Friends whose characters are folded away under their header on the Friends page (BattleTags, only here).
    public HashSet<string> FoldedFriends { get; set; } = [];
    // Each friend's main character (BattleTag -> GUID, only here): it leads their card and their list.
    public Dictionary<string, string> FriendMains { get; set; } = [];

    public void SetNickname(string tag, string name, long at)
    {
        name = name.Trim();
        if (name.Length == 0) FriendNicknames.Remove(tag); else FriendNicknames[tag] = name;
        FriendNicknamesAt[tag] = at;
    }

    // The Friends page's order (BattleTags, first is top left; the addon's Friends tab shows the same,
    // Settings.lua friendOrder with friendOrderAt), and when it was last set.
    public List<string> FriendOrder { get; set; } = [];
    public long FriendOrderAt { get; set; }

    public bool TakeNewerFriendOrder(GameFriendOrder? order)
    {
        if (order is null || order.At <= FriendOrderAt) return false;
        FriendOrder = [.. order.Tags];
        FriendOrderAt = order.At;
        return true;
    }

    // A nickname from the game counts only when it was set after the app's.
    public bool TakeNewerNickname(GameNickname n)
    {
        if (n.At <= FriendNicknamesAt.GetValueOrDefault(n.Tag)) return false;
        SetNickname(n.Tag, n.Name, n.At);
        return true;
    }

    // Forever characters (GUIDs) shown with their standard race portrait instead of the in-game one
    // (a friend's: instead of the armory picture).
    public List<string> StandardPortraits { get; set; } = [];

    // Friends' armory pictures with the old (SD) character models instead of the new (HD) ones, and
    // characters (GUIDs) that override it (true = SD).
    public bool ArmorySd { get; set; }
    public Dictionary<string, bool> ArmoryModels { get; set; } = [];

    public void SetArmoryModel(string guid, bool? sd)
    {
        if (sd is { } v) ArmoryModels[guid] = v; else ArmoryModels.Remove(guid);
    }

    public void SetStandardPortrait(string guid, bool standard)
    {
        StandardPortraits.Remove(guid);
        if (standard) StandardPortraits.Add(guid);
    }

    // Older name, from when the window itself started with Windows. Moved on load.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? StartWithWindows { get; set; }

    // Older versions: one WoW folder (retail only) and one webhook. Moved on load.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? WowPath { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? WebhookUrl { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ActiveWebhookId { get; set; }

    public FlavorSettings For(Flavor f)
    {
        if (!Flavors.TryGetValue(f.Key, out var s))
            Flavors[f.Key] = s = f.Defaults().Migrated();
        return s;
    }

    public List<WebhookInfo> ActiveWebhooks(Flavor f)
    {
        var (s, all) = (For(f), Webhooks);
        return all.Where(w => s.IsActive(w, all)).ToList();
    }

    // The tab's webhooks that take this character: only those for its ruleset (games with rulesets),
    // only those that post for one of its tags and, for a moment (Moments.KeyOf), only those that take
    // that moment, and a group's only for characters in its guild. Events and posts from the app both go by this.
    public List<WebhookInfo> WebhooksFor(Flavor f, string guid, string ruleset, bool hardcore, string? moment = null, string? guild = null)
    {
        var tags = TagsOf(guid);
        return ActiveWebhooks(f)
            .Where(w => !f.HasRulesets || w.AcceptsRuleset(ruleset, hardcore))
            .Where(w => w.AcceptsTags(tags))
            .Where(w => w.AcceptsMoment(moment))
            .Where(w => w.AcceptsGuild(guild))
            .ToList();
    }

    public bool IsActive(Flavor f, WebhookInfo w) => ActiveWebhooks(f).Contains(w);

    public void SetActive(Flavor f, WebhookInfo w, bool active)
    {
        var s = For(f);
        s.ActiveWebhookIds = Toggled(s.ActiveWebhookIds ?? ActiveWebhooks(f).Select(x => x.Id), w.Id, active);
    }

    public void AddWebhook(WebhookInfo w) => Webhooks = [.. Webhooks, w];

    // Gone from the list and from every tab that posted to it.
    public void RemoveWebhook(WebhookInfo w)
    {
        Webhooks = [.. Webhooks.Where(x => x != w)];
        foreach (var s in Flavors.Values.Where(s => s.ActiveWebhookIds is not null))
            s.ActiveWebhookIds = [.. s.ActiveWebhookIds!.Where(id => id != w.Id)];
        DropUnusedGroupOnly();
    }

    // --- groups (Services/GroupCode) ---

    // The webhook a code would replace: the same group again (a new code for it), or the same link.
    public WebhookInfo? JoinedAs(GroupCode code) => Webhooks.FirstOrDefault(w => w.Group is { } g
        && (g.Id == code.Id || (g.Game == code.Game && string.Equals(g.Name, code.Name, StringComparison.OrdinalIgnoreCase))))
        ?? Webhooks.FirstOrDefault(w => w.Url == code.Url);

    // Adds the group's webhook for its game, posting the picked moments. A picked moment that's off in
    // the Sharing table is turned on for groups only (FlavorSettings.GroupOnly), so the player's other
    // webhooks go on as they were.
    public WebhookInfo JoinGroup(GroupCode code, Flavor flavor, IReadOnlyList<string> moments)
    {
        // "Never chosen" means the first webhook, which must not become this one for the other games.
        foreach (var f in Models.Flavors.All)
            For(f).ActiveWebhookIds ??= [.. ActiveWebhooks(f).Select(x => x.Id)];

        var w = JoinedAs(code);
        if (w is null) AddWebhook(w = new WebhookInfo { Name = code.Name });
        w.Url = code.Url;
        w.Group = new GroupInfo(code.Id, code.Name, code.Game, code.Guild);
        w.Offer = null; // one of your own with the same link: it's theirs to offer now, and a group's row can't stop an offer
        w.ForeverRulesets = code.Rulesets;
        w.Moments = [.. moments];

        var s = For(flavor);
        var off = Models.Moments.For(flavor).Where(m => moments.Contains(m.Key) && !m.GetPost(s)).ToList();
        s.GroupOnly = [.. s.GroupOnly ?? [], .. off.Select(m => m.Key)];
        foreach (var m in off) m.SetPost(s, true);
        s.TidyGroupOnly();
        DropUnusedGroupOnly();
        SetActive(flavor, w, true);
        return w;
    }

    // Moments that were turned on for a group none of the webhooks is in any more go off again.
    void DropUnusedGroupOnly()
    {
        var taken = Webhooks.Where(w => w.Group is not null).SelectMany(w => w.Moments ?? []).ToHashSet();
        foreach (var s in Flavors.Values.Where(s => s.GroupOnly is { Count: > 0 }))
        {
            foreach (var m in Models.Moments.All.Where(m => s.GroupOnly!.Contains(m.Key) && !taken.Contains(m.Key))) m.SetPost(s, false);
            s.GroupOnly = [.. s.GroupOnly!.Where(taken.Contains)];
            s.TidyGroupOnly();
        }
    }
}
