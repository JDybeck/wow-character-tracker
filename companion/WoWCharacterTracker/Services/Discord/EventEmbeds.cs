namespace WoWCharacterTracker.Services.Discord;

// What each kind of event looks like in Discord: title, text, color, links. The level-up text is
// the owner's format; max level and legendary loot get extra flair.
sealed class EventEmbeds(Flavor flavor)
{
    public string ItemUrl(int itemId) => WowheadUrl("item", itemId);
    string WowheadUrl(string type, int id) => $"https://www.wowhead.com/{flavor.WowheadPath}{type}={id}";

    // What Wowhead knows an event's item by: loot's item, a mount's item or (learned without one) its
    // spell. Null when there's none. The post's picture and links both use it.
    public static (string Type, int Id)? WowheadThing(Entry e) => e.Kind switch
    {
        "loot" or "mount" or "weekly" when e.ItemId > 0 => ("item", e.ItemId),
        "mount" when e.SpellId > 0 => ("spell", e.SpellId),
        _ => null,
    };

    string? ThingUrl(Entry e) => WowheadThing(e) is { } t ? WowheadUrl(t.Type, t.Id) : null;

    // itemPicture: the post shows the item's (or mount's) tooltip as a picture, so the text leaves out the item line.
    public Dictionary<string, object> Build(Entry e, bool isTest, bool itemPicture = false)
    {
        var (title, lines) = e.Kind switch
        {
            "boss" => BossText(e),
            "keyrun" => KeyRunText(e),
            "run" => RunText(e),
            "loot" when e.Quality >= 5 => LegendaryText(e),
            "loot" => LootText(e, itemPicture),
            "mount" => MountText(e, itemPicture),
            "death" => DeathText(e),
            "died" => DiedText(e),
            "duel" => DuelText(e),
            "makgora" => MakgoraText(e),
            "bg" => BattlegroundText(e),
            "profession" => ProfessionText(e),
            "achievement" => AchievementText(e),
            "reputation" => ReputationText(e),
            "weekly" => WeeklyText(e, itemPicture),
            "mplus" => MPlusText(e),
            "pvp" => PvpText(e),
            "test" => TestText(e),
            _ when e.MaxLevel => MaxLevelText(e),
            _ => LevelText(e),
        };
        if (e.Followed && e.Kind is "loot" or "mount")
        {
            title = "⭐ " + title;
            lines.Insert(0, "On their followed items list!");
        }

        var embed = new Dictionary<string, object>
        {
            ["title"] = title,
            ["description"] = string.Join("\n", lines),
            ["timestamp"] = DateTimeOffset.FromUnixTimeSeconds(e.At).ToString("o"),
        };

        if (e.MaxLevel)
            embed["color"] = GameColors.Gold; // gold, it's a big one
        else if (e.Kind == "loot" && e.Quality is >= 3 and <= 6 && GameColors.Quality(e.Quality) is int qc) // rare to artifact
            embed["color"] = qc;
        else if (e.Kind == "weekly")
            embed["color"] = GameColors.Gold; // gold, it's about the gold
        else if (e.Kind is "death" or "makgora" or "died")
            embed["color"] = 0x8B0000;
        else if (e.Kind == "mplus" || (e.Kind == "keyrun" && e.Timed))
            embed["color"] = 0xA335EE;
        else if (e.Kind == "pvp")
            embed["color"] = 0xC41E3A;
        else if (GameColors.Class(e.ClassFile) is int color)
            embed["color"] = color;

        if (ThingUrl(e) is { } url)
            embed["url"] = url;

        // "Human Fury Warrior", leaving out whatever we don't know.
        var who = string.Join(" ", new[] { e.Race, SpecOf(e.Spec, e.Class), e.Class }.Where(s => s.Length > 0));
        if (who.Length > 0)
        {
            var author = new Dictionary<string, object> { ["name"] = who };
            if (CharacterArt.ClassIconUrl(e.ClassFile) is { } classIcon) author["icon_url"] = classIcon;
            embed["author"] = author;
        }

        // The thumbnail (the character's picture) is added by DiscordPoster, by CharacterPicture's rule.

        var footer = isTest ? "Test message" : e.Realm; // DiscordWebhook adds the app's name and logo
        if (footer.Length > 0) embed["footer"] = new { text = footer };

        return embed;
    }

