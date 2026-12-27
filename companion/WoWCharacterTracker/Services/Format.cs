using System.Text.RegularExpressions;

namespace WoWCharacterTracker.Services;

static partial class Format
{
    // The name posts use, from the tab's NameStyle: "full", "first" or "last" (surname, if there is one).
    public static string Name(string first, string surname, string style) => style switch
    {
        _ when surname.Length == 0 => first,
        "first" => first,
        "last" => surname,
        _ => $"{first} {surname}",
    };

    // "1 character", "3 characters" (plural defaults to the word plus "s").
    public static string Count(int n, string word, string? plural = null) => $"{n} {(n == 1 ? word : plural ?? word + "s")}";

    // Discord can't show item icons in text, so professions get a plain emoji each.
    static readonly Dictionary<string, string> ProfessionEmoji = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Alchemy"] = "⚗️", ["Blacksmithing"] = "🔨", ["Enchanting"] = "✨", ["Engineering"] = "⚙️",
        ["Herbalism"] = "🌿", ["Leatherworking"] = "🧥", ["Mining"] = "⛏️", ["Skinning"] = "🔪",
        ["Tailoring"] = "🧵", ["Inscription"] = "📜", ["Jewelcrafting"] = "💎", ["Cooking"] = "🍳",
        ["Fishing"] = "🎣", ["First Aid"] = "🩹", ["Archaeology"] = "🏺",
    };

    // "Mining 150/225, Herbalism 75" -> "⛏️ Mining 150, 🌿 Herbalism 75" (posts keep their wording, no max)
    // "Alpha", "Alpha and Beta", "Alpha, Beta and Gamma"; past max names, "Alpha, Beta and 3 more".
    public static string AndList(IReadOnlyList<string> names, int max = 6)
    {
        if (names.Count > max) return string.Join(", ", names.Take(max)) + $" and {names.Count - max} more";
        return names.Count <= 1 ? string.Join("", names) : string.Join(", ", names.Take(names.Count - 1)) + " and " + names[^1];
    }

    // The "Are you sure?" line for deleting a tag that characters or webhooks still use.
    public static string DeleteTagQuestion(string tag, IReadOnlyList<string> characters, IReadOnlyList<string> webhooks,
        IReadOnlyList<string>? turnedOff = null)
    {
        var text = $"Delete the tag \"{tag}\"?";
        if (characters.Count > 0)
            text += characters.Count == 1 ? $" It's on {characters[0]}." : $" It's on {characters.Count} characters: {AndList(characters)}.";
        if (webhooks.Count > 0)
            text += webhooks.Count == 1 ? $" The webhook {webhooks[0]} posts by it." : $" The webhooks {AndList(webhooks)} post by it.";
        text += " It's taken off all of them.";
        if (turnedOff is { Count: > 0 })
            text += turnedOff.Count == 1 ? $" {turnedOff[0]} has no other tag, so it's turned off." : $" {AndList(turnedOff)} have no other tag, so they're turned off.";
        return text;
    }

    public static string ProfessionsWithEmoji(string professions) => string.Join(", ", ProfessionSkills.Parse(professions)
        .Select(p => ProfessionEmoji.TryGetValue(p.Name, out var emoji) ? $"{emoji} {p.Text}" : p.Text));

    // Crests as text: "id~qty~name,..." (or the older "Name 45, Name 120") -> "Name 45, Name 120"
    public static string Crests(string crests)
    {
        if (!crests.Contains('~')) return crests;
        return string.Join(", ", crests.Split(',').Select(c => c.Split('~')).Where(p => p.Length >= 3).Select(p => $"{p[2]} {p[1]}"));
    }

    // The Retail keystone: "12~503~Ara-Kara, City of Echoes" -> "+12 Ara-Kara, City of Echoes"; "" for
    // none ("none") or not known.
    // The talent split without empty trees, as the addon shows it (Ui.lua talentText):
    // "Beast Mastery 31 / Marksmanship 9 / Survival 0" -> "Beast Mastery 31 / Marksmanship 9". Parts
    // without a number stay; "" when every tree is empty.
    public static string TalentsWithPoints(string talents) => string.Join(" / ", talents.Split('/')
        .Select(p => p.Trim()).Where(p => p.Length > 0 && !System.Text.RegularExpressions.Regex.IsMatch(p, @"\s0+$")));

    // The talent split as numbers only: "Arms 31 / Fury 20 / Protection 0" -> "31/20/0".
    public static string TalentNumbers(string talents) => string.Join("/", talents.Split('/')
        .Select(p => System.Text.RegularExpressions.Regex.Match(p, @"\d+\s*$").Value.Trim()).Where(n => n.Length > 0));

    public static string Keystone(string keystone)
    {
        var p = keystone.Split('~', 3);
        if (p.Length < 3 || !int.TryParse(p[0], out var level) || level <= 0) return "";
        return $"+{level} {p[2]}".TrimEnd();
    }

    // GetPersonalRatedInfo's bracket numbers as the addon sends them in pvpRatings.
    static readonly Dictionary<int, string> PvpBrackets = new()
    {
        [1] = "2v2", [2] = "3v3", [4] = "RBG", [7] = "Solo Shuffle", [9] = "Blitz",
    };

    // The Retail ratings, Mythic+ first, then the PvP brackets in the game's order: score 2850 and
    // "2~1850,7~2100" -> (Mythic+, 2850), (3v3, 1850), (Solo Shuffle, 2100). Zeros, unknown brackets
    // and broken parts are left out.
    public static IReadOnlyList<(string Name, int Rating)> Ratings(int mplusScore, string pvpRatings)
    {
        var list = new List<(string, int)>();
        if (mplusScore > 0) list.Add(("Mythic+", mplusScore));
        var pvp = pvpRatings.Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(p => p.Split('~'))
            .Where(p => p.Length == 2 && int.TryParse(p[0], out _) && int.TryParse(p[1], out var r) && r > 0)
            .Select(p => (Bracket: int.Parse(p[0]), Rating: int.Parse(p[1])))
            .Where(p => PvpBrackets.ContainsKey(p.Bracket))
            .OrderBy(p => p.Bracket);
        foreach (var (bracket, rating) in pvp) list.Add((PvpBrackets[bracket], rating));
        return list;
    }

    // "Mythic+ 2850, 3v3 1850" (the stream card), "" without ratings.
    public static string RatingsText(int mplusScore, string pvpRatings) =>
        string.Join(", ", Ratings(mplusScore, pvpRatings).Select(r => $"{r.Name} {r.Rating}"));

    public static string Duration(long seconds)
    {
        var ts = TimeSpan.FromSeconds(seconds);
        if (ts.TotalHours >= 1) return $"{(int)ts.TotalHours}h {ts.Minutes}m";
        if (ts.TotalMinutes >= 1) return $"{ts.Minutes}m {ts.Seconds}s";
        return $"{ts.Seconds}s";
    }

    // A run's time the way the game's timer shows it: "32:15", "1:02:09".
    public static string Clock(long seconds)
    {
        var ts = TimeSpan.FromSeconds(seconds);
        return ts.TotalHours >= 1 ? $"{(int)ts.TotalHours}:{ts.Minutes:00}:{ts.Seconds:00}" : $"{ts.Minutes}:{ts.Seconds:00}";
    }

    // "+12 Ara-Kara, City of Echoes" for a Mythic+ run.
    public static string KeyRun(Entry e) => $"+{e.KeyLevel} {(e.Instance.Length > 0 ? e.Instance : "Mythic+")}";

    // Longer form for total /played, e.g. "2d 3h 10m".
    public static string Played(long seconds)
    {
        var ts = TimeSpan.FromSeconds(seconds);
        if (ts.TotalDays >= 1) return $"{(int)ts.TotalDays}d {ts.Hours}h {ts.Minutes}m";
        return Duration(seconds);
    }

    // A release's notes (CHANGELOG markdown) as plain text for the update banner: no ** or `,
    // bullets as dots, sub-bullets indented, section headings as plain lines. What the release workflow
    // adds for the GitHub page only (from a <!-- release-page --> line, or the "Which file?" note of
    // releases made before that marker) is left out.
    public static string ReleaseNotes(string markdown) => string.Join("\n", ForTheApp(markdown).Trim().Split('\n').Select(line =>
    {
        line = PlainNotes(line.TrimEnd('\r'));
        if (line.StartsWith("### ", StringComparison.Ordinal)) return line[4..];
        if (line.StartsWith("  - ", StringComparison.Ordinal)) return "      ◦ " + line[4..];
        if (line.StartsWith("- ", StringComparison.Ordinal)) return "• " + line[2..];
        return line;
    }));

    static string ForTheApp(string markdown)
    {
        var lines = markdown.Split('\n');
        var cut = Array.FindIndex(lines, l => l.TrimStart().StartsWith("<!-- release-page", StringComparison.Ordinal)
            || l.TrimStart().StartsWith("**Which file?**", StringComparison.Ordinal));
        return cut < 0 ? markdown : string.Join("\n", lines[..cut]);
    }

    // Changelog text without its ** and ` marks, and links as their text.
    public static string PlainNotes(string text) => MarkdownLink().Replace(text.Replace("**", "").Replace("`", ""), "$1");

    [System.Text.RegularExpressions.GeneratedRegex(@"\[([^\]]+)\]\((?:https?://[^)\s]+)\)")]
    private static partial System.Text.RegularExpressions.Regex MarkdownLink();

    // Copper as gold, silver and copper.
    public static (long Gold, long Silver, long Copper) Coins(long copper) => (copper / 10000, copper / 100 % 100, copper % 100);

    // "12,345" the same on every PC (the game shows gold that way, whatever Windows' language).
    public static string Thousands(long n) => n.ToString("N0", System.Globalization.CultureInfo.InvariantCulture);

    // Copper as "12,345g 34s 56c", leaving out leading zero parts.
    public static string Money(long copper)
    {
        var (g, s, c) = Coins(copper);
        if (g > 0) return $"{Thousands(g)}g {s}s {c}c";
        if (s > 0) return $"{s}s {c}c";
        return $"{c}c";
    }

    // A price as the game's vendor shows it, zero parts left out: "100g", "12g 50s", "75s".
    public static string Price(long copper)
    {
        var (g, s, c) = Coins(copper);
        var parts = new List<string>();
        if (g > 0) parts.Add($"{Thousands(g)}g");
        if (s > 0) parts.Add($"{s}s");
        if (c > 0 && g == 0) parts.Add($"{c}c");
        return parts.Count > 0 ? string.Join(" ", parts) : "0c";
    }

    // Copper as whole gold: "12,345g".
    public static string Gold(long copper) => $"{Thousands(Coins(copper).Gold)}g";

    // "840 KB", "77.1 MB".
    public static string Size(long bytes) => bytes switch
    {
        < 1_000 => $"{bytes} bytes",
        < 1_000_000 => $"{bytes / 1e3:0} KB",
        < 1_000_000_000 => $"{bytes / 1e6:0.0} MB",
        _ => $"{bytes / 1e9:0.0} GB",
    };

    // A line from the game's tooltip as the addon saved it: "|4Min:Min;" grammar codes (singular:plural,
    // picked by the number before it) resolved, and the line breaks the addon turned into runs of
    // spaces put back.
    public static string TooltipLine(string text)
    {
        text = GrammarCode().Replace(text, m =>
        {
            var number = m.Groups["number"].Value;
            var word = number == "1" ? m.Groups["one"].Value : m.Groups["many"].Value;
            return number + m.Groups["space"].Value + word;
        });
        return LineBreak().Replace(text, "\n");
    }

    // "Enchant Helm - Empowered Blessing of Speed" as "Empowered Blessing of Speed": shown under the
    // item, the slot goes without saying. Enchants without that prefix ("+41 Agility") stay as they are.
    public static string EnchantName(string text) => EnchantSlot().Replace(text, "");

    // The game's text codes out of a saved tooltip line: colors ("|cffRRGGBB", Retail's named
    // "|cnIQ4:"), "|r", icons ("|A...|a", "|T...|t"). The addon cleans its lines since 0.29.0, older
    // saved files still have Retail's named colors in them.
    public static string GameText(string text) => GameCode().Replace(text, "");

    public static string Quality(int q) => q switch { 3 => "Rare", 4 => "Epic", 5 => "Legendary", 6 => "Artifact", _ => "" };

    public static string Ago(long unixSeconds)
    {
        if (unixSeconds <= 0) return "";
        var span = DateTimeOffset.UtcNow - DateTimeOffset.FromUnixTimeSeconds(unixSeconds);
        if (span.TotalMinutes < 1) return "just now";
        if (span.TotalHours < 1) return $"{(int)span.TotalMinutes}m ago";
        if (span.TotalDays < 1) return $"{(int)span.TotalHours}h ago";
        if (span.TotalDays < 30) return $"{(int)span.TotalDays}d ago";
        return DateTimeOffset.FromUnixTimeSeconds(unixSeconds).LocalDateTime.ToString("yyyy-MM-dd");
    }

    // "30 |4Sec:Sec;": the number before it (if any), then the singular and plural word.
    [GeneratedRegex(@"(?<number>\d+(?:[.,]\d+)?)?(?<space>\s*)\|4(?<one>[^:;|]*):(?<many>[^;|]*);")]
    private static partial Regex GrammarCode();

    [GeneratedRegex(" {2,}")]
    private static partial Regex LineBreak();

    [GeneratedRegex("^Enchant [^-]+ - ")]
    private static partial Regex EnchantSlot();

    [GeneratedRegex(@"\|c[0-9a-fA-F]{8}|\|cn[^:|]*:|\|r|\|A.*?\|a|\|T.*?\|t")]
    private static partial Regex GameCode();
}
