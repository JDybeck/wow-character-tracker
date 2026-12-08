using System.Text;
using WoWCharacterTracker.Services.Streaming;

namespace WoWCharacterTracker.Tests;

// The stream text files OBS reads: only the ones whose text changed are rewritten (OBS redraws a
// source each time its file changes).
public class StreamFilesTests
{
    static readonly DateTimeOffset Now = new(2026, 10, 18, 20, 0, 0, TimeSpan.Zero);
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
        var s = StreamSnapshot.Build(CharacterA, [], Now);
        StreamFiles.Write(s);
        var old = DateTime.UtcNow.AddHours(-1);
        foreach (var (file, _) in StreamFiles.Contents(s)) File.SetLastWriteTimeUtc(Path.Combine(StreamFiles.Dir, file), old);

        StreamFiles.Write(s with { Zone = "Zone B" });

        var rewritten = StreamFiles.Contents(s).Select(f => f.File)
            .Where(f => File.GetLastWriteTimeUtc(Path.Combine(StreamFiles.Dir, f)) != old).ToList();
        Assert.Equal(["zone.txt"], rewritten);
        Assert.Equal("Zone B", Text(Path.Combine(StreamFiles.Dir, "zone.txt")));
    }
}
