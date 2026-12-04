using System.Collections.ObjectModel;
using System.Windows.Input;
using System.Windows.Threading;

namespace WoWCharacterTracker.ViewModels;

// New versions: the "Check for updates" button, the banner with the release notes, installing an
// update, and what's new after one.
sealed class UpdatesViewModel : Observable
{
    // justUpdated: started by the updater (--updated), so the banner shows what's new instead.
    // autoUpdate: the user's "Install updates automatically" setting, read when it's needed.
    public UpdatesViewModel(bool justUpdated, Func<bool> autoUpdate)
    {
        this.justUpdated = justUpdated;
        this.autoUpdate = autoUpdate;
        CheckUpdatesCommand = new RelayCommand(_ => CheckAsync(manual: true));
        InstallUpdateCommand = new RelayCommand(_ => InstallAsync(), _ => update is not null && !IsInstalling);
        ToggleNotesCommand = new RelayCommand(_ => ShowNotes = !ShowNotes);
        CloseBannerCommand = new RelayCommand(_ => ShowBanner = false);
        CheckDotNetCommand = new RelayCommand(_ => CheckDotNetAsync(), _ => !IsChecking && !IsSwitching);
        SwitchKindCommand = new RelayCommand(_ => SwitchKindAsync(), _ => !IsSwitching && !IsInstalling && (Updater.IsSmall || DotNetFound));
    }

    readonly bool justUpdated;
    readonly Func<bool> autoUpdate;
    Updater.Release? update;
    Version? autoTried; // the version an automatic install was tried for

    // The app sits in the tray now (App sets this), so the new version starts there too.
    public Func<bool> InTray { get; set; } = () => false;

    // The new version has started and waits for this one to exit.
    public event Action? UpdateStarted;

    // A newer version was found: the game tabs tell the addon (Settings.lua appUpdate).
    public event Action? Found;
    public Version? Available => update?.Version;

    public string VersionText => $"v{Updater.Current}";

    // Beside the version in the header: whether it's the newest ("up to date"), "checking...",
    // "couldn't check", or empty before the first check and while an update waits (its own button
    // shows then). Clicking the version checks now; its tooltip says when it last did.
    string versionStatus = "";
    public string VersionStatus
    {
        get => versionStatus;
        private set { if (Set(ref versionStatus, value)) Raise(nameof(VersionLine)); }
    }
    public string VersionLine => VersionStatus.Length > 0 ? $"{VersionText} · {VersionStatus}" : VersionText;
    DateTimeOffset? lastChecked;
    public string VersionTip => lastChecked is { } at
        ? $"Check for new version (checked {Format.Ago(at.ToUnixTimeSeconds())})"
        : "Check for new version";

    string bannerTitle = "";
    public string BannerTitle { get => bannerTitle; set => Set(ref bannerTitle, value); }
    string bannerNotes = "";
    public string BannerNotes { get => bannerNotes; set => Set(ref bannerNotes, value); }
    bool showBanner;
    public bool ShowBanner { get => showBanner; set => Set(ref showBanner, value); }
    bool showNotes;
    public bool ShowNotes { get => showNotes; set => Set(ref showNotes, value); }
    public bool HasUpdate => update is not null;

    // The What's new popup in the header: the last versions, from the built-in changelog.
    bool showChangelog;
    public bool ShowChangelog { get => showChangelog; set => Set(ref showChangelog, value); }
    public IReadOnlyList<ChangelogVersion> RecentChanges => recentChanges ??= Changelog.Recent(3);
    IReadOnlyList<ChangelogVersion>? recentChanges;
    public string ChangelogUrl => Changelog.PageUrl;

    // What the update button says: "Check for updates", "Checking...", "Up to date", "v0.11.0 ready".
    string updateButtonText = "Check for updates";
    public string UpdateButtonText { get => updateButtonText; set => Set(ref updateButtonText, value); }

    public ICommand CheckUpdatesCommand { get; }
    public ICommand InstallUpdateCommand { get; }
    public ICommand ToggleNotesCommand { get; }
    public ICommand CloseBannerCommand { get; }

    // On start: what's new after an update, or a quiet check. The app can sit in the tray for
    // days, so it looks again every 6 hours.
    public async Task StartAsync()
    {
        if (justUpdated) await ShowWhatsNewAsync();
        else await CheckAsync(manual: false);

        var timer = new DispatcherTimer { Interval = TimeSpan.FromHours(6) };
        timer.Tick += async (_, _) => { if (update is null) await CheckAsync(manual: false); };
        timer.Start();
    }

