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
          add(0, d, { title = "Molten Core", calendarType = "RAID_RESETS", startTime = at(2026, 12, d, 8) })
          add(0, d, { title = "Onyxia's Lair", calendarType = "RAID_RESETS", startTime = at(2026, 12, d, 8) })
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
    public void Upcoming_merges_characters_and_shows_one_raid_reset()
    {
        var events = SavedVariables.ReadCalendar(DynValue.NewTable(ReadInLua()));
        events.Add(events[0] with { Guid = "Player-1-B", Status = "tentative" }); // a second character in the guild
        var names = new Dictionary<string, string> { ["Player-1-A"] = "Aria", ["Player-1-B"] = "Bram" };

        var rows = UpcomingEvents.Build(events, names, DateTimeOffset.FromUnixTimeSeconds(Now));

        Assert.Equal(["Molten Core", "Guild meeting", "Raid reset", "Feast of Winter Veil"], rows.Select(r => r.Title));
        Assert.Equal(("Today 19:00", "Guild event · Raid · Aria, Bram"), (rows[0].When, rows[0].Detail)); // two answers: neither shown
        Assert.Equal(("9", "DEC"), (rows[0].Day, rows[0].Month));
        Assert.Equal("Guild announcement · Meeting · Aria", rows[1].Detail);
        Assert.Equal(("Tue 15 Dec 07:00", "Molten Core, Onyxia's Lair"), (rows[2].When, rows[2].Detail));
        Assert.Equal(("From Wed 16 Dec", "Holiday"), (rows[3].When, rows[3].Detail));
    }

    [Fact]
    public void Upcoming_shows_an_ongoing_holiday_as_now_and_leaves_out_other_characters()
    {
        var events = new List<CalendarEvent>
        {
            new("Player-1-A", "Feast of Winter Veil", "holiday", Utc(12, 16, 6), Utc(1, 2, 6), "", ""),
            new("Player-1-A", "Raid night", "invite", Utc(12, 20, 19), 0, "raid", "signedup"),
            new("Player-1-Gone", "Removed character's raid", "invite", Utc(12, 20, 19), 0, "raid", ""),
        };
        var names = new Dictionary<string, string> { ["Player-1-A"] = "Aria" };

        var rows = UpcomingEvents.Build(events, names, new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero));

        Assert.Equal(["Feast of Winter Veil", "Raid night"], rows.Select(r => r.Title));
        Assert.Equal(("NOW", "", "Until Sat 2 Jan"), (rows[0].Day, rows[0].Month, rows[0].When));
        Assert.Equal("Invite · Raid · Signed up · Aria", rows[1].Detail);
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
