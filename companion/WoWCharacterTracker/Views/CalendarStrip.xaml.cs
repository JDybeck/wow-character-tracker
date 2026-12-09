using System.Windows.Controls;

namespace WoWCharacterTracker.Views;

public partial class CalendarStrip : UserControl
{
    public CalendarStrip() => InitializeComponent();

    // Closed by a click outside: the strip un-presses, so the next click opens it again.
    void ListClosed(object? sender, EventArgs e) => Strip.IsChecked = false;
}
