using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;

namespace WoWCharacterTracker.Services;

// The addon files are embedded in the exe (see the .csproj), so we can install and update them.
static partial class AddonInstaller
{
    const string Prefix = "Addon/";

    public static string TargetDir(string flavorDir) => Path.Combine(Wow.AddOnsDir(flavorDir), "WoWCharacterTracker");

    static string TocPath(string flavorDir) => Path.Combine(TargetDir(flavorDir), "WoWCharacterTracker.toc");

    public static string BundledVersion => ReadVersion(ReadBundled("WoWCharacterTracker.toc")) ?? "?";

    public static string? InstalledVersion(string flavorDir)
    {
        var toc = TocPath(flavorDir);
        return File.Exists(toc) ? ReadVersion(File.ReadAllText(toc)) ?? "?" : null;
    }

    // The installed addon against this app's: null when not installed, below 0 when older (or a
    // version that can't be read), 0 when the same, above 0 when newer.
    public static int? Compare(string? installed, string bundled)
    {
        if (installed is null) return null;
        if (installed == bundled) return 0;
        return Version.TryParse(installed, out var i) && Version.TryParse(bundled, out var b) ? Full(i).CompareTo(Full(b)) : -1;
    }

    // Missing parts count as 0, so "1.2" and "1.2.0" are the same version.
    static Version Full(Version v) => new(v.Major, v.Minor, Math.Max(0, v.Build), Math.Max(0, v.Revision));

    public static string? InstalledInterface(string flavorDir)
    {
        var toc = TocPath(flavorDir);
        if (!File.Exists(toc)) return null;
        var m = InterfaceLine().Match(File.ReadAllText(toc));
        return m.Success ? m.Groups[1].Value.Trim() : null;
    }

    // Copies the bundled addon into the AddOns folder. The interface number is set to the
    // installed client's so the game doesn't flag the addon as out of date.
    // keepOldFiles: the game is running. It only sees new files and a new .toc after a restart, so a
    // /reload still loads the old .toc's files: those stay until the next check with the game closed
    // (RemoveOldFiles).
    public static void Install(string flavorDir, int? interfaceVersion, bool keepOldFiles = false)
    {
        var target = TargetDir(flavorDir);
        Directory.CreateDirectory(target);

        var bundled = BundledFiles();
        foreach (var fileName in bundled)
        {
            var path = PathOf(target, fileName);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            if (!IsText(fileName))
            {
                Files.WriteAtomic(path, ReadBundledBytes(fileName)); // pictures, as they are
                continue;
            }
            // The app's index of portraits (AddonPortraits) stays: the files it points to stay too.
            if (fileName.Equals(AddonPortraits.IndexFile, StringComparison.OrdinalIgnoreCase) && File.Exists(path)) continue;
            var content = ReadBundled(fileName);
            if (fileName.EndsWith(".toc", StringComparison.Ordinal) && interfaceVersion is int v)
                content = InterfaceLine().Replace(content, $"## Interface: {v}", 1);
            Files.WriteAtomic(path, content);
        }

        if (!keepOldFiles) Remove(OldFiles(target, unknownLua: true));
    }

    // Top-level copies of files that now sit in a folder (Window.lua for UI\Window.lua), left by an
    // update while the game ran. The game ignores them once restarted, since the .toc doesn't list them,
    // but they'd only confuse. Never the Portraits folder, Settings.lua or Portraits.lua (the app's own).
    public static bool HasOldFiles(string flavorDir) => OldFiles(TargetDir(flavorDir), unknownLua: false).Any();

    public static void RemoveOldFiles(string flavorDir) => Remove(OldFiles(TargetDir(flavorDir), unknownLua: false));

    static void Remove(IEnumerable<string> files)
    {
        foreach (var old in files.ToList()) File.Delete(old);
    }

    // Files an older version had that this one doesn't: copies of bundled files in another place and,
    // with unknownLua, Lua files at the top it no longer ships (an install's cleanup, as before folders).
    static IEnumerable<string> OldFiles(string target, bool unknownLua)
    {
        if (!Directory.Exists(target)) yield break;
        var bundled = BundledFiles();
        var paths = bundled.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var names = bundled.Select(f => f[(f.LastIndexOf('/') + 1)..]).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var file in Directory.EnumerateFiles(target, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(target, file).Replace(Path.DirectorySeparatorChar, '/');
            if (rel.StartsWith(PortraitsFolder, StringComparison.OrdinalIgnoreCase) || paths.Contains(rel)) continue;
            var topLevel = !rel.Contains('/', StringComparison.Ordinal);
            if (names.Contains(Path.GetFileName(file)) || (unknownLua && topLevel && rel.EndsWith(".lua", StringComparison.OrdinalIgnoreCase)))
                yield return file;
        }
    }