    // The Discord panel's Test button: checks the webhook without pretending something happened.
    static (string, List<string>) TestText(Entry e)
    {
        var lines = new List<string> { "This webhook works. Level-ups, loot, boss kills and more will show up here." };
        if (e.Zone.Length > 0) lines.Add($"Last seen in **{e.Zone}** at level {e.Level}.");
        return ($"{e.Char} sent a test message.", lines);
    }

    // The owner's format: who dinged, how long it took, played, where, professions, talents.
    static (string, List<string>) LevelText(Entry e)
    {
        var lines = new List<string>();
        if (e.Seconds > 0) lines.Add($"{e.Level - 1} to {e.Level} took **{Format.Duration(e.Seconds)}**."); // unknown when the addon came in mid-level
        if (e.Played > 0) lines.Add($"Total played: **{Format.Played(e.Played)}**.");
        if (e.Zone.Length > 0) lines.Add($"They dinged in **{e.Zone}**.");
        AddProfessionsAndTalents(e, lines);
        return ($"{e.Char} just dinged level {e.Level}.", lines);
    }

    // Max level: the big one. Time to max, the last level, where, and who they were with.
    static (string, List<string>) MaxLevelText(Entry e)
    {
        var lines = new List<string> { $"\U0001F389 **{e.Char} has reached level {e.Level}, the max level!** \U0001F389", "" };
        if (e.Played > 0) lines.Add($"Time to max: **{Format.Played(e.Played)}** played.");
        if (e.Seconds > 0) lines.Add($"The last level took {Format.Duration(e.Seconds)}.");
        if (e.Zone.Length > 0) lines.Add($"The final ding happened in **{e.Zone}**.");
        if (e.Members.Count > 0)
            lines.Add("Celebrating with: " + string.Join(", ", e.Members.Select(m => m.Name)) + ".");
        AddProfessionsAndTalents(e, lines);
        return ($"\U0001F3C6 {e.Char} hit max level {e.Level}!", lines);
    }

    static void AddProfessionsAndTalents(Entry e, List<string> lines)
    {
        var talents = Format.TalentsWithPoints(e.Talents);
        if (e.Professions.Length > 0 || talents.Length > 0) lines.Add("");
        if (e.Professions.Length > 0) lines.Add($"**Professions:** {Format.ProfessionsWithEmoji(e.Professions)}");
        if (talents.Length > 0) lines.Add($"**Talents:** {talents}");
    }

    static (string, List<string>) BossText(Entry e)
    {
        var lines = new List<string>();
        if (e.Instance.Length > 0) lines.Add(e.MidBoss ? $"Down in **{e.Instance}**." : $"Final boss of **{e.Instance}** is down.");
        AddGroup(e, lines);
        return ($"{e.Char} killed {e.Boss}!", lines);
    }

    // A finished Mythic+ run (Retail's end boss kill): the key, how it went, the score and the group.
    static (string, List<string>) KeyRunText(Entry e)
    {
        var lines = new List<string>();
        var time = e.Seconds > 0 ? $" in **{Format.Clock(e.Seconds)}**" : "";
        lines.Add(e.Timed ? $"Timed{time}, the key goes up **+{e.Upgrades}**." : $"Finished{time}, over the timer.");
        if (e.Rating > 0) lines.Add($"Mythic+ rating: **{e.Rating}**.");
        AddGroup(e, lines);
        return (e.Timed ? $"\U0001F5DD️ {e.Char} timed {Format.KeyRun(e)}!" : $"{e.Char} finished {Format.KeyRun(e)}", lines);
    }

