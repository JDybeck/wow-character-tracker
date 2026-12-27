namespace WoWCharacterTracker.Tests;

// R7: the tracker's posting thread picks webhooks (Config.WebhooksFor) while the UI thread adds and
// removes webhooks and tags. Those lists are replaced, never changed in place, so a posting run
// never sees "Collection was modified" (which failed the sync until the next one).
public class PostingListsTests
{
    [Fact]
    public void Posting_reads_stable_lists_while_the_ui_changes_webhooks_and_tags()
    {
        var config = new Config();
        var first = new WebhookInfo { Id = "first", Name = "Guild", Tags = ["Main"] };
        config.AddWebhook(first);
        config.SetActive(Flavors.Retail, first, true);
        config.SetActive(Flavors.Forever, first, true);

        Exception? failed = null;
        var picks = 0;
        var stop = false;
        var poster = new Thread(() =>
        {
            try
            {
                while (!Volatile.Read(ref stop))
                {
                    config.WebhooksFor(Flavors.Retail, "Player-1-0000000A", "", false, "level");
                    config.WebhooksFor(Flavors.Forever, "Player-1-0000000A", "Hardcore", true);
                    config.ActiveWebhooks(Flavors.Retail);
                    picks++;
                }
            }
            catch (Exception ex) { failed = ex; }
        });
        poster.Start();

        var until = DateTime.UtcNow.AddSeconds(1);
        for (var i = 0; DateTime.UtcNow < until && Volatile.Read(ref failed) is null; i++)
        {
            var w = new WebhookInfo { Id = $"w{i}", Name = $"Webhook {i}", Tags = ["Main"] };
            config.AddWebhook(w);
            config.SetActive(Flavors.Retail, w, true);
            config.SetActive(Flavors.Forever, w, true);
            config.SetTag("Player-1-0000000A", "Main", true);
            config.SetTag("Player-1-0000000A", $"Tag {i}", true);
            config.SetTag("Player-1-0000000A", $"Tag {i}", false);
            config.SetActive(Flavors.Retail, w, false);
            config.RemoveWebhook(w);
        }
        Volatile.Write(ref stop, true);
        poster.Join();

        Assert.Null(failed);
        Assert.True(picks > 0);
        Assert.Equal(["Guild"], config.WebhooksFor(Flavors.Retail, "Player-1-0000000A", "", false).Select(w => w.Name));
    }

    // A list the posting thread already holds stays as it was; the change is a new list.
    [Fact]
    public void Changes_replace_the_lists_instead_of_changing_them()
    {
        var config = new Config();
        var a = new WebhookInfo { Id = "a", Name = "A", Tags = ["Main"], Moments = ["level"] };
        config.AddWebhook(a);
        config.SetActive(Flavors.Retail, a, true);
        config.SetTag("Player-1-0000000A", "Main", true);

        var hooks = config.Webhooks;
        var active = config.For(Flavors.Retail).ActiveWebhookIds!;
        var tags = config.CharacterTags;
        var charTags = config.TagsOf("Player-1-0000000A");
        var hookTags = a.Tags;

        var b = new WebhookInfo { Id = "b", Name = "B" };
        config.AddWebhook(b);
        config.SetActive(Flavors.Retail, b, true);
        config.SetTag("Player-1-0000000A", "Alts", true);
        config.Tags.AddRange(["Main", "Alts"]);
        config.DeleteTag("Main");

        Assert.Equal(["A"], hooks.Select(w => w.Name));
        Assert.Equal(["a"], active);
        Assert.Equal(["Main"], charTags);
        Assert.Single(tags);
        Assert.Equal(["Main"], hookTags!);

        Assert.Equal(["A", "B"], config.Webhooks.Select(w => w.Name));
        Assert.Equal(["b"], config.For(Flavors.Retail).ActiveWebhookIds!); // A posted by the deleted tag alone
        Assert.Equal(["Alts"], config.TagsOf("Player-1-0000000A"));
        Assert.Equal(["Alts"], config.Tags);
        Assert.Empty(a.Tags!);
    }

