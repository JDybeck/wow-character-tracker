namespace WoWCharacterTracker.Tests;

// The Data page's Open folder list (DataFolders): character pictures first, only folders that are there.
// Windows only: the list names ImageCache's folder, and ImageCache needs WPF.
public class DataFoldersTests
{
    [WindowsFact]
    public void Lists_the_folders_that_are_there_pictures_first()
    {
        var game = Path.Combine(Path.GetTempPath(), "wct-folders-" + Guid.NewGuid().ToString("N"), "_forever_");
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(CharacterArt.PortraitPath("x"))!);
            var saved = Wow.SavedVarsFile(game, "ACCOUNT1");
            Directory.CreateDirectory(Path.GetDirectoryName(saved)!);
            File.WriteAllText(saved, "WoWCharacterTrackerDB = {}");
            Directory.CreateDirectory(Path.Combine(Wow.AccountsDir(game), "EMPTY", "SavedVariables")); // no saved file: left out

            var folders = DataFolders.Find("Forever", game);

            Assert.Equal("Character pictures", folders[0].Name);
            var data = Assert.Single(folders, f => f.Name.StartsWith("Character data", StringComparison.Ordinal));
            Assert.Equal("Character data", data.Name); // one account: no account name
            Assert.Equal(Path.GetDirectoryName(saved), data.Path);
            Assert.DoesNotContain(folders, f => f.Name is "Kept screenshots" or "The addon"); // not made yet
            Assert.All(folders, f => Assert.True(Directory.Exists(f.Path)));

            Directory.CreateDirectory(EventShots.Dir(game));
            Assert.Equal("Kept screenshots", DataFolders.Find("Forever", game)[1].Name);
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(game)!, recursive: true);
        }
    }

    [WindowsFact]
    public void Without_a_game_folder_lists_only_the_apps_own()
    {
        Directory.CreateDirectory(ConfigStore.Dir);
        var folders = DataFolders.Find("Retail", null);
        Assert.Contains(folders, f => f.Name == "App settings and history");
        Assert.DoesNotContain(folders, f => f.Name.StartsWith("Character data", StringComparison.Ordinal));
    }
}
