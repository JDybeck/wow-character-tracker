namespace WoWCharacterTracker.Services;

// Finds the WoW install and the files we care about inside a flavor folder (e.g. ...\_retail_).
static class Wow
{
    // Folder name to product name in .build.info, for flavor folders without a .flavor.info.
    static readonly Dictionary<string, string> KnownProducts = new(StringComparer.OrdinalIgnoreCase)
    {
        ["_retail_"] = "wow", ["_ptr_"] = "wowt", ["_xptr_"] = "wowxptr", ["_beta_"] = "wow_beta",
        ["_classic_"] = "wow_classic", ["_classic_era_"] = "wow_classic_era", ["_classic_beta_"] = "wow_classic_beta",
        ["_classic_ptr_"] = "wow_classic_ptr", ["_anniversary_"] = "wow_anniversary",
    };

    public static string AddOnsDir(string flavorDir) => Path.Combine(flavorDir, "Interface", "AddOns");
    public static string AccountsDir(string flavorDir) => Path.Combine(flavorDir, "WTF", "Account");

    public const string SavedVarsName = "WoWCharacterTracker.lua";

    public static string SavedVarsFile(string flavorDir, string account) =>
        Path.Combine(AccountsDir(flavorDir), account, "SavedVariables", SavedVarsName);

    // A flavor folder sits inside the WoW folder, starts with "_" and has the game's files in it.
    public static bool IsFlavorDir(string? dir) =>
        !string.IsNullOrWhiteSpace(dir) && Directory.Exists(dir)
        && Path.GetFileName(dir.TrimEnd('\\', '/')).StartsWith('_')
        && (File.Exists(Path.Combine(dir, ".flavor.info")) || Directory.Exists(Path.Combine(dir, "WTF"))
            || Directory.Exists(Path.Combine(dir, "Interface")));

    // Whatever the user picked, as this game's flavor folder: the World of Warcraft folder, the flavor
    // folder itself, anything inside them (Interface\AddOns, WTF...), an exe, or even the other
    // game's folder next to it. Problem says in plain words why it isn't one, and what to pick.
    public static (string? Path, string? Problem) Resolve(string input, Flavor flavor)
    {
        var path = input.Trim().Trim('"').TrimEnd('\\', '/');
        if (path.Length == 0) return (null, "Nothing was picked.");
        if (File.Exists(path)) path = Path.GetDirectoryName(path)!;

        string? otherGame = null; // a flavor folder of another game on the way up
        for (var dir = path; !string.IsNullOrEmpty(dir); dir = Path.GetDirectoryName(dir))
        {
            var name = Path.GetFileName(dir);
            if (IsFlavorDir(dir))
            {
                if (flavor.Folders.Contains(name, StringComparer.OrdinalIgnoreCase)) return (dir, null);
                otherGame ??= name;
                continue; // its parent is the WoW folder, which may have this game too
            }
            if (flavor.Folders.Select(f => Path.Combine(dir, f)).FirstOrDefault(IsFlavorDir) is { } inside) return (inside, null);
        }

        var want = FolderHint(flavor);
        if (otherGame is not null)
            return (null, $"That's the {GameName(otherGame)} folder ({otherGame}), not {flavor.Name}, and there's no {want} next to it. Is {flavor.Name} installed?");
        var root = Ancestors(path).FirstOrDefault(d => GameFolders(d).Count > 0);
        if (root is not null)
            return (null, $"This World of Warcraft folder has {string.Join(", ", GameFolders(root))} but no {want}. Is {flavor.Name} installed? Start it once from Battle.net, then pick the folder again.");
        return (null, $"That isn't a World of Warcraft folder. Pick your World of Warcraft folder (usually {LikelyRoot() ?? DefaultRoot}) or the {want} folder inside it.");
    }

    // "_retail_", or for Forever "_forever_" and the beta folders it used before.
    public static string FolderHint(Flavor flavor) =>
        flavor.Folders.Length == 1 ? flavor.Folders[0] : $"{flavor.Folders[0]} (or {string.Join(", ", flavor.Folders[1..])})";

    // A saved folder with an older name for this game gives way to a newer one next to it once that's
    // installed, e.g. Forever's _classic_beta_ to _forever_ when it goes live. Otherwise the same folder.
    public static string NewestFolder(string flavorDir, Flavor flavor)
    {
        var dir = flavorDir.TrimEnd('\\', '/');
        var index = FolderIndex(dir, flavor);
        if (index <= 0) return flavorDir;
        var parent = Path.GetDirectoryName(dir)!;
        return flavor.Folders[..index].Select(f => Path.Combine(parent, f)).FirstOrDefault(IsFlavorDir) ?? flavorDir;
    }

    // One of the game's older folder names (Forever's beta folders), not the live one.
    public static bool IsOlderFolder(string flavorDir, Flavor flavor) => FolderIndex(flavorDir.TrimEnd('\\', '/'), flavor) > 0;

    static int FolderIndex(string dir, Flavor flavor) =>
        Array.FindIndex(flavor.Folders, f => f.Equals(Path.GetFileName(dir), StringComparison.OrdinalIgnoreCase));

    public const string DefaultRoot = @"C:\Program Files (x86)\World of Warcraft";

    // The World of Warcraft folder found on this PC, to start the folder picker in.
    public static string? LikelyRoot() => Roots().FirstOrDefault(Directory.Exists);

    // A game folder's name for people: our tabs' names, else the folder name.
    static string GameName(string folder) =>
        Flavors.All.FirstOrDefault(f => f.Folders.Contains(folder, StringComparer.OrdinalIgnoreCase))?.Name ?? folder;

