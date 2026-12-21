using System.Windows;
using System.Windows.Controls;
using WoWCharacterTracker.ViewModels;

namespace WoWCharacterTracker.Views;

public partial class HomePage : UserControl
{
    public HomePage() => InitializeComponent();

    // Share on your own run: the list of its moments.
    void OpenMoments(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is MomentRow run) run.ShowMoments = true;
    }

    // Share on one moment in that list. The list is a popup, outside the window, so the window's
    // command is reached from here rather than by a binding.
    void PostRunMoment(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is MomentRow moment && Window.GetWindow(this)?.DataContext is MainViewModel main
            && main.PostHighlightCommand.CanExecute(moment))
            main.PostHighlightCommand.Execute(moment);
    }
}
