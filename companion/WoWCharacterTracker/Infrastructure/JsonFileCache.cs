using System.Diagnostics.CodeAnalysis;
using System.Text.Json;

namespace WoWCharacterTracker.Infrastructure;

// Answers from the web kept in a JSON file in the data folder (Wowhead tooltips, Raider.IO renders),
// so each thing is only asked for once. The file is read the first time it's needed and written
// (Files.WriteAtomic) once changes go quiet for a couple of seconds, not once per entry: a bank full
// of new items is hundreds of entries. Safe to use from any thread.
// onLoad: tidies each entry read from the file (Wowhead drops text it makes again from the HTML).
sealed class JsonFileCache<T>(string fileName, JsonSerializerOptions? json = null, Func<T, T>? onLoad = null)
{
    static readonly TimeSpan Quiet = TimeSpan.FromSeconds(2);
    readonly object gate = new();
    Dictionary<string, T>? entries;
    int version;

    public bool TryGet(string key, [MaybeNullWhen(false)] out T value)
    {
        lock (gate) return Entries().TryGetValue(key, out value);
    }

    public void Set(string key, T value)
    {
        lock (gate) Entries()[key] = value;
        SaveSoon();
    }

    // Forgets every entry and removes the file (the Data page's Clear caches).
    public void Clear()
    {
        lock (gate)
        {
            entries = [];
            Interlocked.Increment(ref version); // a save waiting to run skips
            Files.TryDelete(FilePath);
        }
    }

    public string FilePath => Path.Combine(ConfigStore.Dir, fileName);

    // The file's text for these entries, and back (kept public for the tests of each cache's format).
    public string Serialize(Dictionary<string, T> cache) => JsonSerializer.Serialize(cache, json);

    public Dictionary<string, T> Deserialize(string text) => Tidied(JsonSerializer.Deserialize<Dictionary<string, T>>(text, json));

    Dictionary<string, T> Tidied(Dictionary<string, T>? read)
    {
        if (read is null) return [];
        if (onLoad is not null) foreach (var key in read.Keys) read[key] = onLoad(read[key]);
        return read;
    }

    // Straight from the file and back as bytes, not through one string of the whole file: Wowhead's is
    // some 8 MB, twice that as a string, and each such block stays in memory for a good while.
    Dictionary<string, T> Load()
    {
        using var file = File.OpenRead(FilePath);
        return Tidied(JsonSerializer.Deserialize<Dictionary<string, T>>(file, json));
    }

    // Called under the lock.
    Dictionary<string, T> Entries()
    {
        if (entries is not null) return entries;
        try { entries = File.Exists(FilePath) ? Load() : []; }
        catch (Exception) { entries = []; } // a broken file just means asking again
        return entries;
    }

    async void SaveSoon()
    {
        var mine = Interlocked.Increment(ref version);
        await Task.Delay(Quiet);
        if (mine != Volatile.Read(ref version)) return;
        lock (gate)
        {
            try { Files.WriteAtomic(FilePath, JsonSerializer.SerializeToUtf8Bytes(entries!, json)); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }
}
