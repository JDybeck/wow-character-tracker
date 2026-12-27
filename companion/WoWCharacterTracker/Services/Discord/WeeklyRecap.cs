using System.Globalization;

namespace WoWCharacterTracker.Services.Discord;

// The weekly recap: once a week, on the day and hour picked under Sharing (Sunday 20:00 by default,
// local time), one post to the tab's webhooks with what each of your characters did that week:
// "Levelled 41 to 48", the epics and mounts it got, bosses, quests, gold spent and made, item level, professions.
// Your own progress only, no comparing with friends (that's the Stats page). The app may be closed at
// that time, so a missed recap still posts when it opens, for the week up to the planned time,
// unless that was more than CatchUp ago (no recap days late).
static class WeeklyRecap
{
    public static readonly TimeSpan CatchUp = TimeSpan.FromDays(2);
    const int Color = GameColors.Gold;
    const int MaxTotal = 5800;    // Discord takes 6000 characters in all; the app's credit is added to the footer
    const int MaxCharacters = 24; // Discord takes 25 fields; the last says how many more there were
    const int Named = 3;          // epics, mounts, bosses...: the first three by name, then "and 2 more"

    // The latest planned time at or before now (the hour on that weekday, in now's offset).
    public static DateTimeOffset LastSlot(DateTimeOffset now, DayOfWeek day, int hour)
    {
        var back = ((int)now.DayOfWeek - (int)day + 7) % 7;
        var slot = new DateTimeOffset(now.Date.AddDays(-back).AddHours(Math.Clamp(hour, 0, 23)), now.Offset);
        return slot > now ? slot.AddDays(-7) : slot;
    }

    // The planned time of the recap to post now, or null: the latest one, when it hasn't been sent
    // (sentAt: the planned time of the last one that went out, unix seconds) and isn't too old.
    public static DateTimeOffset? Due(DateTimeOffset now, DayOfWeek day, int hour, long sentAt)
    {
        var slot = LastSlot(now, day, hour);
        if (slot.ToUnixTimeSeconds() <= sentAt || now - slot > CatchUp) return null;
        return slot;
    }

    // "16 to 22 November", "28 November to 4 December": the seven days up to at.
    public static string WeekText(DateTimeOffset at)
    {
        var first = at.Date.AddDays(-6);
        var last = at.Date;
        string Day(DateTime d) => d.Day.ToString(CultureInfo.InvariantCulture);
        string Month(DateTime d) => d.ToString("MMMM", CultureInfo.InvariantCulture);
        return first.Month == last.Month
            ? $"{Day(first)} to {Day(last)} {Month(last)}"
            : $"{Day(first)} {Month(first)} to {Day(last)} {Month(last)}";
    }

    // One of your characters as the recap names it. Level: the level it's at now.
    public sealed record Character(string Guid, string Name, int Level);

    // A character's week: its heading and a line per thing it did. Score: how much happened, for the order.
    public sealed record Week(string Title, IReadOnlyList<string> Lines, int Score);

    // Every character that did something in the seven days up to at, the busiest first.
    // events and days: your own (not friends'); days count by the addon's local date.
    // incognito: nothing from then is in it. A day's counts can't be split, so a day with any incognito
    // in it is left out whole.
    public static List<Week> Build(IEnumerable<Character> characters, IReadOnlyList<Entry> events, IReadOnlyList<DayTotals> days, DateTimeOffset at,
        IReadOnlyList<IncognitoWindow>? incognito = null)
    {
        var from = at.ToUnixTimeSeconds() - 7 * 86400L;
        var until = at.ToUnixTimeSeconds();
        var firstDay = at.Date.AddDays(-6).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var lastDay = at.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var inWeek = events.Where(e => e.At > from && e.At <= until && !IncognitoWindow.Any(incognito ?? [], e.At)).Select(e => e.Moment).ToLookup(e => e.Guid);
        var weekDays = DayHistory.OnePerDay(days.Where(d =>
            string.CompareOrdinal(d.Day, firstDay) >= 0 && string.CompareOrdinal(d.Day, lastDay) <= 0)).ToLookup(d => d.Guid);

        return [.. characters
            .Select(c => Of(c, [.. inWeek[c.Guid]], [.. weekDays[c.Guid].OrderBy(d => d.Day, StringComparer.Ordinal)], d => Hidden(d, incognito ?? [])))
            .OfType<Week>()
            .OrderByDescending(w => w.Score)
            .ThenBy(w => w.Title, StringComparer.CurrentCultureIgnoreCase)];
    }

