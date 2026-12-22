namespace WoWCharacterTracker.Models;

// One thing that happened: a level-up ("level"), an end boss kill ("boss"), a Mythic+ run
// ("keyrun"), rare loot ("loot"), a new mount ("mount"), a hardcore death ("death"), any other death ("died") or a
// live-channel check ("test").
record Entry
{
    public string Id { get; init; } = "";
    public string Kind { get; init; } = "level";
    public string Guid { get; init; } = "";
    public string Char { get; init; } = "?";
    public string Realm { get; init; } = "";
    public int Level { get; init; }
    public long At { get; init; }
    public string Zone { get; init; } = "";
    public string Professions { get; init; } = "";
    public string Talents { get; init; } = "";
    public string Spec { get; init; } = "";
    public string Class { get; init; } = "";
    public string ClassFile { get; init; } = "";
    public string Race { get; init; } = "";
    public string RaceFile { get; init; } = "";
    public string Faction { get; init; } = ""; // "Alliance", "Horde", "Neutral"; "" before 0.26.0 (Factions.Of guesses from the race)
    public string Sex { get; init; } = "male";
    public double ItemLevel { get; init; }
    public bool Hardcore { get; init; }
    public string Ruleset { get; init; } = ""; // "Hardcore", "Self-found", "Normal"...
    public string Role { get; init; } = "";    // "TANK", "HEALER", "DAMAGER" on retail
    public bool MaxLevel { get; init; }         // this level-up reached the game's max level
    public long Money { get; init; }            // copper the character had
    public string Crests { get; init; } = "";  // retail: "Gilded Crest 45, Runed Crest 120"
    public string Keystone { get; init; } = ""; // retail: "level~mapID~dungeon", "none" without one
    public int MplusScore { get; init; }          // retail: the Mythic+ score now, 0 = none (from 0.21.0)
    public string PvpRatings { get; init; } = ""; // retail: "bracket~rating,..." (GetPersonalRatedInfo brackets)
    public string ZoneType { get; init; } = ""; // dungeon, raid, pvp, rest (inn or city), zone; "" before 0.20.0
    public string? Guild { get; init; }         // "" = no guild, null = not known
    public string Surname { get; init; } = ""; // Forever: "Fernsong" for Liora Fernsong
    public string Region { get; init; } = "";  // "eu", "us", "kr", "tw", "cn"

    public long Seconds { get; init; }   // level: time the level took
    public long Played { get; init; }    // total /played
    public string Boss { get; init; } = "";
    public string Instance { get; init; } = "";
    public string Item { get; init; } = "";
    public int ItemId { get; init; }
    public int Quality { get; init; }    // 3 rare, 4 epic, 5 legendary
    public long Gold { get; init; }      // copper, for deaths
    public string Killer { get; init; } = "";
    public string Mount { get; init; } = "";
    public int SpellId { get; init; }    // mount: the mount's spell, when it was learned without an item (from 0.26.0)
    public bool Bought { get; init; }    // the mount showed up while a vendor was open
    public bool Shot { get; init; }      // the addon took a screenshot right after
    public string Group { get; init; } = ""; // boss kills, Mythic+ runs, max level: the other party members, see Members
    public int GroupSize { get; init; }
    public string Opponent { get; init; } = ""; // duel / makgora
    public bool Fled { get; init; }              // duel: the loser ran away (the opponent, or this character when Lost)
    public bool Lost { get; init; }              // duel / makgora: this character lost
    public bool Pvp { get; init; }               // died: another player got the killing blow (or it was in a battleground or arena)
    // snapshot / portrait from the live grid: the picture its shot carries (the addon's portraitStyle:
    // "round", "clearhd", "uhd", "maxhd", or "none"/"ask" for no picture); "" from an older addon, which always had one.
    public string Picture { get; init; } = "";
    public bool CarriesPicture => Picture is "" or "round" || FlavorSettings.IsSeeThroughStyle(Picture);
    // Whole body (the addon's Settings > Picture): the light box the picture is cut from, "x,y,s" in
    // thousandths of the drawn square. Empty for a close-up.
    public string Crop { get; init; } = "";
    public string OpponentInfo { get; init; } = ""; // duel / makgora: "level~CLASSFILE~Class~Race" (from 0.16.0)

