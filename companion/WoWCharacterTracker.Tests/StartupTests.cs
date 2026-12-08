using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace WoWCharacterTracker.Tests;

// What the app does before its window can paint and answer. WPF can't load the XAML here, so these
// read the source, like the quit path checks in ConfigStoreTests.
public class StartupTests
{
    static string Source(string file, [CallerFilePath] string here = "") =>
        File.ReadAllText(Path.Combine(Path.GetDirectoryName(here)!, "..", "WoWCharacterTracker", file));

    // The pages under the settings gear and Sharing are built the first time they're shown, like the
    // game pages: built while hidden, their bindings and lists held up every start.
    [Theory]
    [InlineData("SharingPage")]
    [InlineData("SettingsPage")]
    [InlineData("UninstallPage")]
    [InlineData("DataPage")]
    public void Hidden_pages_are_built_when_first_shown(string page)
    {
        var xaml = Source("MainWindow.xaml");
        Assert.True(xaml.Contains($"<DataTemplate><views:{page}/></DataTemplate>", StringComparison.Ordinal),
            $"MainWindow.xaml should put {page} in a ui:LazyPage's Page template, so it's only built when opened");
        Assert.True(Regex.Matches(xaml, $@"<views:{page}\b").Count == 1,
            $"MainWindow.xaml should create {page} only once, inside its ui:LazyPage");
    }

    // A lazy page's slide is on its LazyPage (whose Visibility flips every time), not the page's own
    // root: that one is only made on the first show, so it would skip its first slide.
    [Theory]
    [InlineData("SharingPage", "sharing", "9")]
    [InlineData("SettingsPage", "settings", "10")]
    [InlineData("UninstallPage", "uninstall", "11")]
    [InlineData("DataPage", "data", "12")]
    public void Lazy_pages_slide_and_show_by_their_wrapper(string page, string key, string index)
    {
        var xaml = Source("MainWindow.xaml");
        var at = xaml.IndexOf($"<DataTemplate><views:{page}/></DataTemplate>", StringComparison.Ordinal);
        Assert.True(at > 0, $"{page} should be in a ui:LazyPage");
        var wrapper = xaml[xaml.LastIndexOf("<ui:LazyPage ", at, StringComparison.Ordinal)..at];
        Assert.True(wrapper.Contains($"ConverterParameter={key}}}", StringComparison.Ordinal), $"{page}'s LazyPage should show only on the {key} page");
        Assert.True(wrapper.Contains($"ui:Motion.SlideIndex=\"{index}\"", StringComparison.Ordinal), $"{page}'s LazyPage should carry its slide (index {index})");
        Assert.False(Source($"Views/{page}.xaml").Contains("ui:Motion.SlideGroup", StringComparison.Ordinal),
            $"{page}.xaml's root should leave the slide to its LazyPage, or it skips the first one");
    }

    // The Start menu shortcut (a COM ShellLink load and save) waits until the window has painted, and
    // runs on a thread of its own with the single-threaded apartment the shell's objects want.
    [Fact]
    public void The_start_menu_shortcut_waits_for_the_first_paint()
    {
        var app = Source("App.xaml.cs");
        var start = app.IndexOf("void OnStartup(", StringComparison.Ordinal);
        var startup = app[start..app.IndexOf("\n    }", start, StringComparison.Ordinal)];
        Assert.False(startup.Contains("StartMenu.", StringComparison.Ordinal),
            "OnStartup should leave the Start menu shortcut to UpdateStartMenu, not make it before the window has painted");
        Assert.True(Regex.IsMatch(startup, @"ContentRendered \+= AfterFirstPaint[\s\S]*void AfterFirstPaint[\s\S]*UpdateStartMenu\(refreshIcon\)"),
            "OnStartup should call UpdateStartMenu from the window's ContentRendered (its first paint)");

        var update = app[app.IndexOf("static void UpdateStartMenu(", StringComparison.Ordinal)..];
        update = update[..update.IndexOf("\n    }", StringComparison.Ordinal)];
        Assert.True(update.Contains("StartMenu.Apply();", StringComparison.Ordinal), "UpdateStartMenu should make the shortcut");
        Assert.True(update.Contains("SetApartmentState(ApartmentState.STA)", StringComparison.Ordinal),
            "UpdateStartMenu should use its own STA thread: the shell's ShellLink object isn't meant for pool (MTA) threads");
    }
}
