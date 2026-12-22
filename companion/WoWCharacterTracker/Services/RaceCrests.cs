namespace WoWCharacterTracker.Services;

// The races' crests (heraldic shields) for the Class colors look: shown faintly behind a character.
// They come from Warcraft Wiki and are kept on disk like every other icon (ImageCache), never shipped.
static class RaceCrests
{
    const string Images = "https://warcraft.wiki.gg/images/";

    // By the race's file name (UnitRace's second value). Big originals (up to 2400 px, 3 MB) are taken
    // as the wiki's 280 px thumbnail; the others are about that size already.
    // Forever's Skyborne have no crest.
    static readonly Dictionary<string, (string File, bool Big)> Files = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Human"] = ("Human_Crest.png", true),
        ["Dwarf"] = ("Dwarf_Crest.png", false),
        ["NightElf"] = ("Night_Elf_Crest.png", false),
        ["Gnome"] = ("Gnome_Crest.png", false),
        ["Draenei"] = ("Draenei_Crest.png", false),
        ["Worgen"] = ("Worgen-Icon.png", true),
        ["VoidElf"] = ("Void_Elf_Crest.png", true),
        ["LightforgedDraenei"] = ("Lightforged_Draenei_Crest.png", true),
        ["DarkIronDwarf"] = ("Dark_Iron_crest.png", false),
        ["KulTiran"] = ("Kul_Tiran_crest.png", true),
        ["Mechagnome"] = ("Mechagnome_crest.png", false),
        ["Orc"] = ("Orc_Crest.png", false),
        ["Scourge"] = ("Forsaken_Crest.png", false),
        ["Tauren"] = ("Tauren_Crest.png", false),
        ["Troll"] = ("Troll_Crest.png", false),
        ["BloodElf"] = ("Icon_of_Blood.png", false),
        ["Goblin"] = ("Goblin-Icon.png", true),
        ["Nightborne"] = ("Nightborne_Crest.png", true),
        ["HighmountainTauren"] = ("Highmountain_Tauren_Crest.png", true),
        ["MagharOrc"] = ("Mag%27har_crest.png", false),
        ["ZandalariTroll"] = ("Zandalari_crest.png", true),
        ["Vulpera"] = ("Vulpera_crest.png", false),
        ["Pandaren"] = ("Pandaren_Crest.png", false),
        ["Dracthyr"] = ("Dracthyr_Crest.png", false),
        ["EarthenDwarf"] = ("Earthen_Crest.png", false),
        ["Harronir"] = ("Haranir_Crest.png", false), // the game's own spelling
    };

    public static IReadOnlyCollection<string> Races => Files.Keys;

    // The race's file name as this table spells it (a friend's could differ in case), or null without a crest.
    public static string? Known(string raceFile) => Files.Keys.FirstOrDefault(k => k.Equals(raceFile, StringComparison.OrdinalIgnoreCase));

    // Where the crest is, or null for a race without one.
    public static string? Url(string raceFile) =>
        !Files.TryGetValue(raceFile, out var f) ? null : f.Big ? $"{Images}thumb/{f.File}/280px-{f.File}" : Images + f.File;
}
