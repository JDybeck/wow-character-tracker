-- What's coming up in the game's calendar, for the app's Upcoming list on Home: guild events and
-- announcements, your invites, community events, holidays and raid resets, the next DAYS_AHEAD days.
-- Read only: the addon never opens, answers or posts an event.
--
-- WoWCharacterTrackerDB.calendar[guid] = { at, events = { { title, kind, starts, ends, type, status }, ... } }
--   kind   "invite", "guild", "announcement", "community", "holiday" or "reset"
--   starts, ends  Unix seconds (ends only when the game gives one past the start). The calendar
--          counts in server time, so the addon moves its times by the server's offset from this PC.
--   type   raid, dungeon, pvp or meeting (events players made; none for "other")
--   status your answer, for events you can answer ("signedup", "tentative"...); none when you haven't
-- A character's list is replaced whole on each read, so a cancelled event goes at its next login.
-- Clients without C_Calendar, or where it answers nothing, save an empty list. No game calls at
-- load, so the app's tests load this file.
local ADDON, ns = ...

local DAYS_AHEAD = 28
local DAY = 86400

local KINDS = {
  PLAYER = "invite", GUILD_EVENT = "guild", GUILD_ANNOUNCEMENT = "announcement",
  COMMUNITY_EVENT = "community", HOLIDAY = "holiday", RAID_RESETS = "reset",
}
-- Enum.CalendarEventType, for events players made.
local TYPES = { [0] = "raid", [1] = "dungeon", [2] = "pvp", [3] = "meeting" }
-- Enum.CalendarStatus. NotSignedup (7) and an empty answer say nothing, so they aren't kept.
local STATUS = {
  [0] = "invited", [1] = "accepted", [2] = "declined", [3] = "confirmed", [4] = "out",
  [5] = "standby", [6] = "signedup", [8] = "tentative",
}
local ANSWERABLE = { invite = true, guild = true, community = true }
local MADE = { invite = true, guild = true, announcement = true, community = true } -- by players, so with a type

local function stamp(t)
  if type(t) ~= "table" or not (t.year and t.month and t.monthDay) then return nil end
  return time({ year = t.year, month = t.month, day = t.monthDay, hour = t.hour or 0, min = t.minute or 0, sec = 0 })
end

-- Seconds from server time to this PC's, to the quarter hour (time zones are whole quarters).
local function serverOffset()
  local ok, now = pcall(C_DateAndTime and C_DateAndTime.GetCurrentCalendarTime)
  local server = ok and stamp(now)
  if not server then return 0 end
  return math.floor((time() - server) / 900 + 0.5) * 900
end

local function call(fn, ...)
  if type(fn) ~= "function" then return nil end
  local ok, v = pcall(fn, ...)
  if ok then return v end
end

-- The events from today to DAYS_AHEAD days out, each once (a holiday is on every one of its days).
-- nil when the game has no calendar.
function ns.readCalendar()
  local cal = C_Calendar
  if type(cal) ~= "table" or type(cal.GetDayEvent) ~= "function" then return nil end
  local now, offset = time(), serverOffset()
  local last = now + DAYS_AHEAD * DAY
  local out, seen = {}, {}
  -- Months are counted from the one the calendar shows, which the game's calendar window can move.
  for month = -1, 2 do
    local m = call(cal.GetMonthInfo, month)
    if type(m) == "table" and m.numDays and m.month and m.year then
      for day = 1, m.numDays do
        local dayStart = time({ year = m.year, month = m.month, day = day, hour = 0, min = 0, sec = 0 }) + offset
        if dayStart + DAY > now and dayStart <= last then
          for i = 1, call(cal.GetNumDayEvents, month, day) or 0 do
            local e = call(cal.GetDayEvent, month, day, i)
            local kind = type(e) == "table" and KINDS[ns.plain(e.calendarType) or ""]
            local title = kind and ns.plain(e.title)
            local starts = title and stamp(e.startTime)
            if type(title) == "string" and title ~= "" and starts then
              starts = starts + offset
              local ends = stamp(e.endTime)
              ends = ends and ends + offset > starts and ends + offset or nil
              local status = ANSWERABLE[kind] and STATUS[ns.plainNumber(e.inviteStatus) or -1] or nil
              local key = kind .. "|" .. title .. "|" .. starts
              if (ends or starts + 2 * 3600) > now and status ~= "declined" and not seen[key] then
                seen[key] = true
                out[#out + 1] = {
                  title = title, kind = kind, starts = starts, ends = ends, status = status,
                  type = MADE[kind] and TYPES[ns.plainNumber(e.eventType) or -1] or nil,
                }
              end
            end
          end
        end
      end
    end
  end
  table.sort(out, function(a, b)
    if a.starts ~= b.starts then return a.starts < b.starts end
    return a.title < b.title
  end)
  return out
end

-- Only after the server has answered this session: before that the calendar is empty, and saving
-- that would wipe the last good list.
local answered = false

function ns.saveCalendar()
  local db, guid = WoWCharacterTrackerDB, UnitGUID("player")
  if not (db and guid and answered) then return end
  local ok, events = pcall(ns.readCalendar)
  if not ok or not events then return end
  db.calendar = db.calendar or {}
  db.calendar[guid] = { at = time(), events = events }
end

local saveSoon = ns.debounce(2, ns.saveCalendar) -- the event comes in bursts while the calendar loads

function ns.onCalendarUpdate()
  answered = true
  saveSoon()
end

-- Asks the server; CALENDAR_UPDATE_EVENT_LIST answers. Not during loading, where it never answers.
function ns.requestCalendar()
  if C_Calendar and type(C_Calendar.OpenCalendar) == "function" then pcall(C_Calendar.OpenCalendar) end
end
