namespace WoWCharacterTracker.Models;

// A game version the app has a tab for. Each one lives in its own folder inside the WoW install.
// What sets the games apart is said here once, as what each game has, so the rest of the app asks
// "flavor.HasRatings" instead of "is this Retail".
sealed record Flavor(string Key, string Name, string[] Folders, string WowheadPath, Func<FlavorSettings> Defaults)
{
    // Shown on the tab. Loaded from Warcraft Wiki at runtime and kept on disk (Ui/ImageCache), never shipped.
    public string LogoUrl { get; init; } = "";

    // Characters have a ruleset (hardcore, self-found...): the list is grouped by it instead of by
    // realm, webhooks can be limited to some, cards show it, and the test characters live here.
    public bool HasRulesets { get; init; }
    // Characters last seen before this (unix time) are from a pre-launch stress test and get cleaned once (StressTestCleanup). 0 = none.
    public long StressTestBefore { get; init; }
    public string GroupLabel => HasRulesets ? "Ruleset" : "Realm";

    // UnitName gives a surname (Liora Fernsong), so posts can use the first, last or full name.
    public bool HasSurnames { get; init; }

    // Your character's picture is the portrait the addon shows in its check-in shot.
    public bool HasInGamePortraits { get; init; }

    // Blizzard's armory by name and surname (BlizzardArmory): the page to link, and friends' pictures. "" = none.
    public string ArmoryGame { get; init; } = "";

    // Raider.IO has a render of the character (needs the region).
    public bool HasRenders { get; init; }

    // Specializations with roles, Mythic+ and rated PvP, the talent loadout export string.
    public bool HasSpecs { get; init; }
    public bool HasRatings { get; init; }

    // The classic three talent trees, linked to Wowhead with its classic-style calculator code.
    public bool HasClassicTalents { get; init; }

    // Slot 18 (ranged or relic) and no catalyst (Retail dropped slot 18 in Legion).
    public bool HasRangedSlot { get; init; }

    // The XP table has gaps, so time to max is estimated from Classic's table (CharacterLeveling).
    public bool EstimatesXp { get; init; }

    // The ready-made lists of items it offers to follow.
    public IReadOnlyList<ReadyMadeList> ReadyMadeLists { get; init; } = [];

    // The level cap, for the max level sample post.
    public int MaxLevel { get; init; }

    // The recipe window says the skill each recipe needs (the addon's RecipeSkills.lua holds this game's list).
    public bool HasRecipeSkills { get; init; }

    // Its enchant id -> enchanting spell map (Assets, made by tools/enchant-spells.ps1).
    public string EnchantSpells { get; init; } = "enchant-spells.json";
}

static class Flavors
{
    // Retail has fewer low level moments worth a post: every 10 levels, then every level at the top.
    public static readonly Flavor Retail = new("retail", "Retail", ["_retail_"], "", () => new FlavorSettings
    {
        LevelSplit = 80, LevelEveryBefore = 10, LevelEveryAfter = 1,
        PostRare = false, PostEpic = false, PostMounts = true, PostBosses = false, PostDeaths = false,
        ProfessionSteps = [.. FlavorSettings.RetailProfessionSteps], // each expansion's skill line tops out at 100
        AskKinds = [], // blues and bosses come by the dozen here
    })
    {
        LogoUrl = "https://warcraft.wiki.gg/images/thumb/Midnight_2024_logo.png/250px-Midnight_2024_logo.png",
        HasRenders = true, HasSpecs = true, HasRatings = true, MaxLevel = 90,
        HasInGamePortraits = true, // the addon's picture works the same here; Armory falls back to the Raider.IO render
    };

    // Forever is what this is really made for. Live is _forever_; the beta folders are the fallback,
    // and a saved beta folder moves to _forever_ once that's installed (Wow.NewestFolder).
    public static readonly Flavor Forever = new("forever", "Forever", ["_forever_", "_forever_beta_", "_classic_beta_"], "forever/", () => new FlavorSettings
    {
        LevelSplit = 30, LevelEveryBefore = 5, LevelEveryAfter = 1,
        PostRare = true, PostEpic = true, PostMounts = true, PostBosses = true, PostDeaths = true,
        ProfessionSteps = [.. FlavorSettings.ClassicProfessionSteps],
        // Gear only: every boss before a dungeon's last one asked, 3 to 5 boxes a dungeon (HasQuietAsk).
        AskKinds = ["rare", "epic"],
        Screenshot = new() { ["level"] = true, ["mount"] = true, ["boss"] = true, ["death"] = true },
        PostScreenshot = new() { ["level"] = true, ["mount"] = true, ["boss"] = true, ["death"] = true },
    })
    {
        LogoUrl = "https://warcraft.wiki.gg/images/thumb/WoW_Forever_Logo.png/250px-WoW_Forever_Logo.png",
        HasRulesets = true, HasSurnames = true, HasInGamePortraits = true, ArmoryGame = "forever", HasClassicTalents = true,
        StressTestBefore = 1793746800, // 2026-11-04 00:00 Swedish time: earlier characters are from the stress test
        HasRangedSlot = true, EstimatesXp = true, ReadyMadeLists = ReadyMadeList.All, MaxLevel = 60,
        EnchantSpells = "enchant-spells-forever.json", // Forever renumbered some of Classic's enchants
        HasRecipeSkills = true,
    };

    public static readonly IReadOnlyList<Flavor> All = [Retail, Forever];

    // The game a stream snapshot names (StreamSnapshot.Game is the flavor's name).
    public static Flavor? Named(string name) => All.FirstOrDefault(f => f.Name == name);
}
