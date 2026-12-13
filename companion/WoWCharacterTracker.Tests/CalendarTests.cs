using MoonSharp.Interpreter;

namespace WoWCharacterTracker.Tests;

// The game calendar on Home's Upcoming list: Calendar.lua reads it into the saved file,
// SavedVariables.ReadCalendar reads that, and UpcomingEvents makes the rows.
public class CalendarTests
{
    // 2026-12-09 12:00 UTC on this PC; the server's clock is an hour ahead.
    static readonly long Now = new DateTimeOffset(2026, 12, 9, 12, 0, 0, TimeSpan.Zero).ToUnixTimeSeconds();
    static long Utc(int month, int day, int hour) =>
        new DateTimeOffset(month == 1 ? 2027 : 2026, month, day, hour, 0, 0, TimeSpan.Zero).ToUnixTimeSeconds();

    const string FakeCalendar = """
        function time(t) if t then return os.time(t) end return NOW end
        local function at(y, m, d, h) return { year = y, month = m, monthDay = d, hour = h, minute = 0 } end
        C_DateAndTime = { GetCurrentCalendarTime = function() return at(2026, 12, 9, 13) end } -- server: an hour ahead
        local months = { [-1] = { 11, 2026, 30 }, [0] = { 12, 2026, 31 }, [1] = { 1, 2027, 31 }, [2] = { 2, 2027, 28 } }
        local days = {}
        local function add(o, d, e) days[o .. ":" .. d] = days[o .. ":" .. d] or {}; table.insert(days[o .. ":" .. d], e) end
        add(0, 9, { title = "Molten Core", calendarType = "GUILD_EVENT", eventType = 0, inviteStatus = 6, startTime = at(2026, 12, 9, 20), endTime = at(2026, 12, 9, 20) })
        add(0, 9, { title = "Over already", calendarType = "PLAYER", eventType = 4, inviteStatus = 3, startTime = at(2026, 12, 9, 8), endTime = at(2026, 12, 9, 8) })
        add(0, 9, { title = "Molten Core", calendarType = "RAID_LOCKOUT", startTime = at(2026, 12, 15, 8) })
        add(0, 10, { title = "Not going", calendarType = "PLAYER", eventType = 1, inviteStatus = 2, startTime = at(2026, 12, 10, 19) })
        add(0, 11, { title = "Guild meeting", calendarType = "GUILD_ANNOUNCEMENT", eventType = 3, inviteStatus = 7, startTime = at(2026, 12, 11, 18) })
        for _, d in ipairs({ 15, 22 }) do
          add(0, d, { title = "Molten Core", calendarType = "RAID_RESET", startTime = at(2026, 12, d, 8) })
          add(0, d, { title = "Onyxia's Lair", calendarType = "RAID_RESET", startTime = at(2026, 12, d, 8) })
        end
        for d = 16, 31 do add(0, d, { title = "Feast of Winter Veil", calendarType = "HOLIDAY", startTime = at(2026, 12, 16, 7), endTime = at(2027, 1, 2, 7) }) end
        add(1, 1, { title = "Feast of Winter Veil", calendarType = "HOLIDAY", startTime = at(2026, 12, 16, 7), endTime = at(2027, 1, 2, 7) })
        add(2, 1, { title = "Too far ahead", calendarType = "PLAYER", eventType = 0, inviteStatus = 0, startTime = at(2027, 2, 1, 20) })
        C_Calendar = {
          GetMonthInfo = function(o) local m = months[o]; return m and { month = m[1], year = m[2], numDays = m[3] } end,
          GetNumDayEvents = function(o, d) return #(days[o .. ":" .. d] or {}) end,
          GetDayEvent = function(o, d, i) return days[o .. ":" .. d][i] end,
        }
        """;

    static Table ReadInLua()
    {
        var script = new Script();
        script.Globals["NOW"] = Now;
        script.DoString(FakeCalendar);
        var ns = new Table(script);
        foreach (var file in new[] { "Shared.lua", "Calendar.lua" })
            script.Call(script.LoadString(File.ReadAllText(Path.Combine(AddonLuaTests.AddonDir, file))), "WoWCharacterTracker", ns);
        script.Globals["events"] = script.Call(ns.Get("readCalendar"));
        return script.DoString("return { ['Player-1-A'] = { at = NOW, events = events } }").Table;
    }