    const string PortraitsFolder = "Portraits/";

    // The bundled addon's files by their path in the addon folder, with "/" (UI/Window.lua).
    static List<string> BundledFiles() =>
        [.. Assembly.GetExecutingAssembly().GetManifestResourceNames().Where(n => n.StartsWith(Prefix, StringComparison.Ordinal)).Select(n => n[Prefix.Length..])];

    static string PathOf(string target, string fileName) => Path.Combine(target, fileName.Replace('/', Path.DirectorySeparatorChar));

    // Whether the installed addon is exactly this app's: every bundled file there with the same content
    // (the .toc's interface number, Settings.lua and Portraits.lua, which the app writes itself, aside). An app update
    // can change the addon without raising its version, so the version alone can't tell.
    public static bool MatchesBundled(string flavorDir)
    {
        var target = TargetDir(flavorDir);
        foreach (var fileName in BundledFiles())
        {
            if (fileName.Equals("Settings.lua", StringComparison.OrdinalIgnoreCase) || fileName.Equals(AddonPortraits.IndexFile, StringComparison.OrdinalIgnoreCase)) continue;
            var path = PathOf(target, fileName);
            if (!File.Exists(path)) return false;
            var isToc = fileName.EndsWith(".toc", StringComparison.Ordinal);
            if (!isToc)
            {
                // The same bytes are the same text, so an unchanged addon (~670 KB) is settled without
                // decoding either copy to text. Text that differs only in its encoding (a byte order
                // mark) still counts as the same, as before, by the text compare below.
                var bytes = File.ReadAllBytes(path);
                var bundledBytes = ReadBundledBytes(fileName);
                if (bytes.AsSpan().SequenceEqual(bundledBytes)) continue;
                if (!IsText(fileName)) return false;
            }
            var bundled = ReadBundled(fileName);
            var installed = File.ReadAllText(path);
            if (isToc)
            {
                bundled = InterfaceLine().Replace(bundled, "", 1);
                installed = InterfaceLine().Replace(installed, "", 1);
            }
            if (installed != bundled) return false;
        }
        return true;
    }

    // Takes the addon out of the game's AddOns folder (the data it saved stays, in WTF). For a game
    // the user turned off; the Uninstall page removes it the same way.
    public static void Remove(string flavorDir)
    {
        var target = TargetDir(flavorDir);
        if (Directory.Exists(target)) Directory.Delete(target, recursive: true);
    }

    // Settings.lua tells the addon which events get a screenshot, and carries the characters' notes
    // (by GUID, with when they were written) for /wct note. The game reads it on /reload or login.
    // hasWebhook: the tab has somewhere to post, so the addon may offer to post a highlight.
    // appUpdate: a newer app version, which the addon mentions in chat on the next login.
    // preset: which Sharing preset the settings match (or "custom"), for the addon window's choice.
    // flavor: the game, for the Sharing table's rows and what each preset sets (the addon's Sharing tab).
    // The app writes it through ConfigStore.SaveAddonSettings, in the background; this one writes it
    // at once (tests).
    public static void WriteSettings(string flavorDir, FlavorSettings s, IEnumerable<GameNote>? notes = null, bool hasWebhook = false,
        IReadOnlyDictionary<string, string>? friendNames = null, Version? appUpdate = null, string? preset = null,
        IReadOnlyDictionary<string, long>? friendNamesAt = null, GameFriendOrder? friendOrder = null, Flavor? flavor = null)
    {
        if (!Directory.Exists(TargetDir(flavorDir))) return;
        var lua = SettingsLua(s, notes, hasWebhook, friendNames, appUpdate, preset, friendNamesAt, friendOrder, flavor);
        var file = SettingsFile(flavorDir);
        if (!File.Exists(file) || File.ReadAllText(file) != lua) Files.WriteAtomic(file, lua);
    }

    public static string SettingsFile(string flavorDir) => Path.Combine(TargetDir(flavorDir), "Settings.lua");

