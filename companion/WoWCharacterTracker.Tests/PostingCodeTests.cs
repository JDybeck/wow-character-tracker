using System.Text;

namespace WoWCharacterTracker.Tests;

// Copy settings / Paste settings: every row of the Sharing table travels, and an older code leaves
// alone what it doesn't know.
public class PostingCodeTests
{
    // Fails when a new moment is added to the table and forgotten in the code.
    [Fact]
    public void Every_moment_in_the_table_travels_in_a_code()
    {
        foreach (var m in Moments.All)
            foreach (var on in new[] { true, false })
            {
                var (from, to) = (new FlavorSettings(), new FlavorSettings());
                m.SetPost(from, on);
                m.SetPost(to, !on);
                Assert.Null(PostingCode.Import(PostingCode.Export(from, Flavors.Forever), to).Problem);
                Assert.True(m.GetPost(to) == on, $"{m.Key} isn't in the settings code");
            }
    }

    [Fact]
    public void The_reputation_standing_travels_too()
    {
        var to = new FlavorSettings();
        PostingCode.Import(PostingCode.Export(new() { ReputationFrom = 6 }, Flavors.Forever), to);
        Assert.Equal(6, to.ReputationFrom);
    }

    // What 0.51.1 and older wrote: no achievements, reputations, satchel or deaths.
    [Fact]
    public void An_older_code_leaves_the_rows_it_does_not_know_alone()
    {
        var old = "WCT1:" + Convert.ToBase64String(Encoding.UTF8.GetBytes("""{"Game":"forever","PostLevels":true,"LevelSplit":30,"LevelEveryBefore":5,"LevelEveryAfter":1,"PostEpic":true}"""));
        var to = new FlavorSettings { PostAchievements = false, PostReputations = false, ReputationFrom = 6, PostWeekly = false, PostDied = true, PostPvpDied = true };
        Assert.Null(PostingCode.Import(old, to).Problem);
        Assert.True(to.PostEpic);
        Assert.False(to.PostAchievements || to.PostReputations || to.PostWeekly);
        Assert.True(to.PostDied && to.PostPvpDied);
        Assert.Equal(6, to.ReputationFrom);
    }
}
