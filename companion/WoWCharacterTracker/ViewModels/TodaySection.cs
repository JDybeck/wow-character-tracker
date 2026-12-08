using System.Windows.Input;

namespace WoWCharacterTracker.ViewModels;

// One of Home's TODAY rows: the first TodayStats.Shown numbers always, the rest after "more"
// (kept open for the session).
sealed class TodaySection(string title) : Observable
{
    public string Title { get; } = title;

    IReadOnlyList<TodayCount> all = [];
    bool open;

    public IReadOnlyList<TodayCount> Items => open ? all : [.. all.Take(TodayStats.Shown)];
    public bool HasItems => all.Count > 0; // a quiet day: no TODAY at all
    public bool HasMore => all.Count > TodayStats.Shown;
    public bool IsEmpty => all.Count == 0;
    public string ToggleText => open ? "Less" : $"+{all.Count - TodayStats.Shown} more";

    ICommand? toggle;
    public ICommand ToggleCommand => toggle ??= new RelayCommand(_ =>
    {
        open = !open;
        Refresh();
    });

    public void Show(IReadOnlyList<TodayCount> counts)
    {
        all = counts;
        Refresh();
    }

    void Refresh()
    {
        Raise(nameof(Items));
        Raise(nameof(HasItems));
        Raise(nameof(HasMore));
        Raise(nameof(IsEmpty));
        Raise(nameof(ToggleText));
    }
}
