using System.Windows;
using System.Windows.Controls;
using WoWCharacterTracker.ViewModels;

namespace WoWCharacterTracker.Views;

public partial class HomePage : UserControl
{
    public HomePage() => InitializeComponent();

    // Share on your own run: the list of its moments.
    void OpenLevels(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is MomentRow run) run.ShowLevels = true;
    }

    // Share on one moment in that list. The list is a popup, outside the window, so the window's
    // command is reached from here rather than by a binding.
    void PostLevel(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is MomentRow level && Window.GetWindow(this)?.DataContext is MainViewModel main
            && main.PostHighlightCommand.CanExecute(level))
            main.PostHighlightCommand.Execute(level);
    }
}
