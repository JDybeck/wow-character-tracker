using System.Xml.Linq;

namespace WoWCharacterTracker.Tests;

public class HighlightAfterNameTests
{
    [Theory]
    [InlineData("Looted ", "Felvine Seed", "looted ", "Felvine Seed")]
    [InlineData("Won a Mak'gora against ", "Grimtusk", "won a Mak'gora against ", "Grimtusk")]
    [InlineData("", "Died at level 40", "", "died at level 40")] // no verb: the subject starts the sentence
    public void Reads_after_a_name(string verb, string subject, string expectedVerb, string expectedSubject) =>
        Assert.Equal((expectedVerb, expectedSubject), HighlightText.AfterName(verb, subject));
}

public class SearchTests
{
    [Theory]
    [InlineData("zeb", "Zeb", "", 0)]                    // the name starts with it
    [InlineData("raket", "Ronnie Raket", "", 1)]         // a word in the name does
    [InlineData("nni", "Ronnie Raket", "", 2)]           // somewhere in the name
    [InlineData("paladin", "Zeb", "Paladin Human", 3)]   // only the extra words
    [InlineData("fagel", "Fågelmannen", "", 0)]          // accents don't count
    [InlineData("ZEB", "zeb", "", 0)]                    // nor case
    public void Scores_how_well_it_fits(string query, string name, string words, int expected) =>
        Assert.Equal(expected, Search.Score(query, name, words));

    [Fact]
    public void Every_word_has_to_be_found() =>
        Assert.Equal(3, Search.Score("human paladin", "Zeb", "Paladin Human EU"));

    [Theory]
    [InlineData("warrior")]
    [InlineData("zeb warrior")]
    [InlineData("")]
    [InlineData("   ")]
    public void No_match_is_null(string query) =>
        Assert.Null(Search.Score(query, "Zeb", "Paladin Human"));

    static readonly Flavor[] Games = [Flavors.Retail, Flavors.Forever];

    [Fact]
    public void Topics_open_pages_that_exist()
    {
        string[] pages = ["", "settings", "sharing", "data", "uninstall", "friends", "stats", "professions", "items", "followed"];
        var topics = Games.SelectMany(SearchTopic.For).ToList();
        Assert.All(topics, t => Assert.Contains(t.Page, pages));
        Assert.All(topics, t => Assert.Contains(t.Place, new[] { "", "discord", "stream", "moments", "friends" }));
        Assert.All(Games, g => Assert.Equal(SearchTopic.For(g).Count(), SearchTopic.For(g).Select(t => (t.Title, t.Where)).Distinct().Count()));
    }

    // What someone types, and the setting that comes first (as the search sorts them).
    [Theory]
    [InlineData("class colors", "class-colors")]
    [InlineData("theme", "look")]
    [InlineData("webhooks", "discord")]
    [InlineData("hide chat", "hide-chat")]
    [InlineData("weekly recap", "recap")]
    [InlineData("overlay colors", "stream-colors")]
    [InlineData("world map", "share-map")]
    [InlineData("animations", "animations")]
    [InlineData("mak'gora", "moment-makgora")]
    public void Finds_the_setting(string query, string spot) =>
        Assert.Equal(spot, SearchTopic.For(Flavors.Forever)
            .Select(t => (t.Spot, t.Title, Score: Search.Score(query, t.Title, t.Words)))
            .Where(t => t.Score is not null).OrderBy(t => t.Score).ThenBy(t => t.Title, StringComparer.CurrentCultureIgnoreCase)
            .First().Spot);

    [Fact]
    public void Settings_a_game_doesnt_have_arent_found()
    {
        Assert.DoesNotContain(SearchTopic.For(Flavors.Forever), t => t.Spot is "key-level" or "moment-keyrun");
        Assert.DoesNotContain(SearchTopic.For(Flavors.Retail), t => t.Spot is "name-in-posts" or "first-boss-kill");
    }

    static string? SpotOf(XElement e) => (string?)e.Attributes().FirstOrDefault(a => a.Name.LocalName == "Spot.Key");

    // A spot renamed on one side only would open the page and then do nothing.
    [Fact]
    public void Every_spot_is_in_the_search_and_on_a_page()
    {
        var onPages = AppXaml.All().SelectMany(f => f.Doc.Descendants()).Select(SpotOf).OfType<string>().Where(k => k[0] != '{').ToList();
        var asked = SearchTopic.All.Select(t => t.Spot).Where(s => s.Length > 0).ToList();
        Assert.Equal(asked.Order(StringComparer.Ordinal), onPages.Order(StringComparer.Ordinal));
    }

    // A new setting on these pages needs a ui:Spot.Key (its own, or one around it) and with that a SearchTopic.
    [Theory]
    [InlineData("SettingsPage")]
    [InlineData("SharingPage")]
    [InlineData("StreamPanel")]
    [InlineData("DataPage")]
    public void Every_setting_can_be_found(string page)
    {
        string[] settings = ["CheckBox", "RadioButton", "TextBox", "Slider", "ToggleButton", "ComboBox"];
        var missed = AppXaml.Load($"Views/{page}.xaml").Doc.Descendants()
            .Where(e => settings.Contains(e.Name.LocalName) && !e.Ancestors().Any(a => a.Name.LocalName is "UserControl.Resources"))
            .Where(e => !e.AncestorsAndSelf().Any(a => SpotOf(a) is not null))
            .Select(e => string.Join(" ", e.Attributes().Select(a => a.Value)));
        Assert.Empty(missed);
    }
}