    // Settings.lua's text. Only reads the settings, so it can be built on the UI thread (a consistent
    // copy) and written elsewhere.
    public static string SettingsLua(FlavorSettings s, IEnumerable<GameNote>? notes = null, bool hasWebhook = false,
        IReadOnlyDictionary<string, string>? friendNames = null, Version? appUpdate = null, string? preset = null,
        IReadOnlyDictionary<string, long>? friendNamesAt = null, GameFriendOrder? friendOrder = null, Flavor? flavor = null, IReadOnlyList<WebhookInfo>? webhooks = null)
    {
        static string B(bool v) => v ? "true" : "false";
        static string LuaSet(IEnumerable<string> keys) => string.Join(", ", keys.Select(k => $"{k} = true"));
        var shots = string.Join(", ", EventKinds.ShotKinds.Select(k => $"{k} = {B(s.Shoots(k))}"));
        // What gets posted, so the addon only sends those events live and screenshots only them.
        var post = $"level = {{ on = {B(s.PostLevels)}, split = {s.LevelSplit}, before = {s.LevelEveryBefore}, after = {s.LevelEveryAfter} }}, "
                   + $"rare = {B(s.PostRare)}, followed = {B(s.PostFollowed)}, rareBoe = {B(s.RareBoeOnly)}, epic = {B(s.PostEpic)}, mount = {B(s.PostMounts)}, boss = {B(s.PostBosses)}, run = {B(s.PostRuns)}, death = {B(s.PostDeaths)}, died = {B(s.PostDied)}, pvpdied = {B(s.PostPvpDied)}, "
                   + $"keyrun = {{ on = {B(s.PostKeyRuns)}, min = {s.KeyRunMinLevel}, timed = {B(s.KeyRunTimedOnly)} }}, "
                   + $"maxLevel = {B(s.PostMaxLevel)}, duel = {B(s.PostDuels)}, makgora = {B(s.PostMakgora)}, bg = {B(s.PostBattlegrounds)}, mplus = {B(s.PostMPlus)}, pvp = {B(s.PostPvp)}, "
                   + $"profession = {B(s.PostProfessions)}, achievement = {B(s.PostAchievements)}, reputation = {B(s.PostReputations)}, reputationFrom = {s.ReputationFrom}, weekly = {B(s.PostWeekly)}, professionSteps = {{ {string.Join(", ", s.ProfessionSteps)} }}, "
                   + $"mplusSteps = {{ {string.Join(", ", s.MPlusSteps)} }}, pvpSteps = {{ {string.Join(", ", s.PvpSteps)} }}";
        var lua = "-- Written by the Character Tracker app from its Sharing page. Changes apply on /reload.\n"
                  + "WoWCharacterTrackerSettings = {\n"
                  + $"  screenshot = {{ {shots} }},\n"
                  + $"  post = {{ {post} }},\n"
                  // The Sharing table's Discord boxes, an In game setting the addon's Sharing tab changes too.
                  + $"  posts = {{ {Posts(s)} }},\n"
                  + (flavor is { } game ? SharingTableLua(game) : "")
                  // The level steps and filters, an In game setting the addon's Sharing tab changes too.
                  + $"  filters = {{ split = {s.LevelSplit}, before = {s.LevelEveryBefore}, after = {s.LevelEveryAfter}, rareBoe = {B(s.RareBoeOnly)}, firstKill = {B(s.FirstBossKillOnly)}, endBossInRun = {B(s.RunTakesEndBoss)} }},\n"
                  // The followed items, since the addon only records rare and better otherwise.
                  + $"  followed = {{ {string.Concat(s.AllFollowed.Select(i => $"[{i.Id}] = true, "))}}},\n"
                  + $"  hideChat = {B(s.HideChatInShots)},\n"
                  + $"  hideUI = {B(s.HideUiInShots)},\n"
                  + $"  pictureHideUI = {B(s.PictureHidesUi)},\n"
                  // Where the app uses an in-game portrait: which one (No background until another is picked).
                  + (flavor is { HasInGamePortraits: true } ? $"  portraitStyle = \"{FlavorSettings.PortraitStyleOrNull(s.PortraitStyle) ?? FlavorSettings.DefaultPortraitStyle}\",\n" : "")
                  // The app reads TGA screenshots (Tga.cs): the addon takes pictures as TGA, much quicker for the game to write.
                  + "  readsTga = true,\n"
                  // The app reads events whose character details are saved once for many (SavedVariables.ReadEvents, EventSets.lua).
                  + "  readsEventSets = true,\n"
                  + $"  keepAllHistory = {B(s.KeepAllHistory)},\n"
                  + $"  announce = {{ guild = {B(s.AnnounceGuild)}, party = {B(s.AnnounceParty)}, kinds = {{ {LuaSet(s.AnnounceKinds)} }}, "
                  + $"partyKinds = {{ {LuaSet(s.AnnouncePartyKinds ?? s.AnnounceKinds)} }} }},\n"
                  + $"  inGameAt = {s.InGameAt},\n"
                  // Your main (sent to friends with every shared character) and pinned characters, picked here or in game.
                  + $"  ownMain = {LuaString(s.OwnMain)},\n"
                  + $"  ownPinned = {{ {string.Concat(s.OwnPinned.Select(g => $"{LuaString(g)}, "))}}},\n"
                  + $"  ownPicksAt = {s.OwnPicksAt},\n"
                  + GroupsLua(webhooks ?? [], flavor, s)
                  + $"  ask = {{ {LuaSet(s.AskKinds ?? [])} }},\n"
                  + $"  askSeconds = {FlavorSettings.AskSecondsOrDefault(s.AskSeconds)},\n"
                  // Characters removed in the app and when: never shared with friends until played again.
                  + $"  removed = {{ {string.Concat(s.Removed.OrderBy(r => r.Key, StringComparer.Ordinal).Select(r => $"[{LuaString(r.Key)}] = {r.Value}, "))}}},\n"
                  // Characters not tracked: nothing recorded, announced or shared for them (an In game setting).
                  + $"  ignored = {{ {string.Concat(s.Ignored.Order(StringComparer.Ordinal).Select(g => $"[{LuaString(g)}] = true, "))}}},\n"
                  // What the Data page asked to remove, done once per account (Cleanup.lua applyCleanups).
                  + CleanupLua(s.Cleanups)
                  + $"  discord = {B(hasWebhook)},\n"
                  + $"  gridCorner = \"{FlavorSettings.CornerOrDefault(s.GridCorner)}\",\n"
                  + $"  gridLabel = {B(s.GridLabel)},\n"
                  + $"  distanceUnit = \"{FlavorSettings.DistanceUnitOrDefault(s.DistanceUnit)}\",\n"
                  + (appUpdate is { } update ? $"  appUpdate = \"{update.ToString(3)}\",\n" : "")
                  + (preset is { Length: > 0 } ? $"  preset = {LuaString(preset)},\n" : "")
                  + (s.AdvancedCombatLog is bool acl ? $"  advancedCombatLog = {B(acl)},\n" : "")
                  + "  notes = {\n"
                  + string.Concat((notes ?? []).OrderBy(n => n.Guid, StringComparer.Ordinal)
                      .Select(n => $"    [{LuaString(n.Guid)}] = {{ text = {LuaString(n.Text)}, at = {n.At} }},\n"))
                  + "  },\n"
                  + ShareLua(s.Share)
                  + "  friendNames = { "
                  + string.Concat((friendNames ?? new Dictionary<string, string>()).Where(n => n.Value.Length > 0).OrderBy(n => n.Key, StringComparer.Ordinal)
                      .Select(n => $"[{LuaString(n.Key)}] = {LuaString(n.Value)}, "))
                  + "},\n"
                  // When each was set (or cleared) in the app: a newer one set in game wins (Friends.lua label).
                  + "  friendNameAt = { "
                  + string.Concat((friendNamesAt ?? new Dictionary<string, long>()).OrderBy(n => n.Key, StringComparer.Ordinal)
                      .Select(n => $"[{LuaString(n.Key)}] = {n.Value}, "))
                  + "},\n"
                  // The Friends tab's order as dragged in the app; a newer one dragged in game wins (Friends.lua).
                  + (friendOrder is { At: > 0 } order
                      ? $"  friendOrder = {{ {string.Concat(order.Tags.Select(t => $"{LuaString(t)}, "))}}},\n  friendOrderAt = {order.At},\n"
                      : "")
                  + "}\n";
        return lua;
    }