    [Fact]
    public void Addon_saves_the_next_four_weeks_in_pc_time()
    {
        var events = SavedVariables.ReadCalendar(DynValue.NewTable(ReadInLua()));

        // Over, declined, lockouts and past 28 days are left out; the holiday is there once.
        Assert.Equal(
            ["Molten Core guild", "Guild meeting announcement", "Molten Core reset", "Onyxia's Lair reset", "Feast of Winter Veil holiday",
             "Molten Core reset", "Onyxia's Lair reset"],
            events.Select(e => $"{e.Title} {e.Kind}"));
        var raid = events[0];
        Assert.Equal(Utc(12, 9, 19), raid.Starts); // 20:00 server is 19:00 here
        Assert.Equal(0, raid.Ends); // the game's end is the start: no end
        Assert.Equal(("raid", "signedup"), (raid.Type, raid.Status));
        Assert.Equal(("meeting", ""), (events[1].Type, events[1].Status)); // an announcement has no answer
        var veil = events[4];
        Assert.Equal((Utc(12, 16, 6), Utc(1, 2, 6)), (veil.Starts, veil.Ends));
    }

    [Fact]
    public void Calendar_lists_sign_ups_once_and_holidays_in_one_line()
    {
        var events = SavedVariables.ReadCalendar(DynValue.NewTable(ReadInLua()));
        events.Add(events[0] with { Guid = "Player-1-B", Status = "tentative" }); // a second character in the guild
        var names = new Dictionary<string, string> { ["Player-1-A"] = "Aria", ["Player-1-B"] = "Bram" };
        var now = DateTimeOffset.FromUnixTimeSeconds(Now);

        var rows = UpcomingEvents.Build(events, names, now);

        // Raid resets and holidays aren't rows.
        Assert.Equal(["Molten Core", "Guild meeting"], rows.Select(r => r.Title));
        Assert.Equal(("Today 19:00", "Aria, Bram", ""), (rows[0].When, rows[0].Who, rows[0].Status)); // two answers: neither shown
        Assert.Equal(("", ""), (rows[1].Status, rows[1].Tone)); // an announcement has nothing to answer
        var veil = Assert.Single(UpcomingEvents.Holidays(events, names, now));
        Assert.Equal(("Feast of Winter Veil", "Wed 16 Dec \u2013 Sat 2 Jan", false), (veil.Title, veil.When, veil.IsNow));
        Assert.Equal("https://wow.zamimg.com/images/wow/icons/medium/achievement_worldevent_merrymaker.jpg", veil.IconUrl);
    }

    [Theory]
    [InlineData("signedup", "Signed up", "done")]
    [InlineData("confirmed", "Confirmed", "done")]
    [InlineData("tentative", "Tentative", "todo")]
    [InlineData("invited", "Not answered", "todo")]
    [InlineData("", "Sign up", "todo")]
    public void Calendar_says_where_each_sign_up_stands(string status, string text, string tone)
    {
        var events = new List<CalendarEvent> { new("Player-1-A", "Raid night", "guild", Utc(12, 10, 19), 0, "raid", status) };
        var row = Assert.Single(UpcomingEvents.Build(events, new Dictionary<string, string> { ["Player-1-A"] = "Aria" }, DateTimeOffset.FromUnixTimeSeconds(Now)));
        Assert.Equal((text, tone, "Tomorrow 19:00"), (row.Status, row.Tone, row.When));
    }

    [Fact]
    public void Ongoing_holidays_come_first_and_other_characters_are_left_out()
    {
        var events = new List<CalendarEvent>
        {
            new("Player-1-A", "Fishing Extravaganza", "holiday", Utc(12, 20, 14), Utc(12, 20, 16), "", ""),
            new("Player-1-A", "Darkmoon Faire", "holiday", Utc(12, 14, 6), Utc(12, 21, 6), "", ""),
            new("Player-1-A", "Feast of Winter Veil", "holiday", Utc(12, 16, 6), Utc(1, 2, 6), "", ""),
            new("Player-1-A", "Lunar Festival", "holiday", Utc(1, 20, 6), Utc(1, 30, 6), "", ""), // over a week out
            new("Player-1-Gone", "Removed character's raid", "invite", Utc(12, 20, 19), 0, "raid", ""),
        };
        var names = new Dictionary<string, string> { ["Player-1-A"] = "Aria" };
        var now = new DateTimeOffset(2026, 12, 18, 12, 0, 0, TimeSpan.Zero);

        Assert.Empty(UpcomingEvents.Build(events, names, now));
        Assert.Equal(
            ["Darkmoon Faire: Until Mon 21 Dec", "Feast of Winter Veil: Until Sat 2 Jan", "Fishing Extravaganza: Sun 20 Dec 14:00\u201316:00"],
            UpcomingEvents.Holidays(events, names, now).Select(h => $"{h.Title}: {h.When}"));
    }