    static List<string> GameFolders(string root)
    {
        try { return Directory.EnumerateDirectories(root, "_*").Where(IsFlavorDir).Select(d => Path.GetFileName(d)).ToList(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return []; }
    }

    static IEnumerable<string> Ancestors(string path)
    {
        for (var dir = path; !string.IsNullOrEmpty(dir); dir = Path.GetDirectoryName(dir)) yield return dir;
    }

    public static string? Detect(Flavor flavor) =>
        Roots().SelectMany(r => flavor.Folders.Select(f => Path.Combine(r, f))).FirstOrDefault(IsFlavorDir);

    static IEnumerable<string> Roots()
    {
        // The Battle.net uninstall entry is the most reliable pointer.
        foreach (var key in new[]
                 {
                     @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\World of Warcraft",
                     @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\World of Warcraft",
                     @"SOFTWARE\WOW6432Node\Blizzard Entertainment\World of Warcraft",
                 })
        {
            using var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(key);
            foreach (var name in new[] { "InstallLocation", "InstallPath" })
                if (k?.GetValue(name) is string s && s.Length > 0)
                {
                    var dir = s.TrimEnd('\\', '/');
                    // Some entries point at a flavor folder instead of the WoW folder.
                    yield return Path.GetFileName(dir).StartsWith('_') ? Path.GetDirectoryName(dir)! : dir;
                }
        }

        foreach (var drive in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady))
        {
            var root = drive.RootDirectory.FullName;
            yield return Path.Combine(root, "Program Files (x86)", "World of Warcraft");
            yield return Path.Combine(root, "Program Files", "World of Warcraft");
            yield return Path.Combine(root, "World of Warcraft");
            yield return Path.Combine(root, "Games", "World of Warcraft");
            yield return Path.Combine(root, "Battle.net", "World of Warcraft");
        }
    }

    // The game's product and client version, from .flavor.info and .build.info, each read once
    // (start used to read .build.info twice and .flavor.info three times per game for these).
    // readLines: tests count the reads.
    public static GameBuild ReadBuild(string flavorDir, Func<string, string[]>? readLines = null)
    {
        readLines ??= File.ReadAllLines;
        var product = Product(flavorDir, readLines);
        var file = Path.Combine(Path.GetDirectoryName(flavorDir.TrimEnd('\\', '/'))!, ".build.info");
        if (product is null || !File.Exists(file)) return new(product, null);
        try { return new(product, VersionIn(readLines(file), product)); }
        catch (IOException) { return new(product, null); }
    }

    // The product name, e.g. "wow" or "wow_classic_beta": .flavor.info's second line, else by folder name.
    static string? Product(string flavorDir, Func<string, string[]> readLines)
    {
        var file = Path.Combine(flavorDir, ".flavor.info");
        if (File.Exists(file))
        {
            try
            {
                var lines = readLines(file);
                if (lines.Length >= 2 && lines[1].Trim().Length > 0) return lines[1].Trim();
            }
            catch (IOException) { }
        }
        return KnownProducts.GetValueOrDefault(Path.GetFileName(flavorDir.TrimEnd('\\', '/')));
    }

    // The product's client version in .build.info's lines, e.g. "12.1.5.70391": a header row
    // ("Version!STRING:0|...|Product!STRING:0"), then a row per installed product.
    static string? VersionIn(string[] lines, string product)
    {
        if (lines.Length == 0) return null;
        var header = lines[0].Split('|').Select(h => h.Split('!')[0]).ToList();
        var versionCol = header.IndexOf("Version");
        var productCol = header.IndexOf("Product");
        if (versionCol < 0 || productCol < 0) return null;

        return lines.Skip(1)
            .Select(l => l.Split('|'))
            .Where(f => f.Length > Math.Max(versionCol, productCol) && f[productCol] == product)
            .Select(f => f[versionCol])
            .FirstOrDefault(v => v.Length > 0);
    }

    public static IEnumerable<string> Accounts(string flavorDir)
    {
        var dir = AccountsDir(flavorDir);
        if (!Directory.Exists(dir)) return [];
        return Directory.GetDirectories(dir)
            .Select(Path.GetFileName)
            .Where(n => n is not null && n != "SavedVariables")!;
    }

    // Is this flavor's game running? Its exe running from this folder: Retail and Forever both have a Wow.exe.
    // The exe names are looked up on disk once a minute per folder: this runs on every sync and
    // timer tick, and from the UI thread.
    public static bool IsRunning(string flavorDir)
    {
        try
        {
            return ExeNames(flavorDir).Any(n => GameProcesses.IsRunningFrom(n, flavorDir));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return false; }
    }

    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (DateTime At, string[] Names)> Exes = new(StringComparer.OrdinalIgnoreCase);

    static string[] ExeNames(string flavorDir)
    {
        if (Exes.TryGetValue(flavorDir, out var known) && DateTime.UtcNow - known.At < TimeSpan.FromMinutes(1)) return known.Names;
        var names = Directory.GetFiles(flavorDir, "Wow*.exe").Select(f => Path.GetFileNameWithoutExtension(f)).ToArray();
        Exes[flavorDir] = (DateTime.UtcNow, names);
        return names;
    }
}

// A game folder's product (e.g. "wow") and client version (e.g. "12.1.5.70391"), as Wow.ReadBuild found them.
sealed record GameBuild(string? Product, string? Version)
{
    // The interface number for the addon's .toc, e.g. 12.1.5 -> 120105, 1.60.1 -> 16001.
    public int? InterfaceVersion
    {
        get
        {
            var v = Version?.Split('.');
            if (v is null || v.Length < 3) return null;
            return int.TryParse(v[0], out var a) && int.TryParse(v[1], out var b) && int.TryParse(v[2], out var c)
                ? a * 10000 + b * 100 + c
                : null;
        }
    }
}
