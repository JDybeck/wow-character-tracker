using WoWCharacterTracker.Infrastructure;

namespace WoWCharacterTracker.Tests;

// Files.WriteAtomic and GameProcesses, the shared helpers for saving files and finding the game.
public class FilesAndProcessesTests
{
    [Fact]
    public void WriteAtomic_replaces_the_file_and_leaves_no_temp_file()
    {
        var dir = Directory.CreateTempSubdirectory("wct-files-");
        try
        {
            var path = Path.Combine(dir.FullName, "config.json");
            File.WriteAllText(path, "old and longer than the new text");
            Files.WriteAtomic(path, "new");
            Assert.Equal("new", File.ReadAllText(path));
            Assert.False(File.Exists(path + ".new"));
            Assert.Equal([(byte)'n', (byte)'e', (byte)'w'], File.ReadAllBytes(path)); // no BOM, like File.WriteAllText
        }
        finally { dir.Delete(recursive: true); }
    }

    [Fact]
    public void WriteAtomic_keeps_the_old_file_when_it_cannot_write()
    {
        var dir = Directory.CreateTempSubdirectory("wct-files-");
        try
        {
            var path = Path.Combine(dir.FullName, "posted.json");
            File.WriteAllText(path, "old");
            using (new FileStream(path + ".new", FileMode.Create, FileAccess.Write, FileShare.None)) // the temp file is busy
                Assert.ThrowsAny<IOException>(() => Files.WriteAtomic(path, "new"));
            Assert.Equal("old", File.ReadAllText(path));
        }
        finally { dir.Delete(recursive: true); }
    }

    // A config.json that can't be read is kept as config.json.broken (it has the webhooks in it), not
    // overwritten by the defaults the app starts with.
    [Fact]
    public void An_unreadable_config_is_kept_aside()
    {
        var file = Path.Combine(Config.Dir, "config.json");
        Directory.CreateDirectory(Config.Dir);
        var had = File.Exists(file) ? File.ReadAllText(file) : null;
        try
        {
            File.WriteAllText(file, """{ "Webhooks": [ { "Name": "Guild", } """); // a hand edit gone wrong
            var config = Config.Load();
            Assert.Empty(config.Webhooks);
            Assert.Contains("\"Guild\"", File.ReadAllText(file + ".broken"));
        }
        finally
        {
            Files.TryDelete(file + ".broken");
            if (had is null) Files.TryDelete(file); else File.WriteAllText(file, had);
        }
    }

    // A config from before the dungeon alert gets it switched on once; turned off later, it stays off.
    [Fact]
    public void The_dungeon_alert_is_switched_on_once_for_old_configs()
    {
        var file = Path.Combine(Config.Dir, "config.json");
        Directory.CreateDirectory(Config.Dir);
        var had = File.Exists(file) ? File.ReadAllText(file) : null;
        try
        {
            File.WriteAllText(file, """{ "StreamOptions": { "AlertKinds": ["level"] } }""");
            Assert.Equal(["level", "bg", "keyrun", "profession", "achievement", "reputation", "weekly", "dungeon", "followed"], Config.Load().StreamOptions.AlertKinds);

            File.WriteAllText(file, """{ "StreamOptions": { "AlertKinds": ["level"], "HasBattlegrounds": true, "HasKeyRuns": true, "HasProfessions": true, "HasAchievements": true, "HasReputations": true, "HasWeekly": true, "HasDungeonAlerts": true, "HasFollowed": true } }""");
            Assert.Equal(["level"], Config.Load().StreamOptions.AlertKinds);
        }
        finally
        {
            if (had is null) Files.TryDelete(file); else File.WriteAllText(file, had);
        }
    }

