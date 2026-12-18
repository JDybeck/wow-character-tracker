namespace WoWCharacterTracker.Tests;

// AddonSetup: the folder and addon check that runs on the pool at start (and when a folder is picked or
// Install is clicked). Each case pins what the tab used to decide on the UI thread, on a made-up
// World of Warcraft folder in the temp folder.
public sealed class AddonSetupTests : IDisposable
{
    readonly string root = Path.Combine(Path.GetTempPath(), "wct-setup-" + Guid.NewGuid().ToString("N"), "World of Warcraft");
    string Retail => Path.Combine(root, "_retail_");
    int flushes;
    void Flush() => flushes++;

    public AddonSetupTests()
    {
        foreach (var game in new[] { "_retail_", "_forever_", "_classic_beta_" })
        {
            Directory.CreateDirectory(Path.Combine(root, game, "Interface", "AddOns"));
            Directory.CreateDirectory(Path.Combine(root, game, "WTF", "Account"));
        }
        // The launcher's file next to the games: a row per product, Version and Product among the columns.
        File.WriteAllText(Path.Combine(root, ".build.info"),
            "Branch!STRING:0|Active!DEC:1|Build Key!HEX:16|Version!STRING:0|Product!STRING:0\n"
            + "eu|1|aa|11.2.5.63000|wow\n"
            + "eu|1|bb|1.15.8.64000|wow_forever\n");
        File.WriteAllText(Path.Combine(root, "_forever_", ".flavor.info"), "Flavor!STRING:0\nwow_forever\n");
    }

    public void Dispose() => Directory.Delete(Path.GetDirectoryName(root)!, recursive: true);

    static string Toc(string game) => Path.Combine(AddonInstaller.TargetDir(game), "WoWCharacterTracker.toc");

