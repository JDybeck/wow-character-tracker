using System.Diagnostics;

namespace WoWCharacterTracker.Services;

// Whether this PC has the .NET 10 Desktop Runtime, which the small exe (WoWCharacterTracker-small.exe)
// needs. Asks `dotnet --list-runtimes` like a person would, and if dotnet isn't on the PATH, looks in
// the folder the runtime installs to (where the small exe itself looks for it).
static class DotNetRuntime
{
    const string Name = "Microsoft.WindowsDesktop.App";

    // The newest installed 10.x Desktop Runtime ("10.0.15"), or null when there's none.
    public static async Task<string?> FindDesktop10Async()
    {
        var versions = new List<Version>();
        foreach (var line in await ListRuntimesAsync()) versions.AddRange(Parse(line));
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "dotnet", "shared", Name);
        try
        {
            if (Directory.Exists(folder))
                foreach (var dir in Directory.GetDirectories(folder))
                    if (Version.TryParse(Path.GetFileName(dir).Split('-')[0], out var v)) versions.Add(v);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return versions.Where(v => v.Major == 10).Max()?.ToString();
    }

    // "Microsoft.WindowsDesktop.App 10.0.15 [C:\Program Files\dotnet\shared\Microsoft.WindowsDesktop.App]"
    internal static IEnumerable<Version> Parse(string line)
    {
        var parts = line.Trim().Split(' ', 3);
        if (parts.Length >= 2 && parts[0] == Name && Version.TryParse(parts[1].Split('-')[0], out var v)) yield return v;
    }

    static async Task<string[]> ListRuntimesAsync()
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo("dotnet", "--list-runtimes")
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
            });
            if (p is null) return [];
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            var output = await p.StandardOutput.ReadToEndAsync(cts.Token);
            await p.WaitForExitAsync(cts.Token);
            return output.Split('\n');
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or OperationCanceledException)
        {
            return []; // no dotnet on the PATH
        }
    }
}
