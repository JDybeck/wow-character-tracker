using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace WoWCharacterTracker.Services;

// Which WoW clients are running, for everything that asks (GameWatcher, Wow.IsRunning for the
// trackers and the Screenshots channel). One look at the process list is shared for a few seconds.
// The look is a Toolhelp32 snapshot that only compares exe names: Process.GetProcesses() built a
// Process object plus info on every thread of the system each time, all day long with the app in
// the tray (six lookups per name every 3 seconds once kept it at ~2% CPU with no game open).
// Only the names someone asked about are kept, so a look costs no allocations once they're known.
static partial class GameProcesses
{
    // Every client's exe (Retail, Classic, Forever, betas and PTRs).
    public static readonly string[] Clients = ["Wow", "WowB", "WowT", "WowClassic", "WowClassicB", "WowClassicT"];

    static readonly TimeSpan MaxAge = TimeSpan.FromSeconds(3); // GameWatcher's tick
    static readonly object Lock = new();
    // Exe name (without ".exe", any letter case) -> ids of its processes at the last look. Holds the
    // clients and every other name asked about since; refilled in place by each look.
    static readonly Dictionary<string, List<int>> running = new(StringComparer.OrdinalIgnoreCase);
    static readonly Dictionary<string, List<int>>.AlternateLookup<ReadOnlySpan<char>> byName = running.GetAlternateLookup<ReadOnlySpan<char>>();
    static readonly Dictionary<int, string?> folders = []; // process id -> its exe's folder (null: Windows won't say)
    static readonly List<int> gone = [];
    static DateTime takenAt = DateTime.MinValue;

    static GameProcesses()
    {
        foreach (var name in Clients) running[name] = [];
    }

    public static bool AnyClient()
    {
        lock (Lock)
        {
            Refresh();
            foreach (var name in Clients)
                if (running[name].Count > 0) return true;
            return false;
        }
    }

    // The ids of every running client, sorted, into ids (emptied first). GameWatcher compares these
    // between ticks, so a second game (or Retail next to Forever, both Wow.exe) counts as a change.
    public static void ClientIds(List<int> ids)
    {
        ids.Clear();
        lock (Lock)
        {
            Refresh();
            foreach (var name in Clients) ids.AddRange(running[name]);
        }
        ids.Sort();
    }

    // name: the exe's name without ".exe", any letter case.
    public static bool IsRunning(string name)
    {
        lock (Lock) return IdsOf(name).Count > 0;
    }

    // Whether name runs from folder. Retail and Forever both run Wow.exe, so the name alone can't
    // tell the games apart. A process whose path Windows won't give counts as running there.
    public static bool IsRunningFrom(string name, string folder)
    {
        var want = Path.GetFullPath(folder).TrimEnd('\\', '/');
        lock (Lock)
        {
            foreach (var id in IdsOf(name))
                if (FolderOf(id) is not { } dir || dir.Equals(want, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }
    }

    // A name not asked about before is kept from now on, and looked for at once.
    static List<int> IdsOf(string name)
    {
        if (!running.TryGetValue(name, out var ids))
        {
            running[name] = ids = [];
            takenAt = DateTime.MinValue;
        }
        Refresh();
        return ids;
    }

    static void Refresh()
    {
        if (DateTime.UtcNow - takenAt <= MaxAge) return;
        takenAt = DateTime.UtcNow;
        if (!OperatingSystem.IsWindows()) return; // the tests also run on Linux: no game runs there

        using var snapshot = CreateToolhelp32Snapshot(SnapProcess, 0);
        // Rare (out of memory); the last look stays, so a game doesn't seem to close and open again.
        if (snapshot.IsInvalid) return;
        foreach (var ids in running.Values) ids.Clear();
        var entry = new ProcessEntry { Size = (uint)Unsafe.SizeOf<ProcessEntry>() };
        for (var more = Process32First(snapshot, ref entry); more; more = Process32Next(snapshot, ref entry))
            if (byName.TryGetValue(ExeName(ref entry), out var ids)) ids.Add((int)entry.ProcessId);

        // Folders of processes that ended go with them (ids get reused).
        if (folders.Count == 0) return;
        foreach (var id in folders.Keys)
            if (!Alive(id)) gone.Add(id);
        foreach (var id in gone) folders.Remove(id);
        gone.Clear();
    }

    static bool Alive(int id)
    {
        foreach (var ids in running.Values)
            if (ids.Contains(id)) return true;
        return false;
    }

    // The exe's file name without ".exe", as Process.ProcessName gives it.
    static ReadOnlySpan<char> ExeName(ref ProcessEntry entry)
    {
        ReadOnlySpan<char> name = MemoryMarshal.Cast<ushort, char>((ReadOnlySpan<ushort>)entry.ExeFile);
        var end = name.IndexOf('\0');
        if (end >= 0) name = name[..end];
        return name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;
    }

    // Asked only for the processes someone checks, once per process.
    static string? FolderOf(int id)
    {
        if (folders.TryGetValue(id, out var known)) return known;
        string? dir = null;
        try
        {
            using var p = Process.GetProcessById(id);
            dir = Path.GetDirectoryName(p.MainModule?.FileName)?.TrimEnd('\\', '/');
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or ArgumentException or NotSupportedException) { }
        folders[id] = dir;
        return dir;
    }

    const uint SnapProcess = 0x2; // TH32CS_SNAPPROCESS: the process list only, no threads or modules

    // PROCESSENTRY32W. Blittable (the name as UTF-16 code units), so nothing is copied or allocated per process.
    [StructLayout(LayoutKind.Sequential)]
    struct ProcessEntry
    {
        public uint Size;
        public uint Usage;
        public uint ProcessId;
        public nuint DefaultHeapId;
        public uint ModuleId;
        public uint Threads;
        public uint ParentProcessId;
        public int PriorityClassBase;
        public uint Flags;
        public ExeFileName ExeFile;
    }

    [InlineArray(260)] // MAX_PATH
    struct ExeFileName
    {
        ushort first;
    }

    sealed class SnapshotHandle() : SafeHandleZeroOrMinusOneIsInvalid(ownsHandle: true)
    {
        protected override bool ReleaseHandle() => CloseHandle(handle);
    }

    [LibraryImport("kernel32.dll")]
    private static partial SnapshotHandle CreateToolhelp32Snapshot(uint flags, uint processId);

    [LibraryImport("kernel32.dll", EntryPoint = "Process32FirstW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool Process32First(SnapshotHandle snapshot, ref ProcessEntry entry);

    [LibraryImport("kernel32.dll", EntryPoint = "Process32NextW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool Process32Next(SnapshotHandle snapshot, ref ProcessEntry entry);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(nint handle);
}
