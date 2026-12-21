using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using WoWCharacterTracker.ViewModels;

namespace WoWCharacterTracker.Views;

public partial class HomePage : UserControl
{
    public HomePage() => InitializeComponent();

    const double LeastShare = 0.15, MostShare = 0.85;

    MainViewModel? Main => Window.GetWindow(this)?.DataContext as MainViewModel;

    // The friends' list takes its saved share of the feed card while it shows, and no room when it doesn't.
    void FriendFeed_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e) => ApplyShare();

    void ApplyShare()
    {
        if (!FriendFeedPanel.IsVisible)
        {
            FriendFeedRow.Height = new GridLength(0);
            FriendFeedRow.MinHeight = 0;
            OwnFeedRow.Height = new GridLength(1, GridUnitType.Star);
            return;
        }
        var share = Math.Clamp(Main?.Config.FriendFeedShare ?? 0.5, LeastShare, MostShare);
        FriendFeedRow.MinHeight = 90;
        FriendFeedRow.Height = new GridLength(share, GridUnitType.Star);
        OwnFeedRow.Height = new GridLength(1 - share, GridUnitType.Star);
    }

    // The line was dragged (or moved by the arrow keys): keep the new share for next time.
    void FeedSplit_DragCompleted(object sender, DragCompletedEventArgs e) => SaveShare();
    void FeedSplit_KeyUp(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.Up or Key.Down) SaveShare();
    }

    void SaveShare()
    {
        double own = OwnFeedRow.ActualHeight, friends = FriendFeedRow.ActualHeight;
        if (Main is not { } main || own + friends <= 0) return;
        main.Config.FriendFeedShare = Math.Clamp(friends / (own + friends), LeastShare, MostShare);
        main.SaveConfig();
        ApplyShare();
    }

    // Share on your own run of level-ups: the list of its levels.
    void OpenLevels(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is MomentRow run) run.ShowLevels = true;
    }

    // Share on one level in that list. The list is a popup, outside the window, so the window's
    // command is reached from here rather than by a binding.
    void PostLevel(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is MomentRow level && Window.GetWindow(this)?.DataContext is MainViewModel main
            && main.PostHighlightCommand.CanExecute(level))
            main.PostHighlightCommand.Execute(level);
    }
}
