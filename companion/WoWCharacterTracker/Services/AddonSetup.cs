using System.Collections.Concurrent;

namespace WoWCharacterTracker.Services;

// Where the addon stands in a game folder after a check (AddonSetup), and what the check did about it.
enum AddonState
{
    NoFolder,     // no game folder found: nothing was checked
    NotInstalled, // waits for the user's click on Install
    Newer,        // newer than this app's (a test build, or an addon site's update): left alone
    Current,      // this app's addon, file for file
    Installed,    // copied in (it wasn't there)
    Updated,      // an older version replaced, or Install clicked
    Refreshed,    // the same version with other files replaced with this app's copy
    Blocked,      // Windows didn't let the app write to the AddOns folder
    Locked,       // reading or copying a file failed (in use by the game or a virus scanner, a full disk): Retry checks again
}

// What a check found for one game: the folder, the game's build and the addon's state. Made on the
// pool, shown by the game's tab on the UI thread (FlavorViewModel), which also writes the log lines.
sealed record AddonSetupStatus(
    string? Folder,
    GameBuild Build,
    AddonState State,
    string? Installed,       // the addon's version found there before the check (null: none)
    string Bundled,          // this app's addon version
    string? MovedFrom = null,     // start only: the saved older folder (Forever's beta) it moved on from
    int? MarkedInterface = null,  // the .toc's interface number was set to this game version's
    bool GameRunning = false,     // after a copy: the game is running and has to load it
    string? Error = null,         // Locked: what Windows said
    bool InstalledRead = true);   // Locked: false when it failed before the installed version was read

// The disk side of a game tab's setup: finding the folder, reading the game's version, comparing the
// installed addon with this app's (about 40 files, ~670 KB) and installing or updating it. It ran on
// the UI thread before the first frame; now the tab runs it on the pool and shows the result.
// Never writes Settings.lua: the tab queues that through ConfigStore once it has the result.
static class AddonSetup
{
    // At start (and when a game is turned on): the saved folder, or a newer one for the same game next
    // to it (Forever's beta folder to the live one), else a search. flushWrites runs before the addon
    // is copied, so a Settings.lua write still queued can't clash with the copy.
    public static AddonSetupStatus Start(Flavor flavor, string? savedPath, Action flushWrites, Func<string, string[]>? readLines = null)
    {
        var saved = Wow.IsFlavorDir(savedPath) ? savedPath : null;
        var path = saved is not null ? Wow.NewestFolder(saved, flavor) : Wow.Detect(flavor);
        if (path is null) return new(null, new GameBuild(null, null), AddonState.NoFolder, null, AddonInstaller.BundledVersion);
        // Moved on from a beta folder: the addon goes along when it was installed there (the user said yes once already).
        var moved = saved is not null && path != saved ? saved : null;
        var force = moved is not null && AddonInstaller.InstalledVersion(moved) is not null && AddonInstaller.InstalledVersion(path) is null;
        return Check(path, force, flushWrites, readLines) with { MovedFrom = moved };
    }

    // A known folder: found at start, picked by the user, or Install clicked (force). An installed addon
    // that's older than this app's, or the same version with other files (an app update that changed
    // the addon without raising its version), is replaced right away, so the game always runs this
    // app's addon. A newer or the same one keeps its .toc in step with game patches, so the game
    // doesn't call it out of date.
    public static AddonSetupStatus Check(string folder, bool force, Action flushWrites, Func<string, string[]>? readLines = null)
    {
        // One check per folder at a time: a click on Install while the start check copies files waits for it.
        lock (Gates.GetOrAdd(folder, _ => new object()))
        {
            // A file in use can fail any read or copy here. The status still names the folder, so the
            // tab uses it and starts tracking; only the addon line asks for a Retry.
            var status = new AddonSetupStatus(folder, new GameBuild(null, null), AddonState.NotInstalled, null, AddonInstaller.BundledVersion, InstalledRead: false);
            try
            {
                var build = Wow.ReadBuild(folder, readLines);
                var installed = AddonInstaller.InstalledVersion(folder);
                status = status with { Build = build, Installed = installed, InstalledRead = true };
                var compare = force ? -1 : AddonInstaller.Compare(installed, status.Bundled);
                var refresh = compare == 0 && !AddonInstaller.MatchesBundled(folder);
                switch (refresh ? -1 : compare)
                {
                    case null:
                        return status;
                    case > 0:
                        return status with { State = AddonState.Newer, MarkedInterface = KeepInterfaceCurrent(folder, build.InterfaceVersion) };
                    case 0:
                        // Files an update left behind while the game ran (Install keepOldFiles) go once it's closed.
                        if (AddonInstaller.HasOldFiles(folder) && !Wow.IsRunning(folder)) AddonInstaller.RemoveOldFiles(folder);
                        return status with { State = AddonState.Current, MarkedInterface = KeepInterfaceCurrent(folder, build.InterfaceVersion) };
                    default:
                        flushWrites();
                        var running = Wow.IsRunning(folder);
                        AddonInstaller.Install(folder, build.InterfaceVersion, keepOldFiles: running);
                        var state = installed is null ? AddonState.Installed : refresh ? AddonState.Refreshed : AddonState.Updated;
                        return status with { State = state, GameRunning = running };
                }
            }
            catch (UnauthorizedAccessException)
            {
                return status with { State = AddonState.Blocked };
            }
            catch (IOException ex)
            {
                return status with { State = AddonState.Locked, Error = ex.Message };
            }
        }
    }

    static readonly ConcurrentDictionary<string, object> Gates = new(StringComparer.OrdinalIgnoreCase);

    // The game version the .toc was marked for, or null when it already was (or couldn't be written:
    // the addon still loads, the game only calls it out of date).
    static int? KeepInterfaceCurrent(string folder, int? interfaceVersion)
    {
        if (interfaceVersion is not int v || AddonInstaller.InstalledInterface(folder) == v.ToString()) return null;
        try
        {
            AddonInstaller.SetInterface(folder, v);
            return v;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }
}
