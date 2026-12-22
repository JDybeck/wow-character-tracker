using System.Collections.Concurrent;
using System.Diagnostics;
using WoWCharacterTracker.Services.LiveChannel;

namespace WoWCharacterTracker.Tests;

// The live channel end to end: a data shot written into a temp Screenshots folder comes out as an
// entry, through the folder watcher and through the safety poll alone; it's read once and only when
// new; and the safety poll runs only while the game does. Writing a grid picture needs WIC, so those
// tests need Windows; the timer and listing ones run anywhere.
public sealed class ScreenshotChannelTests : IDisposable
{
    readonly string game = Path.Combine(Path.GetTempPath(), "wct-shots-" + Guid.NewGuid().ToString("N"));
    string Shots => Path.Combine(game, "Screenshots");

    public ScreenshotChannelTests() => Directory.CreateDirectory(Shots);

    public void Dispose()
    {
        try { Directory.Delete(game, recursive: true); }
        catch (IOException) { } // a watcher still letting go of the folder
    }

    // A level-up of Character A, as the addon sends it.
    const string Level = "a=1792101300;C=PALADIN;g=4619-00B6511D;i=:22;k=level;l=22;n=Character A;d=1391;z=Elwynn Forest";

    string WriteShot(string name)
    {
        var file = Path.Combine(Shots, name);
        File.WriteAllBytes(file, LiveGridTests.Shot(Level, "TOPLEFT", png: true));
        return file;
    }

    static ConcurrentQueue<Entry> Collect(ScreenshotChannel channel)
    {
        var got = new ConcurrentQueue<Entry>();
        channel.EntryReceived += (e, _, _) => got.Enqueue(e);
        return got;
    }

    [WindowsFact]
    public async Task A_data_shot_comes_out_once_through_the_watcher()
    {
        // Read one first: loading Windows' picture code isn't part of the time measured below, and
        // which test runs first (and so pays for it) changes from run to run.
        Assert.Equal(GridResult.Ok, GridDecoder.Decode(LiveGridTests.Shot(Level, "TOPLEFT", png: true), out _));
        using var channel = new ScreenshotChannel(game, () => "TOPLEFT", isRunning: () => true);
        var got = Collect(channel);
        channel.Start();
        await Task.Delay(300); // past the start-up look

        var file = WriteShot("WoWScrnShot_120826_200000.png");
        var written = Stopwatch.StartNew();
        Assert.True(await Within(TimeSpan.FromSeconds(5), () => !got.IsEmpty));
        Assert.True(written.ElapsedMilliseconds < 1000, $"took {written.ElapsedMilliseconds} ms"); // instant posting
        Assert.Equal("level", Assert.Single(got).Kind);
        Assert.False(File.Exists(file)); // read and deleted

        await Task.Delay(2500); // a few fast polls later: still only once
        Assert.Single(got);
    }

    // The watcher can miss a picture (too many changes at once, a folder on another drive): the poll
    // alone still finds it, within about a second while the watcher isn't there.
    [WindowsFact]
    public async Task The_safety_poll_finds_a_data_shot_without_the_watcher()
    {
        using var channel = new ScreenshotChannel(game, () => "TOPLEFT", isRunning: () => true) { UseWatcher = false };
        var got = Collect(channel);
        channel.Start();
        await Task.Delay(300);

        var file = WriteShot("WoWScrnShot_120826_200001.png");
        Assert.True(await Within(TimeSpan.FromSeconds(4), () => !got.IsEmpty));
        Assert.Equal("level", Assert.Single(got).Kind);
        Assert.False(File.Exists(file));
        await Task.Delay(2500);
        Assert.Single(got);
    }