    // Quietly on start and every few hours after; the button shows the answer too.
    async Task CheckAsync(bool manual)
    {
        if (manual)
        {
            UpdateButtonText = "Checking...";
            VersionStatus = "checking...";
        }
        var latest = await Updater.LatestAsync();
        if (latest is null)
        {
            if (manual) Log.Warn("Couldn't reach GitHub to check for updates.");
            UpdateButtonText = manual ? "Couldn't check" : "Check for updates";
            VersionStatus = manual || lastChecked is null ? "couldn't check" : VersionStatus;
            return;
        }
        lastChecked = DateTimeOffset.Now;
        Raise(nameof(VersionTip));
        if (latest.Version <= Updater.Current)
        {
            if (manual) Log.Info($"You have the latest version ({VersionText}).");
            UpdateButtonText = "Up to date";
            VersionStatus = "up to date";
            return;
        }
        VersionStatus = ""; // the Update button beside it says it
        Offer(latest);
    }

    // A newer version: the banner and the header button offer it.
    internal void Offer(Updater.Release latest)
    {
        UpdateButtonText = $"Update to v{latest.Version}";
        update = latest;
        BannerTitle = $"Version {latest.Version} is available (you have {Updater.Current}).";
        BannerNotes = Format.ReleaseNotes(latest.Notes);
        ShowNotes = false;
        ShowBanner = true;
        Raise(nameof(HasUpdate));
        CommandManager.InvalidateRequerySuggested(); // Update now is clickable right away
        Log.Info($"Update available: {latest.Version}.");
        Found?.Invoke();
        TryAutoInstall();
    }

    // The last game closed: half a minute for the tracker to read and post what the game saved on
    // exit, then a waiting update may install.
    public async Task AfterGameClosedAsync()
    {
        await Task.Delay(TimeSpan.FromSeconds(30));
        TryAutoInstall();
    }

    // With "Install updates automatically" on: installs a waiting update, unless a game runs (then
    // AfterGameClosedAsync tries again). Also called when the setting goes on.
    public void TryAutoInstall()
    {
        if (update is null || IsInstalling) return;
        if (!Updater.ShouldAutoInstall(autoUpdate(), Updater.CanInstall, GameProcesses.AnyClient(), autoTried == update.Version)) return;
        autoTried = update.Version;
        Log.Info($"Installing version {update.Version} automatically.");
        _ = InstallAsync(automatic: true);
    }

    // --- installing, step by step in the banner ---

    public ObservableCollection<UpdateStepRow> InstallSteps { get; } = [];
    bool isInstalling;
    public bool IsInstalling { get => isInstalling; set => Set(ref isInstalling, value); }
    // The install's steps stay in the banner after a failure, while Update now can be tried again.
    bool showSteps;
    public bool ShowSteps { get => showSteps; set => Set(ref showSteps, value); }
    double downloadPercent;
    public double DownloadPercent { get => downloadPercent; set => Set(ref downloadPercent, value); }
    string downloadText = "";
    public string DownloadText { get => downloadText; set => Set(ref downloadText, value); }

    // Settings, App version: the standard exe (.NET inside) is what everyone gets; the small one is for
    // PCs that already have the .NET 10 Desktop Runtime. The standard one can check for it and switch.
    public ICommand CheckDotNetCommand { get; }
    public ICommand SwitchKindCommand { get; }
    public bool IsSmall => Updater.IsSmall;
    public bool IsStandard => !Updater.IsSmall;
    public string KindTitle => Updater.IsSmall ? "Small version (uses .NET 10 on this PC)" : "Standard version (recommended)";
    public string KindDetail => Updater.IsSmall
        ? "About 6 MB. It needs the .NET 10 Desktop Runtime installed. The standard version has .NET inside and works on any PC."
        : "Has everything it needs inside, so it works on any PC. If you already have the .NET 10 Desktop Runtime installed, the small version (about 6 MB instead of 58 MB) does the same.";
    public string SwitchText => Updater.IsSmall ? "Switch to the standard version" : "Switch to the small version";
    public string SwitchTip => Updater.IsSmall
        ? "Downloads the standard exe of this version, puts it in place of this one and restarts. Your settings and data stay."
        : "Downloads the small exe of this version, puts it in place of this one and restarts. Your settings and data stay. You can switch back here.";

    bool isChecking;
    public bool IsChecking { get => isChecking; private set => Set(ref isChecking, value); }
    bool dotNetFound;
    public bool DotNetFound { get => dotNetFound; private set { if (Set(ref dotNetFound, value)) Raise(nameof(CanSwitch)); } }
    // The standard version shows the switch only once the check found .NET 10; the small one always can.
    public bool CanSwitch => Updater.IsSmall || DotNetFound;
    string dotNetText = "";
    public string DotNetText { get => dotNetText; private set => Set(ref dotNetText, value); }
    bool isSwitching;
    public bool IsSwitching { get => isSwitching; private set => Set(ref isSwitching, value); }
    string switchStatus = "";
    public string SwitchStatus { get => switchStatus; private set => Set(ref switchStatus, value); }