    // "level 21 Human Warrior", or "" when the addon couldn't see the opponent.
    public string OpponentText
    {
        get
        {
            var p = OpponentInfo.Split('~');
            if (p.Length < 4) return "";
            var who = $"{p[3]} {p[2]}".Trim();
            return p[0].Length > 0 ? $"level {p[0]} {who}".TrimEnd() : who;
        }
    }
    public int Rating { get; init; }             // mplus / pvp: the rating now; profession: the skill now
    public int Step { get; init; }               // mplus / pvp / profession: the milestone passed
    public string Bracket { get; init; } = "";  // pvp: "3v3", "Solo Shuffle"...
    public string Profession { get; init; } = ""; // profession: "Mining" (from 0.29.0)
    public string Achievement { get; init; } = "";  // achievement (Forever's legacy ones): its name (from 0.42.1)
    public int AchievementId { get; init; }
    public string Reputation { get; init; } = "";   // reputation: the faction's name; Step is the standing reached (8 Exalted)
    public int FactionId { get; init; }
    public int Renown { get; init; }               // reputation: a Retail renown faction's top renown, reached (Step 0 then)
    // weekly (Forever's In Demand satchel): the valuable is Item/ItemId/Quality; Sell what a
    // vendor pays for it (copper), Quest the week's quest ("In Demand - Plague Records", "" when the
    // addon didn't see the turn-in), Bag the satchel, Extras the bonus items that came out, unpriced ("Thorium Ore x3^Black Lotus").
    public long Sell { get; init; }
    public string Quest { get; init; } = "";
    public string Bag { get; init; } = "";
    public string Extras { get; init; } = "";
    public IReadOnlyList<string> ExtraList => Extras.Length == 0 ? [] : Extras.Split('^');
    // The bonus items' ids, in the same order as Extras ("12363^8846"), for links; empty from older addons.
    public string ExtraIds { get; init; } = "";
    public bool Boe { get; init; }               // loot: binds when equipped (from 0.29.0; older loot reads as not)
    public bool Mat { get; init; }               // loot: can't be worn, so legendary doesn't mean always posted (from 0.30.0; older loot reads as gear)
    // On the tab's followed list. Not from the addon: the app marks it from the list as it is now
    // (FlavorSettings.Followed), so an item followed after the last /reload counts too.
    public bool Followed { get; init; }
    // The "Bind on Equip only" rule for rares, the one copy Discord posts and the overlay both use.
    public bool PassesRareRule(bool boeOnly) => Quality != 3 || Boe || !boeOnly;
    // kind "ask": the player clicked Post on a moment no setting posts (the addon's Ask.lua). It carries
    // the moment, as AskedKind, and is its own event so the moment isn't counted twice in the history.
    public string AskedKind { get; init; } = "";
    public bool IsAsk => Kind == "ask";
    public Entry Moment => IsAsk ? this with { Kind = AskedKind } : this;
    public bool MidBoss { get; init; }           // boss, on request only: not the instance's last boss
    public int KeyLevel { get; init; }           // keyrun: the keystone's level (the dungeon is Instance, the run's time Seconds)
    public int Upgrades { get; init; }           // keyrun: 1-3 when timed, 0 over time
    public bool Timed => Upgrades > 0;
    // Dungeon runs (kind "run", Runs.lua): the bosses killed, the party's loot, whether the end boss
    // died; the dungeon is Instance, the time in Seconds. Run: the run a boss kill or loot belongs to.
    public long Run { get; init; }
    public string Bosses { get; init; } = "";    // "Name^Name"
    public string Drops { get; init; } = "";     // "who~itemId~quality~name^...", who "" = this character
    public bool Cleared { get; init; }
    // Without the app: this moment was meant for a guild member's app to post (GuildPosts.lua), so it's never
    // posted from here, whether that happened or not. The other app may have it.
    public string Relay { get; init; } = "";
    public bool Raid { get; init; }              // run: a raid's summary (posted under Boss kills), not a dungeon run
    public IReadOnlyList<string> BossList => Bosses.Length == 0 ? [] : Bosses.Split('^');
    public IReadOnlyList<RunDrop> DropList => Drops.Length == 0 ? [] : [.. Drops.Split('^')
        .Select(d => d.Split('~'))
        .Where(p => p.Length >= 4 && int.TryParse(p[1], out _))
        .Select(p => new RunDrop(p[0], int.Parse(p[1], System.Globalization.CultureInfo.InvariantCulture),
            int.TryParse(p[2], out var q) ? q : 0, p[3]))];
    public string TalentExport { get; init; } = ""; // check-ins: the talent loadout code
    public string TalentCalc { get; init; } = "";   // check-ins (Forever): Wowhead talent calculator code

    // "Name~level~CLASSFILE~Class~Race~Realm~Spec~Role,..." as the addon writes it (Spec from 0.28.0,
    // Retail, when known; Role when the group set one).
    public IReadOnlyList<GroupMember> Members => Group.Length == 0 ? [] : Group.Split(',')
        .Select(m => m.Split('~'))
        .Where(p => p.Length >= 5)
        .Select(p => new GroupMember(p[0], int.TryParse(p[1], out var l) ? l : 0, p[2], p[3], p[4], p.Length > 5 ? p[5] : "",
            p.Length > 6 ? p[6] : "", p.Length > 7 ? p[7] : ""))
        .ToList();

