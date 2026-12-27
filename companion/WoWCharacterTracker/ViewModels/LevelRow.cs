namespace WoWCharacterTracker.ViewModels;

// Took is "" for a ding the addon couldn't time.
sealed record LevelRow(string LevelText, string Took, string Zone, string When)
{
    public bool HasTime => Took.Length > 0;
}

// One bar in the Leveling tab's chart: a level's time, scaled to the slowest one shown.
// Current: the level being played, so far. Others: every character's time on this level, fastest first;
// the tooltip lists those of others than Guid. Made when it's read: hundreds of bars, few of them on screen.
sealed record LevelBar(int Level, double Height, string Text, bool Highlight, bool Current = false)
{
    const int MaxOthers = 8;
    public string Guid { get; init; } = "";
    public IReadOnlyList<LevelRace.Time>? Others { get; init; }

    public string Tooltip
    {
        get
        {
            var others = Others?.Where(t => t.Guid != Guid).ToList() ?? [];
            if (others.Count == 0) return Text;
            var lines = others.Take(MaxOthers).Select(t => $"{t.Name}: {Format.Duration(t.Seconds)}");
            if (others.Count > MaxOthers) lines = lines.Append($"and {others.Count - MaxOthers} more");
            return Text + "\n" + string.Join("\n", lines);
        }
    }
}
