namespace WoWCharacterTracker.Services;

// Moments come in bursts: a battleground ten times in an evening, a profession taken from 75 to 300
// in an afternoon. The feed shows one row per character, kind and day (the PC's own calendar day),
// at its newest moment, whatever came in between: "won 3, lost 2 in Warsong Gulch",
// "reached 150, 225, 300 Alchemy" (the highest in bold), "reached levels 4 to 6",
// "killed 4 bosses in Molten Core". Each row's hover lists the moments it stands for.
// Loot, mounts and the weekly satchel (items), a max-level ding and deaths always stand on their own.
static class MomentRuns
{
    // The runs of these events, given newest first; each run newest first, the runs in that order
    // (each at its newest moment). day: the calendar day of a time (tests pin it; else the PC's day).
    public static List<List<Entry>> Of(IEnumerable<Entry> newestFirst, Func<long, DateTime>? day = null)
    {
        day ??= LocalDay;
        var runs = new List<List<Entry>>();
        var open = new Dictionary<(string Guid, DateTime Day, string Key), List<Entry>>();
        foreach (var e in newestFirst)
        {
            if (Key(e) is { } key)
            {
                var at = (e.Guid, day(e.At), key);
                if (open.TryGetValue(at, out var run))
                {
                    run.Add(e);
                    continue;
                }
                open[at] = run = [e];
                runs.Add(run);
            }
            else runs.Add([e]);
        }
        return runs;
    }

    static DateTime LocalDay(long unixSeconds) => DateTimeOffset.FromUnixTimeSeconds(unixSeconds).LocalDateTime.Date;

    // What makes two moments of a day one row; null: never grouped.
    static string? Key(Entry e) => e.Kind switch
    {
        "level" => e.MaxLevel ? null : "level",
        "death" or "died" or "loot" or "mount" or "weekly" => null,
        "bg" => "bg\0" + e.Instance,
        "duel" or "makgora" => e.Kind + "\0" + e.Opponent,
        "profession" => "profession\0" + e.Profession,
        "reputation" => "reputation\0" + e.Reputation,
        "pvp" => "pvp\0" + e.Bracket,
        "mplus" or "achievement" => e.Kind,
        "boss" => "boss\0" + e.Instance,
        _ => HighlightText.Text(e) is { Length: > 0 } text ? e.Kind + "\0" + text : null,
    };

    // The line after the name for a run (newest first): a verb, steps before the subject ("150, 225, "),
    // the subject, and what follows it. Steps mean the subject is the highest, shown in bold.
    // A single moment says what it always says.
    public static RunLine Line(IReadOnlyList<Entry> run)
    {
        var latest = run[0];
        var (verb, subject) = HighlightText.Of(latest);
        (verb, subject) = HighlightText.AfterName(verb, subject);
        if (run.Count == 1) return new(verb, "", subject, "");
        var times = $" {run.Count} times";
        int lost = run.Count(e => e.Lost), won = run.Count - lost;
        switch (latest.Kind)
        {
            case "level":
                var levels = run.Select(e => e.Level).Distinct().Order().ToList();
                return levels.Count == 1 ? new(verb, "", subject, "")
                    : levels[^1] - levels[0] == levels.Count - 1 ? new("reached levels ", "", $"{levels[0]} to {levels[^1]}", "")
                    : new("reached levels ", Steps(levels.Select(l => l.ToString(System.Globalization.CultureInfo.InvariantCulture))), $"{levels[^1]}", "");
            case "profession" or "reputation" or "mplus" or "pvp":
                var steps = Steps(run.Reverse().Select(StepText));
                return new(verb, steps, subject, "");
            case "bg" when won > 0 && lost > 0:
                return new($"won {won}, lost {lost} in ", "", subject, "");
            case "duel" or "makgora":
                return new(Versus(latest.Kind, won, lost), "", latest.Opponent, "");
            case "boss":
                // One boss again and again: how many times, like the addon's runLine.
                return new("killed ", "", Few(run.Select(e => e.Boss), "bosses"),
                    (latest.Instance.Length > 0 ? $" in {latest.Instance}" : "") + (run.All(e => e.Boss == latest.Boss) ? times : ""));
            case "achievement":
                return new("earned ", "", Few(run.Select(e => e.Achievement), "achievements"), "");
            default:
                return new(verb, "", subject, times);
        }
    }

    // The steps reached before the highest, oldest first, each once: "150, 225, " ("" when none).
    static string Steps(IEnumerable<string> oldestFirst)
    {
        var all = oldestFirst.Distinct().ToList();
        return all.Count < 2 ? "" : string.Join(", ", all.SkipLast(1)) + ", ";
    }

    // What a milestone moment reached, without the rest: "225", "Honored".
    static string StepText(Entry e) => e.Kind == "reputation"
        ? Discord.EventEmbeds.ReputationReached(e)
        : e.Step.ToString(System.Globalization.CultureInfo.InvariantCulture);

    // Up to three names, oldest first ("Lucifron, Magmadar and Gehennas"), else how many ("8 bosses").
    static string Few(IEnumerable<string> newestFirst, string plural)
    {
        var names = newestFirst.Reverse().Distinct().ToList();
        if (names.Count > 3 || names.Any(n => n.Length == 0)) return $"{names.Count} {plural}";
        return Format.AndList(names);
    }

    // One line per moment of a run, newest first: "Level 6  ·  took 38m  ·  12h ago",
    // "Reached 225 Alchemy  ·  4h ago".
    public static IEnumerable<string> Lines(IReadOnlyList<Entry> run) =>
        run.Select(e => $"{Name(e)}  ·  {Detail(e)}");

    // A moment of a run on its own: "Level 6", "Reached 225 Alchemy", "Won Warsong Gulch".
    public static string Name(Entry e) => e.Kind == "level" ? $"Level {e.Level}" : HighlightText.Text(e);

    // A moment's time and when: "took 38m  ·  12h ago" for a timed level, else just "12h ago".
    public static string Detail(Entry e) =>
        (e.Kind == "level" && e.Seconds > 0 ? $"took {Format.Duration(e.Seconds)}  ·  " : "") + Format.Ago(e.At);

    // "won 3 duels against ", "lost 2 Mak'goras to ", "won 2, lost 1 duels against ".
    static string Versus(string kind, int won, int lost)
    {
        var what = kind == "duel" ? "duels" : "Mak'goras";
        if (lost == 0) return $"won {won} {what} against ";
        if (won == 0) return $"lost {lost} {what} to ";
        return $"won {won}, lost {lost} {what} against ";
    }
}

// A run's line after the name: "reached " + "150, 225, " + "300 Alchemy" (bold when there are steps) + "".
readonly record struct RunLine(string Verb, string Steps, string Subject, string Tail);