    static string Posts(FlavorSettings s) => string.Join(", ", Moments.All.Select(m => $"{m.Key} = {(m.GetPost(s) ? "true" : "false")}"));

    // The addon's Sharing tab: a row per moment this game has (Shared.lua ns.momentRows), and what each
    // preset sets, so the addon can apply and recognize them without its own copy of SharingPresets.
    static string SharingTableLua(Flavor flavor)
    {
        static string B(bool v) => v ? "true" : "false";
        static string Set(IEnumerable<string> keys) => string.Join(", ", keys.Select(k => $"{k} = true"));
        static string Opt(string key, string? value) => value is null ? "" : $", {key} = {LuaString(value)}";
        var rows = Moments.For(flavor);
        var lines = rows.Select(m => $"    {{ key = {LuaString(m.Key)}, name = {LuaString(m.Name)}"
            + Opt("shot", m.Shot) + Opt("announce", m.Announce) + Opt("ask", m.Ask) + " },\n");
        var presets = SharingPresets.Keys.Select(key =>
        {
            var p = new FlavorSettings();
            SharingPresets.Apply(p, flavor, key);
            return $"    {key} = {{ posts = {{ {Posts(p)} }}, "
                + $"screenshot = {{ {string.Join(", ", EventKinds.ShotKinds.Select(k => $"{k} = {B(p.Shoots(k))}"))} }}, "
                + $"filters = {{ split = {p.LevelSplit}, before = {p.LevelEveryBefore}, after = {p.LevelEveryAfter}, rareBoe = {B(p.RareBoeOnly)}, firstKill = {B(p.FirstBossKillOnly)} }}, "
                + $"kinds = {{ {Set(p.AnnounceKinds)} }}, ask = {{ {Set(p.AskKinds ?? [])} }} }},\n";
        });
        return "  moments = {\n" + string.Concat(lines) + "  },\n"
               + "  presets = {\n" + string.Concat(presets) + "  },\n";
    }