    // A holiday of a few hours says its hours, while it's on too; one without a known icon gets none.
    [Fact]
    public void A_short_holiday_says_its_hours()
    {
        var fishing = new CalendarEvent("Player-1-A", "Stranglethorn Fishing Extravaganza", "holiday", Utc(12, 13, 14), Utc(12, 13, 16), "", "");
        Assert.Equal("Today 14:00\u201316:00", UpcomingEvents.HolidayWhen(fishing, new DateTimeOffset(2026, 12, 13, 9, 0, 0, TimeSpan.Zero)));
        Assert.Equal("Now until 16:00", UpcomingEvents.HolidayWhen(fishing, new DateTimeOffset(2026, 12, 13, 15, 0, 0, TimeSpan.Zero)));
        Assert.Equal("inv_fishingpole_02", UpcomingEvents.HolidayIcon(fishing.Title));
        Assert.Null(UpcomingEvents.HolidayIcon("Children's Week"));
    }

    // An event after a summer/winter time change shows the clock time of its own day, not today's
    // offset: 19:00 on Sun 1 Nov is 18:00 UTC (winter time), even though 20 Oct is summer time.
    [Fact]
    public void An_event_after_the_clock_change_keeps_its_own_time()
    {
        var stockholm = TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm");
        var now = new DateTimeOffset(2026, 10, 20, 12, 0, 0, TimeSpan.FromHours(2));
        var raid = new DateTimeOffset(2026, 11, 1, 18, 0, 0, TimeSpan.Zero).ToUnixTimeSeconds();
        Assert.Equal(new DateTime(2026, 11, 1, 19, 0, 0), UpcomingEvents.Local(raid, now, stockholm));
        Assert.Equal("Sun 1 Nov 19:00", UpcomingEvents.Time(raid, now, stockholm));
        Assert.Equal(new DateTime(2026, 11, 1, 20, 0, 0), UpcomingEvents.Local(raid, now)); // no zone: today's offset stays
    }

    // The addon window's Calendar card says the same as the app's: one line per event, its answer
    // only when every character agrees, and holidays with their hours.
    [Fact]
    public void Addon_window_rows_match_the_apps()
    {
        // The game's os.date always writes English day and month names; MoonSharp's follows this PC's
        // culture ("fre 11 dec." on a Swedish PC), so the script runs in English like the game.
        var before = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
        try { AddonRows(); }
        finally { System.Globalization.CultureInfo.CurrentCulture = before; }
    }

    static void AddonRows()
    {
        var script = new Script();
        script.Globals["NOW"] = Now;
        script.DoString("function time(t) if t then return os.time(t) end return NOW end date = os.date");
        var ns = new Table(script);
        foreach (var file in new[] { "Shared.lua", "Calendar.lua" })
            script.Call(script.LoadString(File.ReadAllText(Path.Combine(AddonLuaTests.AddonDir, file))), "WoWCharacterTracker", ns);
        script.Globals["ns"] = ns;
        var rows = script.DoString($$"""
            local h = 3600
            local cal = {
              A = { events = {
                { title = 'Raid night', kind = 'guild', starts = {{Utc(12, 10, 19)}}, status = 'signedup' },
                { title = 'Guild meeting', kind = 'announcement', starts = {{Utc(12, 11, 18)}} },
                { title = 'Stranglethorn Fishing Extravaganza', kind = 'holiday', starts = {{Utc(12, 13, 14)}}, ends = {{Utc(12, 13, 16)}} },
                { title = 'Darkmoon Faire', kind = 'holiday', starts = NOW - 24 * h, ends = {{Utc(12, 14, 6)}} } } },
              B = { events = { { title = 'Raid night', kind = 'guild', starts = {{Utc(12, 10, 19)}}, status = 'tentative' } } },
            }
            local events, days = ns.calendarRows(cal, { A = { char = 'Aria' }, B = { char = 'Bram' } }, NOW)
            local out = {}
            for _, e in ipairs(events) do out[#out + 1] = e.when .. ' ' .. e.title .. ' ' .. e.who .. ' [' .. e.status .. ']' end
            for _, d in ipairs(days) do out[#out + 1] = d.title .. ': ' .. d.when .. (d.icon and ' icon' or '') end
            return table.concat(out, '\n')
            """).String;
        Assert.Equal(
            "Tomorrow 19:00 Raid night Aria, Bram []\n" +
            "Fri 11 Dec 18:00 Guild meeting Aria []\n" +
            "Darkmoon Faire: Until Mon 14 Dec icon\n" +
            "Stranglethorn Fishing Extravaganza: Sun 13 Dec 14:00-16:00 icon", rows);
    }

