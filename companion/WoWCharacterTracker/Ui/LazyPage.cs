using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace WoWCharacterTracker.Ui;

// A page that's built the first time it's shown, then kept. Every page of a game tab used to be built
// at startup, hidden ones too, and their bindings and lists cost about 0.7 s before the window could
// answer. Set Visibility like the page's own (PageIs) and put the page in Page.
public sealed class LazyPage : ContentControl
{
    public DataTemplate? Page { get; set; }

    public LazyPage()
    {
        Focusable = false;
        IsVisibleChanged += (_, _) =>
        {
            // While the window is first shown, this comes before the Visibility bindings are attached, so
            // every page counts as visible for a moment and all of them were built. Look again once they are.
            if (IsLoaded) Build();
            else Dispatcher.BeginInvoke(DispatcherPriority.DataBind, Build);
        };
    }

    void Build()
    {
        if (Content is null && IsVisible && Page is not null) Content = Page.LoadContent();
    }
}
