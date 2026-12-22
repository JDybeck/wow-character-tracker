namespace WoWCharacterTracker.Services;

// "What gets posted" as a short text code, so friends can share and sync their settings:
// "WCT1:" followed by the settings as base64 JSON. Webhooks, folders and characters are never
// part of it.
static class PostingCode
{
    const string Prefix = "WCT1:";

    sealed record Settings(
        string Game,
        bool PostLevels, int LevelSplit, int LevelEveryBefore, int LevelEveryAfter, bool PostMaxLevel,
        bool PostRare, bool PostEpic, bool PostMounts, bool PostBosses, bool PostDeaths,
        bool PostDuels, bool PostMakgora, bool PostMPlus, bool PostPvp,
        List<int> MPlusSteps, List<int> PvpSteps, string SkipBossGroupRegex, string NameStyle,
        bool HideChatInShots, Dictionary<string, bool> Screenshot, Dictionary<string, bool> PostScreenshot, bool HideUiInShots = false, bool FirstBossKillOnly = true,
        bool PostKeyRuns = true, int KeyRunMinLevel = 10, bool KeyRunTimedOnly = false,
        bool RareBoeOnly = true, bool PostBattlegrounds = false, bool PostProfessions = true, List<int>? ProfessionSteps = null, bool PostFollowed = true, bool PostRuns = false, bool RunTakesEndBoss = true,
        // Not in codes from before 0.51.2: null keeps the reader's own choice.
        bool? PostAchievements = null, bool? PostReputations = null, int? ReputationFrom = null, bool? PostWeekly = null,
        bool? PostDied = null, bool? PostPvpDied = null);

    public static string Export(FlavorSettings s, Flavor flavor)
    {
        var dto = new Settings(flavor.Key,
            s.PostLevels, s.LevelSplit, s.LevelEveryBefore, s.LevelEveryAfter, s.PostMaxLevel,
            s.PostRare, s.PostEpic, s.PostMounts, s.PostBosses, s.PostDeaths,
            s.PostDuels, s.PostMakgora, s.PostMPlus, s.PostPvp,
            s.MPlusSteps, s.PvpSteps, s.SkipBossGroupRegex, s.NameStyle,
            s.HideChatInShots, s.Screenshot, s.PostScreenshot, s.HideUiInShots, s.FirstBossKillOnly,
            s.PostKeyRuns, s.KeyRunMinLevel, s.KeyRunTimedOnly,
            s.RareBoeOnly, s.PostBattlegrounds, s.PostProfessions, s.ProfessionSteps, s.PostFollowed, s.PostRuns, s.RunTakesEndBoss,
            s.PostAchievements, s.PostReputations, s.ReputationFrom, s.PostWeekly, s.PostDied, s.PostPvpDied);
        return ShareCode.Encode(Prefix, dto);
    }

    // Applies a code to the settings. Returns the game the code was made for, or null with a
    // reason when the text isn't a settings code.
    public static (string? Game, string? Problem) Import(string text, FlavorSettings target)
    {
        if (ShareCode.Has(GroupCode.Prefix, text)) return (null, "That's a group's code, not a settings code. Use Join a group under Discord.");
        if (!ShareCode.Has(Prefix, text)) return (null, "That isn't a settings code. Codes start with WCT1:");
        var d = ShareCode.Decode<Settings>(Prefix, text);
        if (d is null) return (null, "The settings code is damaged. Copy it again, the whole line.");

        // The code's settings, checked, then taken over the same way Reset does (FlavorSettings.CopyPostingFrom).
        static List<int> Steps(List<int>? steps, List<int> fallback) =>
            steps?.Where(n => n is > 0 and < 10000).Distinct().Order().ToList() is { Count: > 0 } ok ? ok : fallback;
        target.CopyPostingFrom(new FlavorSettings
        {
            PostLevels = d.PostLevels,
            LevelSplit = Math.Clamp(d.LevelSplit, 1, 100),
            LevelEveryBefore = Math.Clamp(d.LevelEveryBefore, 1, 100),
            LevelEveryAfter = Math.Clamp(d.LevelEveryAfter, 1, 100),
            PostMaxLevel = d.PostMaxLevel,
            PostRare = d.PostRare, RareBoeOnly = d.RareBoeOnly, PostEpic = d.PostEpic, PostMounts = d.PostMounts, PostBosses = d.PostBosses, PostDeaths = d.PostDeaths, FirstBossKillOnly = d.FirstBossKillOnly,
            PostKeyRuns = d.PostKeyRuns, KeyRunMinLevel = Math.Clamp(d.KeyRunMinLevel, FlavorSettings.KeyLevelMin, FlavorSettings.KeyLevelMax), KeyRunTimedOnly = d.KeyRunTimedOnly,
            PostDuels = d.PostDuels, PostMakgora = d.PostMakgora, PostBattlegrounds = d.PostBattlegrounds, PostMPlus = d.PostMPlus, PostPvp = d.PostPvp,
            PostProfessions = d.PostProfessions, PostFollowed = d.PostFollowed, PostRuns = d.PostRuns, RunTakesEndBoss = d.RunTakesEndBoss,
            PostAchievements = d.PostAchievements ?? target.PostAchievements,
            PostReputations = d.PostReputations ?? target.PostReputations,
            ReputationFrom = Math.Clamp(d.ReputationFrom ?? target.ReputationFrom, Reputations.LowestStep, Reputations.Exalted),
            PostWeekly = d.PostWeekly ?? target.PostWeekly,
            PostDied = d.PostDied ?? target.PostDied, PostPvpDied = d.PostPvpDied ?? target.PostPvpDied,
            ProfessionSteps = Steps(d.ProfessionSteps, target.ProfessionSteps),
            MPlusSteps = Steps(d.MPlusSteps, target.MPlusSteps),
            PvpSteps = Steps(d.PvpSteps, target.PvpSteps),
            Screenshot = d.Screenshot ?? [],
            PostScreenshot = d.PostScreenshot ?? [],
        });
        // Also in a code, not part of a Reset.
        target.SkipBossGroupRegex = d.SkipBossGroupRegex ?? "";
        target.NameStyle = d.NameStyle is "first" or "last" ? d.NameStyle : "full";
        target.HideChatInShots = d.HideChatInShots;
        target.HideUiInShots = d.HideUiInShots;
        return (d.Game, null);
    }
}
