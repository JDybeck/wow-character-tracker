namespace WoWCharacterTracker.ViewModels;

// One value of a setting shown as a radio chip (the weekly recap's day, how long the in-game post box
// stays, the lowest reputation standing). isOn reads the setting, pick sets it; Refresh after the
// setting changed elsewhere (another chip, the game).
sealed class RadioChoice(string label, string group, Func<bool> isOn, Action pick) : Observable
{
    public string Label { get; } = label;
    public string Group { get; } = group;
    public bool IsOn { get => isOn(); set { if (value && !isOn()) pick(); } }
    public void Refresh() => Raise(nameof(IsOn));
}
