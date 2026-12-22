using WoWCharacterTracker.Infrastructure;

namespace WoWCharacterTracker.Tests;

public class MemoryCleanupTests
{
    const long MB = 1_000_000;

    [Theory]
    [InlineData(200, 0, 60, true)]   // a busy moment is over
    [InlineData(200, 20, 5, false)]  // still busy
    [InlineData(200, 20, 16, true)]  // busy for a long time
    [InlineData(5, 0, 60, false)]    // nothing worth giving back
    [InlineData(200, 0, 1, false)]   // cleaned a minute ago
    public void Cleans_up_once_a_busy_moment_is_over(long sinceCleanup, long sinceLook, int minutesAgo, bool due) =>
        Assert.Equal(due, MemoryCleanup.IsDue(sinceCleanup * MB, sinceLook * MB, TimeSpan.FromMinutes(minutesAgo), first: false));

    [Fact]
    public void The_first_cleanup_waits_only_for_the_start_to_settle()
    {
        Assert.False(MemoryCleanup.IsDue(200 * MB, 20 * MB, TimeSpan.FromMinutes(1), first: true));
        Assert.True(MemoryCleanup.IsDue(200 * MB, 0, TimeSpan.FromMinutes(1), first: true));
        Assert.True(MemoryCleanup.IsDue(200 * MB, 20 * MB, TimeSpan.FromMinutes(16), first: true)); // it never settled
    }
}
