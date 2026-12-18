using WoWCharacterTracker.Services.Streaming;

namespace WoWCharacterTracker.Services;

// Everything the app and the addon have put on this PC, so it can be removed again from the Uninstall
// page. Each part lists its exact files and folders, and removing a part deletes exactly those.
// (There's no Windows installer: the app is one exe, so it's the one that knows what it created.)
static class Uninstaller
{
    public enum Kind { App, Addon, Data, Settings }

    // Game: which game's folder the part is in (addon and data); the game must be closed to remove it.
    public sealed record Part(Kind Kind, string Title, string Detail, IReadOnlyList<string> Paths, long Bytes, Flavor? Game = null, string? GameDir = null);

    public static List<Part> Find(IEnumerable<(Flavor Flavor, string? Dir)> games)
    {
        var parts = new List<Part>();
        if (CanRemoveApp && Environment.ProcessPath is { } exe)
        {
            // Test runs never make the Start menu shortcut, so they leave the real one alone.
            var shortcut = ConfigStore.IsTest ? "" : StartMenu.ShortcutPath;
            var files = new[] { exe, exe + ".old", exe + ".new", shortcut }.Where(File.Exists).ToList();
            // The parts .NET unpacked into %TEMP% (ExtractedFiles), gone with the exe.
            var unpacked = ExtractedFiles.BaseDir();
            parts.Add(new Part(Kind.App, "The app",
                "The program, its Start menu shortcut, the files Windows unpacked for it in your temp folder and its entry in Windows startup (Open with World of Warcraft). It's removed a moment after the app closes.",
                unpacked is null ? files : [.. files, unpacked], files.Sum(f => new FileInfo(f).Length) + (unpacked is null ? 0 : Files.Size(unpacked))));
        }
        foreach (var (flavor, dir) in games)
        {
            if (dir is null) continue;
            var addon = AddonInstaller.TargetDir(dir);
            if (Directory.Exists(addon))
                parts.Add(new Part(Kind.Addon, $"The addon in {flavor.Name}",
                    "The addon's files and the settings the app wrote for it. Your other addons aren't touched.",
                    [addon], Files.Size(addon), flavor, dir));
            var saved = Wow.Accounts(dir)
                .Select(account => Wow.SavedVarsFile(dir, account))
                .SelectMany(file => new[] { file, file + ".bak" })
                .Where(File.Exists).ToList();
            if (saved.Count > 0)
                parts.Add(new Part(Kind.Data, $"Your character data in {flavor.Name}",
                    "What the addon saved for each WoW account: level history, gear, bags and bank, highlights. Keep it and a reinstall shows it all again.",
                    saved, saved.Sum(f => new FileInfo(f).Length), flavor, dir));
            // The game doesn't write here, so a running game doesn't block it (no GameDir).
            var shots = EventShots.Dir(dir);
            if (Directory.Exists(shots))
                parts.Add(new Part(Kind.Data, $"Kept screenshots in {flavor.Name}",
                    "The event screenshots the app kept, a folder per character. Your other screenshots aren't touched.",
                    [shots], Files.Size(shots), flavor));
        }
        // The app's data folder, one part per folder the Data page lists (DataFolders) and the rest as
        // settings, so the pictures can be kept or removed on their own.
        if (Directory.Exists(ConfigStore.Dir))
        {
            (Kind Kind, string Title, string Detail, string Path)[] own =
            [
                (Kind.Data, "Character pictures", "The picture of each character the addon took, one PNG each.", DataFolders.PicturesDir),
                (Kind.Settings, "Stream text files", "The text files for OBS or Streamlabs.", StreamFiles.Dir),
                (Kind.Settings, "Downloaded pictures", "Icons, armory pictures and tab logos the app keeps so it doesn't download them again.", ImageCache.KeptDir),
            ];
            foreach (var (kind, title, detail, path) in own.Where(o => Directory.Exists(o.Path)))
                parts.Add(new Part(kind, title, detail, [path], Files.Size(path)));
            var rest = Directory.EnumerateFileSystemEntries(ConfigStore.Dir)
                .Where(p => !own.Any(o => string.Equals(Path.GetFullPath(o.Path).TrimEnd('\\', '/'), Path.GetFullPath(p).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase)))
                .ToList();
            parts.Add(new Part(Kind.Settings, "App settings and history",
                "Your webhooks and settings, what has been posted, day stats and the Wowhead and Raider.IO caches.",
                [.. rest, ConfigStore.Dir], rest.Sum(Files.Size)));
        }
        return parts;
    }

    // Removes the parts (except the app's exe, which can only go once the app has closed: see
    // RemoveAppAfterExit). Returns each part with the reason it couldn't be removed, or null.
    public static List<(Part Part, string? Problem)> Remove(IEnumerable<Part> parts)
    {
        var results = new List<(Part, string?)>();
        foreach (var part in parts)
        {
            try
            {
                if (part.Kind == Kind.App)
                {
                    Autostart.Apply(false);
                    foreach (var leftover in part.Paths.Where(p => p != Environment.ProcessPath && File.Exists(p))) File.Delete(leftover);
                    ExtractedFiles.CleanUp(); // the folder in use goes after exit (RemoveAppAfterExit)
                }
                else
                {
                    foreach (var path in part.Paths)
                    {
                        // The app's data folder itself goes only once it's empty: picture folders kept
                        // on the page stay in it.
                        if (path == ConfigStore.Dir) { if (Directory.Exists(path) && !Directory.EnumerateFileSystemEntries(path).Any()) Directory.Delete(path); }
                        else if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
                        else if (File.Exists(path)) File.Delete(path);
                    }
                }
                results.Add((part, null));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                results.Add((part, ex.Message));
            }
        }
        return results;
    }

    // A development build (dotnet build) runs from a folder of dlls, which the user deletes themselves.
    public static bool CanRemoveApp => Updater.CanInstall;

    // The running exe can't delete itself, so a hidden command waits for the app to close, then does.
    public static void RemoveAppAfterExit()
    {
        if (!CanRemoveApp || Environment.ProcessPath is not { } exe) return;
        var unpacked = ExtractedFiles.BaseDir() is { } dir ? $" & rmdir /s /q \"{dir}\"" : "";
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe",
            $"/c ping 127.0.0.1 -n 4 >nul & del /f /q \"{exe}\"{unpacked}") { CreateNoWindow = true, UseShellExecute = false });
    }
}
