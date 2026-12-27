namespace WoWCharacterTracker.Services;

// Who a character is, as far as its picture goes.
sealed record PictureSubject(string Guid, string Region, string Realm, string Name, string RaceFile, string Sex, string ClassFile);

// The one rule for a character's picture, used everywhere it shows (the character list and details,
// Discord posts, character cards), so they always agree:
// - Your own (Forever and Retail): the in-game portrait from the character's last check-in, unless the user picked the
//   standard picture for it (Config.StandardPortraits). With the picture style "none" (Armory, no
//   picture taken in game), or before there's one, its armory picture when the armory has one
//   (Forever), else the standard picture (on Retail the Raider.IO render, Blizzard's own render).
// - A friend's character, where the game has Blizzard's armory: its armory picture (there are no
//   check-ins of theirs here), unless the user picked the standard picture for it.
// - Otherwise the standard picture: on Retail the character's render from Raider.IO (needs the
//   region), else the race portrait, else the class icon (CharacterArt).
// Discord needs a web address for the sender's avatar, so posts use the standard picture there and
// upload the in-game portrait as the thumbnail.
static class CharacterPicture
{
    // The web picture: render, race portrait or class icon.
    public static async Task<string?> StandardAsync(Flavor flavor, PictureSubject who)
    {
        if (flavor.HasRenders && await RaiderIo.AvatarUrlAsync(who.Region, who.Realm, who.Name) is { } render) return render;
        return await CharacterArt.PictureUrlAsync(who.RaceFile, who.Sex, who.ClassFile);
    }

    // The in-game portrait file when that's the one to show, else null.
    public static string? GamePortrait(Flavor flavor, string guid, bool standardChosen) =>
        flavor.HasInGamePortraits && !standardChosen && !ArmoryOnly.ContainsKey(flavor.Key) ? CharacterArt.LocalPortrait(guid) : null;

    // Games where the picture style is "none" (FlavorSettings.PortraitStyle): the armory picture,
    // never the in-game one. Set by the game's tab when its settings load or change.
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> ArmoryOnly = new();
    public static bool IsArmoryOnly(Flavor flavor) => ArmoryOnly.ContainsKey(flavor.Key);
    public static void SetArmoryOnly(Flavor flavor, bool on)
    {
        if (on) ArmoryOnly[flavor.Key] = true; else ArmoryOnly.TryRemove(flavor.Key, out _);
    }

    // Games where no picture style is picked yet ("ask"): no in-game portrait is taken until one is.
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> Unpicked = new();
    public static bool IsUnpicked(Flavor flavor) => Unpicked.ContainsKey(flavor.Key);
    public static void SetUnpicked(Flavor flavor, bool on)
    {
        if (on) Unpicked[flavor.Key] = true; else Unpicked.TryRemove(flavor.Key, out _);
    }

    // The picture by the rule above once it's all looked up (no class icon placeholder), for the
    // addon's portraits (AddonPortraits).
    public static async Task<string?> ShownAsync(Flavor flavor, PictureSubject who, bool friend, bool standardChosen, bool armorySd)
    {
        if (!friend && GamePortrait(flavor, who.Guid, standardChosen) is { } own) return own;
        if (!standardChosen && await ArmoryAsync(flavor, who, armorySd) is { } armory) return armory;
        return await StandardAsync(flavor, who);
    }

    // The armory picture (a friend's, or yours before an in-game portrait; sd: old models, Config.ArmorySd) when the armory has one, else null.
    // New models: the head and shoulders cut from the armory's big render (BlizzardArmory.HeadUrl),
    // else (no render, or none that could be loaded and cut) its small avatar; old models: the avatar,
    // the only picture the armory has of them. The render is loaded here, so its address is only
    // handed out with a picture behind it (ImageCache keeps it for whoever shows it).
    // The old address, without the realm, only when there's nothing at the new one: its pictures are
    // from 2026-12-02 at the latest.
    public static async Task<string?> ArmoryAsync(Flavor flavor, PictureSubject who, bool sd) =>
        await ArmoryAtAsync(flavor, who, sd, oldAddress: false) ?? await ArmoryAtAsync(flavor, who, sd, oldAddress: true);

    static async Task<string?> ArmoryAtAsync(Flavor flavor, PictureSubject who, bool sd, bool oldAddress)
    {
        if (!sd && BlizzardArmory.HeadUrl(flavor.ArmoryGame, who.Region, who.Guid, who.RaceFile, oldAddress) is { } head
            && await CharacterArt.ExistsAsync(head) && await ImageCache.LoadAsync(head) is not null) return head;
        return BlizzardArmory.AvatarUrl(flavor.ArmoryGame, who.Region, who.Guid, sd, oldAddress) is { } url && await CharacterArt.ExistsAsync(url) ? url : null;
    }
}