    // With its last tag gone a webhook would post for every character, so it's turned off. One with another
    // tag, or none from the start, stays on.
    [Fact]
    public void Deleting_a_webhooks_only_tag_turns_it_off()
    {
        var config = new Config();
        var only = new WebhookInfo { Id = "a", Name = "Alts only", Tags = ["Alts"] };
        var both = new WebhookInfo { Id = "b", Name = "Both", Tags = ["Alts", "Main"] };
        var all = new WebhookInfo { Id = "c", Name = "All" };
        foreach (var w in new[] { only, both, all })
        {
            config.AddWebhook(w);
            config.SetActive(Flavors.Retail, w, true);
        }

        Assert.Equal(["Alts only"], config.OnlyBy("Alts").Select(w => w.Name));
        Assert.Equal(["Alts only"], config.DeleteTag("Alts"));
        Assert.Equal(["Both", "All"], config.ActiveWebhooks(Flavors.Retail).Select(w => w.Name));
        Assert.EndsWith("Alts only has no other tag, so it's turned off.", Format.DeleteTagQuestion("Alts", [], ["Alts only"], ["Alts only"]));
    }

    // Same results as the old in-place edits: the clicked one goes last, an emptied character goes.
    [Fact]
    public void Tag_and_webhook_edits_keep_their_meaning()
    {
        var config = new Config();
        config.SetTag("Player-1-0000000A", "Main", true);
        config.SetTag("Player-1-0000000A", "Alts", true);
        config.SetTag("Player-1-0000000A", "Main", true);
        Assert.Equal(["Alts", "Main"], config.TagsOf("Player-1-0000000A"));
        config.SetTag("Player-1-0000000A", "Alts", false);
        config.SetTag("Player-1-0000000A", "Main", false);
        Assert.False(config.CharacterTags.ContainsKey("Player-1-0000000A"));

        config.SetTag("Player-1-0000000B", "Main", true);
        config.ForgetTags("Player-1-0000000B");
        Assert.Empty(config.CharacterTags);

        var a = new WebhookInfo { Id = "a", Name = "A" };
        var b = new WebhookInfo { Id = "b", Name = "B" };
        config.AddWebhook(a);
        config.AddWebhook(b);
        Assert.Equal(["A"], config.ActiveWebhooks(Flavors.Retail).Select(w => w.Name)); // never chosen: the first
        config.SetActive(Flavors.Retail, b, true);
        config.SetActive(Flavors.Forever, b, true);
        config.RemoveWebhook(b);
        Assert.Equal(["a"], config.For(Flavors.Retail).ActiveWebhookIds!);
        Assert.Equal(["a"], config.For(Flavors.Forever).ActiveWebhookIds!); // the first was on by itself there
        Assert.Equal(["A"], config.Webhooks.Select(w => w.Name));
    }

    // The x on a tag in use asks first and names who has it.
    [Fact]
    public void Deleting_a_tag_in_use_names_its_characters_and_webhooks()
    {
        Assert.Equal("Delete the tag \"Main\"? It's on Alpha. It's taken off all of them.",
            Format.DeleteTagQuestion("Main", ["Alpha"], []));
        Assert.Equal("Delete the tag \"Main\"? It's on 3 characters: Alpha, Beta and Gamma. The webhook Guild posts by it. It's taken off all of them.",
            Format.DeleteTagQuestion("Main", ["Alpha", "Beta", "Gamma"], ["Guild"]));
        Assert.Equal("Delete the tag \"Main\"? The webhooks Guild and Raid post by it. It's taken off all of them.",
            Format.DeleteTagQuestion("Main", [], ["Guild", "Raid"]));
        Assert.Equal("A, B, C, D, E, F and 2 more", Format.AndList(["A", "B", "C", "D", "E", "F", "G", "H"]));
    }
}