    // Data that isn't a whole picture (an error page, a cut-off download) gives no picture, never an error.
    [Fact]
    public async Task ImageCache_gives_null_for_broken_pictures()
    {
        var dir = Directory.CreateTempSubdirectory("wct-images-");
        try
        {
            var png = new System.Windows.Media.Imaging.PngBitmapEncoder();
            png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(
                System.Windows.Media.Imaging.BitmapSource.Create(8, 8, 96, 96, System.Windows.Media.PixelFormats.Gray8, null, new byte[64], 8)));
            using var ms = new MemoryStream();
            png.Save(ms);
            var whole = Path.Combine(dir.FullName, "whole.png");
            var cut = Path.Combine(dir.FullName, "cut.png");
            var html = Path.Combine(dir.FullName, "page.png");
            File.WriteAllBytes(whole, ms.ToArray());
            File.WriteAllBytes(cut, ms.ToArray()[..(int)(ms.Length / 2)]);
            File.WriteAllText(html, "<html>Just a moment...</html>");

            Assert.NotNull(await WoWCharacterTracker.Ui.ImageCache.LoadAsync(whole));
            Assert.Null(await WoWCharacterTracker.Ui.ImageCache.LoadAsync(cut));
            Assert.Null(await WoWCharacterTracker.Ui.ImageCache.LoadAsync(html));
        }
        finally { dir.Delete(recursive: true); }
    }

    static byte[] Png(byte gray, int size = 8)
    {
        var png = new System.Windows.Media.Imaging.PngBitmapEncoder();
        png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(
            System.Windows.Media.Imaging.BitmapSource.Create(size, size, 96, 96, System.Windows.Media.PixelFormats.Gray8, null, Enumerable.Repeat(gray, size * size).ToArray(), size)));
        using var ms = new MemoryStream();
        png.Save(ms);
        return ms.ToArray();
    }

    static byte Shade(System.Windows.Media.ImageSource? img)
    {
        var px = new byte[4];
        new System.Windows.Media.Imaging.FormatConvertedBitmap((System.Windows.Media.Imaging.BitmapSource)img!, System.Windows.Media.PixelFormats.Bgra32, null, 0)
            .CopyPixels(new System.Windows.Int32Rect(0, 0, 1, 1), px, 4, 0);
        return px[0];
    }

    // Rows are rebuilt on every live event: a portrait already shown is known without the disk (here
    // the file is even gone), and a new one saved at a check-in shows instead of the old one (not the
    // one WPF saw at that address before: it caches pictures by address).
    [Fact]
    public async Task ImageCache_knows_a_shown_portrait_until_a_new_one_is_saved()
    {
        var guid = "Player-1-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var file = CharacterArt.PortraitPath(guid);
        try
        {
            CharacterArt.SavePortrait(guid, Png(0));
            Assert.NotNull(WoWCharacterTracker.Ui.ImageCache.Get(file)); // the picture, or a stand-in that becomes it
            Assert.Equal(0, Shade(await WoWCharacterTracker.Ui.ImageCache.PortraitAsync(file)));
            Assert.Equal(0, Shade(WoWCharacterTracker.Ui.ImageCache.Get(file)));

            File.Delete(file); // a second binding mustn't look at the disk
            Assert.Equal(0, Shade(WoWCharacterTracker.Ui.ImageCache.Get(file)));

            CharacterArt.SavePortrait(guid, Png(255));
            Assert.Equal(255, Shade(await WoWCharacterTracker.Ui.ImageCache.PortraitAsync(file)));
            Assert.Equal(255, Shade(WoWCharacterTracker.Ui.ImageCache.Get(file)));

            CharacterArt.DeletePortrait(guid);
            Assert.Null(await WoWCharacterTracker.Ui.ImageCache.PortraitAsync(file));
        }
        finally { Files.TryDelete(file); }
    }

    // Portraits are shown small: a big one is decoded no wider than needed, a small one as it is.
    [Fact]
    public async Task ImageCache_decodes_portraits_no_wider_than_shown()
    {
        var big = CharacterArt.PortraitPath("Player-1-BIG" + Guid.NewGuid().ToString("N")[..6].ToUpperInvariant());
        var small = CharacterArt.PortraitPath("Player-1-SMALL" + Guid.NewGuid().ToString("N")[..6].ToUpperInvariant());
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(big)!);
            Files.WriteAtomic(big, Png(10, 400));
            Files.WriteAtomic(small, Png(10, 64));
            Assert.Equal(160, (await WoWCharacterTracker.Ui.ImageCache.PortraitAsync(big))!.PixelWidth);
            Assert.Equal(64, (await WoWCharacterTracker.Ui.ImageCache.PortraitAsync(small))!.PixelWidth);
        }
        finally { Files.TryDelete(big); Files.TryDelete(small); }
    }

    // The test host stands in for the game: found by its exe name (Toolhelp32 gives "testhost.exe").
    [WindowsFact]
    public void GameProcesses_sees_running_processes_by_name()
    {
        using var me = System.Diagnostics.Process.GetCurrentProcess();
        Assert.True(GameProcesses.IsRunning(me.ProcessName));
        Assert.True(GameProcesses.IsRunning(me.ProcessName.ToUpperInvariant()));
        Assert.False(GameProcesses.IsRunning("NoSuchProcess-" + Guid.NewGuid()));
    }

    // Retail and Forever both run Wow.exe: only the one from the asked folder counts.
    [WindowsFact]
    public void GameProcesses_tells_the_same_exe_name_apart_by_folder()
    {
        using var me = System.Diagnostics.Process.GetCurrentProcess();
        var folder = Path.GetDirectoryName(me.MainModule!.FileName)!;
        Assert.True(GameProcesses.IsRunningFrom(me.ProcessName, folder));
        Assert.True(GameProcesses.IsRunningFrom(me.ProcessName, folder + Path.DirectorySeparatorChar));
        Assert.False(GameProcesses.IsRunningFrom(me.ProcessName, Path.Combine(Path.GetTempPath(), "_forever_")));
        Assert.False(GameProcesses.IsRunningFrom("NoSuchProcess-" + Guid.NewGuid(), folder));
    }

    // A process that starts or ends is seen within a look or two (the look is shared for 3 s). Windows
    // names this one "PING.EXE", so the ".exe" goes whatever its letter case.
    [WindowsFact]
    public async Task GameProcesses_notices_a_process_start_and_end()
    {
        Assert.False(GameProcesses.IsRunning("ping"), "another ping is running, so its start can't be told apart");
        using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", "/c ping -n 30 127.0.0.1")
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardOutput = true,
        })!;
        try
        {
            Assert.True(await Within(TimeSpan.FromSeconds(8), () => GameProcesses.IsRunning("ping")));
        }
        finally { p.Kill(entireProcessTree: true); }
        Assert.True(await Within(TimeSpan.FromSeconds(8), () => !GameProcesses.IsRunning("ping")));
    }

    static async Task<bool> Within(TimeSpan time, Func<bool> done)
    {
        var until = DateTime.UtcNow + time;
        while (!done())
        {
            if (DateTime.UtcNow > until) return false;
            await Task.Delay(100);
        }
        return true;
    }
}