    static bool Hidden(DayTotals d, IReadOnlyList<IncognitoWindow> incognito)
    {
        if (incognito.Count == 0 || !DateTime.TryParseExact(d.Day, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var day)) return false;
        var (from, until) = (new DateTimeOffset(day).ToUnixTimeSeconds(), new DateTimeOffset(day.AddDays(1)).ToUnixTimeSeconds());
        return incognito.Any(w => w.From < until && w.Until >= from);
    }

    static Week? Of(Character c, List<Entry> events, List<DayTotals> all, Func<DayTotals, bool> hidden)
    {
        var days = all.Where(d => !hidden(d)).ToList();
        var lines = new List<string>();
        var score = 0;
        void Add(string line, int weight = 1) { lines.Add(line); score += weight; }
        List<Entry> Kind(params string[] kinds) => [.. events.Where(e => kinds.Contains(e.Kind)).OrderBy(e => e.At)];

        // Levels: each once, from the level before the first ding to the last one.
        var levels = Kind("level").DistinctBy(e => e.Level).OrderBy(e => e.Level).ToList();
        if (levels.Count > 0)
        {
            var leveling = levels.Sum(e => e.Seconds);
            var line = levels.Count == 1
                ? $"Levelled from **{levels[0].Level - 1}** to **{levels[0].Level}**"
                : $"Levelled from **{levels[0].Level - 1}** to **{levels[^1].Level}** ({levels.Count} levels)";
            if (leveling > 0) line += $" in {Format.Played(leveling)}";
            if (levels.Any(e => e.MaxLevel)) line += ", reaching max level! 🎉";
            Add("⬆️ " + line, 10 * levels.Count);
        }

        var epics = Kind("loot").Where(e => e.Quality >= 4 && !e.Mat).ToList();
        if (epics.Count > 0)
            Add($"💜 {(epics.Count == 1 ? "New epic" : $"{epics.Count} new epics")}: {Names(epics.Select(e => e.Item))}", 5 * epics.Count);
        var mounts = Kind("mount");
        if (mounts.Count > 0)
            Add($"🐎 {(mounts.Count == 1 ? "New mount" : $"{mounts.Count} new mounts")}: {Names(mounts.Select(e => e.Mount))}", 5 * mounts.Count);

        var bosses = Kind("boss");
        if (bosses.Count > 0)
            Add($"💀 Killed {Names(bosses.Select(e => e.Boss).Distinct())}", 3 * bosses.Count);
        var keys = Kind("keyrun");
        if (keys.Count > 0)
        {
            var best = keys.MaxBy(e => (e.Timed, e.KeyLevel))!;
            Add($"🗝️ {Format.Count(keys.Count, "Mythic+ run")}, best {Format.KeyRun(best)}{(best.Timed ? " in time" : "")}", 3 * keys.Count);
        }

        // Professions: the highest skill reached in each.
        var professions = Kind("profession").Where(e => e.Profession.Length > 0)
            .GroupBy(e => e.Profession).Select(g => $"{g.Key} {g.Max(e => Math.Max(e.Rating, e.Step))}").ToList();
        if (professions.Count > 0) Add($"⚒️ Reached {Join(professions)}", 2 * professions.Count);

        var achievements = Kind("achievement").Where(e => e.Achievement.Length > 0).ToList();
        if (achievements.Count > 0) Add($"🏆 {Names(achievements.Select(e => e.Achievement))}", 3 * achievements.Count);

        var quests = days.Sum(d => d.Quests);
        if (quests > 0) Add($"📜 {Format.Count(quests, "quest")} done", quests / 10 + 1);

        var gathered = new[] { (days.Sum(d => d.Herbs), "herb"), (days.Sum(d => d.Ore), "vein"), (days.Sum(d => d.Skins), "skin"), (days.Sum(d => d.Fish), "fish") }
            .Where(x => x.Item1 > 0)
            .Select(x => x.Item2 == "fish" ? $"{x.Item1} fish" : Format.Count(x.Item1, x.Item2)).ToList();
        if (gathered.Count > 0) Add($"🌿 Gathered {Join(gathered)}");

        // Item level: from the first day's start to the last day's end.
        var ilvlFrom = days.Select(d => d.IlvlStart > 0 ? d.IlvlStart : d.Ilvl).FirstOrDefault(v => v > 0);
        var ilvlTo = days.Select(d => d.Ilvl).LastOrDefault(v => v > 0);
        if (ilvlFrom > 0 && Math.Round(ilvlTo - ilvlFrom, 1) >= 0.1)
            Add($"🛡️ Item level {Ilvl(ilvlFrom)} to **{Ilvl(ilvlTo)}**", 2);

        // Gold: what it spent and made over the week, each on its own (a 900g mount bought on a week
        // that made 600g is "Spent 900g, made 600g", not "Spent 300g"). Gold that changed between one
        // day's end and the next one's start (a change the addon hadn't saved yet at logout) counts
        // too, so spent minus made is what it had at the end against the start, apart from gold mailed
        // between your own characters. Under a gold either way is left out.
        var (spent, made) = (0L, 0L);
        DayTotals? before = null;
        foreach (var d in all.Where(d => d.Money > 0 || d.MoneyStart > 0))
        {
            if (hidden(d)) { before = null; continue; } // nor what changed around it
            var (s, m) = Gold(d);
            var between = before is null ? 0 : d.MoneyStart - before.Money;
            spent += s + Math.Max(0, -between);
            made += m + Math.Max(0, between);
            before = d;
        }
        var goldParts = new[] { (spent, "Spent"), (made, "Made") }
            .Where(x => x.Item1 >= 10000).OrderByDescending(x => x.Item1).ToList();
        if (goldParts.Count > 0)
        {
            var line = $"{goldParts[0].Item2} **{Format.Gold(goldParts[0].Item1)}**";
            if (goldParts.Count > 1) line += $", {goldParts[1].Item2.ToLowerInvariant()} {Format.Gold(goldParts[1].Item1)}";
            Add((goldParts[0].Item2 == "Spent" ? "💸 " : "💰 ") + line);
        }

        var duels = Kind("duel", "makgora").Count(e => !e.Lost);
        var bgs = Kind("bg").Count(e => !e.Lost);
        var wins = new[] { (duels, "duel"), (bgs, "battleground") }.Where(x => x.Item1 > 0).Select(x => Format.Count(x.Item1, x.Item2)).ToList();
        if (wins.Count > 0) Add($"⚔️ Won {Join(wins)}");

        var deaths = Kind("death").Count;
        if (deaths > 0) Add($"🪦 Died {(deaths == 1 ? "once" : $"{deaths} times")}", 0);

        return lines.Count == 0 ? null : new Week($"{c.Name}, level {c.Level}", lines, score);
    }

