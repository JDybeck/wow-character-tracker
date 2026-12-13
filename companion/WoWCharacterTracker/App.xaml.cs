using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace WoWCharacterTracker;

public partial class App : Application
{
    // Test runs get their own names, so they never talk to (or give way to) the copy you use.
    static readonly string InstanceName = @"Local\WoWCharacterTracker" + (ConfigStore.IsTest ? ".Test" : "");
    static readonly string ShowSignalName = InstanceName + ".Show";

    Mutex? singleInstance;
    EventWaitHandle? showSignal;
    MainViewModel? vm;
    TrayIcon? tray;
    GameWatcher? watcher;
    bool quitting;

    protected override void OnStartup(StartupEventArgs e)
    {
        // Right after an update the old version may still be closing, so wait for it a moment.
        singleInstance = new Mutex(false, InstanceName);
        bool isFirstInstance;
        try { isFirstInstance = singleInstance.WaitOne(e.Args.Contains("--updated") || e.Args.Contains("--switched") ? TimeSpan.FromSeconds(15) : TimeSpan.Zero); }
        catch (AbandonedMutexException) { isFirstInstance = true; } // the old one exited without letting go
        if (!isFirstInstance)
        {
            // Already running (maybe in the tray): bring that window up instead.
            if (EventWaitHandle.TryOpenExisting(ShowSignalName, out var signal)) signal.Set();
            Shutdown();
            return;
        }

        DispatcherUnhandledException += OnCrash;
        // Hover info comes up quickly (Windows' default wait feels like nothing is there) and stays
        // long enough to read.
        ToolTipService.InitialShowDelayProperty.OverrideMetadata(typeof(FrameworkElement), new FrameworkPropertyMetadata(300));
        ToolTipService.ShowDurationProperty.OverrideMetadata(typeof(FrameworkElement), new FrameworkPropertyMetadata(20000));
        ScrollChaining.Register(); // the wheel over a list inside a page scrolls the page once the list can't
        FocusCue.Register(); // the focus ring shows for keyboard focus, not after a click

        base.OnStartup(e);
        Updater.CleanUp();

        vm = new MainViewModel(backfill: e.Args.Contains("--backfill"), justUpdated: e.Args.Contains("--updated"));
        vm.Updates.UpdateStarted += QuitForUpdate;
        vm.Updates.InTray = () => MainWindow?.IsVisible == false;
        vm.Uninstall.QuitRequested += QuitAfterUninstall;
        var window = new MainWindow(vm);
        MainWindow = window;
        window.Closing += (_, args) =>
        {
            // With "Open with World of Warcraft" on, closing hides to the tray and tracking keeps going.
            if (!quitting && vm.OpenWithWow && !ConfigStore.IsTest)
            {
                args.Cancel = true;
                window.Hide();
                tray?.ShowHint();
            }
        };
        window.Closed += (_, _) => Quit();

        tray = new TrayIcon(ShowWindow, Quit);

        // Another launch of the exe asks this one to show its window.
        showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, ShowSignalName);
        new Thread(() =>
        {
            while (showSignal.WaitOne()) Dispatcher.BeginInvoke(ShowWindow);
        }) { IsBackground = true }.Start();

        // Started at login: only the tray icon until a game starts.
        // ("--minimized" is what older versions put in the startup entry; the app rewrites it on start.)
        var shown = !e.Args.Contains("--background") && !e.Args.Contains("--minimized");
        var refreshIcon = e.Args.Contains("--updated") || e.Args.Contains("--switched");
        if (shown)
        {
            window.ContentRendered += AfterFirstPaint;
            void AfterFirstPaint(object? sender, EventArgs args)
            {
                window.ContentRendered -= AfterFirstPaint;
                UpdateStartMenu(refreshIcon);
            }
            window.Show();
        }
        else UpdateStartMenu(refreshIcon); // nothing to paint
        _ = vm.StartAsync();

        // Open the window when WoW starts, put it back in the tray when the last WoW closes.
        // changed comes first, so the tabs know before the window shows.
        watcher = new GameWatcher(
            started: () => Dispatcher.BeginInvoke(() => { if (vm.OpenWithWow) ShowWindow(); }),
            stopped: () => Dispatcher.BeginInvoke(() =>
            {
                if (vm.OpenWithWow && vm.HideWhenGameCloses && window.IsVisible) window.Hide();
                _ = vm.Updates.AfterGameClosedAsync(); // an update that waited for the game
            }),
            changed: () => Dispatcher.BeginInvoke(() =>
            {
                vm.GameStartedOrStopped();
                UpdateEfficiencyMode();
            }));

        // Efficiency mode while nothing happens: no game, and the window not in use.
        // (The app's Activated, not the window's: a box of the app's own still counts as in use.)
        Activated += (_, _) => UpdateEfficiencyMode();
        Deactivated += (_, _) => UpdateEfficiencyMode();
        window.IsVisibleChanged += (_, _) => UpdateEfficiencyMode();
        window.StateChanged += (_, _) => UpdateEfficiencyMode();
        UpdateEfficiencyMode();
    }

    // In use: shown, not minimized, and the app is what you're working in.
    void UpdateEfficiencyMode()
    {
        if (quitting || MainWindow is not { } w) return;
        var inUse = w.IsVisible && w.WindowState != WindowState.Minimized && Windows.OfType<Window>().Any(x => x.IsActive);
        EfficiencyMode.Update(GameProcesses.AnyClient(), inUse);
    }

    // The Start menu shortcut (a COM ShellLink load, and a save when the exe moved) and, after an
    // update, the shell's icon refresh: done once the window has painted, on a thread of their own,
    // instead of before the window existed. The shell's objects want a single-threaded apartment,
    // which pool threads aren't.
    static void UpdateStartMenu(bool refreshIcon)
    {
        var thread = new Thread(() =>
        {
            StartMenu.Apply();
            if (refreshIcon) StartMenu.RefreshIcon();
        }) { IsBackground = true, Name = "Start menu" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
    }

    void ShowWindow()
    {
        if (MainWindow is not { } w) return;
        w.Show();
        if (w.WindowState == WindowState.Minimized) w.WindowState = WindowState.Normal;
        w.Activate();
    }

    void Quit()
    {
        if (quitting) return;
        quitting = true;
        watcher?.Dispose();
        tray?.Dispose();
        vm?.Shutdown();
        MainWindow?.Close();
        Shutdown();
    }

    // The exe this runs from was just renamed to .old, and a single-file app reads parts of itself
    // from that file as it goes, so a normal shutdown can fail. Save, drop the tray icon, and go.
    // (Shutdown waits for the settings to be on disk: Environment.Exit would drop a write still queued.)
    void QuitForUpdate()
    {
        quitting = true;
        tray?.Dispose();
        vm?.Shutdown();
        Environment.Exit(0);
    }

    // After an uninstall: the exe is removed once this process has gone (if that was picked).
    // A setting changed since (kept data only) is written first; with the data folder removed, the
    // store writes nothing, so the folder stays gone.
    void QuitAfterUninstall()
    {
        if (vm?.Uninstall.RemovesApp == true) Uninstaller.RemoveAppAfterExit();
        quitting = true;
        tray?.Dispose();
        vm?.Store.Flush();
        Environment.Exit(0);
    }

    // Keep running if something unexpected goes wrong, and say what happened in the console.
    static void OnCrash(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Error("Something went wrong: " + e.Exception.Message);
        e.Handled = true;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        vm?.Store.Flush(); // also when Windows ends the session without Quit
        tray?.Dispose();
        singleInstance?.Dispose();
        base.OnExit(e);
    }
}
