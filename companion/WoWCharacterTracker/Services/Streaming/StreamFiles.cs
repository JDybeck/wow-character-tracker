using System.Text;

namespace WoWCharacterTracker.Services.Streaming;

// Text files for OBS / Streamlabs Text sources ("Read from file"), one value per file, in
// <data dir>\stream (inside the app's folder, so Uninstall removes them). A file is only rewritten
// when its text changes, so the stream software doesn't redraw for nothing.
static class StreamFiles
{
    public static string Dir => Path.Combine(ConfigStore.Dir, "stream");

    // File name -> what it holds, for the snapshot.
    public static IReadOnlyList<(string File, string Text)> Contents(StreamSnapshot s) =>
    [
        ("character.txt", s.Character),
        ("character_line.txt", s.CharacterLine),
        ("level.txt", s.HasCharacter ? s.Level.ToString() : ""),
        ("last_level.txt", s.LastLevel),
        ("levels.txt", string.Join(Environment.NewLine, s.Levels.Select(l => $"Level {l.Level}: {l.Took}"))),
        ("today.txt", s.HasCharacter ? s.Today : ""),
        ("highlights.txt", string.Join(Environment.NewLine, s.Highlights.Take(StreamSnapshot.HighlightsShown).Select(h => h.Text))),
        ("zone.txt", s.Zone),
        ("played.txt", s.Played),
        ("item_level.txt", s.ItemLevel),
        ("duels.txt", s.Duels?.ToString() ?? ""),
        ("makgora.txt", s.Makgora?.ToString() ?? ""),
        ("battlegrounds.txt", s.Battlegrounds?.ToString() ?? ""),
    ];

    // UTF-8 with a BOM: OBS reads it right, names like Fågelmannen included.
    static readonly UTF8Encoding WithBom = new(encoderShouldEmitUTF8Identifier: true);

    internal static byte[] Bytes(string text) => [.. WithBom.GetPreamble(), .. WithBom.GetBytes(text)];

    static readonly StreamFileWriter Writer = new(Dir);

    // Called on every refresh while the overlay is on (each live event). The texts are made here, which
    // is cheap; the disk work (13 checks and an fsync'd write per changed file) goes to the writer, so
    // a slow disk or OBS holding a file never makes the app window stutter.
    public static void Write(StreamSnapshot s) => Writer.Enqueue(Contents(s));

    // Waits (a short while at most) until what was handed over is on disk: on quit, and in tests.
    public static void Flush() => Writer.Flush(TimeSpan.FromSeconds(2));
}

// Writes the stream text files on a pool thread, one batch at a time. A file's newest text wins: texts
// that come in while a batch is being written replace each other, and only the last one is written.
// Kept small and local to the stream files; it can fold into a shared background writer later.
sealed class StreamFileWriter(string dir, Action<string, byte[]>? write = null)
{
    // Whole or not at all, so OBS never reads a half-written file.
    readonly Action<string, byte[]> writeFile = write ?? Files.WriteAtomic;
    readonly object gate = new();
    readonly Dictionary<string, string> pending = []; // under gate: file -> newest text not yet written
    Task draining = Task.CompletedTask;                // under gate
    bool running;                                      // under gate: a Drain is going

    // What each file was last written with, so an unchanged one isn't rewritten. Only Drain touches
    // it, and only one Drain runs at a time (running), so it needs no lock of its own.
    readonly Dictionary<string, string> written = [];

    public void Enqueue(IEnumerable<(string File, string Text)> contents)
    {
        lock (gate)
        {
            foreach (var (file, text) in contents) pending[file] = text;
            if (running) return; // the Drain going now picks these up before it stops
            running = true;
            draining = Task.Run(Drain);
        }
    }

    public void Flush(TimeSpan timeout)
    {
        Task task;
        lock (gate) task = draining;
        task.Wait(timeout);
    }

    void Drain()
    {
        while (true)
        {
            List<KeyValuePair<string, string>> batch;
            lock (gate)
            {
                if (pending.Count == 0) { running = false; return; }
                batch = [.. pending];
                pending.Clear();
            }
            // Never makes the data folder itself: after Uninstall removed it, a refresh that was still
            // waiting mustn't bring it back.
            if (Path.GetDirectoryName(dir) is { } root && !Directory.Exists(root)) continue;
            try
            {
                Directory.CreateDirectory(dir);
                foreach (var (file, text) in batch)
                {
                    var path = Path.Combine(dir, file);
                    // Checked on disk too: a file deleted by hand comes back at the next refresh.
                    if (written.GetValueOrDefault(file) == text && File.Exists(path)) continue;
                    writeFile(path, StreamFiles.Bytes(text));
                    written[file] = text;
                }
            }
            catch (Exception ex)
            {
                // Any failure, not only disk ones: on a pool thread an escaping one would leave the
                // writer stuck as running. The files not written stay unknown in written, so the next
                // refresh tries them again.
                Log.Warn("Couldn't write the stream text files: " + ex.Message);
            }
        }
    }
}