    // A dungeon run (or a raid, e.Raid) in one post: how long, the bosses, the group by role, and who got what.
    (string, List<string>) RunText(Entry e)
    {
        var bosses = e.BossList;
        var time = e.Seconds > 0 ? $" in **{Format.Duration(e.Seconds)}**" : "";
        var lines = new List<string>
        {
            e.Cleared ? $"Cleared{time}, {Format.Count(bosses.Count, "boss", "bosses")} down." : $"Left{time} with {Format.Count(bosses.Count, "boss", "bosses")} down.",
        };
        if (bosses.Count > 0) lines.Add($"**Bosses:** {string.Join(", ", bosses)}");

        var retail = flavor.HasRatings;
        var party = new[] { (Name: e.Char, Role: Roles.Of(e.Role, e.ClassFile, e.Spec, retail), Line: Who(e.Char, e.Level, e.Race, e.Spec, e.Class)) }
            .Concat(e.Members.Select(m => (m.Name, Role: Roles.Of(m.Role, m.ClassFile, m.Spec, retail), Line: Who(m.Name, m.Level, m.Race, m.Spec, m.Class))))
            .OrderBy(p => p.Role switch { Roles.Tank => 0, Roles.Healer => 1, "" => 3, _ => 2 })
            .ToList();
        if (e.Raid && e.Members.Count == 0 && e.GroupSize > 5)
        {
            lines.Add("");
            lines.Add($"With a raid of {e.GroupSize}.");
        }
        else if (party.Count > 1)
        {
            lines.Add("");
            lines.Add("**Group:**");
            lines.AddRange(party.Select(p => RoleEmoji(p.Role) is { } icon ? $"{icon} {p.Line}" : p.Line));
        }

        var drops = e.DropList;
        if (drops.Count > 0)
        {
            const int shown = 20; // the post's text has room for about that many
            lines.Add("");
            lines.Add("**Loot:**");
            lines.AddRange(drops.Take(shown).Select(d =>
                $"{QualityEmoji(d.Quality)} {(d.Who.Length > 0 ? d.Who : e.Char)}: [{d.Name}]({ItemUrl(d.ItemId)})".TrimStart()));
            if (drops.Count > shown) lines.Add($"...and {Format.Count(drops.Count - shown, "more item")}.");
        }
        return (e.Cleared ? $"{e.Char} cleared {e.Instance}!" : $"{e.Char} ran {e.Instance}", lines);
    }

    static string Who(string name, int level, string race, string spec, string cls) =>
        $"{name}, {level} {race} {SpecOf(spec, cls)} {cls}".Replace("  ", " ").TrimEnd();

    // The spec, unless it only repeats the class: the game can name a spec after its class (a druid's
    // spec seen as "Druid"), and "Druid Druid" says nothing more.
    static string SpecOf(string spec, string cls) => spec.Equals(cls, StringComparison.OrdinalIgnoreCase) ? "" : spec;

    static string? RoleEmoji(string role) => role switch
    {
        Roles.Tank => "\U0001F6E1️",
        Roles.Healer => "\U0001F49A",
        Roles.Melee => "⚔️",
        Roles.Ranged => "\U0001F3F9",
        Roles.Caster => "\U0001F52E",
        _ => null,
    };

    static string QualityEmoji(int quality) => quality switch
    {
        3 => "\U0001F7E6",
        4 => "\U0001F7EA",
        >= 5 => "\U0001F7E7",
        _ => "",
    };

    // The team: this character first, then the rest of the party.
    static void AddGroup(Entry e, List<string> lines)
    {
        var members = e.Members;
        if (members.Count > 0)
        {
            lines.Add("");
            lines.Add("**Group:**");
            lines.Add(Who(e.Char, e.Level, e.Race, e.Spec, e.Class));
            lines.AddRange(members.Select(m => Who(m.Name, m.Level, m.Race, m.Spec, m.Class)));
        }
        else if (e.GroupSize > 5)
        {
            lines.Add($"With a raid of {e.GroupSize}.");
        }
        else if (e.Level > 0)
        {
            lines.Add($"Solo at level {e.Level}.");
        }
    }

    // The item links to Wowhead, in the title (the embed's url) and in the text (unless the item's
    // picture is there, which shows the name already).
    (string, List<string>) LootText(Entry e, bool itemPicture)
    {
        var quality = Format.Quality(e.Quality);
        var lines = new List<string>();
        if (e.ItemId > 0 && !itemPicture) lines.Add($"**[{e.Item}]({ItemUrl(e.ItemId)})**");
        // A followed item can be of any quality, and bought, crafted or a quest reward.
        var what = quality.Length > 0 ? $"{quality} item" : "Item";
        var how = e.Followed ? "got" : "looted";
        lines.Add(e.Zone.Length > 0 ? $"{what}, {how} in **{e.Zone}**." : $"{what}.");
        return ($"{e.Char} {how} [{e.Item}]", lines);
    }

    (string, List<string>) LegendaryText(Entry e)
    {
        var lines = new List<string>
        {
            $"\U0001F525 **{e.Char} just got their hands on a legendary item!** \U0001F525",
            "",
            e.ItemId > 0 ? $"**[{e.Item}]({ItemUrl(e.ItemId)})**" : $"**[{e.Item}]**",
        };
        if (e.Zone.Length > 0) lines.Add($"Looted in **{e.Zone}** at level {e.Level}.");
        return ($"\U0001F7E7 LEGENDARY! {e.Char} looted [{e.Item}]", lines);
    }