    // Builds an entry from the addon's key/value data, wherever it came from.
    // own: false for another player's, whose realm name isn't remembered for the player's own characters.
    public static Entry From(Func<string, string> s, Func<string, double> n, bool own = true)
    {
        var id = s("id");
        var guid = s("guid");
        return new Entry
        {
            Id = id,
            Kind = s("kind") is { Length: > 0 } k ? k : "level",
            Guid = guid.Length > 0 ? guid : GuidFromId(id),
            Char = s("char") is { Length: > 0 } c ? c : "?",
            Realm = !own && s("realm") is { Length: > 0 } realm ? realm : Realms.Of(guid.Length > 0 ? guid : GuidFromId(id), s("realm")),
            Level = (int)n("level"),
            At = (long)n("at"),
            Zone = s("zone"),
            Professions = s("professions") == "None" ? "" : s("professions"),
            Talents = s("talents"),
            Spec = s("spec"),
            Class = s("class"),
            ClassFile = s("classFile"),
            Race = s("race"),
            RaceFile = s("raceFile"),
            Faction = s("faction"),
            Sex = s("sex") == "female" ? "female" : "male",
            ItemLevel = n("ilvl"),
            Hardcore = s("hardcore") is "true" or "1",
            Ruleset = s("ruleset"),
            Role = s("role"),
            MaxLevel = s("maxLevel") is "true" or "1",
            Money = (long)n("money"),
            Crests = s("crests"),
            Keystone = s("keystone"),
            MplusScore = (int)n("mplusScore"),
            PvpRatings = s("pvpRatings"),
            ZoneType = s("zoneType"),
            Guild = s("guild") is { Length: > 0 } g ? g : null,
            Surname = s("surname"),
            Region = s("region"),
            Seconds = (long)n("seconds"),
            Played = (long)n("played"),
            Boss = s("boss"),
            Instance = s("instance"),
            Item = s("item"),
            ItemId = (int)n("itemId"),
            Quality = (int)n("quality"),
            Gold = (long)n("gold"),
            Killer = s("killer"),
            Mount = s("mount"),
            SpellId = (int)n("spellId"),
            Bought = s("bought") is "true" or "1",
            Shot = s("shot") is "true" or "1",
            Group = s("group"),
            GroupSize = (int)n("groupSize"),
            Opponent = s("opponent"),
            Fled = s("fled") is "true" or "1",
            Lost = s("lost") is "true" or "1",
            Pvp = s("pvp") is "true" or "1",
            Picture = s("picture"),
            Crop = s("crop"),
            OpponentInfo = s("opponentInfo"),
            Rating = (int)n("rating"),
            Step = (int)n("step"),
            Bracket = s("bracket"),
            Profession = s("profession"),
            Achievement = s("achievement"),
            AchievementId = (int)n("achievementId"),
            Reputation = s("reputation"),
            FactionId = (int)n("factionId"),
            Renown = (int)n("renown"),
            Sell = (long)n("sell"),
            Quest = s("quest"),
            Bag = s("bag"),
            Extras = s("extras"),
            ExtraIds = s("extraIds"),
            Boe = s("boe") is "true" or "1",
            Mat = s("mat") is "true" or "1",
            AskedKind = s("askedKind"),
            MidBoss = s("midBoss") is "true" or "1",
            KeyLevel = (int)n("keyLevel"),
            Upgrades = (int)n("upgrades"),
            TalentExport = s("talentExport"),
            TalentCalc = s("talentCalc"),
            Run = (long)n("run"),
            Bosses = s("bosses"),
            Drops = s("drops"),
            Cleared = s("cleared") is "true" or "1",
            Raid = s("raid") is "true" or "1",
            Relay = s("relay"),
        };
    }

    // Level-up ids are "<guid>:<level>". Player GUIDs look like "Player-1403-0A1B2C3D".
    static string GuidFromId(string id) => id.IndexOf(':') is var i and > 0 ? id[..i] : id;
}

// An item someone in a dungeon run got. Who is "" for the run's own character.
record RunDrop(string Who, int ItemId, int Quality, string Name);

// Role: "TANK", "HEALER", "DAMAGER" when the group set one, else "".
record GroupMember(string Name, int Level, string ClassFile, string Class, string Race, string Realm, string Spec = "", string Role = "")
{
    public string FullName => Realm.Length > 0 ? $"{Name}-{Realm}" : Name;

    // "Havoc" when the spec is known, else "Demon Hunter" (the name's class color tells specs apart).
    public string SpecOrClass => Spec.Length > 0 ? Spec : Class;
}