    // Sharing with friends (the addon's Friends.lua `share`), only when the app has a copy: otherwise
    // the game's own settings stay. A contact's category left out follows the general choice.
    static string ShareLua(ShareSettings? share)
    {
        if (share is null) return "";
        static string B(bool v) => v ? "true" : "false";
        static string Opt(string key, bool? v) => v is bool b ? $", {key} = {B(b)}" : "";
        var d = share.Defaults;
        var contacts = string.Concat(share.Contacts.OrderBy(c => c.Key, StringComparer.Ordinal).Select(c =>
            $"[{LuaString(c.Key)}] = {{ share = {B(c.Value.Share)}, receive = {B(c.Value.Receive)}"
            + Opt("gear", c.Value.Gear) + Opt("talents", c.Value.Talents) + Opt("location", c.Value.Location) + Opt("gold", c.Value.Gold) + Opt("professions", c.Value.Professions)
            + Opt("map", c.Value.Map) + Opt("otherFaction", c.Value.OtherFaction) + Opt("highlights", c.Value.Highlights) + Opt("leveling", c.Value.Leveling)
            + Opt("reputations", c.Value.Reputations) + " }, "));
        var chars = string.Concat(share.Chars.OrderBy(c => c.Key, StringComparer.Ordinal).Select(c => $"[{LuaString(c.Key)}] = {B(c.Value)}, "));
        var blocked = string.Concat(share.Blocked.Order(StringComparer.Ordinal).Select(t => $"[{LuaString(t)}] = true, "));
        return $"  share = {{ enabled = {B(share.Enabled)}, newChars = {B(share.NewChars)}, at = {share.At}, mapRate = {share.MapRate},\n"
               + $"    defaults = {{ gear = {B(d.Gear)}, talents = {B(d.Talents)}, location = {B(d.Location)}, gold = {B(d.Gold)}, professions = {B(d.Professions)}, map = {B(d.Map)}, otherFaction = {B(d.OtherFaction)}, highlights = {B(d.Highlights)}, leveling = {B(d.Leveling)}, reputations = {B(d.Reputations)} }},\n"
               + $"    contacts = {{ {contacts}}},\n"
               + $"    chars = {{ {chars}}},\n"
               + $"    blocked = {{ {blocked}}} }},\n";
    }

