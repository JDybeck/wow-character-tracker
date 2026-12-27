namespace WoWCharacterTracker.ViewModels;

// Took is "" for a ding the addon couldn't time.
sealed record LevelRow(string LevelText, string Took, string Zone, string When)
{
    public bool HasTime => Took.Length > 0;
}

// One bar in the Leveling tab's chart: a level's time, scaled to the slowest one shown.
sealed record LevelBar(int Level, double Height, string Tooltip, bool Highlight, bool Current = false); // Current: the level being played, so far
