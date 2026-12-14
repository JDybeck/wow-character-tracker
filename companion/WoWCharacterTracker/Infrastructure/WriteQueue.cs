namespace WoWCharacterTracker.Infrastructure;

// Writes files in the background, so a click never waits for the disk (each write is flushed to the
// disk, which takes a few ms on an SSD and up to hundreds of ms on a busy HDD or while WoW loads).
// - A file waiting to be written keeps only its newest content: twenty quick clicks make a write or two.
// - Files are written one at a time, in the order they were first queued, so the same file is never
//   written twice at once and a newer copy is never overwritten by an older one.
// - Flush waits until everything queued so far is on disk (quitting, updating, uninstalling).
// - It never makes a folder: a file whose folder is gone (the data folder after Uninstall removed it,
//   an addon that was removed) is dropped, so nothing comes back after it was deleted.
// write: how a file is written, Files.WriteAtomic (tests slow it down).
sealed class WriteQueue(Action<string, byte[]>? write = null)
{
    readonly Action<string, byte[]> write = write ?? Files.WriteAtomic;

    sealed record Job(string Path, byte[] Bytes, bool OnlyIfChanged, Action<Exception>? Failed);

    readonly object gate = new();
    readonly Queue<string> order = new();
    readonly Dictionary<string, Job> waiting = new(StringComparer.OrdinalIgnoreCase);
    bool scheduled; // a pool thread has been asked to write
    bool draining;  // a thread (that one, or Flush's) is writing right now

    // onlyIfChanged: left alone when the file already has these bytes (the game would see a newer
    // Settings.lua and nothing else would change). failed: told when it couldn't be written after a
    // few tries; on the writer's thread.
    public void Write(string path, byte[] bytes, bool onlyIfChanged = false, Action<Exception>? failed = null)
    {
        lock (gate)
        {
            if (!waiting.ContainsKey(path)) order.Enqueue(path);
            waiting[path] = new Job(path, bytes, onlyIfChanged, failed);
            if (scheduled) return;
            scheduled = true;
        }
        ThreadPool.UnsafeQueueUserWorkItem(_ => Drain(), null);
    }

    // Blocks until every file queued before it is written (or dropped). Writes them on the calling
    // thread when the background writer hasn't started yet, so a busy thread pool can't hold up a quit.
    public void Flush()
    {
        Drain();
        lock (gate)
            while (draining) Monitor.Wait(gate);
    }

    void Drain()
    {
        lock (gate)
        {
            if (draining) return; // the other thread writes what's queued, this one included
            draining = true;
        }
        while (true)
        {
            Job job;
            lock (gate)
            {
                if (order.Count == 0)
                {
                    draining = false;
                    scheduled = false;
                    Monitor.PulseAll(gate);
                    return;
                }
                job = waiting[order.Dequeue()];
                waiting.Remove(job.Path);
            }
            WriteNow(job);
        }
    }

    // A file another program has open for a moment (a virus scanner checking files just copied, a
    // backup, the game reading Settings.lua) gets four more tries, about 3 s in all, before it's given up on.
    void WriteNow(Job job)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                if (!Directory.Exists(Path.GetDirectoryName(job.Path))) return;
                if (job.OnlyIfChanged && File.Exists(job.Path) && File.ReadAllBytes(job.Path).AsSpan().SequenceEqual(job.Bytes)) return;
                write(job.Path, job.Bytes);
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && attempt < 5)
            {
                Thread.Sleep(200 * attempt);
            }
            catch (Exception ex)
            {
                // Everything else is reported too: an exception left on a pool thread would end the app.
                try { job.Failed?.Invoke(ex); } catch (Exception) { }
                return;
            }
        }
    }
}