    // A guild's shared setup (GuildSetup.lua): what this player offers their guild on this game, the groups
    // the app already has, and which code from the game was answered. An offer has the webhook's link in it.
    static string GroupsLua(IReadOnlyList<WebhookInfo> webhooks, Flavor? flavor, FlavorSettings s)
    {
        var offers = webhooks.Where(w => w.Offer is { } o && o.Code.Game == flavor?.Key).Select(w =>
            $"{{ id = {LuaString(w.Id)}, name = {LuaString(w.Offer!.Code.Name)}, guild = {LuaString(w.Offer.Guild)}, code = {LuaString(w.Offer.Code.Export())} }}, ");
        var groups = webhooks.Where(w => w.Group is not null).Select(w => $"[{LuaString(w.Group!.Id)}] = true, ");
        // The guilds this player posts for: members without the app hand theirs over (GuildPosts.lua).
        // Only while it would be posted: with the webhook off or Discord paused, another member's app gets them.
        var helps = flavor is null || s.DiscordPaused ? [] : webhooks.Where(w => w.HelpsIn(flavor) && s.IsActive(w, webhooks))
            .GroupBy(w => w.HelpedGuild!, w => w.HelpedMoments)
            .Select(g => $"[{LuaString(g.Key)}] = {{ {string.Concat(g.SelectMany(m => m).Distinct().Where(k => Moments.All.Any(m => m.Key == k)).Select(k => $"{k} = true, "))}}}, ");
        return $"  offers = {{ {string.Concat(offers)}}},\n  helps = {{ {string.Concat(helps)}}},\n  groups = {{ {string.Concat(groups)}}},\n  groupCodeAt = {s.GroupCodeAt},\n";
    }

    static string CleanupLua(IReadOnlyList<CleanupOrder> orders)
    {
        if (orders.Count == 0) return "";
        static string Set(IEnumerable<string> keys) => string.Concat(keys.Order(StringComparer.Ordinal).Select(k => $"[{LuaString(k)}] = true, "));
        var lines = orders.OrderBy(o => o.At).Select(o =>
            $"    {{ at = {o.At}, chars = {{ {Set(o.Chars)}}}, "
            + (o.Chars.Count > 0 ? $"charsDay = {LuaString(DataCleanup.CharsDay(o))}, " : "")
            + $"before = {o.Before}, kinds = {{ {Set(o.Kinds)}}}, "
            + (o.BeforeDay.Length > 0 ? $"beforeDay = {LuaString(o.BeforeDay)}, " : "")
            + $"friendsBefore = {o.FriendsBefore} }},\n");
        return "  cleanup = {\n" + string.Concat(lines) + "  },\n";
    }

    // A Lua string literal for any text. "|" is doubled: in a game font string it starts a color or
    // link code, and "||" shows a plain "|".
    internal static string LuaString(string text)
    {
        var sb = new StringBuilder("\"");
        foreach (var c in text)
        {
            switch (c)
            {
                case '\\': sb.Append(@"\\"); break;
                case '"': sb.Append("\\\""); break;
                case '\n': sb.Append(@"\n"); break;
                case '\r': break;
                case '\t': sb.Append(@"\t"); break;
                case '|': sb.Append("||"); break;
                default: if (!char.IsControl(c)) sb.Append(c); break;
            }
        }
        return sb.Append('"').ToString();
    }

    public static void SetInterface(string flavorDir, int interfaceVersion)
    {
        var toc = TocPath(flavorDir);
        var text = File.ReadAllText(toc);
        Files.WriteAtomic(toc, InterfaceLine().Replace(text, $"## Interface: {interfaceVersion}", 1));
    }

    static readonly string[] TextExtensions = [".lua", ".toc", ".xml", ".md", ".txt"];

    static bool IsText(string fileName) => TextExtensions.Contains(Path.GetExtension(fileName), StringComparer.OrdinalIgnoreCase);

    static Stream OpenBundled(string fileName) =>
        Assembly.GetExecutingAssembly().GetManifestResourceStream(Prefix + fileName)
        ?? throw new InvalidOperationException($"Bundled addon file {fileName} is missing.");

    static string ReadBundled(string fileName)
    {
        using var r = new StreamReader(OpenBundled(fileName));
        return r.ReadToEnd();
    }

    static byte[] ReadBundledBytes(string fileName)
    {
        using var s = OpenBundled(fileName);
        using var bytes = new MemoryStream();
        s.CopyTo(bytes);
        return bytes.ToArray();
    }

    static string? ReadVersion(string toc)
    {
        var m = VersionLine().Match(toc);
        return m.Success ? m.Groups[1].Value.Trim() : null;
    }

    [GeneratedRegex(@"^##\s*Version:\s*(.+?)\s*$", RegexOptions.Multiline)]
    private static partial Regex VersionLine();

    [GeneratedRegex(@"^##\s*Interface:\s*(.+?)\s*$", RegexOptions.Multiline)]
    private static partial Regex InterfaceLine();
}
