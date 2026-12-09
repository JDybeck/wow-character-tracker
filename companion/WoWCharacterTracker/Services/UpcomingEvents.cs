using System.Globalization;

namespace WoWCharacterTracker.Services;

// One line of Home's Calendar card: "Tomorrow 19:00  Raid night  Aria  ✓ Signed up".
// Tone: "done" (signed up, confirmed...), "todo" (yours to answer) or "" (nothing to answer).
sealed record UpcomingEvent(string Title, string When, string Who, string Status, string Tone, long Starts)
{
    public bool IsDone => Tone == "done";
    public bool IsTodo => Tone == "todo";
}

// The game calendar's events of your characters (Calendar.lua, saved per character) for Home's
// Calendar card. It's about what to sign up for or has been signed up for: guild events, invites
// and community events, one line each, the same event seen by several characters once. Holidays
// only get one short line under them; raid resets aren't shown. Anything already over is left out.
static class UpcomingEvents
{
    public const int Shown = 6;
    const int HolidaysShown = 3;
    const long EventLasts = 2 * 3600; // an event without an end counts as over 2 hours after its start
    const long HolidayWindow = 7 * 86400; // holidays on now or starting within a week

    static readonly CultureInfo C = CultureInfo.InvariantCulture;
    static readonly HashSet<string> SignUps = ["invite", "guild", "community", "announcement"];

    static List<CalendarEvent> Live(IEnumerable<CalendarEvent> events, IReadOnlyDictionary<string, string> names, long at) =>
        [.. events.Where(e => names.ContainsKey(e.Guid) && (e.Ends > 0 ? e.Ends : e.Starts + EventLasts) > at)];

    // names: the characters shown in this game tab (guid -> name); events of others (removed, ignored) are left out.
    public static List<UpcomingEvent> Build(IEnumerable<CalendarEvent> events, IReadOnlyDictionary<string, string> names, DateTimeOffset now, int max = Shown)
    {
        var at = now.ToUnixTimeSeconds();
        var rows = new List<UpcomingEvent>();
        foreach (var g in Live(events, names, at).Where(e => SignUps.Contains(e.Kind)).GroupBy(e => (e.Kind, e.Title, e.Starts)))
        {
            var e = g.First();
            var who = g.Select(x => names[x.Guid]).Distinct().ToList();
            // An announcement is only news; for the rest, the answer when your characters agree on it.
            var answers = g.Select(x => x.Status).Distinct().ToList();
            var (status, tone) = e.Kind == "announcement" ? ("", "") : answers.Count == 1 ? Status(answers[0]) : ("", "");
            rows.Add(new UpcomingEvent(e.Title, Time(e.Starts, now), Who(who), status, tone, e.Starts));
        }
        return [.. rows.OrderBy(r => r.Starts).ThenBy(r => r.Title, StringComparer.CurrentCultureIgnoreCase).Take(max)];
    }

    // "Holidays: Darkmoon Faire until Mon 14 Dec · Fishing Extravaganza Sun 13 Dec +2 more", "" when none.
    public static string Holidays(IEnumerable<CalendarEvent> events, IReadOnlyDictionary<string, string> names, DateTimeOffset now)
    {
        var at = now.ToUnixTimeSeconds();
        var list = Live(events, names, at)
            .Where(e => e.Kind == "holiday" && e.Starts <= at + HolidayWindow)
            .GroupBy(e => (e.Title, e.Starts)).Select(g => g.First())
            .OrderBy(e => e.Starts > at).ThenBy(e => e.Starts > at ? e.Starts : e.Ends)
            .ToList();
        if (list.Count == 0) return "";
        var shown = list.Take(HolidaysShown).Select(e => e.Starts <= at
            ? e.Ends > 0 ? $"{e.Title} until {Date(e.Ends, now)}" : e.Title
            : $"{e.Title} from {Date(e.Starts, now)}");
        var more = list.Count > HolidaysShown ? $" +{list.Count - HolidaysShown} more" : "";
        return $"Holidays: {string.Join(" · ", shown)}{more}";
    }

    static DateTime Local(long unix, DateTimeOffset now) => DateTimeOffset.FromUnixTimeSeconds(unix).ToOffset(now.Offset).DateTime;

    // "Today 20:00", "Tomorrow 20:00", "Wed 17 Dec 20:00".
    internal static string Time(long unix, DateTimeOffset now)
    {
        var t = Local(unix, now);
        var days = (t.Date - now.DateTime.Date).Days;
        var day = days switch { 0 => "Today", 1 => "Tomorrow", _ => t.ToString("ddd d MMM", C) };
        return $"{day} {t.ToString("HH:mm", C)}";
    }

    // "today", "tomorrow", "Sun 14 Dec".
    static string Date(long unix, DateTimeOffset now)
    {
        var t = Local(unix, now);
        return (t.Date - now.DateTime.Date).Days switch { 0 => "today", 1 => "tomorrow", _ => t.ToString("ddd d MMM", C) };
    }

    static string Who(List<string> names) => names.Count switch
    {
        0 => "",
        1 or 2 => string.Join(", ", names),
        _ => $"{names[0]} +{names.Count - 1}",
    };

    // The answer and whether it's settled. No answer on an event you can join reads "Sign up".
    static (string, string) Status(string status) => status switch
    {
        "signedup" => ("Signed up", "done"),
        "confirmed" => ("Confirmed", "done"),
        "accepted" => ("Accepted", "done"),
        "standby" => ("Standby", "done"),
        "tentative" => ("Tentative", "todo"),
        "invited" => ("Not answered", "todo"),
        "out" => ("Out", ""),
        _ => ("Sign up", "todo"),
    };
}