    // Like loot: the mount links to Wowhead (its item, or its spell), and the picture shows the name already.
    (string, List<string>) MountText(Entry e, bool itemPicture)
    {
        var lines = new List<string>();
        if (!itemPicture) lines.Add(ThingUrl(e) is { } url ? $"**[{e.Mount}]({url})**" : $"**{e.Mount}**");
        if (e.Level > 0) lines.Add($"At level {e.Level}.");
        return (e.Bought ? $"{e.Char} bought a mount!" : $"{e.Char} got a new mount!", lines);
    }

    // Hardcore deaths: who, what killed them (when known), and what they lose.
    static (string, List<string>) DeathText(Entry e)
    {
        var lines = new List<string>();
        var where = e.Zone.Length > 0 ? $" in **{e.Zone}**" : "";
        lines.Add(e.Killer.Length > 0
            ? $"Killed by **{e.Killer}**{where} at level {e.Level}."
            : $"Died{where} at level {e.Level}.");
        if (e.Played > 0) lines.Add($"Total played: **{Format.Played(e.Played)}**.");
        lines.Add($"Gold lost: **{Format.Money(e.Gold)}**.");
        return ($"\U0001F480 {e.Char} has died.", lines);
    }

    // Any other death (not hardcore): who or what killed them and where. Nothing is lost, so no gold.
    static (string, List<string>) DiedText(Entry e)
    {
        var where = e.Zone.Length > 0 ? $" in **{e.Zone}**" : "";
        // Falling, drowning and the like (the addon's deathCause): no one killed them, even in a battleground.
        var environment = Environmental.Contains(e.Killer);
        var line = e.Killer.Length == 0 ? $"Died{where} at level {e.Level}."
            : environment ? $"Died of {e.Killer.ToLowerInvariant()}{where} at level {e.Level}."
            : $"Killed by **{e.Killer}**{where} at level {e.Level}.";
        var title = !e.Pvp ? $"\U0001FAA6 {e.Char} died."
            : environment ? $"\u2694\uFE0F {e.Char} died in PvP."
            : $"\u2694\uFE0F {e.Char} was killed by {(e.Killer.Length > 0 ? e.Killer : "another player")}.";
        return (title, [line]);
    }

    // The death recap's environmental causes, as the addon writes them.
    static readonly HashSet<string> Environmental = ["Drowning", "Falling", "Fatigue", "Fire", "Lava", "Slime"];

    static (string, List<string>) DuelText(Entry e)
    {
        if (e.Lost) return ($"{e.Char} lost a duel to {e.Opponent}", [e.Fled ? "Ran away mid-duel." : $"Beaten by **{e.Opponent}**."]);
        var lines = new List<string> { e.Fled ? $"**{e.Opponent}** ran away mid-duel." : $"Beat **{e.Opponent}** in a duel." };
        if (e.OpponentText.Length > 0) lines.Add($"Opponent: {e.OpponentText}.");
        if (e.Zone.Length > 0) lines.Add($"In **{e.Zone}**, at level {e.Level}.");
        return ($"⚔️ {e.Char} won a duel against {e.Opponent}!", lines);
    }

    // Mak'gora: the hardcore duel to the death. The loser's character is gone for good.
    static (string, List<string>) MakgoraText(Entry e)
    {
        if (e.Lost) return ($"{e.Char} lost a Mak'gora to {e.Opponent}", [$"The duel to the death went to **{e.Opponent}**."]);
        var lines = new List<string> { $"☠️ **{e.Opponent}** challenged fate and lost. Their character is no more." };
        if (e.OpponentText.Length > 0) lines.Add($"Opponent: {e.OpponentText}.");
        if (e.Zone.Length > 0) lines.Add($"Fought in **{e.Zone}**, at level {e.Level}.");
        return ($"\U0001FA78 {e.Char} won a Mak'gora against {e.Opponent}!", lines);
    }

    // A battleground won (losses aren't posted).
    static (string, List<string>) BattlegroundText(Entry e)
    {
        var where = e.Instance.Length > 0 ? e.Instance : "a battleground";
        var lines = new List<string> { $"Victory in **{where}**" + (e.Level > 0 ? $", at level {e.Level}." : ".") };
        return ($"\U0001F6A9 {e.Char} won {where}!", lines);
    }

    // A profession's skill passing a step: "⛏️ Mining is now **152**."
    static (string, List<string>) ProfessionText(Entry e)
    {
        var lines = new List<string>();
        if (e.Rating > 0) lines.Add($"{Format.ProfessionsWithEmoji(e.Profession)} is now **{e.Rating}**.");
        if (e.Level > 0) lines.Add($"At level {e.Level}.");
        return ($"\U0001F6E0️ {e.Char} reached {e.Step} {e.Profession}!", lines);
    }

