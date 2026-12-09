namespace WoWCharacterTracker.Tests;

// A test that needs Windows itself (its process list, WIC imaging): skipped elsewhere, so a run in a
// Linux container shows it as skipped instead of failed.
public sealed class WindowsFactAttribute : FactAttribute
{
    public WindowsFactAttribute()
    {
        if (!OperatingSystem.IsWindows()) Skip = "Needs Windows";
    }
}
