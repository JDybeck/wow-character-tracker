using System.Globalization;

namespace WoWCharacterTracker.Services;

// One line of Home's Calendar card: "Tomorrow 19:00  Raid night  Aria  ✓ Signed up".
// Tone: "done" (signed up, confirmed...), "todo" (yours to answer) or "" (nothing to answer).
sealed record UpcomingEvent(string Title, string When, string Who, string Status, string Tone, long Starts)
{
    public bool IsDone => Tone == "done";
    public bool IsTodo => Tone == "todo";
}

// A holiday under the Calendar card's events: "Darkmoon Faire", "Until Mon 14 Dec", with a related
// icon from Wowhead where there is one (else the card's calendar glyph). IsNow: it's on right now.
// Url: Wowhead's search for it in this game's version (forever/ or the main site for Retail), which lists the event.
sealed record HolidayRow(string Title, string When, string? IconUrl, bool IsNow, string Url = "");

// The game calendar's events of your characters (Calendar.lua, saved per character) for Home's
// Calendar card. It's about what to sign up for or has been signed up for: guild events, invites
// and community events, one line each, the same event seen by several characters once. Holidays on
// now or within a week follow in a short list of their own; raid resets aren't shown. Anything already over is left out.
static class UpcomingEvents
{
    public const int Shown = 6;
    const int HolidaysShown = 4;
    const long ShortHoliday = 12 * 3600; // a few hours on one day (Stranglethorn Fishing Extravaganza): its hours, not its dates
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

    // The holidays on now (first) or starting within a week, each once.
    // wowheadPath: the game's part of Wowhead links (Flavor.WowheadPath: "forever/", "" for Retail).
    public static List<HolidayRow> Holidays(IEnumerable<CalendarEvent> events, IReadOnlyDictionary<string, string> names, DateTimeOffset now, string wowheadPath = "")
    {
        var at = now.ToUnixTimeSeconds();
        return [.. Live(events, names, at)
            .Where(e => e.Kind == "holiday" && e.Starts <= at + HolidayWindow)
            .GroupBy(e => (e.Title, e.Starts)).Select(g => g.First())
            .OrderBy(e => e.Starts > at).ThenBy(e => e.Starts > at ? e.Starts : e.Ends)
            .Take(HolidaysShown)
            .Select(e => new HolidayRow(e.Title, HolidayWhen(e, now), HolidayIcon(e.Title) is { } icon ? Wowhead.IconUrl(icon) : null, e.Starts <= at,
                HolidayUrl(e.Title, wowheadPath)))];
    }

    // Wowhead has a page per holiday, but its ids aren't in the game's calendar: its search finds the
    // holiday among that game version's events.
    internal static string HolidayUrl(string title, string wowheadPath) =>
        $"https://www.wowhead.com/{wowheadPath}search?q={Uri.EscapeDataString(title)}";

    // On now: "Until Mon 14 Dec", or "Now until 16:00" for a short one. Coming: "Sun 13 Dec 14:00-16:00"
    // for a short one, else "Tue 15 Dec - Sat 2 Jan". Without an end: "Now", "From Tue 15 Dec".
    internal static string HolidayWhen(CalendarEvent e, DateTimeOffset now)
    {
        var at = now.ToUnixTimeSeconds();
        var isShort = e.Ends > 0 && e.Ends - e.Starts <= ShortHoliday;
        var end = Local(e.Ends, now).ToString("HH:mm", C);
        if (e.Starts <= at)
            return e.Ends <= 0 ? "Now" : isShort ? $"Now until {end}" : $"Until {Date(e.Ends, now)}";
        if (e.Ends <= 0) return $"From {Date(e.Starts, now)}";
        return isShort ? $"{Time(e.Starts, now)}\u2013{end}" : $"{Capital(Date(e.Starts, now))} \u2013 {Date(e.Ends, now)}";
    }

    static string Capital(string s) => s.Length > 0 ? char.ToUpperInvariant(s[0]) + s[1..] : s;

    // A Wowhead icon that goes with the holiday, by its name (the game's own holiday art isn't on Wowhead).
    internal static string? HolidayIcon(string title)
    {
        var t = title.ToLowerInvariant();
        foreach (var (word, icon) in HolidayIcons)
            if (t.Contains(word, StringComparison.Ordinal)) return icon;
        return null;
    }

    static readonly (string Word, string Icon)[] HolidayIcons =
    [
        ("darkmoon", "inv_misc_ticket_darkmoon_01"),
        ("winter veil", "achievement_worldevent_merrymaker"),
        ("fishing", "inv_fishingpole_02"),
        ("arathi", "inv_jewelry_amulet_07"),
        ("warsong", "inv_misc_rune_07"),
        ("alterac", "inv_jewelry_necklace_21"),
        ("call to arms", "inv_bannerpvp_01"),
        ("hallow", "inv_misc_bag_28_halloween"),
        ("lunar", "inv_misc_elvencoins"),
        ("brewfest", "inv_cask_01"),
        ("midsummer", "spell_fire_fire"),
    ];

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