    // A day's gold spent and made, in copper. The addon counts both as the gold moves (Spent, Earned);
    // whatever its start and end differ by beyond that (days from before it counted, or a change it
    // missed) goes to spent or made by its sign. Gold mailed between your own characters is neither.
    internal static (long Spent, long Made) Gold(DayTotals d)
    {
        var rest = d.Money - d.MoneyStart - (d.Earned - d.Spent) - (d.FromAlts - d.ToAlts);
        return (d.Spent + Math.Max(0, -rest), d.Earned + Math.Max(0, rest));
    }

    // The post, or null when none of your characters did anything that week.
    public static Dictionary<string, object>? Embed(IReadOnlyList<Week> weeks, string footer, DateTimeOffset at)
    {
        if (weeks.Count == 0) return null;
        var fields = new List<object>();
        var length = 200 + footer.Length; // the title, the description and the last line
        foreach (var w in weeks.Take(MaxCharacters))
        {
            var value = Cut(string.Join("\n", w.Lines), 1024);
            length += w.Title.Length + value.Length;
            if (length > MaxTotal) break;
            fields.Add(new { name = w.Title, value, inline = false });
        }
        if (weeks.Count > fields.Count)
            fields.Add(new { name = "​", value = $"And {Format.Count(weeks.Count - fields.Count, "more character")} played.", inline = false });

        return new Dictionary<string, object>
        {
            ["title"] = "Weekly recap",
            ["description"] = $"The week of {WeekText(at)}: {Format.Count(weeks.Count, "character")} played.",
            ["color"] = Color,
            ["fields"] = fields,
            ["timestamp"] = at.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture),
            ["footer"] = new { text = footer }, // DiscordWebhook adds the app's name and logo
        };
    }

    // "**A**, **B** and 2 more"
    static string Names(IEnumerable<string> names)
    {
        var all = names.Where(n => n.Length > 0).ToList();
        if (all.Count == 0) return "";
        var shown = all.Take(Named).Select(n => $"**{n}**").ToList();
        return all.Count > Named ? $"{string.Join(", ", shown)} and {all.Count - Named} more" : Join(shown);
    }

    // "a", "a and b", "a, b and c"
    static string Join(IReadOnlyList<string> parts) =>
        parts.Count <= 1 ? string.Join("", parts) : $"{string.Join(", ", parts.Take(parts.Count - 1))} and {parts[^1]}";

    static string Ilvl(double v) => v.ToString("0.#", CultureInfo.InvariantCulture);

    static string Cut(string text, int max) => text.Length <= max ? text : text[..(max - 3)] + "...";
}
