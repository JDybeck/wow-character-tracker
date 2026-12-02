namespace WoWCharacterTracker.Services;

// What a highlight says, the same everywhere: the character's details in the app, the stream
// overlay's highlights box and the stream text files. A verb and a subject, so the app can color
// the subject ("Won a duel against " + "Grimtusk").
static class HighlightText
{
    public static (string Verb, string Subject) Of(Entry e) => e.Kind switch
    {
        "level" => (e.MaxLevel ? "Reached max level " : "Reached level ", e.Level.ToString(System.Globalization.CultureInfo.InvariantCulture)),
        "boss" => ("Killed ", e.Boss + (e.Instance.Length > 0 ? $" ({e.Instance})" : "")),
        "run" => (e.Cleared ? "Cleared " : "Ran ", e.Instance),
        "keyrun" => (e.Timed ? "Timed " : "Finished ", Format.KeyRun(e) + (e.Timed ? $" (+{e.Upgrades})" : " (over time)")),
        "loot" => ("Looted ", e.Item),
        "mount" => (e.Bought ? "Bought " : "Got ", e.Mount),
        "duel" when e.Lost => (e.Fled ? "Ran from a duel with " : "Lost a duel to ", e.Opponent),
        "duel" => ("Won a duel against ", e.Opponent),
        "makgora" when e.Lost => ("Lost a Mak'gora to ", e.Opponent),
        "makgora" => ("Won a Mak'gora against ", e.Opponent),
        "bg" => (e.Lost ? "Lost " : "Won ", e.Instance.Length > 0 ? e.Instance : "a battleground"),
        "profession" => ("Reached ", $"{e.Step} {e.Profession}"),
        "achievement" => ("Earned ", e.Achievement),
        "reputation" => ("Reached ", $"{EventEmbeds.ReputationReached(e)} with {(e.Reputation.Length > 0 ? e.Reputation : "a faction")}"),
        "weekly" => ("Got ", e.Item + (e.Sell > 0 ? $" ({Format.Price(e.Sell)})" : "") + " from the weekly satchel"),
        "mplus" => ("Reached ", $"{e.Step} Mythic+ rating" + (e.Rating > 0 ? $" ({e.Rating})" : "")),
        "pvp" => ("Reached ", $"{e.Step} in {e.Bracket}" + (e.Rating > 0 ? $" ({e.Rating})" : "")),
        "death" => ("", $"Died at level {e.Level}" + (e.Killer.Length > 0 ? $", killed by {e.Killer}" : "")),
        "died" => ("", $"Died at level {e.Level}" + (e.Killer.Length > 0 ? $", killed by {e.Killer}" : "") + (e.Pvp ? " (PvP)" : "")),
        _ => ("", ""),
    };

    // The same after a name: "Kitty Pryde " + "looted " + "Felvine Seed", "Zeb " + "" + "died at level 40".
    public static (string Verb, string Subject) AfterName(string verb, string subject) =>
        verb.Length > 0 ? (Lower(verb), subject) : ("", Lower(subject));

    static string Lower(string s) => s.Length > 0 ? char.ToLowerInvariant(s[0]) + s[1..] : s;

    // The whole line, "" when the event has nothing to say (an item or opponent we don't know).
    public static string Text(Entry e)
    {
        var (verb, subject) = Of(e);
        return subject.Length == 0 ? "" : verb + subject;
    }
}
