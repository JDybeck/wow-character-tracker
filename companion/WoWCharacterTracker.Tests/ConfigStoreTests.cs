using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using WoWCharacterTracker.Infrastructure;

namespace WoWCharacterTracker.Tests;

// ConfigStore and its WriteQueue (R4): settings are saved in the background, the newest wins, every
// quit path waits for the disk, nothing comes back after Uninstall, and the file stays as 0.46.1 wrote it.
public sealed class ConfigStoreTests : IDisposable
{
    readonly DirectoryInfo dir = Directory.CreateTempSubdirectory("wct-store-");
    string ConfigFile => Path.Combine(dir.FullName, "config.json");

    public void Dispose()
    {
        if (dir.Exists) dir.Delete(recursive: true);
    }

    static string Fixture => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "config-0.46.1.json"));

    // What 0.46.1 wrote (Config.Save): indented JSON, UTF-8 without a BOM.
    static byte[] OldSave(Config c) => Encoding.UTF8.GetBytes(JsonSerializer.Serialize(c, new JsonSerializerOptions { WriteIndented = true }));

    static string Lf(string s) => s.Replace("\r\n", "\n");

    // A writer that takes its time, like an HDD while WoW loads, and counts what it wrote.
    sealed class SlowDisk(int ms)
    {
        public readonly List<string> Written = [];
        public readonly ManualResetEventSlim Release = new(ms >= 0);
        public void Write(string path, byte[] bytes)
        {
            Release.Wait();
            if (ms > 0) Thread.Sleep(ms);
            Files.WriteAtomic(path, bytes);
            lock (Written) Written.Add(Encoding.UTF8.GetString(bytes));
        }
    }

    // --- the file itself ---

    // Another program has the file open when the app starts: it waits, instead of starting with default
    // settings and writing those over every webhook.
    [Fact]
    public async Task A_file_that_cant_be_opened_yet_is_waited_for_and_never_overwritten()
    {
        File.WriteAllText(ConfigFile, Fixture);
        var store = new ConfigStore(dir.FullName);
        Task<Config> loading;
        using (File.Open(ConfigFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            loading = store.LoadAsync(TimeSpan.FromMilliseconds(20));
            await Task.Delay(100);
            Assert.False(loading.IsCompleted);
            store.Save(new Config());
            store.Flush();
        }
        Assert.NotEmpty((await loading).Webhooks);
        store.Flush();
        Assert.NotEmpty(JsonSerializer.Deserialize<Config>(File.ReadAllText(ConfigFile))!.Webhooks);
    }

    // A config made fresh already has today's defaults: what the player picks in the first session
    // survives the next start (the one-time moves are for configs from before only).
    [Fact]
    public void A_fresh_configs_first_choices_survive_the_next_start()
    {
        var store = new ConfigStore(dir.FullName);
        var config = store.Load();
        var forever = config.For(Flavors.Forever);
        forever.AskKinds = [.. forever.AskKinds!, "boss"];
        forever.Screenshot = new(forever.Screenshot) { ["died"] = false, [EventKinds.PvpDied] = true };
        store.Save(config);
        store.Flush();

        var next = new ConfigStore(dir.FullName);
        var again = next.Load().For(Flavors.Forever);
        next.Flush();
        Assert.Contains("boss", again.AskKinds!);
        Assert.True(again.Screenshot[EventKinds.PvpDied]);
        Assert.False(again.Screenshot["died"]);
    }

    [Fact]
    public void Todays_config_loads_unchanged()
    {
        // 0.46.1's file gets the PvP death screenshot box once (HasPvpDiedShot) and stops asking about
        // Forever's bosses once (HasQuietAsk); after that it's today's.
        File.WriteAllText(ConfigFile, Fixture);
        var first = new ConfigStore(dir.FullName);
        first.Load();
        first.Flush();
        var today = File.ReadAllText(ConfigFile);
        Assert.Contains("\"HasPvpDiedShot\": true", today);
        Assert.Contains("\"HasQuietAsk\": true", today);

        var store = new ConfigStore(dir.FullName);
        var config = store.Load();
        store.Flush();
        Assert.Equal(today, File.ReadAllText(ConfigFile)); // nothing to move over, so not written
        Assert.Equal(Lf(today), Lf(Encoding.UTF8.GetString(OldSave(config))));
        Assert.Equal(["Guild \u00d6", "Friends & \"family\""], config.Webhooks.Select(w => w.Name));
        Assert.Equal(["Alts", "Main"], config.TagsOf("Player-1-0000000B"));
        Assert.Equal(["a1"], config.For(Flavors.Retail).ActiveWebhookIds!);
        Assert.Equal(["Hardcore"], config.Webhooks[1].ForeverRulesets!);
        Assert.Equal(["death", "died"], config.Webhooks[0].Moments!);
        Assert.Equal(["rare", "epic"], config.For(Flavors.Forever).AskKinds!); // was boss, rare, epic
        Assert.Equal("Character A's note: <b> \u00fcn\u00efc\u00f6d\u00e9 \u2713", config.NoteOf("Player-1-0000000A"));
    }

    // Byte for byte what 0.46.1 wrote, so an update (or going back a version) keeps every setting.
    [Fact]
    public void The_store_writes_the_same_bytes_as_before()
    {
        File.WriteAllText(ConfigFile, Fixture);
        var store = new ConfigStore(dir.FullName);
        var config = store.Load();
        config.SetTag("Player-1-0000000C", "Alts", true);
        config.Animations = false;
        store.Save(config);
        store.Flush();
        Assert.Equal(OldSave(config), File.ReadAllBytes(ConfigFile));
    }

    [Fact]
    public void A_config_written_by_the_store_loads_identically()
    {
        File.WriteAllText(ConfigFile, Fixture);
        var store = new ConfigStore(dir.FullName);
        var config = store.Load();
        config.AddWebhook(new WebhookInfo { Id = "c3", Name = "Raid", Url = "https://discord.com/api/webhooks/3/z", Moments = ["boss"] });
        config.SetActive(Flavors.Forever, config.Webhooks[2], true);
        config.SetNickname("FriendC#5678", "Friend C", 1700000100);
        store.Save(config);
        store.Flush();

        var again = new ConfigStore(dir.FullName).Load();
        Assert.Equal(OldSave(config), OldSave(again));
        Assert.Equal(["a1", "b2", "c3"], again.For(Flavors.Forever).ActiveWebhookIds!);
    }

    // A settings file from an older version is moved over and saved once, as before.
    [Fact]
    public void Old_settings_are_moved_over_and_saved()
    {
        File.WriteAllText(ConfigFile, """{ "WebhookUrl": "https://discord.com/api/webhooks/1/x", "WowPath": "C:\\Games\\World of Warcraft" }""");
        var store = new ConfigStore(dir.FullName);
        var config = store.Load();
        store.Flush();
        Assert.Equal(["Discord"], config.Webhooks.Select(w => w.Name));
        Assert.Equal([config.Webhooks[0].Id], config.For(Flavors.Retail).ActiveWebhookIds!);
        Assert.DoesNotContain("WebhookUrl", File.ReadAllText(ConfigFile));
        Assert.Equal(OldSave(config), File.ReadAllBytes(ConfigFile));
    }

    // --- T5: writes in the background ---

    // Twenty quick clicks while the disk is busy: the first write, then one more with the last state.
    [Fact]
    public void Saves_coalesce_and_the_last_state_wins()
    {
        var disk = new SlowDisk(-1); // holds the first write until released
        var store = new ConfigStore(dir.FullName, new WriteQueue(disk.Write));
        var config = new Config();
        for (var i = 1; i <= 20; i++)
        {
            config.StreamPort = 9000 + i;
            store.Save(config);
        }
        disk.Release.Set();
        store.Flush();

        Assert.InRange(disk.Written.Count, 1, 2);
        Assert.Equal(9020, JsonSerializer.Deserialize<Config>(File.ReadAllText(ConfigFile))!.StreamPort);
        Assert.Contains("9020", disk.Written[^1]);
    }

    // Save takes a copy at once: what changes after it is saved by the next Save, not slipped into this one.
    [Fact]
    public void A_save_is_a_copy_of_that_moment()
    {
        var disk = new SlowDisk(-1);
        var store = new ConfigStore(dir.FullName, new WriteQueue(disk.Write));
        var config = new Config { StreamPort = 9001 };
        store.Save(config);
        config.StreamPort = 9002; // not saved
        disk.Release.Set();
        store.Flush();
        Assert.Equal(9001, JsonSerializer.Deserialize<Config>(File.ReadAllText(ConfigFile))!.StreamPort);
    }

    // The caller doesn't wait for the disk; Flush does, for everything queued.
    [Fact]
    public void Save_returns_at_once_and_flush_writes_everything()
    {
        var disk = new SlowDisk(300);
        var store = new ConfigStore(dir.FullName, new WriteQueue(disk.Write));
        var game = Path.Combine(dir.FullName, "game");
        Directory.CreateDirectory(AddonInstaller.TargetDir(game));

        var watch = System.Diagnostics.Stopwatch.StartNew();
        store.Save(new Config { StreamPort = 9100 });
        store.SaveAddonSettings(game, "-- settings\n", "Retail");
        Assert.True(watch.ElapsedMilliseconds < 250, $"Save waited {watch.ElapsedMilliseconds} ms");
        Assert.False(File.Exists(ConfigFile));

        store.Flush();
        Assert.Equal(9100, JsonSerializer.Deserialize<Config>(File.ReadAllText(ConfigFile))!.StreamPort);
        Assert.Equal("-- settings\n", File.ReadAllText(AddonInstaller.SettingsFile(game)));
    }

    // Settings.lua is only rewritten when it changed (the game would see a newer file for nothing).
    [Fact]
    public void Addon_settings_are_written_only_when_they_changed()
    {
        var disk = new SlowDisk(0);
        var store = new ConfigStore(dir.FullName, new WriteQueue(disk.Write));
        var game = Path.Combine(dir.FullName, "game");
        Directory.CreateDirectory(AddonInstaller.TargetDir(game));
        store.SaveAddonSettings(game, "-- a\n", "Retail");
        store.Flush();
        store.SaveAddonSettings(game, "-- a\n", "Retail");
        store.Flush();
        store.SaveAddonSettings(game, "-- b\n", "Retail");
        store.Flush();
        Assert.Equal(["-- a\n", "-- b\n"], disk.Written);
    }

    // After Uninstall removed the data folder (or the addon), a save that comes later writes nothing
    // and makes no folder, so what was removed stays gone.
    [Fact]
    public void Nothing_is_written_after_the_folder_was_removed()
    {
        var store = new ConfigStore(dir.FullName);
        var config = store.Load();
        var game = Path.Combine(dir.FullName, "game");
        Directory.CreateDirectory(AddonInstaller.TargetDir(game));
        store.Save(config);
        store.SaveAddonSettings(game, "-- a\n", "Retail");
        store.Flush();
        Assert.True(File.Exists(ConfigFile));

        dir.Delete(recursive: true);
        store.Save(config);
        store.SaveAddonSettings(game, "-- b\n", "Retail");
        store.Flush();
        Assert.False(Directory.Exists(dir.FullName));
    }

    // A write that can't finish (here: something in the way of the temp file, on every try) leaves the
    // old file as it was, is reported (ConfigStore says so in the console), and the next save writes again.
    [Fact]
    public void A_failed_write_leaves_the_old_file()
    {
        var failures = new List<Exception>();
        var queue = new WriteQueue();
        void Save(int port) => queue.Write(ConfigFile, JsonSerializer.SerializeToUtf8Bytes(new Config { StreamPort = port }), failed: ex => { lock (failures) failures.Add(ex); });
        int Saved() => JsonSerializer.Deserialize<Config>(File.ReadAllText(ConfigFile))!.StreamPort;

        Save(9201);
        queue.Flush();
        Directory.CreateDirectory(ConfigFile + ".new"); // can't be opened as a file, and isn't deleted as one
        Save(9202);
        queue.Flush();
        Assert.Equal(9201, Saved());
        Assert.Single(failures);

        Directory.Delete(ConfigFile + ".new");
        Save(9203);
        queue.Flush();
        Assert.Equal(9203, Saved());
        Assert.Single(failures);
    }

    // Each file keeps its place in the queue, and a newer copy never lands before an older one.
    [Fact]
    public void Files_are_written_in_order_one_at_a_time()
    {
        var disk = new SlowDisk(5);
        var queue = new WriteQueue(disk.Write);
        var a = Path.Combine(dir.FullName, "a.txt");
        var b = Path.Combine(dir.FullName, "b.txt");
        var threads = Enumerable.Range(0, 4).Select(t => new Thread(() =>
        {
            for (var i = 0; i < 50; i++) queue.Write(i % 2 == 0 ? a : b, Encoding.UTF8.GetBytes($"{t}:{i}"));
        })).ToList();
        threads.ForEach(t => t.Start());
        threads.ForEach(t => t.Join());
        queue.Write(a, "last a"u8.ToArray());
        queue.Write(b, "last b"u8.ToArray());
        queue.Flush();
        Assert.Equal("last a", File.ReadAllText(a));
        Assert.Equal("last b", File.ReadAllText(b));
        Assert.True(disk.Written.Count < 200, "waiting copies of the same file were merged");
    }

    // --- every quit path flushes ---

    [Fact]
    public void Shutdown_waits_for_the_settings_to_be_written()
    {
        var disk = new SlowDisk(300);
        var main = new MainViewModel(backfill: false, justUpdated: false, new ConfigStore(dir.FullName, new WriteQueue(disk.Write)));
        main.Config.StreamPort = 9300;
        main.SaveConfig();
        main.Shutdown();
        Assert.Equal(9300, JsonSerializer.Deserialize<Config>(File.ReadAllText(ConfigFile))!.StreamPort);
    }

    static string AppSource([CallerFilePath] string here = "") =>
        File.ReadAllText(Path.Combine(Path.GetDirectoryName(here)!, "..", "WoWCharacterTracker", "App.xaml.cs"));

    static string Body(string source, string method)
    {
        var start = source.IndexOf($"void {method}()", StringComparison.Ordinal);
        Assert.True(start >= 0, method);
        var end = source.IndexOf("\n    }", start, StringComparison.Ordinal);
        return source[start..end];
    }

    // The update and uninstall paths end with Environment.Exit, which drops a write still queued, so
    // each waits for the store first; the normal quit goes through Shutdown, and OnExit catches the rest.
    [Theory]
    [InlineData("Quit", "vm?.Shutdown();")]
    [InlineData("QuitForUpdate", "vm?.Shutdown();")]
    [InlineData("QuitAfterUninstall", "vm?.Store.Flush();")]
    public void Each_quit_path_flushes(string method, string flush)
    {
        var body = Body(AppSource(), method);
        Assert.Contains(flush, body, StringComparison.Ordinal);
        var exit = body.IndexOf("Environment.Exit", StringComparison.Ordinal);
        if (exit >= 0) Assert.True(body.IndexOf(flush, StringComparison.Ordinal) < exit, $"{method} flushes before it exits");
    }

    [Fact]
    public void OnExit_flushes() =>
        Assert.Contains("vm?.Store.Flush();", AppSource()[AppSource().IndexOf("void OnExit(", StringComparison.Ordinal)..], StringComparison.Ordinal);
}
