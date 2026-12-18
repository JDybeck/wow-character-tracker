namespace WoWCharacterTracker.Tests;

// Installing the addon bundled in the exe, into a fake game folder.
public class AddonInstallerTests
{
    [Fact]
    public void Install_copies_pictures_as_bytes_and_still_sets_the_interface_in_the_toc()
    {
        var dir = Path.Combine(Path.GetTempPath(), "wct-install-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(dir, "Interface"));
        try
        {
            AddonInstaller.Install(dir, 99999);
            var target = AddonInstaller.TargetDir(dir);

            using var s = typeof(AddonInstaller).Assembly.GetManifestResourceStream("Addon/Media/Icon.tga")!;
            using var bundled = new MemoryStream();
            s.CopyTo(bundled);
            Assert.Equal(bundled.ToArray(), File.ReadAllBytes(Path.Combine(target, "Media", "Icon.tga")));

            Assert.Equal("99999", AddonInstaller.InstalledInterface(dir));
            Assert.Equal(File.ReadAllText(AddonLuaTests.AddonFile("Minimap.lua")).ReplaceLineEndings(),
                File.ReadAllText(Path.Combine(target, "UI", "Minimap.lua")).ReplaceLineEndings());
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    // An app update can change the addon without raising its version: the files tell, not the number.
    // The interface number and Settings.lua are the app's own changes and still count as the same.
    [Fact]
    public void An_installed_addon_matches_only_with_the_same_files()
    {
        var dir = Path.Combine(Path.GetTempPath(), "wct-install-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(dir, "Interface"));
        try
        {
            Assert.False(AddonInstaller.MatchesBundled(dir)); // not installed
            AddonInstaller.Install(dir, 16001);
            var target = AddonInstaller.TargetDir(dir);
            File.WriteAllText(Path.Combine(target, "Settings.lua"), "WoWCharacterTrackerSettings = { discord = true }");
            Assert.True(AddonInstaller.MatchesBundled(dir));

            File.AppendAllText(Path.Combine(target, "Tracking", "Recipes.lua"), "-- an older build's copy\n");
            Assert.False(AddonInstaller.MatchesBundled(dir));
            AddonInstaller.Install(dir, 16001);
            Assert.True(AddonInstaller.MatchesBundled(dir));

            File.Delete(Path.Combine(target, "Media", "Icon.tga"));
            Assert.False(AddonInstaller.MatchesBundled(dir));
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    // An addon from before the folders (every file at the top) updated to this one: the top-level
    // copies of moved files go, unless the game is running (a /reload still loads the old .toc's files).
    // The app's own files (Settings.lua, Portraits.lua, the Portraits folder) always stay.
    [Fact]
    public void Old_top_level_files_go_once_the_game_is_closed()
    {
        var dir = Path.Combine(Path.GetTempPath(), "wct-install-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(dir, "Interface"));
        try
        {
            var target = AddonInstaller.TargetDir(dir);
            Directory.CreateDirectory(Path.Combine(target, "Portraits"));
            string[] old = ["Window.lua", "Shared.lua", "MapPins.xml", "Icon.tga"];
            foreach (var f in old) File.WriteAllText(Path.Combine(target, f), "-- an older version's\n");
            File.WriteAllText(Path.Combine(target, "Settings.lua"), "WoWCharacterTrackerSettings = {}");
            File.WriteAllText(Path.Combine(target, "Portraits", "1.tga"), "a picture");
            File.WriteAllText(Path.Combine(target, "Portraits", "Window.lua"), "not ours to judge");

            AddonInstaller.Install(dir, 16001, keepOldFiles: true);
            Assert.All(old, f => Assert.True(File.Exists(Path.Combine(target, f)), f));
            Assert.True(File.Exists(Path.Combine(target, "UI", "Window.lua")));
            Assert.True(AddonInstaller.HasOldFiles(dir));

            AddonInstaller.RemoveOldFiles(dir);
            Assert.All(old, f => Assert.False(File.Exists(Path.Combine(target, f)), f));
            Assert.False(AddonInstaller.HasOldFiles(dir));
            Assert.True(File.Exists(Path.Combine(target, "Settings.lua")));
            Assert.True(File.Exists(Path.Combine(target, "Portraits", "1.tga")));
            Assert.True(File.Exists(Path.Combine(target, "Portraits", "Window.lua")));
            Assert.True(File.Exists(Path.Combine(target, "Portraits.lua")));
            Assert.True(AddonInstaller.MatchesBundled(dir));

            // A Lua file at the top that this version doesn't ship: only an install takes it away (a
            // check that finds this app's addon leaves files it doesn't know alone, see AddonSetupTests).
            File.WriteAllText(Path.Combine(target, "Gone.lua"), "-- an older version's\n");
            Assert.False(AddonInstaller.HasOldFiles(dir));
            File.WriteAllText(Path.Combine(target, "Window.lua"), "-- an older version's\n");
            AddonInstaller.Install(dir, 16001); // game closed: removed at once
            Assert.False(File.Exists(Path.Combine(target, "Window.lua")));
            Assert.False(File.Exists(Path.Combine(target, "Gone.lua")));
        }
        finally { Directory.Delete(dir, recursive: true); }
    }
}
