using System.Text.Json;
using System.Text.Json.Serialization;

namespace WoWCharacterTracker.Models;

// Settings remembered between runs, in %LOCALAPPDATA%\WoWCharacterTracker\config.json.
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
    public void DeleteTag(string tag)
    {
        Tags.Remove(tag);
        CharacterTags = CharacterTags
            .Select(kv => (kv.Key, Tags: (IReadOnlyList<string>)[.. kv.Value.Where(t => t != tag)]))
            .Where(c => c.Tags.Count > 0)
            .ToDictionary(c => c.Key, c => c.Tags);
        foreach (var w in Webhooks.Where(w => w.Tags is not null)) w.Tags = [.. w.Tags!.Where(t => t != tag)];
    }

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

    // How the character list is sorted, per game tab (flavor key -> "key:asc"/"key:desc", ViewModels/CharacterSort).
    public Dictionary<string, string> CharacterSort { get; set; } = [];
    // Battle.net friends: nicknames by BattleTag (all games; the addon gets them as Settings.lua
    // friendNames with friendNameAt), and friends' characters hidden on the Friends page (by GUID, only here).
    // Like notes, a nickname set in game wins when it's newer (FriendNicknamesAt, also kept for a cleared one).
    public Dictionary<string, string> FriendNicknames { get; set; } = [];
    public Dictionary<string, long> FriendNicknamesAt { get; set; } = [];
    public HashSet<string> HiddenFriendCharacters { get; set; } = [];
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
            Flavors[f.Key] = s = f.Defaults();
        return s;
    }

    public List<WebhookInfo> ActiveWebhooks(Flavor f)
    {
        var ids = For(f).ActiveWebhookIds;
        if (ids is null) return Webhooks.Take(1).ToList();
        return Webhooks.Where(w => ids.Contains(w.Id)).ToList();
    }

    // The tab's webhooks that take this character: only those for its ruleset (games with rulesets),
    // only those that post for one of its tags and, for a moment (Moments.KeyOf), only those that take
    // that moment. Events and posts from the app both go by this.
    public List<WebhookInfo> WebhooksFor(Flavor f, string guid, string ruleset, bool hardcore, string? moment = null)
    {
        var tags = TagsOf(guid);
        return ActiveWebhooks(f)
            .Where(w => !f.HasRulesets || w.AcceptsRuleset(ruleset, hardcore))
            .Where(w => w.AcceptsTags(tags))
            .Where(w => w.AcceptsMoment(moment))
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
    }

    // CHARACTERTRACKER_DATA_DIR lets tests run without touching the real settings.
    public static bool IsTest { get; } = Environment.GetEnvironmentVariable("CHARACTERTRACKER_DATA_DIR") is { Length: > 0 };

    public static string Dir { get; } = IsTest
        ? Environment.GetEnvironmentVariable("CHARACTERTRACKER_DATA_DIR")!
        : System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WoWCharacterTracker");

    static string FilePath => System.IO.Path.Combine(Dir, "config.json");

    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static Config Load()
    {
        Directory.CreateDirectory(Dir);
        Config config;
        try
        {
            config = File.Exists(FilePath)
                ? JsonSerializer.Deserialize<Config>(File.ReadAllText(FilePath)) ?? new Config()
                : new Config();
        }
        catch (JsonException)
        {
            // Kept as config.json.broken, not overwritten by the next save: it has every webhook in it,
            // and a hand edit with a typo is easy to fix and put back.
            File.Move(FilePath, FilePath + ".broken", overwrite: true);
            Log.Warn($"Your settings file couldn't be read, so the app started with default settings. The old one is saved as {FilePath}.broken: fix it and rename it back to config.json (with the app closed) to get your webhooks and settings back.");
            config = new Config();
        }

        var changed = false;
        if (!string.IsNullOrWhiteSpace(config.WebhookUrl))
        {
            var moved = new WebhookInfo { Name = "Discord", Url = config.WebhookUrl };
            config.AddWebhook(moved);
            config.ActiveWebhookId ??= moved.Id;
            config.WebhookUrl = null;
            changed = true;
        }
        if (config.ActiveWebhookId is not null)
        {
            config.For(Models.Flavors.Retail).ActiveWebhookId ??= config.ActiveWebhookId;
            config.ActiveWebhookId = null;
            changed = true;
        }
        if (!string.IsNullOrWhiteSpace(config.WowPath))
        {
            config.For(Models.Flavors.Retail).Path ??= System.IO.Path.Combine(config.WowPath, "_retail_");
            config.WowPath = null;
            changed = true;
        }
        if (config.StartWithWindows is not null)
        {
            config.OpenWithWow ??= config.StartWithWindows;
            config.StartWithWindows = null;
            changed = true;
        }
        foreach (var s in config.Flavors.Values.Where(s => s.ActiveWebhookId is not null))
        {
            s.ActiveWebhookIds ??= [s.ActiveWebhookId!];
            s.ActiveWebhookId = null;
            changed = true;
        }

        foreach (var (key, s) in config.Flavors)
        {
            if (s.MPlusSteps.SequenceEqual(FlavorSettings.OldMPlusSteps)) { s.MPlusSteps = [.. FlavorSettings.DefaultMPlusSteps]; changed = true; }
            if (s.PvpSteps.SequenceEqual(FlavorSettings.OldPvpSteps)) { s.PvpSteps = [.. FlavorSettings.DefaultPvpSteps]; changed = true; }
            // Profession steps came in 0.29.0 and differ per game: configs from before get the game's.
            if (s.ProfessionSteps.Count == 0 && WoWCharacterTracker.Models.Flavors.All.FirstOrDefault(f => f.Key == key) is { } flavor)
            {
                s.ProfessionSteps = flavor.Defaults().ProfessionSteps;
                changed = true;
            }
            // Asking in game came in 0.31.0, and is on by default only where moments are rare enough.
            if (s.AskKinds is null && WoWCharacterTracker.Models.Flavors.All.FirstOrDefault(f => f.Key == key) is { } askFlavor)
            {
                s.AskKinds = askFlavor.Defaults().AskKinds;
                changed = true;
            }
            // Guild and group chat got their own kinds in 0.32.0: the group starts with what both had.
            if (s.AnnouncePartyKinds is null)
            {
                s.AnnouncePartyKinds = [.. s.AnnounceKinds];
                changed = true;
            }
            // Legacy achievements came in 0.42.1: they start like the profession row.
            if (!s.HasAchievements)
            {
                s.TakeAchievementsFromProfessions();
                changed = true;
            }
            // Reputation milestones came after 0.42.3: they start like the profession row too.
            if (!s.HasReputations)
            {
                s.TakeReputationsFromProfessions();
                changed = true;
            }
            // The weekly satchel is newer: it starts like the legacy achievement row.
            if (!s.HasWeekly)
            {
                s.TakeWeeklyFromAchievements();
                changed = true;
            }
        }

        var stream = config.StreamOptions;
        if (!stream.HasBattlegrounds)
        {
            if (!stream.HighlightKinds.Contains("bg")) stream.HighlightKinds.Add("bg");
            if (!stream.AlertKinds.Contains("bg")) stream.AlertKinds.Add("bg");
            stream.HasBattlegrounds = true;
            changed = true;
        }
        if (!stream.HasKeyRuns)
        {
            if (!stream.HighlightKinds.Contains("keyrun")) stream.HighlightKinds.Add("keyrun");
            if (!stream.AlertKinds.Contains("keyrun")) stream.AlertKinds.Add("keyrun");
            stream.HasKeyRuns = true;
            changed = true;
        }
        if (!stream.HasProfessions)
        {
            if (!stream.HighlightKinds.Contains("profession")) stream.HighlightKinds.Add("profession");
            if (!stream.AlertKinds.Contains("profession")) stream.AlertKinds.Add("profession");
            stream.HasProfessions = true;
            changed = true;
        }
        if (!stream.HasAchievements)
        {
            if (!stream.HighlightKinds.Contains("achievement")) stream.HighlightKinds.Add("achievement");
            if (!stream.AlertKinds.Contains("achievement")) stream.AlertKinds.Add("achievement");
            stream.HasAchievements = true;
            changed = true;
        }
        if (!stream.HasReputations)
        {
            if (!stream.HighlightKinds.Contains("reputation")) stream.HighlightKinds.Add("reputation");
            if (!stream.AlertKinds.Contains("reputation")) stream.AlertKinds.Add("reputation");
            stream.HasReputations = true;
            changed = true;
        }
        if (!stream.HasWeekly)
        {
            if (!stream.HighlightKinds.Contains("weekly")) stream.HighlightKinds.Add("weekly");
            if (!stream.AlertKinds.Contains("weekly")) stream.AlertKinds.Add("weekly");
            stream.HasWeekly = true;
            changed = true;
        }
        if (!stream.HasDungeonAlerts)
        {
            if (!stream.AlertKinds.Contains("dungeon")) stream.AlertKinds.Add("dungeon");
            stream.HasDungeonAlerts = true;
            changed = true;
        }
        if (!stream.HasFollowed)
        {
            if (!stream.AlertKinds.Contains("followed")) stream.AlertKinds.Add("followed");
            stream.HasFollowed = true;
            changed = true;
        }

        if (stream.SplitHighlightsOpacity()) changed = true;

        if (changed) config.Save();
        return config;
    }

    public void Save() => Files.WriteAtomic(FilePath, JsonSerializer.Serialize(this, Json));
}
