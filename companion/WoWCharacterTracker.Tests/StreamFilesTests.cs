using System.Text;
using WoWCharacterTracker.Infrastructure;
using WoWCharacterTracker.Services.Streaming;

namespace WoWCharacterTracker.Tests;

// The stream text files OBS reads: only the ones whose text changed are rewritten (OBS redraws a
// source each time its file changes).
public class StreamFilesTests
{
    // In this PC's own time zone, as the app's DateTimeOffset.Now is (a UTC+0 clock breaks on Swedish time).
    static readonly DateTimeOffset Now = new(2026, 10, 18, 20, 0, 0, TimeZoneInfo.Local.GetUtcOffset(new DateTime(2026, 10, 18)));
    static readonly StreamCharacter CharacterA = new("P-1", "Character A", "Forever", 22, "Paladin", "#F48CBA", "Dwarf", "Realm A",
        "Zone A", "1d 6h", "21", Now.ToUnixTimeSeconds());

    static string Text(string path)
    {
        var bytes = File.ReadAllBytes(path);
        Assert.Equal(Encoding.UTF8.GetPreamble(), bytes[..3]); // with a BOM, so OBS reads names with accents right
        return Encoding.UTF8.GetString(bytes[3..]);
    }

    [Fact]
    public void Only_changed_files_are_rewritten()
    {
        Directory.CreateDirectory(ConfigStore.Dir); // the writer never makes the data folder itself
        var s = StreamSnapshot.Build(CharacterA, [], Now);
        StreamFiles.Write(s);
        StreamFiles.Flush();
        var old = DateTime.UtcNow.AddHours(-1);
        foreach (var (file, _) in StreamFiles.Contents(s)) File.SetLastWriteTimeUtc(Path.Combine(StreamFiles.Dir, file), old);

        StreamFiles.Write(s with { Zone = "Zone B" });
        StreamFiles.Flush();

        var rewritten = StreamFiles.Contents(s).Select(f => f.File)
            .Where(f => File.GetLastWriteTimeUtc(Path.Combine(StreamFiles.Dir, f)) != old).ToList();
        Assert.Equal(["zone.txt"], rewritten);
        Assert.Equal("Zone B", Text(Path.Combine(StreamFiles.Dir, "zone.txt")));
    }

    // A writer into a fresh folder under a fresh "data folder", counting each file it writes.
    sealed class Folder : IDisposable
    {
        readonly DirectoryInfo root = Directory.CreateTempSubdirectory("wct-stream-");
        public string Dir => Path.Combine(root.FullName, "stream");
        public readonly List<(string File, string Text)> Writes = [];
        public Action<string, byte[]> Write(Action? before = null) => (path, bytes) =>
        {
            before?.Invoke();
            lock (Writes) Writes.Add((Path.GetFileName(path), Encoding.UTF8.GetString(bytes[3..])));
            Files.WriteAtomic(path, bytes);
        };
        public void Dispose() => root.Delete(recursive: true);
    }

    [Fact]
    public void The_writer_writes_only_what_changed_and_a_deleted_file_again()
    {
        using var folder = new Folder();
        var writer = new StreamFileWriter(folder.Dir, folder.Write());
        writer.Enqueue([("a.txt", "one"), ("b.txt", "two")]);
        writer.Flush(TimeSpan.FromSeconds(10));
        writer.Enqueue([("a.txt", "one"), ("b.txt", "three")]);
        writer.Flush(TimeSpan.FromSeconds(10));
        Assert.Equal([("a.txt", "one"), ("b.txt", "two"), ("b.txt", "three")], folder.Writes);

        File.Delete(Path.Combine(folder.Dir, "a.txt"));
        writer.Enqueue([("a.txt", "one"), ("b.txt", "three")]);
        writer.Flush(TimeSpan.FromSeconds(10));
        Assert.Equal(("a.txt", "one"), folder.Writes[^1]);
        Assert.Equal(4, folder.Writes.Count);
        Assert.Equal("one", Text(Path.Combine(folder.Dir, "a.txt")));
    }

    // Texts that come in while a write is under way replace each other: only the newest is written.
    [Fact]
    public void The_newest_text_wins_while_a_write_is_under_way()
    {
        using var folder = new Folder();
        using var started = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var writer = new StreamFileWriter(folder.Dir, folder.Write(() => { started.Set(); release.Wait(TimeSpan.FromSeconds(10)); }));

        writer.Enqueue([("zone.txt", "Zone A")]);
        Assert.True(started.Wait(TimeSpan.FromSeconds(10)));
        writer.Enqueue([("zone.txt", "Zone B")]);
        writer.Enqueue([("zone.txt", "Zone C")]);
        release.Set();
        writer.Flush(TimeSpan.FromSeconds(10));

        Assert.Equal([("zone.txt", "Zone A"), ("zone.txt", "Zone C")], folder.Writes);
        Assert.Equal("Zone C", Text(Path.Combine(folder.Dir, "zone.txt")));
    }

    // Refreshes from several threads at once: each file ends with the last text handed over for it.
    [Fact]
    public void The_last_writer_wins_when_updates_race()
    {
        using var folder = new Folder();
        var writer = new StreamFileWriter(folder.Dir, folder.Write());
        Parallel.For(0, 8, t =>
        {
            for (var i = 0; i <= 200; i++) writer.Enqueue([($"{t}.txt", $"{t}:{i}"), ("shared.txt", "same")]);
        });
        writer.Enqueue([("shared.txt", "last")]);
        writer.Flush(TimeSpan.FromSeconds(10));

        for (var t = 0; t < 8; t++) Assert.Equal($"{t}:200", Text(Path.Combine(folder.Dir, $"{t}.txt")));
        Assert.Equal("last", Text(Path.Combine(folder.Dir, "shared.txt")));
        Assert.True(folder.Writes.Count(w => w == ("shared.txt", "same")) <= 1); // unchanged text: at most once, never again
    }

    // After Uninstall removed the data folder, a refresh still waiting mustn't bring it back.
    [Fact]
    public void The_writer_never_makes_the_data_folder()
    {
        using var folder = new Folder();
        var dir = Path.Combine(folder.Dir, "gone", "stream");
        var writer = new StreamFileWriter(dir, folder.Write());
        writer.Enqueue([("zone.txt", "Zone A")]);
        writer.Flush(TimeSpan.FromSeconds(10));
        Assert.Empty(folder.Writes);
        Assert.False(Directory.Exists(Path.GetDirectoryName(dir)));
    }
}
