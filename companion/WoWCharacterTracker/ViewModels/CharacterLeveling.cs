namespace WoWCharacterTracker.ViewModels;

// The Leveling tab of the character details: average and slowest level (the fastest is nearly always 1 to 2), a chart of level
// times, the time-to-max estimate (Forever), how gear and professions grew, and the duel record.
sealed class CharacterLeveling : Observable
{
    const double ChartHeight = 70;
    const int HomeBars = 40;

    public string AverageText { get; init; } = "";
    public string SlowestText { get; init; } = "";
    public string TotalText { get; init; } = "";
    public bool HasStats { get; init; }
    public string EstimateText { get; init; } = "";
    public bool HasEstimate => EstimateText.Length > 0;
    public IReadOnlyList<LevelBar> Bars { get; private set; } = []; // every timed level (the Leveling tab)
    public IReadOnlyList<LevelBar> RecentBars { get; private set; } = []; // the last HomeBars of them (Home's mini chart)
    public IReadOnlyList<string> Progress { get; init; } = [];
    public bool HasProgress => Progress.Count > 0;
    public string DuelText { get; init; } = "";
    public bool HasDuels => DuelText.Length > 0;

    // all: the character's events, oldest first. xp: the newest snapshot that has XP (saved file).
    // thisLevel: played seconds on the level being played so far (0: unknown, or max level), a paler last bar.
    public static CharacterLeveling From(IReadOnlyList<Entry> all, int level, Snapshot? xp, IReadOnlyDictionary<int, long> xpTable, bool estimate,
        long thisLevel = 0)
    {
        var timed = LevelStats.Timed(all);
        var summary = LevelStats.Summarize(timed);

        var bars = ChartBars(timed, summary, level, thisLevel);
        var recent = timed.Count + (thisLevel > 0 ? 1 : 0) > HomeBars
            ? ChartBars(timed.TakeLast(thisLevel > 0 ? HomeBars - 1 : HomeBars).ToList(), summary, level, thisLevel)
            : bars;

        // A bar saved at an earlier level (dinged since, the saved file not written yet) says nothing
        // about this one, so then the whole level counts.
        var sameLevel = xp is not null && xp.Level == level;
        var toMax = estimate && xp is not null
            ? LevelStats.TimeToMax(timed, xpTable, level, sameLevel ? xp.Xp : 0, sameLevel ? xp.XpMax : 0, xp.MaxLevel > 0 ? xp.MaxLevel : 60)
            : null;

        return new CharacterLeveling
        {
            HasStats = summary is not null,
            AverageText = summary is null ? "" : Format.Duration(summary.Average),
            SlowestText = summary is null ? "" : $"{Format.Duration(summary.Slowest.Seconds)} ({summary.Slowest.Number - 1} to {summary.Slowest.Number})",
            TotalText = LevelStats.TotalText(timed),
            EstimateText = toMax is long left ? $"About {Format.Played(left)} played to level {(xp!.MaxLevel > 0 ? xp.MaxLevel : 60)}, at your recent pace" : "",
            Bars = bars,
            RecentBars = recent,
            Progress = ProgressLines(all),
            DuelText = Duels(all),
        };
    }

    // A bar per timed level, scaled to the slowest of them (or the level being played, if slower), then the
    // level being played as a paler last bar.
    static List<LevelBar> ChartBars(List<LevelStats.Level> shown, LevelStats.Summary? summary, int level, long thisLevel)
    {
        var slowest = Math.Max(shown.Count > 0 ? shown.Max(l => l.Seconds) : 1, thisLevel);
        var bars = shown.Select(l => new LevelBar(l.Number, Math.Max(3, ChartHeight * l.Seconds / slowest),
            $"{l.Number - 1} to {l.Number}: {Format.Duration(l.Seconds)}", l == summary?.Slowest)).ToList();
        if (thisLevel > 0 && shown.Count > 0)
            bars.Add(new LevelBar(level + 1, Math.Max(3, ChartHeight * thisLevel / slowest), $"{level} to {level + 1} so far: {Format.Duration(thisLevel)}", false, Current: true));
        return bars;
    }

    const int MaxOthers = 8;

    // Each finished level's tooltip also lists the other characters' times on it (yours and friends'),
    // fastest first. The same board again changes nothing.
    public void AddOthers(string guid, IReadOnlyDictionary<int, List<LevelRace.Time>> board)
    {
        if (ReferenceEquals(others, board)) return;
        others = board;
        var (all, recent) = bare ??= (Bars, RecentBars);
        Bars = WithOthers(all, guid, board);
        RecentBars = WithOthers(recent, guid, board);
        Raise(nameof(Bars));
        Raise(nameof(RecentBars));
    }
    IReadOnlyDictionary<int, List<LevelRace.Time>>? others;
    (IReadOnlyList<LevelBar> All, IReadOnlyList<LevelBar> Recent)? bare; // without the others' times

    static List<LevelBar> WithOthers(IReadOnlyList<LevelBar> bars, string guid, IReadOnlyDictionary<int, List<LevelRace.Time>> board)
    {
        return [.. bars.Select(bar =>
        {
            if (bar.Current || !board.TryGetValue(bar.Level, out var times)) return bar;
            var others = times.Where(t => t.Guid != guid).ToList();
            if (others.Count == 0) return bar;
            var lines = others.Take(MaxOthers).Select(t => $"{t.Name}: {Format.Duration(t.Seconds)}");
            if (others.Count > MaxOthers) lines = lines.Append($"and {others.Count - MaxOthers} more");
            return bar with { Tooltip = bar.Tooltip + "\n" + string.Join("\n", lines) };
        })];
    }

    // "Item level 24 to 38 (levels 30 to 40)" and "Mining 75 to 210", from what each event recorded.
    static List<string> ProgressLines(IReadOnlyList<Entry> all)
    {
        var lines = new List<string>();
        var geared = all.Where(e => e.ItemLevel > 0).ToList();
        if (geared.Count > 1 && geared[^1].ItemLevel > geared[0].ItemLevel)
            lines.Add($"Item level {geared[0].ItemLevel:0} to {geared[^1].ItemLevel:0} (levels {geared[0].Level} to {geared[^1].Level})");

        var skills = new Dictionary<string, (int First, int Last)>();
        foreach (var e in all)
            foreach (var p in ProfessionSkills.Parse(e.Professions))
                if (p.Skill is { } skill)
                    skills[p.Name] = skills.TryGetValue(p.Name, out var s) ? (s.First, skill) : (skill, skill);
        lines.AddRange(skills.Where(s => s.Value.Last > s.Value.First).Select(s => $"{s.Key} {s.Value.First} to {s.Value.Last}"));
        return lines;
    }

    // "Duels: 5 won, 2 lost (1 ran away). Mak'gora: 1 won."
    static string Duels(IReadOnlyList<Entry> all)
    {
        string Record(string kind, string label)
        {
            var fights = all.Where(e => e.Kind == kind).ToList();
            if (fights.Count == 0) return "";
            var won = fights.Count(f => !f.Lost);
            var lost = fights.Count - won;
            var fled = fights.Count(f => f.Lost && f.Fled);
            return $"{label}: {won} won" + (lost > 0 ? $", {lost} lost" : "") + (fled > 0 ? $" ({fled} ran away)" : "");
        }
        var parts = new[] { Record("duel", "Duels"), Record("makgora", "Mak'gora") }.Where(p => p.Length > 0).ToList();
        return parts.Count == 0 ? "" : string.Join(". ", parts) + ".";
    }
}
