using System.Text;
using System.Text.Json;

namespace WoWCharacterTracker.Services;

// config.json: read once at start (moving settings over from older versions) and saved in the
// background. Save turns the settings into JSON right away on the caller's thread (a consistent copy
// of what was just clicked; measured about 0.1 ms for an 8 KB config and 0.5 ms for 54 KB with 300
// notes and tags) and hands the bytes to one background writer (WriteQueue), so a click never waits
// for the disk; a burst of clicks makes a write or two, and the newest wins.
// The addon's Settings.lua goes through the same writer. Flush (quit, update, uninstall) waits until
// all of it is on disk. The JSON is the same as 0.46.1 wrote, so an update or a downgrade keeps it.
sealed class ConfigStore(string dir, WriteQueue writes)
{
    // CHARACTERTRACKER_DATA_DIR lets tests run without touching the real settings.
    public static bool IsTest { get; } = Environment.GetEnvironmentVariable("CHARACTERTRACKER_DATA_DIR") is { Length: > 0 };

    // The app's data folder: config.json, what was posted, the caches.
    public static string Dir { get; } = IsTest
        ? Environment.GetEnvironmentVariable("CHARACTERTRACKER_DATA_DIR")!
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WoWCharacterTracker");

    public ConfigStore() : this(Dir) { }
    public ConfigStore(string dir) : this(dir, new WriteQueue()) { }

    public string FilePath => Path.Combine(dir, "config.json");

    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    // The settings file is there but couldn't be read: nothing may be saved over it.
    volatile bool unread;

    // Load, waiting for a file that another program has open (a virus scanner or a backup when Windows
    // starts): starting with default settings would write them over every webhook, tag and note.
    public async Task<Config> LoadAsync(TimeSpan? retryAfter = null)
    {
        for (var said = false; ; said = true)
        {
            try { return Load(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (!said) Log.Warn($"Your settings file can't be opened yet ({ex.Message}). The app starts as soon as it can.");
                await Task.Delay(retryAfter ?? TimeSpan.FromSeconds(1));
            }
        }
    }

    public Config Load()
    {
        unread = true;
        Directory.CreateDirectory(dir);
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
        unread = false;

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
            config.For(Flavors.Retail).ActiveWebhookId ??= config.ActiveWebhookId;
            config.ActiveWebhookId = null;
            changed = true;
        }
        if (!string.IsNullOrWhiteSpace(config.WowPath))
        {
            config.For(Flavors.Retail).Path ??= System.IO.Path.Combine(config.WowPath, "_retail_");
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
            if (s.ProfessionSteps.Count == 0 && Flavors.All.FirstOrDefault(f => f.Key == key) is { } flavor)
            {
                s.ProfessionSteps = flavor.Defaults().ProfessionSteps;
                changed = true;
            }
            // Asking in game came in 0.31.0, and is on by default only where moments are rare enough.
            if (s.AskKinds is null && Flavors.All.FirstOrDefault(f => f.Key == key) is { } askFlavor)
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
            // Forever no longer asks about bosses by default: configs from before drop it once. Retail
            // never asked, so a boss box there was ticked by the player and stays.
            if (!s.HasQuietAsk)
            {
                if (key == Flavors.Forever.Key) s.StopAskingAboutBosses();
                else s.HasQuietAsk = true;
                changed = true;
            }
            // PvP deaths got their own screenshot box: it starts like the "died" one they shared.
            if (!s.HasPvpDiedShot)
            {
                s.TakePvpDiedShotFromDied();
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

        if (changed) Save(config);
        return config;
    }

    public void Save(Config config)
    {
        if (unread) return;
        writes.Write(FilePath, JsonSerializer.SerializeToUtf8Bytes(config, Json),
            failed: ex => Log.Warn($"Your settings couldn't be saved ({ex.Message}). The next change tries again."));
    }

    // The addon's Settings.lua (AddonInstaller.SettingsLua), written only when it changed, and only
    // while the addon is installed (it never makes the addon's folder).
    public void SaveAddonSettings(string flavorDir, string lua, string gameName) =>
        writes.Write(AddonInstaller.SettingsFile(flavorDir), Encoding.UTF8.GetBytes(lua), onlyIfChanged: true,
            failed: ex => Log.Warn($"[{gameName}] Couldn't save the addon's settings: {ex.Message}"));

    // Waits until every save so far is on disk. Call it before quitting and before anything removes
    // or replaces the folders it writes to.
    public void Flush() => writes.Flush();
}
