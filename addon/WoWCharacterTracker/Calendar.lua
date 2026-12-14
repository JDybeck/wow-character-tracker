-- What's coming up in the game's calendar, for the Calendar on the app's Home and the window's: guild events and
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
  COMMUNITY_EVENT = "community", HOLIDAY = "holiday", RAID_RESET = "reset",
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

-- Holidays held in more than one place (Classic's Darkmoon Faire: Elwynn Forest or Mulgore, and
-- Terokkar Forest in TBC) get the place in their title, "Darkmoon Faire (Mulgore)", from the
-- holiday's own description when the title doesn't say it. Every calendar shows the same title.
local PLACES = { "Elwynn Forest", "Mulgore", "Terokkar Forest" }
local function placed(title, month, day, i)
  if not string.find(string.lower(title), "darkmoon", 1, true) then return title end
  for _, place in ipairs(PLACES) do
    if string.find(title, place, 1, true) then return title end
  end
  local info = call(C_Calendar.GetHolidayInfo, month, day, i)
  local text = type(info) == "table" and ns.plain(info.description)
  if type(text) ~= "string" then return title end
  for _, place in ipairs(PLACES) do
    if string.find(text, place, 1, true) then return title .. " (" .. place .. ")" end
  end
  return title
end

-- The events from today to DAYS_AHEAD days out, each once (a holiday is on every one of its days).
-- nil when the game has no calendar, or its window shows another month.
function ns.readCalendar()
  local cal = C_Calendar
  if type(cal) ~= "table" or type(cal.GetDayEvent) ~= "function" then return nil end
  -- Months are counted from the one the calendar shows, which the game's calendar window can move.
  -- Paged away from this month (the player looked ahead), the months read wouldn't be the next
  -- four weeks: nil, so the last good list stays (it's read again at the next login). Shown a month
  -- behind is fine: the calendar stays on its month when a new one starts mid-session, and -1..2
  -- around it still covers the next four weeks.
  local shown = call(cal.GetMonthInfo, 0)
  local ok, today = pcall(C_DateAndTime and C_DateAndTime.GetCurrentCalendarTime)
  if ok and type(today) == "table" and type(shown) == "table" and today.month and today.year and shown.month and shown.year then
    local behind = (today.year * 12 + today.month) - (shown.year * 12 + shown.month)
    if behind ~= 0 and behind ~= 1 then return nil end
  end
  local now, offset = time(), serverOffset()
  local last = now + DAYS_AHEAD * DAY
  local out, seen = {}, {}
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
              if kind == "holiday" then title = placed(title, month, day, i) end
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

-- The Home tab's Calendar card, the same as the app's (Services/UpcomingEvents.cs): what your
-- characters on this account can sign up for or have, one line per event however many of them see
-- it, then the holidays on now or within a week. Pure, so the app's tests run it.
local EVENTS_SHOWN = 5
local HOLIDAYS_SHOWN = 3
local SHORT_HOLIDAY = 12 * 3600 -- a few hours on one day (Stranglethorn Fishing Extravaganza): its hours, not its dates
local EVENT_LASTS = 2 * 3600
local HOLIDAY_WINDOW = 7 * DAY
local SIGN_UPS = { invite = true, guild = true, community = true, announcement = true }
-- The answer and whether it's settled ("done") or yours to give ("todo"). No answer reads "Sign up".
local ANSWERS = {
  signedup = { "Signed up", "done" }, confirmed = { "Confirmed", "done" }, accepted = { "Accepted", "done" },
  standby = { "Standby", "done" }, tentative = { "Tentative", "todo" }, invited = { "Not answered", "todo" },
  out = { "Out", "" },
}
-- An icon that goes with a holiday, by a word in its name (the same as the app's).
local HOLIDAY_ICONS = {
  { "darkmoon", "inv_misc_ticket_darkmoon_01" }, { "winter veil", "achievement_worldevent_merrymaker" },
  { "fishing", "inv_fishingpole_02" }, { "arathi", "inv_jewelry_amulet_07" }, { "warsong", "inv_misc_rune_07" },
  { "alterac", "inv_jewelry_necklace_21" }, { "call to arms", "inv_bannerpvp_01" }, { "hallow", "inv_misc_bag_28_halloween" },
  { "lunar", "inv_misc_elvencoins" }, { "brewfest", "inv_cask_01" }, { "midsummer", "spell_fire_fire" },
}

function ns.holidayIcon(title)
  local t = string.lower(title or "")
  for _, pair in ipairs(HOLIDAY_ICONS) do
    if string.find(t, pair[1], 1, true) then return "Interface\\Icons\\" .. pair[2] end
  end
end

local function dayNumber(t) return math.floor((t - time({ year = 2000, month = 1, day = 1, hour = 12 })) / DAY + 0.5) end
local function daysFrom(now, t)
  local a, b = date("*t", now), date("*t", t)
  return dayNumber(time({ year = b.year, month = b.month, day = b.day, hour = 12 }))
    - dayNumber(time({ year = a.year, month = a.month, day = a.day, hour = 12 }))
end
local function dayName(t, now, capital)
  local d = daysFrom(now, t)
  if d == 0 then return capital and "Today" or "today" end
  if d == 1 then return capital and "Tomorrow" or "tomorrow" end
  return date("%a ", t) .. tonumber(date("%d", t)) .. date(" %b", t)
end

-- "Today 20:00", "Tomorrow 20:00", "Wed 17 Dec 20:00".
function ns.calendarTime(t, now) return dayName(t, now, true) .. " " .. date("%H:%M", t) end

-- On now: "Until Mon 14 Dec", or "Now until 16:00" for a short one. Coming: "Sun 13 Dec 14:00-16:00"
-- for a short one, else "Tue 15 Dec - Sat 2 Jan". Without an end: "Now", "From Tue 15 Dec".
function ns.holidayWhen(e, now)
  local ends = e.ends or 0
  local isShort = ends > 0 and ends - e.starts <= SHORT_HOLIDAY
  if e.starts <= now then
    if ends <= 0 then return "Now" end
    return isShort and ("Now until " .. date("%H:%M", ends)) or ("Until " .. dayName(ends, now))
  end
  if ends <= 0 then return "From " .. dayName(e.starts, now) end
  if isShort then return ns.calendarTime(e.starts, now) .. "-" .. date("%H:%M", ends) end
  return dayName(e.starts, now, true) .. " - " .. dayName(ends, now)
end

-- calendar: WoWCharacterTrackerDB.calendar; chars: WoWCharacterTrackerDB.chars (only these characters
-- count, so a removed one's events go). Returns the event rows { when, title, who, status, tone }
-- and the holiday rows { title, when, icon, now }.
function ns.calendarRows(calendar, chars, now)
  local groups, order, holidays, seenHoliday = {}, {}, {}, {}
  for guid, saved in pairs(calendar or {}) do
    local c = chars and chars[guid]
    for _, e in ipairs(c and type(saved) == "table" and saved.events or {}) do
      if type(e) == "table" and e.title and e.starts and ((e.ends or 0) > 0 and e.ends or e.starts + EVENT_LASTS) > now then
        if SIGN_UPS[e.kind] then
          local key = e.kind .. "|" .. e.title .. "|" .. e.starts
          local g = groups[key]
          if not g then
            g = { e = e, who = {}, named = {}, answers = {}, count = 0 }
            groups[key] = g
            order[#order + 1] = g
          end
          local name = ns.fullName(c)
          if not g.named[name] then g.named[name], g.who[#g.who + 1] = true, name end
          local answer = e.status or ""
          if not g.answers[answer] then g.answers[answer], g.count = true, g.count + 1 end
        elseif e.kind == "holiday" and e.starts <= now + HOLIDAY_WINDOW then
          local key = e.title .. "|" .. e.starts
          if not seenHoliday[key] then
            seenHoliday[key] = true
            holidays[#holidays + 1] = e
          end
        end
      end
    end
  end

  table.sort(order, function(a, b)
    if a.e.starts ~= b.e.starts then return a.e.starts < b.e.starts end
    return string.lower(a.e.title) < string.lower(b.e.title)
  end)
  local rows = {}
  for i = 1, math.min(#order, EVENTS_SHOWN) do
    local g = order[i]
    table.sort(g.who)
    local who = #g.who <= 2 and table.concat(g.who, ", ") or (g.who[1] .. " +" .. (#g.who - 1))
    -- An announcement is only news; for the rest, the answer when your characters agree on it.
    local status, tone = "", ""
    if g.e.kind ~= "announcement" and g.count == 1 then
      local a = ANSWERS[next(g.answers)] or { "Sign up", "todo" }
      status, tone = a[1], a[2]
    end
    rows[i] = { when = ns.calendarTime(g.e.starts, now), title = g.e.title, who = who, status = status, tone = tone }
  end

  -- On now first (the one ending soonest on top), then by start.
  table.sort(holidays, function(a, b)
    local aNow, bNow = a.starts <= now, b.starts <= now
    if aNow ~= bNow then return aNow end
    local ka = aNow and (a.ends or 0) or a.starts
    local kb = bNow and (b.ends or 0) or b.starts
    if ka ~= kb then return ka < kb end
    return a.title < b.title
  end)
  local days = {}
  for i = 1, math.min(#holidays, HOLIDAYS_SHOWN) do
    local h = holidays[i]
    days[i] = { title = h.title, when = ns.holidayWhen(h, now), icon = ns.holidayIcon(h.title), now = h.starts <= now }
  end
  return rows, days
end
