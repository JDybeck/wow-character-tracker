namespace WoWCharacterTracker.Services;

// Friends' moments come in bursts: a battleground ten times in an evening. A run is one character
// doing the same thing again with nothing else of theirs in between (other characters' moments may
// come between), and the feed shows it once: "won 3, lost 2 in Darkspear Islands", at its latest
// time. Battlegrounds, duels and Mak'gora count wins and losses together; anything else groups when
// it says the same thing ("looted Felvine Seed 3 times"). Level-ups one after another (4, 5, 6) are
// one row too: "reached levels 4 to 6". A max-level ding and deaths always stand on their own.
static class MomentRuns
{
    // The runs of these events, given newest first; each run newest first, the runs in that order.
    // levelsOnly: only level-ups group (your own moments, each shared on its own).
    public static List<List<Entry>> Of(IEnumerable<Entry> newestFirst, bool levelsOnly = false)
    {
        var runs = new List<List<Entry>>();
        var open = new Dictionary<string, (string? Key, List<Entry> Run)>();
        foreach (var e in newestFirst)
        {
            var key = levelsOnly && e.Kind != "level" ? null : Key(e);
            if (key is not null && open.TryGetValue(e.Guid, out var last) && last.Key == key
                && (e.Kind != "level" || last.Run[^1].Level == e.Level + 1))
            {
                last.Run.Add(e);
                continue;
            }
            var run = new List<Entry> { e };
            runs.Add(run);
            open[e.Guid] = (key, run);
        }
        return runs;
    }

    // What makes two moments the same; null: never grouped.
    static string? Key(Entry e) => e.Kind switch
    {
        "level" => e.MaxLevel ? null : "level",
        "death" => null,
        "bg" => "bg\0" + e.Instance,
        "duel" or "makgora" => e.Kind + "\0" + e.Opponent,
        _ => HighlightText.Text(e) is { Length: > 0 } text ? e.Kind + "\0" + text : null,
    };

    // The line after the name for a run (newest first): a verb, the subject, and what follows it.
    // A single moment says what it always says.
    public static (string Verb, string Subject, string Tail) Line(IReadOnlyList<Entry> run)
    {
        var latest = run[0];
        var (verb, subject) = HighlightText.Of(latest);
        (verb, subject) = HighlightText.AfterName(verb, subject);
        if (run.Count == 1) return (verb, subject, "");
        if (latest.Kind == "level") return ("reached levels ", $"{run[^1].Level} to {latest.Level}", "");
        var times = $" {run.Count} times";
        int lost = run.Count(e => e.Lost), won = run.Count - lost;
        return latest.Kind switch
        {
            "bg" when won > 0 && lost > 0 => ($"won {won}, lost {lost} in ", subject, ""),
            "bg" => (verb, subject, times),
            "duel" or "makgora" => (Versus(latest.Kind, won, lost), latest.Opponent, ""),
            _ => (verb, subject, times),
        };
    }

    // One line per level of a run of level-ups, newest first: "Level 6  ·  took 38m  ·  12h ago".
    public static IEnumerable<string> LevelLines(IReadOnlyList<Entry> run) =>
        run.Select(e => $"Level {e.Level}  ·  {LevelDetail(e)}");

    // A level's time and when: "took 38m  ·  12h ago", just "12h ago" when it wasn't timed.
    public static string LevelDetail(Entry e) =>
        (e.Seconds > 0 ? $"took {Format.Duration(e.Seconds)}  ·  " : "") + Format.Ago(e.At);

    // "won 3 duels against ", "lost 2 Mak'goras to ", "won 2, lost 1 duels against ".
    static string Versus(string kind, int won, int lost)
    {
        var what = kind == "duel" ? "duels" : "Mak'goras";
        if (lost == 0) return $"won {won} {what} against ";
        if (won == 0) return $"lost {lost} {what} to ";
        return $"won {won}, lost {lost} {what} against ";
    }
}