    // The Darkmoon Faire says where it is, from the holiday's description, in the saved title (so
    // the app and the addon window both show it).
    [Fact]
    public void The_darkmoon_faire_says_where_it_is()
    {
        var script = new Script();
        script.Globals["NOW"] = Now;
        script.DoString("""
            function time(t) if t then return os.time(t) end return NOW end
            local function at(d, h) return { year = 2026, month = 12, monthDay = d, hour = h, minute = 0 } end
            C_DateAndTime = { GetCurrentCalendarTime = function() return at(9, 12) end }
            local faire = { title = "Darkmoon Faire", calendarType = "HOLIDAY", startTime = at(11, 4), endTime = at(17, 23) }
            C_Calendar = {
              GetMonthInfo = function(o) if o == 0 then return { month = 12, year = 2026, numDays = 31 } end end,
              GetNumDayEvents = function(o, d) return (o == 0 and d >= 11 and d <= 17) and 1 or 0 end,
              GetDayEvent = function() return faire end,
              GetHolidayInfo = function() return { name = "Darkmoon Faire", description = "The Darkmoon Faire has come to Mulgore! Visit the faire near Thunder Bluff." } end,
            }
            """);
        var ns = new Table(script);
        foreach (var file in new[] { "Shared.lua", "Calendar.lua" })
            script.Call(script.LoadString(File.ReadAllText(Path.Combine(AddonLuaTests.AddonDir, file))), "WoWCharacterTracker", ns);
        var events = script.Call(ns.Get("readCalendar")).Table;
        Assert.Equal(1, events.Length);
        Assert.Equal("Darkmoon Faire (Mulgore)", events.Get(1).Table.Get("title").String);
        Assert.Equal("inv_misc_ticket_darkmoon_01", UpcomingEvents.HolidayIcon("Darkmoon Faire (Mulgore)"));
    }

    // The player paged the game's calendar to another month: what it shows isn't the next four
    // weeks, so nothing is read and the last good list stays.
    [Fact]
    public void A_calendar_paged_to_another_month_is_not_read()
    {
        var script = new Script();
        script.DoString("""
            function time(t) if t then return os.time(t) end return 1000 end
            C_DateAndTime = { GetCurrentCalendarTime = function() return { year = 2026, month = 12, monthDay = 9, hour = 12, minute = 0 } end }
            C_Calendar = {
              GetMonthInfo = function(o) return { month = 3 + o, year = 2027, numDays = 31 } end,
              GetNumDayEvents = function() return 0 end, GetDayEvent = function() end,
            }
            """);
        var ns = new Table(script);
        foreach (var file in new[] { "Shared.lua", "Calendar.lua" })
            script.Call(script.LoadString(File.ReadAllText(Path.Combine(AddonLuaTests.AddonDir, file))), "WoWCharacterTracker", ns);
        Assert.Equal(DataType.Nil, script.Call(ns.Get("readCalendar")).Type);

        // A month behind is how it stays when a new month starts mid-session: still read.
        script.DoString("local m = { [-1] = { 10, 2026 }, [0] = { 11, 2026 }, [1] = { 12, 2026 }, [2] = { 1, 2027 } } C_Calendar.GetMonthInfo = function(o) return { month = m[o][1], year = m[o][2], numDays = 28 } end");
        Assert.Equal(DataType.Table, script.Call(ns.Get("readCalendar")).Type);
    }

    [Fact]
    public void Nothing_is_saved_before_the_server_answers()
    {
        var script = new Script();
        script.DoString("""
            function time() return 1000 end
            function UnitGUID() return "Player-1-A" end
            C_Timer = { After = function(_, fn) fn() end }
            C_Calendar = { GetDayEvent = function() end, GetNumDayEvents = function() return 0 end, GetMonthInfo = function() end }
            WoWCharacterTrackerDB = {}
            """);
        var ns = new Table(script);
        foreach (var file in new[] { "Shared.lua", "Calendar.lua" })
            script.Call(script.LoadString(File.ReadAllText(Path.Combine(AddonLuaTests.AddonDir, file))), "WoWCharacterTracker", ns);

        script.Call(ns.Get("saveCalendar")); // a logout before the calendar loaded
        Assert.Equal(DataType.Nil, script.DoString("return WoWCharacterTrackerDB.calendar").Type);

        script.Call(ns.Get("onCalendarUpdate"));
        Assert.Equal(0, script.DoString("return #WoWCharacterTrackerDB.calendar['Player-1-A'].events").Number);
    }
}
