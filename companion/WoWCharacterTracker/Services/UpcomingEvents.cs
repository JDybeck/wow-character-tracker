using System.Globalization;

namespace WoWCharacterTracker.Services;

// One row of Home's Upcoming list: "Molten Core" on 17 DEC, "Today 20:00", "Guild event · Raid · Signed up · Aria".
// Day and Month fill the little date chip; an ongoing holiday shows NOW instead.
sealed record UpcomingEvent(string Title, string When, string Detail, string Day, string Month, string Kind, long Starts);

// The game calendar's events of your characters (Calendar.lua, saved per character) as one list:
// the same event seen by several characters (a guild event, a holiday) is one row that names them,
// raid resets are one row for the next reset, and anything already over is left out.
static class UpcomingEvents
{
    public const int Shown = 8;
    const long EventLasts = 2 * 3600; // an event without an end counts as over 2 hours after its start

    static readonly CultureInfo C = CultureInfo.InvariantCulture;

    // names: the characters shown in this game tab (guid -> name); events of others (removed, ignored) are left out.
    public static List<UpcomingEvent> Build(IEnumerable<CalendarEvent> events, IReadOnlyDictionary<string, string> names, DateTimeOffset now, int max = Shown)
    {
        var at = now.ToUnixTimeSeconds();
        var live = events.Where(e => names.ContainsKey(e.Guid) && (e.Ends > 0 ? e.Ends : e.Starts + EventLasts) > at).ToList();
        var rows = new List<UpcomingEvent>();

        foreach (var g in live.Where(e => e.Kind != "reset").GroupBy(e => (e.Kind, e.Title, e.Starts)))
        {
            var e = g.First();
            var who = g.Select(x => names[x.Guid]).Distinct().ToList();
            var holiday = e.Kind == "holiday";
            var ongoing = e.Starts <= at;
            var parts = new List<string> { KindLabel(e.Kind) };
            if (TypeLabel(e.Type) is { Length: > 0 } type) parts.Add(type);
            // An answer only says something for one character; with several, theirs can differ.
            if (who.Count == 1 && StatusLabel(e.Status) is { Length: > 0 } status) parts.Add(status);
            if (!holiday) parts.Add(Who(who));
            var when = holiday
                ? ongoing ? e.Ends > 0 ? $"Until {Date(e.Ends, now)}" : "Now" : $"From {Date(e.Starts, now)}"
                : Time(e.Starts, now);
            var local = Local(e.Starts, now);
            rows.Add(new UpcomingEvent(e.Title, when, string.Join(" · ", parts.Where(p => p.Length > 0)),
                holiday && ongoing ? "NOW" : local.Day.ToString(C), holiday && ongoing ? "" : local.ToString("MMM", C).ToUpperInvariant(),
                e.Kind, ongoing ? at : e.Starts));
        }

        // The next raid reset: every raid resets at the same time, so one row names them.
        if (live.Where(e => e.Kind == "reset").GroupBy(e => e.Starts).MinBy(g => g.Key) is { } reset)
        {
            var local = Local(reset.Key, now);
            rows.Add(new UpcomingEvent("Raid reset", Time(reset.Key, now),
                string.Join(", ", reset.Select(e => e.Title).Distinct().Order(StringComparer.CurrentCultureIgnoreCase)),
                local.Day.ToString(C), local.ToString("MMM", C).ToUpperInvariant(), "reset", reset.Key));
        }

        return [.. rows.OrderBy(r => r.Starts).ThenBy(r => r.Title, StringComparer.CurrentCultureIgnoreCase).Take(max)];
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

    static string KindLabel(string kind) => kind switch
    {
        "invite" => "Invite",
        "guild" => "Guild event",
        "announcement" => "Guild announcement",
        "community" => "Community event",
        "holiday" => "Holiday",
        _ => "",
    };

    static string TypeLabel(string type) => type switch
    {
        "raid" => "Raid",
        "dungeon" => "Dungeon",
        "pvp" => "PvP",
        "meeting" => "Meeting",
        _ => "",
    };

    static string StatusLabel(string status) => status switch
    {
        "invited" => "Not answered",
        "accepted" => "Accepted",
        "confirmed" => "Confirmed",
        "signedup" => "Signed up",
        "tentative" => "Tentative",
        "standby" => "Standby",
        "out" => "Out",
        _ => "",
    };
}