    // A data shot left from long before the app started (taken while it was closed) isn't read: its
    // event comes with the saved file instead.
    [WindowsFact]
    public async Task An_old_data_shot_already_there_at_start_is_left_alone()
    {
        var file = WriteShot("WoWScrnShot_120826_195959.png");
        File.SetLastWriteTimeUtc(file, DateTime.UtcNow - ScreenshotChannel.AtStart - TimeSpan.FromMinutes(1));
        using var channel = new ScreenshotChannel(game, () => "TOPLEFT", isRunning: () => true);
        var got = Collect(channel);
        channel.Start();
        await Task.Delay(2500);
        Assert.Empty(got);
        Assert.True(File.Exists(file));
    }

    // Data shots taken while the app was closed go, unread, whatever their format. Everything without the
    // addon's grid stays, and so do kept pictures in the folder below. Each is looked at once ever.
    [WindowsFact]
    public async Task Old_data_shots_are_removed_once_and_other_pictures_stay()
    {
        string Old(string name, byte[] picture, int minutes = 10)
        {
            var file = Path.Combine(Shots, name);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllBytes(file, picture);
            File.SetLastWriteTimeUtc(file, DateTime.UtcNow - ScreenshotChannel.AtStart - TimeSpan.FromMinutes(minutes));
            return file;
        }
        byte[] Shot(bool png) => LiveGridTests.Shot(Level, "TOPLEFT", png: png);
        byte[] Own(bool png) => LiveGridTests.Shot(Level, "TOPLEFT", png: png, draw: (px, _, _) => Array.Fill(px, (byte)90));
        string[] data = [Old("1.jpg", Shot(png: false)), Old("2.tga", Tga(Shot(png: true))), Old("3.png", Shot(png: true))];
        string[] stay = [Old("4.jpg", Own(png: false)), Old("5.tga", Tga(Own(png: true))), Old(Path.Combine(EventShots.FolderName, "Character A", "6.jpg"), Shot(png: false))];
        var done = Path.Combine(game, "old-shots.txt");

        async Task<int> Start()
        {
            var before = File.Exists(done) ? File.GetLastWriteTimeUtc(done) : DateTime.MinValue;
            using var channel = new ScreenshotChannel(game, () => "TOPLEFT", isRunning: () => true) { LeftoversFile = done, LeftoversAfter = TimeSpan.Zero };
            var got = Collect(channel);
            channel.Start();
            Assert.True(await Within(TimeSpan.FromSeconds(20), () => File.Exists(done) && File.GetLastWriteTimeUtc(done) > before));
            return got.Count;
        }

        Assert.Equal(0, await Start());
        Assert.All(data, f => Assert.False(File.Exists(f), f));
        Assert.All(stay, f => Assert.True(File.Exists(f), f));

        var checkedBefore = Old("7.jpg", Shot(png: false), minutes: 60); // from before the last look: not looked at again
        Assert.Equal(0, await Start());
        Assert.True(File.Exists(checkedBefore));
    }

    // The picture as the game's TGA: 32 bits, rows top down.
    static byte[] Tga(byte[] image)
    {
        var frame = new System.Windows.Media.Imaging.FormatConvertedBitmap(GridDecoder.Load(image)!, System.Windows.Media.PixelFormats.Bgra32, null, 0);
        int w = frame.PixelWidth, h = frame.PixelHeight;
        var px = new byte[w * h * 4];
        frame.CopyPixels(px, w * 4, 0);
        return [0, 0, 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, (byte)w, (byte)(w >> 8), (byte)h, (byte)(h >> 8), 32, 0x28, .. px];
    }

    // One written just before the app started (it was starting or restarting while the game took
    // the shot) is still read: otherwise its events would wait for the next /reload.
    [WindowsFact]
    public async Task A_fresh_data_shot_already_there_at_start_is_read()
    {
        var file = WriteShot("WoWScrnShot_120826_195958.png");
        using var channel = new ScreenshotChannel(game, () => "TOPLEFT", isRunning: () => true);
        var got = Collect(channel);
        channel.Start();
        Assert.True(await Within(TimeSpan.FromSeconds(4), () => !got.IsEmpty));
        Assert.Equal("level", Assert.Single(got).Kind);
        Assert.False(File.Exists(file));
    }