    async Task CheckDotNetAsync()
    {
        IsChecking = true;
        DotNetText = "Checking...";
        var found = await DotNetRuntime.FindDesktop10Async();
        IsChecking = false;
        DotNetFound = found is not null;
        DotNetText = found is { } v
            ? $"Found the .NET 10 Desktop Runtime ({v}). You can switch to the small version, or keep the standard one."
            : "The .NET 10 Desktop Runtime isn't installed, so keep the standard version.";
        Log.Info(found is { } f ? $".NET 10 Desktop Runtime {f} is installed." : "No .NET 10 Desktop Runtime on this PC.");
        CommandManager.InvalidateRequerySuggested();
    }

    async Task SwitchKindAsync()
    {
        if (IsSwitching) return;
        if (!Updater.CanInstall) { SwitchStatus = "This is a development build, so it can't replace itself."; return; }
        var small = !Updater.IsSmall;
        IsSwitching = true;
        SwitchStatus = "Looking up this version...";
        var release = await Updater.ForVersionAsync(Updater.Current, small);
        if (release is null || release.DownloadUrl.Length == 0)
        {
            IsSwitching = false;
            SwitchStatus = release is null ? "Couldn't reach GitHub. Try again in a moment."
                : $"Version {Updater.Current} has no {(small ? "small" : "standard")} exe. It comes with the next update.";
            return;
        }
        Log.Info($"Switching to the {(small ? "small" : "standard")} version...");
        var outcome = await Updater.InstallAsync(release,
            new Progress<Updater.Step>(s => SwitchStatus = Updater.Steps[s.Index] + (s.Detail.Length > 0 ? $" ({s.Detail})" : "") + "..."),
            switching: true);
        if (outcome.Problem is not { } problem)
        {
            UpdateStarted?.Invoke();
            return;
        }
        Log.Error(problem);
        SwitchStatus = problem;
        IsSwitching = outcome.Installed; // only the restart is left
    }

    // automatic: nobody clicked, so a failure stays in the banner instead of opening the release page.
    async Task InstallAsync(bool automatic = false)
    {
        if (update is null || IsInstalling) return;
        Log.Info($"Updating to version {update.Version}...");
        InstallSteps.Clear();
        foreach (var s in Updater.Steps) InstallSteps.Add(new UpdateStepRow(s == "Downloading" ? $"Downloading version {update.Version}" : s));
        IsInstalling = true;
        ShowSteps = true;
        ShowNotes = false;

        var outcome = await Updater.InstallAsync(update, new Progress<Updater.Step>(ShowStep), background: InTray());
        if (outcome.Problem is not { } problem)
        {
            UpdateStarted?.Invoke();
            return;
        }
        if (InstallSteps.FirstOrDefault(s => s.State == "active") is { } failed) failed.State = "failed";
        InstallSteps.Add(new UpdateStepRow(problem) { State = "note" });
        if (outcome.Installed)
        {
            Log.Warn(problem); // only the restart is left, nothing to download again
            return;
        }
        Log.Error(problem);
        IsInstalling = false; // so Install can be tried again
        if (!automatic) Browser.Open(update.PageUrl);
    }

    public void ShowStep(Updater.Step step)
    {
        for (var i = 0; i < InstallSteps.Count; i++)
            InstallSteps[i].State = i < step.Index ? "done" : i == step.Index ? "active" : "waiting";
        if (step.Index == 0)
        {
            DownloadPercent = (step.Fraction ?? 0) * 100;
            DownloadText = step.Detail;
        }
        else DownloadPercent = 100;
    }

    // After an update: what's new in this version.
    async Task ShowWhatsNewAsync()
    {
        Log.Success($"Updated to {VersionText}.");
        if (await Updater.ForVersionAsync(Updater.Current) is not { } release) return;
        BannerTitle = $"Updated to {VersionText}. Here's what's new:";
        BannerNotes = Format.ReleaseNotes(release.Notes);
        ShowNotes = true;
        ShowBanner = true;
    }
}

// One step of an app update: waiting, active, done or failed (and "note" for the reason it failed).
sealed class UpdateStepRow(string text) : Observable
{
    public string Text { get; } = text;
    string state = "waiting";
    public string State { get => state; set => Set(ref state, value); }
}