    static void SetTocVersion(string game, string version) =>
        File.WriteAllText(Toc(game), System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(Toc(game)),
            @"^##\s*Version:.*$", $"## Version: {version}", System.Text.RegularExpressions.RegexOptions.Multiline));

    [Fact]
    public void Not_installed_waits_for_the_click_and_writes_nothing()
    {
        var s = AddonSetup.Start(Flavors.Retail, Retail, Flush);

        Assert.Equal(Retail, s.Folder);
        Assert.Null(s.MovedFrom);
        Assert.Equal(AddonState.NotInstalled, s.State);
        Assert.Null(s.Installed);
        Assert.Equal(AddonInstaller.BundledVersion, s.Bundled);
        Assert.Equal("11.2.5.63000", s.Build.Version);
        Assert.Equal("wow", s.Build.Product);
        Assert.Equal(110205, s.Build.InterfaceVersion);
        Assert.False(Directory.Exists(AddonInstaller.TargetDir(Retail)), "a check without a click must not install the addon");
        Assert.Equal(0, flushes);
    }

    // A file in use during the update (the game or a virus scanner has it open) doesn't lose the
    // folder: the status still names it, so the tab tracks it and the addon line offers Retry.
    [Fact]
    public void A_file_in_use_keeps_the_folder_and_asks_for_a_retry()
    {
        AddonInstaller.Install(Retail, 100000);
        SetTocVersion(Retail, "0.0.1");

        var s = AddonSetup.Start(Flavors.Retail, Retail, () => throw new IOException("The file is in use."));

        Assert.Equal(Retail, s.Folder);
        Assert.Equal(AddonState.Locked, s.State);
        Assert.Equal("0.0.1", s.Installed);
        Assert.Equal("11.2.5.63000", s.Build.Version);
    }

    [Fact]
    public void An_older_addon_is_updated_with_the_games_interface_number()
    {
        AddonInstaller.Install(Retail, 100000);
        SetTocVersion(Retail, "0.0.1");

        var s = AddonSetup.Start(Flavors.Retail, Retail, Flush);

        Assert.Equal(AddonState.Updated, s.State);
        Assert.Equal("0.0.1", s.Installed);
        Assert.True(AddonInstaller.MatchesBundled(Retail), "the app's copy replaced the older one");
        Assert.Equal("110205", AddonInstaller.InstalledInterface(Retail));
        Assert.Equal(1, flushes); // a queued Settings.lua write is finished before the copy
        Assert.False(s.GameRunning);
    }

    [Fact]
    public void The_same_version_with_changed_files_is_refreshed()
    {
        AddonInstaller.Install(Retail, 110205);
        var recipes = Path.Combine(AddonInstaller.TargetDir(Retail), "Tracking", "Recipes.lua");
        File.AppendAllText(recipes, "-- an older build's copy\n");

        var s = AddonSetup.Start(Flavors.Retail, Retail, Flush);

        Assert.Equal(AddonState.Refreshed, s.State);
        Assert.Equal(AddonInstaller.BundledVersion, s.Installed);
        Assert.DoesNotContain("an older build's copy", File.ReadAllText(recipes));
        Assert.Equal(1, flushes);
    }

    // A file the app doesn't ship doesn't make the addon different: only the bundled files are compared.
    [Fact]
    public void The_same_version_with_an_extra_file_is_left_alone()
    {
        AddonInstaller.Install(Retail, 110205);
        var extra = Path.Combine(AddonInstaller.TargetDir(Retail), "Extra.lua");
        File.WriteAllText(extra, "-- not the app's\n");

        var s = AddonSetup.Start(Flavors.Retail, Retail, Flush);

        Assert.Equal(AddonState.Current, s.State);
        Assert.Null(s.MarkedInterface); // already the game's number
        Assert.True(File.Exists(extra), "a check that finds the same addon must not reinstall it");
        Assert.Equal(0, flushes);
    }

    [Fact]
    public void A_newer_addon_is_left_alone_but_follows_the_games_interface_number()
    {
        AddonInstaller.Install(Retail, 100000);
        SetTocVersion(Retail, "999.0.0");
        var recipes = Path.Combine(AddonInstaller.TargetDir(Retail), "Tracking", "Recipes.lua");
        File.AppendAllText(recipes, "-- a test build\n");

        var s = AddonSetup.Start(Flavors.Retail, Retail, Flush);

        Assert.Equal(AddonState.Newer, s.State);
        Assert.Equal("999.0.0", s.Installed);
        Assert.Equal(110205, s.MarkedInterface);
        Assert.Equal("110205", AddonInstaller.InstalledInterface(Retail));
        Assert.Contains("a test build", File.ReadAllText(recipes));
        Assert.Equal(0, flushes);
    }

    [Fact]
    public void Install_clicked_installs_even_the_same_version()
    {
        AddonInstaller.Install(Retail, 110205);

        var s = AddonSetup.Check(Retail, force: true, Flush);

        Assert.Equal(AddonState.Updated, s.State); // "Updated the addon to v..." as before
        Assert.Equal(1, flushes);
    }

    // Forever moved on from its beta folder: the addon goes along when it was installed there.
    [Fact]
    public void A_newer_folder_next_to_the_saved_one_takes_the_addon_along()
    {
        var beta = Path.Combine(root, "_classic_beta_");
        AddonInstaller.Install(beta, 11508);

        var s = AddonSetup.Start(Flavors.Forever, beta, Flush);

        Assert.Equal(Path.Combine(root, "_forever_"), s.Folder);
        Assert.Equal(beta, s.MovedFrom);
        Assert.Equal(AddonState.Installed, s.State);
        Assert.Equal("wow_forever", s.Build.Product);
        Assert.Equal(11508, s.Build.InterfaceVersion);
        Assert.True(AddonInstaller.MatchesBundled(s.Folder!));
    }

    [Fact]
    public void A_newer_folder_without_the_addon_in_the_old_one_waits_for_the_click()
    {
        var s = AddonSetup.Start(Flavors.Forever, Path.Combine(root, "_classic_beta_"), Flush);

        Assert.Equal(Path.Combine(root, "_forever_"), s.Folder);
        Assert.Equal(AddonState.NotInstalled, s.State);
    }

    // The tab used to read .build.info twice and .flavor.info three times per start (version,
    // product, interface number); one read each now gives all three.
    [Fact]
    public void The_games_build_files_are_read_once_per_check()
    {
        var reads = new List<string>();
        string[] Read(string path)
        {
            reads.Add(Path.GetFileName(path));
            return File.ReadAllLines(path);
        }
        AddonInstaller.Install(Path.Combine(root, "_forever_"), 11508);

        var s = AddonSetup.Start(Flavors.Forever, Path.Combine(root, "_forever_"), Flush, Read);

        Assert.Equal("1.15.8.64000", s.Build.Version);
        Assert.Equal(1, reads.Count(r => r == ".build.info"));
        Assert.Equal(1, reads.Count(r => r == ".flavor.info"));
    }

    [Theory]
    [InlineData("12.1.5.70391", 120105)]
    [InlineData("1.60.1.123", 16001)]
    [InlineData("1.15", null)]
    [InlineData(null, null)]
    public void The_interface_number_comes_from_the_client_version(string? version, int? expected) =>
        Assert.Equal(expected, new GameBuild("wow", version).InterfaceVersion);

    [Fact]
    public void A_folder_without_build_info_has_no_version()
    {
        File.Delete(Path.Combine(root, ".build.info"));
        var s = AddonSetup.Check(Retail, force: false, Flush);
        Assert.Equal("wow", s.Build.Product);
        Assert.Null(s.Build.Version);
        Assert.Null(s.Build.InterfaceVersion);
    }
}