    [Fact]
    public async Task The_safety_poll_runs_only_while_the_game_does()
    {
        var running = true;
        using var channel = new ScreenshotChannel(game, () => "TOPLEFT", isRunning: () => running);
        channel.Start();
        Assert.True(await Within(TimeSpan.FromSeconds(3), () => channel.NextPoll == ScreenshotChannel.Slow), $"next poll: {channel.NextPoll}");

        running = false;
        channel.GamesChanged(); // GameWatcher: the game closed
        Assert.Null(channel.NextPoll);

        running = true;
        channel.GamesChanged(); // and started again
        Assert.Equal(ScreenshotChannel.Slow, channel.NextPoll);
    }

    [Fact]
    public async Task A_channel_started_with_the_game_closed_doesnt_poll()
    {
        using var channel = new ScreenshotChannel(game, () => "TOPLEFT", isRunning: () => false);
        channel.Start();
        await Task.Delay(300); // past the start-up look, which sets the timer
        Assert.Null(channel.NextPoll);
    }

    // The game makes the Screenshots folder on its first screenshot: until then there's nothing to
    // watch, so the poll runs every second, and goes slow once the watcher is there.
    [Fact]
    public async Task Until_the_folder_is_there_the_poll_runs_every_second()
    {
        Directory.Delete(Shots);
        using var channel = new ScreenshotChannel(game, () => "TOPLEFT", isRunning: () => true);
        channel.Start();
        Assert.True(await Within(TimeSpan.FromSeconds(3), () => channel.NextPoll == ScreenshotChannel.Fast), $"next poll: {channel.NextPoll}");

        Directory.CreateDirectory(Shots);
        Assert.True(await Within(TimeSpan.FromSeconds(4), () => channel.NextPoll == ScreenshotChannel.Slow), $"next poll: {channel.NextPoll}");
    }

    [Theory]
    [InlineData(true, false, false, 10)] // watching, nothing going on: the safety net only
    [InlineData(false, false, false, 1)] // no watcher (yet)
    [InlineData(true, true, false, 1)] // a picture still being written
    [InlineData(true, false, true, 1)] // the watcher just saw a picture
    public void Poll_interval(bool watching, bool waiting, bool justSaw, int seconds) =>
        Assert.Equal(TimeSpan.FromSeconds(seconds), ScreenshotChannel.PollEvery(watching, waiting, justSaw));

    // One listing gives only the pictures written since the last poll; old screenshots, other files
    // and folders are skipped without a call per file.
    [Fact]
    public void The_listing_has_only_new_pictures()
    {
        var now = DateTime.UtcNow;
        void Make(string name, DateTime written)
        {
            var file = Path.Combine(Shots, name);
            File.WriteAllBytes(file, [1]);
            File.SetLastWriteTimeUtc(file, written);
        }
        Make("old.jpg", now.AddMinutes(-10));
        Make("new.jpg", now);
        Make("new.JPEG", now);
        Make("new.png", now);
        Make("new.tga", now); // the addon's pictures
        Make("new.bmp", now);
        Make("notes.txt", now);
        Directory.CreateDirectory(Path.Combine(Shots, "folder.png"));

        var since = now.AddMinutes(-1);
        Assert.Equal(["new.JPEG", "new.jpg", "new.png", "new.tga"], ScreenshotChannel.Pictures(Shots, since).Select(p => Path.GetFileName(p.File)).Order(StringComparer.Ordinal));
        Assert.All(ScreenshotChannel.Pictures(Shots, since), p => Assert.True(p.Written >= since));
        Assert.Equal(5, ScreenshotChannel.Pictures(Shots, DateTime.MinValue).Count());
    }

    static async Task<bool> Within(TimeSpan time, Func<bool> done)
    {
        var until = DateTime.UtcNow + time;
        while (!done())
        {
            if (DateTime.UtcNow > until) return false;
            await Task.Delay(50);
        }
        return true;
    }
}