    // A legacy achievement (Forever), linked to Wowhead: "Conqueror of the Lair, a first on the account."
    (string, List<string>) AchievementText(Entry e)
    {
        var name = e.AchievementId > 0 ? $"[{e.Achievement}]({WowheadUrl("achievement", e.AchievementId)})" : e.Achievement;
        var lines = new List<string> { $"**{name}**, a legacy achievement for the whole account." };
        if (e.Level > 0) lines.Add(e.Zone.Length > 0 ? $"At level {e.Level}, in **{e.Zone}**." : $"At level {e.Level}.");
        return ($"\U0001F3C6 {e.Char} earned {e.Achievement}!", lines);
    }

    // A reputation milestone, the faction linked to Wowhead: "Exalted with Argent Dawn."
    (string, List<string>) ReputationText(Entry e)
    {
        var faction = e.Reputation.Length > 0 ? e.Reputation : "a faction";
        var name = e.FactionId > 0 ? $"[{faction}]({WowheadUrl("faction", e.FactionId)})" : faction;
        var reached = ReputationReached(e);
        var lines = new List<string> { $"**{reached}** with **{name}**." };
        if (e.Level > 0) lines.Add(e.Zone.Length > 0 ? $"At level {e.Level}, in **{e.Zone}**." : $"At level {e.Level}.");
        return ($"\U0001F91D {e.Char} reached {reached} with {faction}!", lines);
    }

    // "Exalted", or "Renown 25" for a renown faction's top.
    internal static string ReputationReached(Entry e) => e.Renown > 0 ? $"Renown {e.Renown}" : Reputations.StandingName(e.Step > 0 ? e.Step : Reputations.Exalted);

    // The weekly In Demand satchel (Forever): the valuable, what it sells for, the week's quest and any bonus.
    (string, List<string>) WeeklyText(Entry e, bool itemPicture)
    {
        var bag = e.Bag.Length > 0 ? e.Bag : "weekly satchel";
        var item = e.ItemId > 0 ? $"[{e.Item}]({ItemUrl(e.ItemId)})" : e.Item;
        var lines = new List<string>();
        if (!itemPicture || e.Sell > 0)
            lines.Add((itemPicture ? $"Out came **{e.Item}**" : $"Out came **{item}**") + (e.Sell > 0 ? $", it sells for **{Format.Price(e.Sell)}**." : "."));
        lines.Add(e.Quest.Length > 0 ? $"The reward for **{e.Quest}** in Booty Bay." : "The reward for this week's In Demand quest in Booty Bay.");
        if (e.ExtraList.Count > 0) lines.Add($"Bonus: {string.Join(", ", BonusItems(e))}.");
        var value = e.Sell > 0 ? $" ({Format.Price(e.Sell)})" : "";
        return ($"💰 {e.Char} opened the {bag}: {e.Item}{value}!", lines);
    }

    // "[Demonsage](wowhead) x2": each bonus item linked when the addon sent its id (older addons didn't).
    IEnumerable<string> BonusItems(Entry e)
    {
        var ids = e.ExtraIds.Length == 0 ? [] : e.ExtraIds.Split('^');
        for (var i = 0; i < e.ExtraList.Count; i++)
        {
            var text = e.ExtraList[i];
            if (i >= ids.Length || !int.TryParse(ids[i], out var id) || id <= 0) { yield return text; continue; }
            var cut = text.LastIndexOf(" x", StringComparison.Ordinal);
            var counted = cut > 0 && cut + 2 < text.Length && text[(cut + 2)..].All(char.IsAsciiDigit);
            var (name, count) = counted ? (text[..cut], text[cut..]) : (text, "");
            yield return $"[{name}]({ItemUrl(id)}){count}";
        }
    }

    static (string, List<string>) MPlusText(Entry e)
    {
        var lines = new List<string> { $"Mythic+ rating is now **{e.Rating}**." };
        if (e.Spec.Length > 0) lines.Add($"As {e.Spec}.");
        return ($"\U0001F5DD️ {e.Char} reached {e.Step} Mythic+ rating!", lines);
    }

    static (string, List<string>) PvpText(Entry e)
    {
        var lines = new List<string> { $"{e.Bracket} rating is now **{e.Rating}**." };
        if (e.Spec.Length > 0) lines.Add($"As {e.Spec}.");
        return ($"\U0001F3C5 {e.Char} reached {e.Step} in {e.Bracket}!", lines);
    }
}
