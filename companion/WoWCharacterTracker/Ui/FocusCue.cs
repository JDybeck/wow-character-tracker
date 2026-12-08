using System.Windows;
using System.Windows.Input;

namespace WoWCharacterTracker.Ui;

// ui:FocusCue.Shown is true on the element with keyboard focus when that focus came from the keyboard
// (Tab, arrows, Alt+Tab back to the window), and stays false after a mouse click. The templates draw
// their focus ring on it, so a keyboard user always sees where they are, and a mouse user never sees
// a ring left around the button they just clicked: buttons take focus on a click, so
// IsKeyboardFocused alone would light it up there too. Same rule as WPF's own focus rectangle (and
// the web's :focus-visible), including Windows' "always show focus" setting.
// Registered once for every element in the app (App.OnStartup).
static class FocusCue
{
    public static readonly DependencyProperty ShownProperty = DependencyProperty.RegisterAttached(
        "Shown", typeof(bool), typeof(FocusCue), new PropertyMetadata(false));

    public static bool GetShown(DependencyObject d) => (bool)d.GetValue(ShownProperty);
    public static void SetShown(DependencyObject d, bool value) => d.SetValue(ShownProperty, value);

    public static void Register()
    {
        EventManager.RegisterClassHandler(typeof(UIElement), Keyboard.GotKeyboardFocusEvent, new KeyboardFocusChangedEventHandler(OnGotFocus));
        EventManager.RegisterClassHandler(typeof(UIElement), Keyboard.LostKeyboardFocusEvent, new KeyboardFocusChangedEventHandler(OnLostFocus));
    }

    // The events bubble, so act only on the element that gained or lost focus itself.
    static void OnGotFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (sender != e.OriginalSource || sender is not UIElement element) return;
        if (SystemParameters.KeyboardCues || InputManager.Current.MostRecentInputDevice is KeyboardDevice)
            element.SetValue(ShownProperty, true);
    }

    static void OnLostFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (sender == e.OriginalSource && sender is UIElement element) element.ClearValue(ShownProperty);
    }
}
