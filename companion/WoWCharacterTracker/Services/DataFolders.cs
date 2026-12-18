using WoWCharacterTracker.Services.Streaming;

namespace WoWCharacterTracker.Services;

// Every folder where the app or the addon keeps something, for the Data page's Open folder buttons
// (some people want the pictures for other things). Character pictures come first. Only folders
// that are there are listed: nothing to open is left out rather than shown empty.
static class DataFolders
{
    public sealed record Folder(string Name, string Detail, string Path);

    // Where CharacterArt keeps each character's picture.
    public static string PicturesDir => Path.GetDirectoryName(CharacterArt.PortraitPath("x"))!;

    public static List<Folder> Find(string gameName, string? flavorDir)
    {
        var all = new List<Folder>
        {
            new("Character pictures", "One PNG per character, the newest picture the addon took. All games.", PicturesDir),
        };
        if (flavorDir is not null)
        {
            all.Add(new("Kept screenshots", $"Event screenshots from {gameName}, a folder per character.", EventShots.Dir(flavorDir)));
            var accounts = Wow.Accounts(flavorDir).Where(a => File.Exists(Wow.SavedVarsFile(flavorDir, a))).ToList();
            foreach (var account in accounts)
                all.Add(new(accounts.Count == 1 ? "Character data" : $"Character data ({account})",
                    $"What the addon saved in {gameName}: {Wow.SavedVarsName} in the game's SavedVariables.",
                    Path.GetDirectoryName(Wow.SavedVarsFile(flavorDir, account))!));
            all.Add(new("The addon", $"The addon's files in {gameName}, with the settings and pictures the app writes for it.", AddonInstaller.TargetDir(flavorDir)));
        }
        all.Add(new("App settings and history", "Webhooks, settings, what was posted and day stats. All games. Holds the pictures and stream folders above too.", ConfigStore.Dir));
        all.Add(new("Stream text files", "The text files for OBS or Streamlabs.", StreamFiles.Dir));
        all.Add(new("Downloaded pictures", "Icons, armory pictures and tab logos the app keeps so it doesn't download them again.", ImageCache.KeptDir));
        return [.. all.Where(f => Directory.Exists(f.Path))];
    }
}
