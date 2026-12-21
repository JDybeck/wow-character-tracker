using System.Globalization;

namespace WoWCharacterTracker.Services;

// Blizzard's own armory for games that have one without a realm in the address (Forever): the page is
// found by name and surname, the picture by the number at the end of the GUID. Both need the region.
// Seen with real characters (2026-11-16): Player-6948-003D4BBD is character 0x3D4BBD = 4017085, its
// picture sits under 4017085 % 256 = 189. A character the armory has no picture for answers 403.
static class BlizzardArmory
{
    // game: Flavor.ArmoryGame ("forever"), region: "eu", "us"... sd: the old character models
    // ("-avatar-sd"), else the new ones; the armory has both for every character with a picture.
    public static string? AvatarUrl(string game, string region, string guid, bool sd = false)
    {
        if (game.Length == 0 || region.Length == 0 || CharacterId(guid) is not { } id) return null;
        return $"https://render.worldofwarcraft.com/{game}-{region}/character/{id % 256}/{id}-avatar{(sd ? "-sd" : "")}.jpg";
    }

    // The armory's whole-body render with a see-through background (1600x1200, new models only; the
    // old models have none), marked "#crop4-" so ImageCache keeps only the head and shoulders of it
    // (CharacterArt.HeadShot). The fragment never goes to the server. Checked on Forever 2026-12-10.
    // The mark carries how much of the body's height the square takes for the race (HeadShare): a
    // gnome's head is a far bigger part of it than a human's (2026-12-21: gnomes showed only the eyes).
    public static string? HeadUrl(string game, string region, string guid, string raceFile = "")
    {
        if (game.Length == 0 || region.Length == 0 || CharacterId(guid) is not { } id) return null;
        return $"https://render.worldofwarcraft.com/{game}-{region}/character/{id % 256}/{id}-main-raw.png{HeadMark}{(int)Math.Round(HeadShare(raceFile) * 100)}{(HeadDrop(raceFile) > 0 ? $"d{(int)Math.Round(HeadDrop(raceFile) * 100)}" : "")}";
    }
    // Renamed (#head, #face, #look, #crop, #crop2-, #crop3-, now #crop4-) whenever the crop changes, so crops cached under an old address aren't reused.
    const string HeadMark = "#crop4-";
    public static bool IsHeadShot(string url) => url.Contains(HeadMark, StringComparison.Ordinal);
    // The share a head-shot address carries (0.34 when it says none).
    public static double HeadShareOf(string url)
    {
        var i = url.IndexOf(HeadMark, StringComparison.Ordinal);
        return i >= 0 && Digits(url, i + HeadMark.Length) is { } pct && pct is >= 10 and <= 100 ? pct / 100.0 : HeadShare("");
    }

    // How far below the top of the drawn body the square starts, as a share of the body's height (the
    // address's "d<pct>" after the share; 0 when it says none).
    public static double HeadDropOf(string url)
    {
        var i = url.IndexOf(HeadMark, StringComparison.Ordinal);
        var d = i >= 0 ? url.IndexOf('d', i + HeadMark.Length) : -1;
        return d >= 0 && Digits(url, d + 1) is { } pct && pct <= 30 ? pct / 100.0 : 0;
    }

    // The whole number written at from (its leading digits), or null.
    static int? Digits(string s, int from)
    {
        var end = from;
        while (end < s.Length && char.IsAsciiDigit(s[end])) end++;
        return end > from && int.TryParse(s.AsSpan(from, end - from), NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : null;
    }

    // Tauren: the hump and mane are the top of the body, well above the face, so the square starts lower.
    public static double HeadDrop(string raceFile) => raceFile is "Tauren" or "HighmountainTauren" ? 0.03 : 0;

    // The head and shoulders' share of a render's drawn height, by race (UnitRace's file name):
    // small races have big heads, tauren a hump and horns over theirs. By eye on Forever's renders.
    // Night elves stay at the default: a bigger square for their long ears (0.36, 0.38) left the face
    // small and high, so an ear tip may touch the edge instead.
    public static double HeadShare(string raceFile) => raceFile switch
    {
        "Gnome" or "Mechagnome" or "Vulpera" => 0.55,
        "Goblin" => 0.48,
        "Dwarf" or "DarkIronDwarf" => 0.42,
        "Tauren" or "HighmountainTauren" => 0.52, // horns out to the sides; HeadDrop starts it below the hump
        "Pandaren" or "KulTiran" or "ZandalariTroll" => 0.38,

        _ => 0.34,
    };

    // "Name" "Surname" -> .../armory/character/zeb-drygbeck. Without a surname there's no address to make.
    public static string? ProfileUrl(string game, string region, string name, string surname)
    {
        if (game.Length == 0 || region.Length == 0 || name.Length == 0 || surname.Length == 0) return null;
        var slug = Uri.EscapeDataString($"{name}-{surname}".ToLowerInvariant());
        return $"https://worldofwarcraft.blizzard.com/en-us/{game}/{region}/armory/character/{slug}";
    }

    // "Player-6948-003D4BBD" -> 4017085
    internal static long? CharacterId(string guid)
    {
        var parts = guid.Split('-');
        if (parts.Length != 3 || parts[0] != "Player") return null;
        return long.TryParse(parts[2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var id) && id > 0 ? id : null;
    }
}
