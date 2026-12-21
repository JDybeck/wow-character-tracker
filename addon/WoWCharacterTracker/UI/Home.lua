-- The window's Home tab (/wct), laid out like the app's Home page in two columns. On the left, the
-- character you're playing (portrait on a class-tinted card, XP, its numbers, its level times from
-- Leveling.lua as a small chart, a level history that folds open, and today), and under it the
-- friends who share with you, the one seen last first. On the right, your newest moments and your
-- friends'. Redrawn every few seconds while it's shown, so played time ticks.
local ADDON, ns = ...
local ui = ns.ui
local C = ui.COLOR

local WIDTH = 680  -- the page's content width at the window's first size
local GAP = 10     -- between the columns, and between the cards in a column
local PAD = 12     -- inside a card
local CHART_BARS = 30
local CHART_HEIGHT = 30
local BAR_STEP = 9 -- a bar and its gap
local HISTORY_ROWS = 20
local ROW = 19
local MOMENT_ROW = 40 -- an icon and two lines
local FEED_SIZE = 6   -- moment rows per list at least; a taller page gets more
local FEED_MAX = 50   -- kept per list, the mouse wheel scrolls through them
local FRIENDS_SHOWN = 6
local FRIEND_ROW = 38
local PORTRAIT = 68
local PORTRAIT_WHOLE = 88 -- a see-through picture (ns.portraitWhole): bigger, no ring
local CIRCLE = "Interface\\CharacterFrame\\TempPortraitAlphaMask"
local GOLD = { 1, 0.82, 0, 1 }
local TODAY_MAX = 12 -- room for every stat Today.lua has
local REDRAW_EVERY = 2 -- seconds
local GROW = 1 -- a point more than the window's fonts (Ui.lua ui.font): Home is read at a glance, so its text is a size up
local SLOW_EVERY = 15  -- redraws


-- The page's text: the window's font a little bigger (Ui.lua ui.font).
local function bigText(parent, template, str) return ui.text(parent, template, str, GROW) end

local function db() return WoWCharacterTrackerDB or {} end

-- Whether the level history is open, kept with the window's other choices.
local function historyOpen() return (db().window or {}).homeHistory == true end
local function setHistoryOpen(on)
  local d = db()
  d.window = d.window or {}
  d.window.homeHistory = on
end

local function todayOpen() return (db().window or {}).homeToday == true end
local function setTodayOpen(on)
  local d = db()
  d.window = d.window or {}
  d.window.homeToday = on
end

-- Live numbers for the character being played, from the game where it's cheap, else its snapshot.
local function playing()
  local guid = UnitGUID("player")
  local snap = (db().chars or {})[guid] or {}
  local name = UnitName and UnitName("player") or snap.char
  local className, classFile = UnitClass("player")
  local maxLevel = (GetMaxPlayerLevel and GetMaxPlayerLevel()) or MAX_PLAYER_LEVEL or snap.maxLevel
  return {
    guid = guid,
    name = (snap.surname and snap.surname ~= "") and (name .. " " .. snap.surname) or name,
    level = UnitLevel("player"),
    race = UnitRace and UnitRace("player") or snap.race,
    class = className or snap.class,
    classFile = classFile or snap.classFile,
    zone = (GetRealZoneText and GetRealZoneText()) or snap.zone,
    ilvl = snap.ilvl,
    money = (GetMoney and GetMoney()) or snap.money,
    played = ns.playedNow() or snap.played,
    levelTime = ns.levelTimeNow(),
    xp = UnitXP and UnitXP("player"),
    xpMax = UnitXPMax and UnitXPMax("player"),
    maxLevel = maxLevel,
  }
end

local function midnight()
  local t = date("*t")
  return time({ year = t.year, month = t.month, day = t.day, hour = 0 })
end

-- value nil: unknown, so the tile hides (no "?").
-- The text stays inside the tile (the layout gives it fitWidth): a smaller size before it spills.
local function fitTile(t)
  if not t.fitWidth then return end
  ui.fitText(t.value, t.fitWidth, 10)
  ui.fitText(t.label, t.fitWidth, 9)
end

local function setTile(t, value, label)
  t.value:SetText(value or "")
  t.label:SetText(label)
  t.known = value ~= nil
  fitTile(t)
end

local hideTip = ns.hideTip


-- The whole line on hover, for a moment cut short by its column; under it, a run of level-ups'
-- levels, each with its time (self.lines).
local function showRowTip(self)
  if not (GameTooltip and self.full) then return end
  GameTooltip:SetOwner(self, "ANCHOR_TOP")
  GameTooltip:SetText(self.full, 1, 1, 1, 1, true)
  for _, line in ipairs(self.lines or {}) do GameTooltip:AddDoubleLine(line[1], line[2], 1, 1, 1, 0.7, 0.7, 0.7) end
  GameTooltip:Show()
end

-- Loot and mounts show the item's own tooltip, the rest the whole line.
local function rowEnter(self)
  self.hover:SetShown(self.open ~= nil)
  if self.itemId then return ui.itemTip(self, self.itemId, nil, "ANCHOR_CURSOR") end
  showRowTip(self)
end
local function rowLeave(self)
  self.hover:Hide()
  hideTip()
end
local function rowClick(self) if self.open then self.open() end end

-- The content width the window gives now (Window.lua; it can be resized wider than WIDTH).
local function contentWidth() return ns.pageWidth and math.max(WIDTH, ns.pageWidth() - 30) or WIDTH end
-- The left column's width for a page this wide (the right one takes the rest).
local function leftWidth(w) return math.floor((w - GAP) * 0.48) end

-- A moment: its icon (the item's, else the class's), the line, and who and when under it. A
-- friend's opens their character.
local function newMomentRow(parent)
  local row = CreateFrame("Frame", nil, parent)
  row:SetHeight(MOMENT_ROW - 2)
  row:EnableMouse(true)
  row.hover = row:CreateTexture(nil, "BACKGROUND")
  ui.fill(row.hover, C.hover)
  row.hover:SetAllPoints()
  row.hover:Hide()
  row.icon = row:CreateTexture(nil, "ARTWORK")
  row.icon:SetSize(30, 30)
  row.icon:SetPoint("LEFT", row, "LEFT", 0, 0)
  row.portrait = ui.portrait(row, 30)
  row.portrait:SetPoint("LEFT", row, "LEFT", 0, 0)
  row.what = bigText(row, "GameFontHighlightSmall")
  row.what:SetPoint("TOPLEFT", row, "TOPLEFT", 38, -3)
  row.what:SetWordWrap(false)
  row.sub = bigText(row, "GameFontDisableSmall")
  row.sub:SetPoint("TOPLEFT", row.what, "BOTTOMLEFT", 0, -3)
  row.sub:SetWordWrap(false)
  row:SetScript("OnEnter", rowEnter)
  row:SetScript("OnLeave", rowLeave)
  row:SetScript("OnMouseUp", rowClick)
  return row
end

local function sizeMomentRow(row, width)
  row:SetWidth(width)
  row.what:SetWidth(math.max(40, width - 38))
  row.sub:SetWidth(math.max(40, width - 38))
end

-- The item's icon for loot and mounts; else the character's portrait (the app's picture, or the
-- live one for the character you're on); else the class icon.
local function setRowIcon(row, classFile, itemId, guid)
  local icon = itemId and ns.itemIcon(itemId)
  local live = guid and UnitGUID and guid == UnitGUID("player")
  local face = not icon and guid and ((ns.portraitSlot and ns.portraitSlot(guid)) or live)
  row.portrait:SetShown(face and true or false)
  if face then
    row.icon:Hide()
    ui.setPortrait(row.portrait, { guid = guid, classFile = classFile })
  elseif icon then
    row.icon:SetTexture(icon)
    row.icon:SetTexCoord(0.08, 0.92, 0.08, 0.92)
    row.icon:Show()
  else
    row.icon:SetShown(ui.classIcon(row.icon, classFile))
  end
end

local hexColor = ui.classHex

-- A friend row's hover: how long the last level took while they level; at max level that's old
-- news, so their latest moment instead, or no hover at all.
local function friendTip(c)
  local level, max = tonumber(c.level), tonumber(c.maxLevel)
  if not (level and max and level >= max) then
    local fl = ns.friendLevels(c)
    return #fl > 0 and (ns.fullName(c) .. ": " .. ns.levelText(fl[#fl])) or nil
  end
  for _, e in ipairs(ns.friendHighlights(c)) do
    local what = e.kind ~= "level" and ns.momentLine(e)
    if what then return string.format("%s: %s  (%s)", ns.fullName(c), what, ns.ago(e.at)) end
  end
  return nil
end

-- open: what a click does (nil: nothing, no hover). itemId: the item the moment is about, for its
-- tooltip. label: whose friend it is, beside the time. lines: more for the hover, { left, right } each.
local function setMomentRow(row, who, classFile, what, at, open, itemId, label, guid, lines)
  setRowIcon(row, classFile, itemId, guid)
  row.what:SetText(what)
  local parts = { hexColor(classFile) .. (who or "?") .. "|r" }
  if label and label ~= "" then parts[#parts + 1] = label end
  parts[#parts + 1] = ns.ago(at)
  row.sub:SetText(table.concat(parts, "  ·  "))
  row.full, row.open, row.itemId, row.lines = (who or "?") .. ": " .. what, open, itemId, lines
  row:Show()
end

local ITEM_KINDS = { loot = true, mount = true }
local function momentItem(e) return ITEM_KINDS[e.kind] and tonumber(e.itemId) or nil end

-- A run's line (newest first, oldest shown first): "Ding! Levels 4 to 6.", "Reached 75, 150, 225,
-- 300 Alchemy!" with the highest in gold (a font string can't be bold), "Killed Lucifron, Magmadar and
-- Gehennas in Molten Core!", else the newest's line with how many: "Won Warsong Gulch!  (6 times)".
local HIGHEST = "|cffffd100%s|r"
local function joinNames(names)
  if #names == 1 then return names[1] end
  return table.concat(names, ", ", 1, #names - 1) .. " and " .. names[#names]
end
-- Each value once, oldest first (run is newest first).
local function oldestFirst(run, value)
  local out, seen = {}, {}
  for i = #run, 1, -1 do
    local v = value(run[i])
    if v ~= nil and not seen[v] then seen[v], out[#out + 1] = true, v end
  end
  return out
end
local function stepText(e)
  if e.kind == "reputation" then return e.renown and ("Renown " .. e.renown) or ns.standingName(e.step or 8) end
  return tostring(e.step or 0)
end
local function runLine(run)
  local e = run[1]
  local k = e.kind
  if k == "level" then
    local levels = oldestFirst(run, function(x) return x.level end)
    table.sort(levels)
    if #levels == 1 then return ns.momentLine(e) end
    if levels[#levels] - levels[1] == #levels - 1 then
      return string.format("Ding! Levels %d to %d.", levels[1], levels[#levels])
    end
    return "Ding! Levels " .. joinNames(levels) .. "."
  end
  if k == "profession" or k == "reputation" or k == "mplus" or k == "pvp" then
    local steps = oldestFirst(run, stepText)
    if #steps > 1 then
      local before = table.concat(steps, ", ", 1, #steps - 1) .. ", "
      local top = string.format(HIGHEST, steps[#steps])
      if k == "profession" then return string.format("Reached %s%s %s!", before, top, e.profession or "in a profession") end
      if k == "reputation" then return string.format("Reached %s%s with %s!", before, top, e.reputation or "a faction") end
      if k == "mplus" then return string.format("Reached %s%s Mythic+ rating!", before, top) end
      return string.format("Reached %s%s rating in %s!", before, top, e.bracket or "PvP")
    end
  end
  if k == "boss" then
    local names = oldestFirst(run, function(x) return x.boss end)
    local where = (e.instance and e.instance ~= "") and (" in " .. e.instance) or ""
    if #names > 1 then
      return string.format("Killed %s%s!", #names > 3 and (#names .. " bosses") or joinNames(names), where)
    end
  end
  if k == "achievement" and #run > 1 then
    local names = oldestFirst(run, function(x) return x.achievement end)
    if #names > 1 and #names <= 3 then return "Earned the legacy achievements " .. joinNames(names) .. "!" end
    return string.format("Earned %d legacy achievements!", #run)
  end
  local line = ns.momentLine(e)
  return #run > 1 and string.format("%s  (%d times)", line, #run) or line
end
-- A run's hover: each moment with when, the newest on top (a timed level says how long it took).
local function runLines(run)
  local out = {}
  for i, e in ipairs(run) do
    if e.kind == "level" then
      local took = type(e.seconds) == "number" and e.seconds > 0 and ("took " .. ns.formatDuration(e.seconds) .. "  ·  ") or ""
      out[i] = { "Level " .. e.level, took .. ns.ago(e.at) }
    else
      out[i] = { ns.momentLine(e), ns.ago(e.at) }
    end
  end
  return out
end

-- Shows col.size rows of col.list from col.offset (the mouse wheel moves it), and "1-6 of 50" when
-- there's more. col.size grows with a taller page.
local function showColumn(col)
  local list, size = col.list, col.size
  col.offset = math.max(0, math.min(col.offset or 0, #list - size))
  for i, row in ipairs(col.rows) do
    local item = i <= size and list[col.offset + i]
    if item then
      local e = item.e
      local open = item.c and function() ns.toggleFriendDetails(item.c, item.label) end or nil
      local what, lines = ns.momentLine(e), nil
      if item.run and #item.run > 1 then what, lines = runLine(item.run), runLines(item.run) end
      setMomentRow(row, ns.fullName(e), e.classFile, what, e.at, open, momentItem(e), item.label, e.guid, lines)
    else
      row:Hide()
    end
  end
  col.empty:SetShown(#list == 0)
  col.more:SetShown(#list > size)
  col.more:SetText(string.format("%d-%d of %d", col.offset + 1, math.min(col.offset + size, #list), #list))
end

-- A list of moments from list ({ e, c, label, run }: c and label for a friend's, whose click opens
-- it; run: the moments an item stands for, as runs() makes them).
local function fillColumn(col, list)
  col.list = list
  showColumn(col)
end

-- Moments come in bursts (a battleground won ten times in an evening, a profession from 75 to 300): a
-- character's moments of one kind on one day (the PC's calendar day) are one item at its newest,
-- whatever came in between, its moments in item.run, newest first (the app's MomentRuns). Items
-- (loot, mounts, the weekly satchel), a max-level ding and deaths are each their own. list: newest first.
local function runKey(e)
  local k = e.kind
  if k == "level" then return not e.maxLevel and type(e.level) == "number" and "level" or nil end
  if k == "death" or k == "loot" or k == "mount" or k == "weekly" then return nil end
  if k == "bg" or k == "boss" then return k .. "\0" .. tostring(e.instance) end
  if k == "duel" or k == "makgora" then return k .. "\0" .. tostring(e.opponent) end
  if k == "profession" then return k .. "\0" .. tostring(e.profession) end
  if k == "reputation" then return k .. "\0" .. tostring(e.reputation) end
  if k == "pvp" then return k .. "\0" .. tostring(e.bracket) end
  if k == "mplus" or k == "achievement" then return k end
  return ns.momentLine(e)
end
local function dayOf(at)
  local t = type(at) == "number" and date("*t", at)
  return type(t) == "table" and ((t.year or 0) * 10000 + (t.month or 0) * 100 + (t.day or 0)) or 0
end
local function runs(list)
  local out, open = {}, {}
  for _, item in ipairs(list) do
    local e = item.e
    local key = runKey(e)
    key = key and (tostring(e.guid) .. "\0" .. dayOf(e.at) .. "\0" .. key)
    local into = key and open[key]
    if into then
      into.run[#into.run + 1] = e
    else
      item.run = { e }
      out[#out + 1] = item
      if key then open[key] = item end
    end
  end
  return out
end

-- Scrolls col by delta (the wheel's: 1 up, -1 down); false at the end, so the page scrolls instead.
local function scrollColumn(col, delta)
  local before = col.offset or 0
  col.offset = before - delta
  showColumn(col)
  return col.offset ~= before
end


-- events[i] as the feed shows it, or nil when it doesn't go to Discord: what LiveGrid's wanted()
-- says, a boss again only without first kills only (the app's IsRepeatKill), and a moment posted
-- from the ask box as the moment it was. Without the app every moment counts. repeats: repeatKills.
local function postedMoment(events, i, repeats)
  local e = events[i]
  if e.kind == "ask" then
    local shown = ns.copy(e)
    shown.kind = e.askedKind
    return shown
  end
  if not ns.setting("post") then return e end
  if ns.wanted and not ns.wanted(e) then return nil end
  if repeats[i] then return nil end
  return e
end

-- { [i] = true } for each boss kill a character had made before, in one pass; empty without first kills only.
local function repeatKills(events)
  local out = {}
  if not ns.setting("post") or ns.filters().firstKill == false then return out end
  local seen = {}
  for i = 1, #events do
    local e = events[i]
    if type(e) == "table" and e.kind == "boss" then
      local key = tostring(e.guid) .. "\0" .. tostring(e.boss)
      if seen[key] then out[i] = true end
      seen[key] = true
    end
  end
  return out
end

-- At y below the card's top edge.
local function at(w, card, y, x)
  w:ClearAllPoints()
  w:SetPoint("TOPLEFT", card, "TOPLEFT", 14 + (x or 0), -y)
end

-- Without the app (ns.hasApp): what it adds and where to get it, over the card, until Got it.
local APP_HINT = 62
local function appHintShown() return not ns.hasApp() and (db().window or {}).appHintHidden ~= true end

local function buildAppHint(p)
  local hint = CreateFrame("Frame", nil, p)
  hint:SetSize(WIDTH, APP_HINT - 10)
  hint:SetPoint("TOPLEFT", p, "TOPLEFT", 16, -12)
  ui.box(hint, C.request, C.requestBorder)
  local text = bigText(hint, "GameFontHighlightSmall",
    "Discord posts, screenshots and the stream overlay need the free Character Tracker app on your PC. Get it here (click the link, then Ctrl+C):")
  text:SetPoint("TOPLEFT", hint, "TOPLEFT", 12, -8)
  text:SetWidth(WIDTH - 24)
  hint.text = text
  local link = ui.copyBox(hint, ns.APP_URL, 380)
  link:SetPoint("TOPLEFT", text, "BOTTOMLEFT", 0, -5)
  local gotIt = ui.button(hint, "Got it", 80, function()
    local d = db()
    d.window = d.window or {}
    d.window.appHintHidden = true
    hint:Hide()
    if hint.onHide then hint.onHide() end
  end)
  gotIt:SetPoint("BOTTOMRIGHT", hint, "BOTTOMRIGHT", -10, 8)
  return hint
end


-- "12,345g account": the gold of all your characters in this game (this one's live), under the
-- character's own gold. Just "Gold" with only this one.
local function accountGold(me)
  local total, others = me.money or 0, 0
  for guid, c in pairs(db().chars or {}) do
    if guid ~= me.guid and tonumber(c.money) then
      total, others = total + c.money, others + 1
    end
  end
  if others == 0 then return "Gold" end
  return ns.formatGold(total) .. " account"
end

-- A card: the theme's card color with a thin edge.
local function newCard(p)
  local card = CreateFrame("Frame", nil, p)
  card:SetSize(WIDTH, 100)
  ui.box(card, C.card, C.border)
  return card
end

-- A small grey heading in a card, at y below its top (right: on the right edge instead).
local function cardLabel(card, s, y, right)
  local fs = bigText(card, "GameFontDisableSmall", s)
  if right then fs:SetPoint("TOPRIGHT", card, "TOPRIGHT", -PAD, -y)
  else fs:SetPoint("TOPLEFT", card, "TOPLEFT", PAD, -y) end
  return fs
end

-- The calendar's list (Calendar.lua ns.calendarRows), opened from the strip in the header: the events
-- your characters on this account can sign up for or have, and the holidays on now or soon.
local CAL_ROW = 20
local DONE_TEXT = { 0.45, 0.85, 0.5 }
local TODO_TEXT = { 1, 0.74, 0.3 }
local function newCalendarCard(p)
  local cal = { card = newCard(p), events = {}, days = {}, height = 0 }
  local card = cal.card
  cardLabel(card, "CALENDAR", PAD)
  cal.holidayLabel = bigText(card, "GameFontDisableSmall", "HOLIDAYS")
  local function row(withIcon)
    local r = CreateFrame("Frame", nil, card)
    r:SetHeight(CAL_ROW)
    if withIcon then
      r.icon = r:CreateTexture(nil, "ARTWORK")
      r.icon:SetSize(16, 16)
      r.icon:SetPoint("LEFT", r, "LEFT", 0, 0)
      r.icon:SetTexCoord(0.08, 0.92, 0.08, 0.92)
    end
    r.title = bigText(r, "GameFontHighlightSmall")
    r.title:SetPoint("LEFT", r, "LEFT", withIcon and 22 or 0, 0)
    r.right = bigText(r, "GameFontHighlightSmall")
    r.right:SetPoint("RIGHT", r, "RIGHT", 0, 0)
    r.right:SetJustifyH("RIGHT")
    return r
  end

  -- The rows are cut to the card's width, so a new width draws them again.
  function cal.fit(width)
    if width == cal.width then return end
    cal.width = width
    card:SetWidth(width)
    cal.draw()
  end

  function cal.draw()
    local d = db()
    local rows, days = ns.calendarRows(d.calendar, d.chars, time())
    local inner = (cal.width or WIDTH) - 2 * PAD
    local y = PAD + 20
    -- Two lines an event: its name and who on top, the answer on the right; when under it.
    for i = 1, math.max(#rows, #cal.events) do
      local e = rows[i]
      local r = cal.events[i]
      if e and not r then
        r = row(false)
        r:SetHeight(2 * CAL_ROW - 4)
        r.title:ClearAllPoints()
        r.title:SetPoint("TOPLEFT", r, "TOPLEFT", 0, 0)
        r.right:ClearAllPoints()
        r.right:SetPoint("TOPRIGHT", r, "TOPRIGHT", 0, 0)
        r.when = bigText(r, "GameFontDisableSmall")
        r.when:SetPoint("TOPLEFT", r, "TOPLEFT", 0, -CAL_ROW + 4)
        cal.events[i] = r
      end
      if r then r:SetShown(e ~= nil) end
      if e then
        r:ClearAllPoints()
        r:SetPoint("TOPLEFT", card, "TOPLEFT", PAD, -y)
        r:SetWidth(inner)
        r.title:SetText(e.who ~= "" and string.format("%s |cff9a9a9a%s|r", e.title, e.who) or e.title)
        r.when:SetText(e.when)
        r.right:SetText(e.status)
        local c = e.tone == "done" and DONE_TEXT or e.tone == "todo" and TODO_TEXT or nil
        if c then r.right:SetTextColor(c[1], c[2], c[3]) else r.right:SetTextColor(0.6, 0.6, 0.6) end
        local statusWidth = e.status ~= "" and (ui.textWidth(r.right) + 2) or 0
        r.right:SetWidth(statusWidth)
        ui.fitText(r.title, math.max(40, inner - statusWidth - 8), 9)
        r.when:SetWidth(inner)
        y = y + 2 * CAL_ROW
      end
    end
    cal.holidayLabel:SetShown(#days > 0)
    if #days > 0 then
      if #rows > 0 then y = y + 4 end
      cal.holidayLabel:ClearAllPoints()
      cal.holidayLabel:SetPoint("TOPLEFT", card, "TOPLEFT", PAD, -y)
      y = y + 18
    end
    for i = 1, math.max(#days, #cal.days) do
      local h = days[i]
      local r = cal.days[i]
      if h and not r then
        r = row(true)
        cal.days[i] = r
      end
      if r then r:SetShown(h ~= nil) end
      if h then
        r:ClearAllPoints()
        r:SetPoint("TOPLEFT", card, "TOPLEFT", PAD, -y)
        r:SetWidth(inner)
        -- A holiday without an icon of its own gets the game's calendar one.
        if not (h.icon and r.icon:SetTexture(h.icon) ~= false) then r.icon:SetTexture("Interface\\Icons\\INV_Misc_Note_01") end
        r.title:SetText(h.title)
        r.right:SetText(h.when)
        if h.now then r.right:SetTextColor(DONE_TEXT[1], DONE_TEXT[2], DONE_TEXT[3]) else r.right:SetTextColor(0.6, 0.6, 0.6) end
        local whenWidth = ui.textWidth(r.right) + 2
        r.right:SetWidth(whenWidth)
        ui.fitText(r.title, math.max(40, inner - 22 - whenWidth - 8), 9)
        y = y + CAL_ROW
      end
    end
    cal.height = (#rows + #days) > 0 and (y + PAD - 4) or 0
    card:SetShown(cal.height > 0)
    card:SetHeight(math.max(1, cal.height))
  end
  return cal
end

-- The calendar in the window's header, like the app's on its tab row (Views/CalendarStrip.xaml): the
-- next event with when it is and where your sign-up stands, the holidays' icons, and a click opens
-- the whole list under it. Shown on Home and Characters (Shell.lua), hidden with nothing coming.
local STRIP_HEIGHT = 26
local STRIP_MAX = 380
local LIST_WIDTH = 340
local HOLIDAY_ICONS = 3
function ns.buildCalendarStrip(head)
  local strip = CreateFrame("Button", nil, head)
  strip:SetHeight(STRIP_HEIGHT)
  ui.box(strip, C.card, C.border)
  local hover = strip:CreateTexture(nil, "HIGHLIGHT")
  ui.fill(hover, C.hover)
  hover:SetAllPoints()
  local glyph = strip:CreateTexture(nil, "ARTWORK")
  glyph:SetSize(16, 16)
  glyph:SetPoint("LEFT", strip, "LEFT", 6, 0)
  glyph:SetTexture("Interface\\Icons\\INV_Misc_Note_01")
  glyph:SetTexCoord(0.08, 0.92, 0.08, 0.92)
  local text = ui.text(strip, "GameFontHighlightSmall", "")
  text:SetPoint("LEFT", glyph, "RIGHT", 6, 0)
  text:SetWordWrap(false)
  -- The window's usual fold arrow (Level history, Today's +N more): down while closed, up while open.
  local arrow = ui.arrow(strip, 12)
  arrow:SetPoint("RIGHT", strip, "RIGHT", -6, 0)
  ui.pointArrow(arrow, false)
  local icons = {}
  for i = 1, HOLIDAY_ICONS do
    local t = strip:CreateTexture(nil, "ARTWORK")
    t:SetSize(16, 16)
    t:SetTexCoord(0.08, 0.92, 0.08, 0.92)
    icons[i] = t
  end

  -- The list, under the strip's right edge, over the page.
  local list = newCalendarCard(strip)
  list.card:SetFrameLevel((strip:GetFrameLevel() or 1) + 40) -- over the page, still under Blizzard's popups
  list.card:SetPoint("TOPRIGHT", strip, "BOTTOMRIGHT", 0, -4)
  list.card:EnableMouse(true)
  list.fit(LIST_WIDTH)
  list.card:Hide()

  local function tone(e)
    local c = e.tone == "done" and DONE_TEXT or e.tone == "todo" and TODO_TEXT or nil
    return c and string.format("|cff%02x%02x%02x", c[1] * 255, c[2] * 255, c[3] * 255) or "|cff9a9a9a"
  end

  function strip.draw()
    local d = db()
    local rows, days = ns.calendarRows(d.calendar, d.chars, time())
    strip.empty = #rows == 0 and #days == 0
    strip:SetShown(not strip.empty and strip.wanted ~= false)
    if strip.empty then return end
    local e = rows[1]
    local s = e and (e.title .. "  |cff9a9a9a" .. e.when .. "|r") or "Holidays"
    if e and e.status ~= "" then s = s .. "  " .. tone(e) .. e.status .. "|r" end
    text:SetText(s)
    -- The holidays' icons after the text, then the arrow.
    local iconsWidth = 0
    for i, t in ipairs(icons) do
      local h = days[i]
      t:SetShown(h ~= nil)
      if h then
        if not (h.icon and t:SetTexture(h.icon) ~= false) then t:SetTexture("Interface\\Icons\\INV_Misc_Note_01") end
        iconsWidth = iconsWidth + 19
      end
    end
    -- What the header has left after its title and version (about 300) and the "by" line (Shell.lua).
    local room = math.min(STRIP_MAX, math.max(160, (head:GetWidth() or 600) - 300 - (strip.reserve or 0)))
    local textRoom = room - 28 - iconsWidth - 20
    ui.fitText(text, math.min(textRoom, ui.textWidth(text) + 2), 9)
    local x = 28 + (text:GetWidth() or 0) + 6
    for i, t in ipairs(icons) do
      if days[i] then
        t:ClearAllPoints()
        t:SetPoint("LEFT", strip, "LEFT", x, 0)
        x = x + 19
      end
    end
    strip:SetWidth(x + 16)
    if list.card:IsShown() then list.draw() end
  end

  strip:SetScript("OnClick", function()
    if list.card:IsShown() then
      list.card:Hide()
    else
      list.draw()
      list.card:SetShown(list.height > 0)
    end
    ui.pointArrow(arrow, list.card:IsShown())
  end)
  strip:SetScript("OnHide", function()
    list.card:Hide()
    ui.pointArrow(arrow, false)
  end)
  strip:SetScript("OnEnter", function(self)
    if not GameTooltip then return end
    GameTooltip:SetOwner(self, "ANCHOR_BOTTOM")
    GameTooltip:SetText("Calendar: click for every event and holiday", 1, 1, 1)
    GameTooltip:Show()
  end)
  strip:SetScript("OnLeave", ns.hideTip)
  -- Shell.lua says on which tabs it's wanted; it shows only with something in it.
  function strip.want(on)
    strip.wanted = on
    if on then strip.draw() else strip:Hide() end
  end
  return strip
end

-- A friend who shares with you: portrait, name and what they're on, whose friend and when seen.
-- Per line, the right side (nickname or battletag on top, when seen under it) takes what it needs,
-- up to 45% of the row, and the left side (name; class and zone) the rest. "When" is short, so the
-- zone gets most of its line. Each is cut short instead of running into the other.
local function sizeFriendRow(row, width)
  if not width then return end
  local cap = math.floor(width * 0.45)
  for _, pair in ipairs({ { row.label, row.who }, { row.when, row.what } }) do
    local right = math.min(cap, ui.textWidth(pair[1]) + 2)
    pair[1]:SetWidth(right)
    pair[2]:SetWidth(math.max(40, width - 38 - right - 10))
  end
end

local function newFriendRow(parent)
  local row = CreateFrame("Frame", nil, parent)
  row:SetHeight(FRIEND_ROW - 2)
  row:EnableMouse(true)
  row.hover = row:CreateTexture(nil, "BACKGROUND")
  ui.fill(row.hover, C.hover)
  row.hover:SetAllPoints()
  row.hover:Hide()
  row.portrait = ui.portrait(row, 30)
  row.portrait:SetPoint("LEFT", row, "LEFT", 0, 0)
  row.who = bigText(row, "GameFontHighlightSmall")
  row.who:SetPoint("TOPLEFT", row, "TOPLEFT", 38, -2)
  row.who:SetWordWrap(false)
  row.what = bigText(row, "GameFontDisableSmall")
  row.what:SetPoint("TOPLEFT", row.who, "BOTTOMLEFT", 0, -3)
  row.what:SetWordWrap(false)
  row.label = bigText(row, "GameFontHighlightSmall")
  row.label:SetJustifyH("RIGHT")
  row.label:SetWordWrap(false)
  row.label:SetPoint("TOPRIGHT", row, "TOPRIGHT", 0, -2)
  row.when = bigText(row, "GameFontDisableSmall")
  row.when:SetJustifyH("RIGHT")
  row.when:SetWordWrap(false)
  row.when:SetPoint("TOPRIGHT", row.label, "BOTTOMRIGHT", 0, -3)
  row:SetScript("OnEnter", rowEnter)
  row:SetScript("OnLeave", rowLeave)
  row:SetScript("OnMouseUp", rowClick)
  return row
end

function ns.buildHomeTab(p)
  local hint = buildAppHint(p)
  local hintHeight = 0
  local width = WIDTH -- what the page is laid out for now (fit)

  -- Playing now: the left column's first card ------------------------------------------------------
  local card = newCard(p)
  local tint = card:CreateTexture(nil, "BORDER")
  tint:SetPoint("TOPLEFT", 1, -1)
  tint:SetPoint("TOPRIGHT", -1, -1)
  tint:SetHeight(104)

  local dot = card:CreateTexture(nil, "ARTWORK")
  dot:SetSize(6, 6)
  dot:SetColorTexture(0.3, 0.85, 0.4)
  dot:SetPoint("TOPLEFT", card, "TOPLEFT", PAD, -15)
  local nowLabel = bigText(card, "GameFontDisableSmall", "PLAYING NOW")
  nowLabel:SetPoint("LEFT", dot, "RIGHT", 6, 0)

  local ring = card:CreateTexture(nil, "ARTWORK")
  ring:SetTexture(CIRCLE)
  ring:SetSize(PORTRAIT + 6, PORTRAIT + 6)
  ring:SetPoint("TOPLEFT", card, "TOPLEFT", PAD, -30)
  local heroSize = PORTRAIT -- PORTRAIT_WHOLE for a see-through picture (drawHeader)
  local liveModel -- your character's live 3D model, until the app's see-through picture loads (drawHeader)
  local portrait = ui.portrait(card, PORTRAIT)
  portrait:SetPoint("CENTER", ring, "CENTER")
  local classColor = { 1, 1, 1, 1 } -- the level badge's edge, the class's color
  local levelBadge = CreateFrame("Frame", nil, card)
  levelBadge:SetSize(30, 17)
  levelBadge:SetPoint("BOTTOMRIGHT", ring, "BOTTOMRIGHT", 4, 0)
  levelBadge:SetFrameLevel((portrait:GetFrameLevel() or 1) + 2)
  ui.box(levelBadge, C.bar, classColor)
  local levelText = bigText(levelBadge, "GameFontHighlightSmall")
  levelText:SetJustifyH("CENTER")
  levelText:SetPoint("CENTER", 0, 0)

  local name = bigText(card, "GameFontNormalHuge")
  name:SetPoint("TOPLEFT", ring, "TOPRIGHT", 12, -8) -- drawHeader moves it for a see-through picture
  name:SetWordWrap(false)
  local sub = bigText(card, "GameFontHighlight")
  sub:SetPoint("TOPLEFT", name, "BOTTOMLEFT", 0, -4)
  local zone = bigText(card, "GameFontDisableSmall")
  local headerWidth = 200 -- name, race and class, zone: beside the portrait (fit)
  local headerTexts = { name, sub, zone }
  zone:SetPoint("TOPLEFT", sub, "BOTTOMLEFT", 0, -3)

  -- XP to the next level, with this level's time; the time to the top at your pace on the right.
  local xpBar = CreateFrame("StatusBar", nil, card)
  xpBar:SetHeight(6)
  xpBar:SetStatusBarTexture("Interface\\Buttons\\WHITE8X8")
  xpBar:SetStatusBarColor(0.58, 0.38, 0.96)
  local track = xpBar:CreateTexture(nil, "BACKGROUND")
  track:SetAllPoints()
  track:SetColorTexture(1, 1, 1, 0.08)
  local xpText = bigText(card, "GameFontDisableSmall")
  local estimate = bigText(card, "GameFontDisableSmall")
  estimate:SetJustifyH("RIGHT")
  xpText:SetWordWrap(false)
  estimate:SetWordWrap(false)

  local pace = bigText(card, "GameFontHighlightSmall")
  local tiles = {}
  for i = 1, 3 do
    local t = CreateFrame("Frame", nil, card)
    t:SetHeight(46)
    ui.box(t, C.bar, C.border)
    t.value = bigText(t, "GameFontHighlightLarge")
    t.value:SetPoint("TOPLEFT", t, "TOPLEFT", 8, -6)
    t.label = bigText(t, "GameFontDisableSmall")
    t.label:SetPoint("TOPLEFT", t.value, "BOTTOMLEFT", 0, -2)
    tiles[i] = t
  end
  ui.tint(tiles[2].value, GOLD)

  -- The mini chart (Ui.lua): a bar per level, the last CHART_BARS.
  local chart = ui.levelChart(card, CHART_BARS, CHART_HEIGHT, BAR_STEP)

  -- The level history, folded until opened: the numbers, then the newest levels.
  local layout -- below
  local toggle = ui.button(card, "", 150, function()
    setHistoryOpen(not historyOpen())
    layout()
  end)
  local factLines = {}
  for i = 1, 2 do factLines[i] = bigText(card, "GameFontHighlightSmall") end
  local history = {}
  for i = 1, HISTORY_ROWS do
    local row = CreateFrame("Frame", nil, card)
    row:SetHeight(ROW)
    row.level = bigText(row, "GameFontHighlightSmall")
    row.level:SetPoint("LEFT", row, "LEFT", 0, 0)
    row.took = bigText(row, "GameFontHighlightSmall")
    row.took:SetPoint("LEFT", row, "LEFT", 80, 0)
    row.took:SetTextColor(0.45, 0.85, 0.5)
    row.zone = bigText(row, "GameFontDisableSmall")
    row.zone:SetPoint("LEFT", row, "LEFT", 165, 0)
    row.zone:SetWordWrap(false)
    row.when = bigText(row, "GameFontDisableSmall")
    row.when:SetPoint("RIGHT", row, "RIGHT", 0, 0)
    history[i] = row
  end

  local line = card:CreateTexture(nil, "ARTWORK")
  ui.fill(line, C.border)
  line:SetHeight(1)
  -- Today: the four that matter most (Today.lua ns.todayStats), the rest folded behind "+N more".
  local todayLabel = bigText(card, "GameFontDisableSmall", "TODAY")
  local today, todayStats = {}, {}
  for i = 1, TODAY_MAX do today[i] = bigText(card, "GameFontHighlight") end
  local todayToggle = ui.button(card, "", 90, function()
    setTodayOpen(not todayOpen())
    layout()
  end)

  -- Friends who share with you, the one seen last first: the left column's second card ------------
  local friendsCard = newCard(p)
  local friendsTitle = cardLabel(friendsCard, "FRIENDS", PAD)
  cardLabel(friendsCard, "LAST SEEN", PAD, true)
  local noFriends = bigText(friendsCard, "GameFontDisableSmall", "Nobody shares with you yet. Ask a friend on the Friends tab, they see your characters and level times too when you share.")
  noFriends:SetPoint("TOPLEFT", friendsTitle, "BOTTOMLEFT", 0, -8)
  local friendRows = {}
  for i = 1, FRIENDS_SHOWN do
    local row = newFriendRow(friendsCard)
    row:SetPoint("TOPLEFT", friendsCard, "TOPLEFT", PAD, -(PAD + 20 + (i - 1) * FRIEND_ROW))
    friendRows[i] = row
  end
  local openFriends = ui.button(friendsCard, "Friends tab", 110, function() ns.openWindow("friends") end)

  -- The newest moments: yours, then your friends', in the right column's card ----------------------
  local momentsCard = newCard(p)
  local function column(title, empty)
    local col = { rows = {}, list = {}, offset = 0, size = FEED_SIZE }
    -- Each list takes the wheel itself: past its ends, or without more, the page scrolls.
    col.frame = CreateFrame("Frame", nil, momentsCard)
    col.frame:EnableMouseWheel(true)
    col.frame:SetScript("OnMouseWheel", function(_, delta)
      if scrollColumn(col, delta) then return end
      local page = p:GetParent()
      if page and page.GetVerticalScrollRange then ui.scrollBy(page, delta) end
    end)
    col.title = bigText(col.frame, "GameFontNormal", title)
    ui.tint(col.title, C.accent)
    col.title:SetPoint("TOPLEFT", col.frame, "TOPLEFT", 0, 0)
    col.more = bigText(col.frame, "GameFontDisableSmall")
    col.more:SetPoint("TOPRIGHT", col.frame, "TOPRIGHT", 0, -2)
    col.empty = bigText(col.frame, "GameFontDisableSmall", empty)
    col.empty:SetPoint("TOPLEFT", col.frame, "TOPLEFT", 0, -26)
    for i = 1, FEED_SIZE do col.rows[i] = newMomentRow(col.frame) end
    return col
  end
  -- Friends' first: the newest list made takes the wheel's tests' place (yours, on top).
  local theirs = column("Friends' moments", "Nothing from friends yet.")
  local mine = column("Latest moments", "Nothing yet. Level-ups, boss kills and loot show up here.")
  local divider = momentsCard:CreateTexture(nil, "ARTWORK")
  ui.fill(divider, C.border)
  divider:SetHeight(1)

  -- n rows per list, built as they're needed, the lists placed one over the other.
  local feedRows, listWidth = FEED_SIZE, 300
  local function placeLists()
    local listHeight = 28 + feedRows * MOMENT_ROW
    for i, col in ipairs({ mine, theirs }) do
      col.size = feedRows
      for r = #col.rows + 1, feedRows do col.rows[r] = newMomentRow(col.frame) end
      col.frame:ClearAllPoints()
      col.frame:SetPoint("TOPLEFT", momentsCard, "TOPLEFT", PAD, -(PAD + (i - 1) * (listHeight + 14)))
      col.frame:SetSize(listWidth, listHeight)
      col.empty:SetWidth(listWidth)
      for r, row in ipairs(col.rows) do
        row:ClearAllPoints()
        row:SetPoint("TOPLEFT", col.frame, "TOPLEFT", 0, -26 - (r - 1) * MOMENT_ROW)
        sizeMomentRow(row, listWidth)
      end
    end
    divider:ClearAllPoints()
    divider:SetPoint("TOPLEFT", momentsCard, "TOPLEFT", PAD, -(PAD + listHeight + 6))
    divider:SetPoint("TOPRIGHT", momentsCard, "TOPRIGHT", -PAD, -(PAD + listHeight + 6))
    return PAD + 2 * listHeight + 14 + PAD
  end

  -- Everything sized for the page's width (the window can be resized).
  local function fit()
    local w = contentWidth()
    width = w
    local left = leftWidth(w)
    local inner = left - 2 * PAD
    hint:SetWidth(w)
    hint.text:SetWidth(w - 24)
    card:SetWidth(left)
    friendsCard:SetWidth(left)
    momentsCard:SetWidth(w - left - GAP)
    listWidth = w - left - GAP - 2 * PAD
    headerWidth = inner - heroSize - (heroSize == PORTRAIT and 18 or 20)
    for _, fs in ipairs(headerTexts) do ui.fitText(fs, headerWidth, fs == name and 14 or 10) end
    xpBar:SetWidth(inner)
    -- XP on the left, the time to max on the right: each its own half, cut short before they meet.
    xpText:SetWidth(math.floor(inner * 0.55) - 4)
    estimate:SetWidth(math.floor(inner * 0.45) - 4)
    for _, fs in ipairs({ pace, factLines[1], factLines[2] }) do fs:SetWidth(inner) end
    for _, row in ipairs(history) do
      row:SetWidth(inner)
      row.zone:SetWidth(math.max(0, inner - 165 - 70))
    end
    noFriends:SetWidth(inner)
    for _, row in ipairs(friendRows) do
      row:SetWidth(inner)
      row.fitWidth = inner
      sizeFriendRow(row, inner)
    end
  end

  -- What only changes with new events is worked out again only then (the redraw runs every few
  -- seconds, and the list holds thousands): level times, today's counts and the feed.
  local seenList, seenCount, seenGuid
  local levels, summary, paceLine = {}, nil, ""
  local shownFriends = 0

  -- Places what's shown from the top down, and sizes the cards and the page.
  layout = function()
    fit()
    local shown = appHintShown()
    hint:SetShown(shown)
    hintHeight = shown and APP_HINT or 0
    local top = 12 + hintHeight
    card:ClearAllPoints()
    card:SetPoint("TOPLEFT", p, "TOPLEFT", 16, -top)
    local left = leftWidth(width)
    momentsCard:ClearAllPoints()
    momentsCard:SetPoint("TOPLEFT", p, "TOPLEFT", 16 + left + GAP, -top)

    local y = 30 + heroSize + 6 + 10
    xpBar:ClearAllPoints()
    xpText:ClearAllPoints()
    estimate:ClearAllPoints()
    if xpBar:IsShown() then
      at(xpBar, card, y, -2)
      xpText:SetPoint("TOPLEFT", xpBar, "BOTTOMLEFT", 0, -4)
      estimate:SetPoint("TOPRIGHT", xpBar, "BOTTOMRIGHT", 0, -4)
      y = y + 6 + 20
    else
      at(xpText, card, y, -2)
      estimate:SetPoint("TOPRIGHT", card, "TOPRIGHT", -PAD, -y)
      y = y + ((xpText:GetText() or "") ~= "" and 18 or 0)
    end
    if pace:IsShown() then
      at(pace, card, y + 4, -2)
      y = y + 4 + 20
    end
    -- Only the tiles with a value, sharing the row.
    local known = 0
    for _, t in ipairs(tiles) do if t.known then known = known + 1 end end
    if known > 0 then
      local tileWidth = math.floor((left - 2 * PAD - 6 * (known - 1)) / known)
      local n = 0
      for _, t in ipairs(tiles) do
        t:SetShown(t.known)
        if t.known then
          t:SetWidth(tileWidth)
          t.fitWidth = tileWidth - 16
          fitTile(t)
          at(t, card, y, -2 + n * (tileWidth + 6))
          n = n + 1
        end
      end
      y = y + 46 + 10
    else
      for _, t in ipairs(tiles) do t:Hide() end
    end

    local open = historyOpen()
    chart:SetShown(summary ~= nil)
    toggle:SetShown(summary ~= nil)
    if summary then
      at(chart, card, y, -2)
      y = y + CHART_HEIGHT + 8
      ui.setToggle(toggle, "Level history", open)
      at(toggle, card, y, -2)
      y = y + 22 + 8
    end
    local shownRows = 0
    for _, fs in ipairs(factLines) do
      local show = summary ~= nil and open and (fs:GetText() or "") ~= ""
      fs:SetShown(show)
      if show then
        at(fs, card, y, -2)
        y = y + ROW
      end
    end
    if summary and open then
      y = y + 4
      for i = 1, HISTORY_ROWS do
        local l = levels[#levels - i + 1]
        local row = history[i]
        if l then
          row.level:SetText(string.format("%d to %d", l.level - 1, l.level))
          row.took:SetText(ns.formatDuration(l.seconds))
          row.zone:SetText(l.zone or "")
          row.when:SetText((l.at or 0) > 0 and ns.ago(l.at) or "")
          at(row, card, y, -2)
          row:Show()
          y = y + ROW
          shownRows = shownRows + 1
        else
          row:Hide()
        end
      end
    end
    for i = shownRows + 1, HISTORY_ROWS do history[i]:Hide() end

    -- A quiet day shows no TODAY at all: a row of zeros says nothing.
    local hasToday = #todayStats > 0
    line:SetShown(hasToday)
    todayLabel:SetShown(hasToday)
    line:ClearAllPoints()
    line:SetPoint("TOPLEFT", card, "TOPLEFT", PAD, -(y + 4))
    line:SetPoint("TOPRIGHT", card, "TOPRIGHT", -PAD, -(y + 4))
    at(todayLabel, card, y + 12, -2)
    local more = #todayStats - ns.TODAY_SHOWN
    todayToggle:SetShown(more > 0)
    if more > 0 then
      ui.setToggle(todayToggle, todayOpen() and "Less" or string.format("+%d more", more), todayOpen())
      todayToggle:ClearAllPoints()
      todayToggle:SetPoint("TOPRIGHT", card, "TOPRIGHT", -PAD, -(y + 8))
    end
    -- Two to a row in a narrow column, four in a wide one.
    local cols = (left - 2 * PAD) >= 400 and ns.TODAY_SHOWN or 2
    local colWidth = math.floor((left - 2 * PAD) / cols)
    local count = todayOpen() and #todayStats or math.min(#todayStats, ns.TODAY_SHOWN)
    for i, fs in ipairs(today) do
      fs:SetShown(i <= count)
      if i <= count then
        local col, row = (i - 1) % cols, math.floor((i - 1) / cols)
        at(fs, card, y + 32 + row * 22, -2 + col * colWidth)
        ui.fitText(fs, colWidth - 8, 10)
      end
    end
    local cardHeight = hasToday and (y + 32 + math.ceil(count / cols) * 22 + 8) or (y + 8)
    card:SetHeight(cardHeight)

    -- The friends card under it.
    friendsCard:ClearAllPoints()
    friendsCard:SetPoint("TOPLEFT", card, "BOTTOMLEFT", 0, -GAP)
    local friendsHeight = PAD + 20 + math.max(shownFriends * FRIEND_ROW, shownFriends == 0 and 40 or 0) + 6
    openFriends:ClearAllPoints()
    openFriends:SetPoint("TOPRIGHT", friendsCard, "TOPRIGHT", -PAD, -friendsHeight)
    friendsHeight = friendsHeight + 22 + PAD
    friendsCard:SetHeight(friendsHeight)
    local leftHeight = cardHeight + GAP + friendsHeight

    -- The moments take the left column's height, or the window's if that's taller: more rows each.
    local room = math.max(leftHeight, (ns.pageHeight and ns.pageHeight() or 0) - top - 20)
    local rows = math.max(FEED_SIZE, math.min(FEED_MAX, math.floor((room - 2 * PAD - 14 - 48) / (2 * MOMENT_ROW))))
    local changed = rows ~= feedRows
    feedRows = rows
    local rightHeight = placeLists()
    if changed then
      showColumn(mine)
      showColumn(theirs)
    end
    momentsCard:SetHeight(math.max(rightHeight, leftHeight))
    p:SetHeight(top + math.max(rightHeight, leftHeight) + 16)
  end
  hint.onHide = layout

  -- The card's top (colors, portrait, name, race and class, zone) as last drawn: redrawn when one of
  -- them changes and on every full draw (refresh, slow redraw), not on every 2 s redraw.
  local headerKey
  local function drawHeader(me)
    -- Your current character: always the live 3D model (the author's pick), whole like a No background
    -- picture. It's your look right now, where a picture file only changes on /reload.
    local live = UnitGUID and me.guid == UnitGUID("player") or false
    local whole = ns.portraitWhole(me.guid) or live
    local key = tostring(live) .. "~" .. tostring(me.guid) .. "~" .. tostring(me.classFile) .. "~" .. tostring(me.level) .. "~" .. (me.name or "") .. "~" .. tostring(whole)
      .. "~" .. (me.race or "") .. "~" .. (me.class or "") .. "~" .. (me.zone or "") -- a new width refits in the layout
    if key == headerKey then return end
    headerKey = key
    local r, g, b = ui.classRgb(me.classFile)
    ui.gradient(tint, r, g, b, 0.28, 0.02)
    ring:SetVertexColor(r, g, b)
    classColor[1], classColor[2], classColor[3] = r, g, b
    ui.box(levelBadge, C.bar, classColor)
    ui.setPortrait(portrait, { guid = me.guid, classFile = me.classFile })
    if live and not liveModel then
      local model = ns.characterModel(portrait)
      if model then
        model:SetAllPoints()
        -- Loaded only while it's on screen: closing the window unloads it, opening loads you again.
        model:SetScript("OnHide", function(self) pcall(self.ClearModel, self) end)
        -- Framed again once loaded: set before, the camera can miss it.
        pcall(model.SetScript, model, "OnModelLoaded", function(self)
          -- The picture's camera, learnt for this size (LiveGrid.lua learnCamera) unless the
          -- standard close-up shows.
          self.cameraTag = "home"
          if not ns.portraitHomeStandard() and not ns.knowsCamera(self) then pcall(ns.learnCamera, self) end
          pcall(ns.framePortrait, self, true, true)
          -- Again a moment later: the game puts its own camera back after reading it.
          C_Timer.After(0.1, function() if self:IsVisible() then pcall(ns.framePortrait, self, true, true) end end)
        end)
        -- Loaded a frame after it shows, once the window has its layout (loaded in OnShow itself,
        -- it could come up thrown off or empty, like the Framing preview).
        model:SetScript("OnShow", function(self)
          C_Timer.After(0, function()
            if not self:IsVisible() then return end
            pcall(function()
              self:SetUnit("player")
              ns.framePortrait(self, true, true) -- framed like the picture, but alive
            end)
          end)
        end)
        liveModel = model
      else
        live, whole = false, ns.portraitWhole(me.guid)
      end
    end
    if liveModel then
      liveModel:SetShown(live)
      if live then
        pcall(function()
          liveModel:ClearModel()
          liveModel:SetUnit("player")
          ns.framePortrait(liveModel, true, true)
        end)
      end
    end
    portrait.icon:SetShown(not live and portrait.icon:IsShown())
    -- A see-through picture like the app's: bigger, no ring or disc, more room before the name.
    heroSize = whole and PORTRAIT_WHOLE or PORTRAIT
    ring:SetSize(heroSize + 6, heroSize + 6)
    ring:SetAlpha(whole and 0 or 1)
    portrait:SetSize(heroSize, heroSize)
    tint:SetHeight(30 + heroSize + 6 + (whole and 4 or 0)) -- the class glow reaches below the picture
    name:ClearAllPoints()
    name:SetPoint("TOPLEFT", ring, "TOPRIGHT", whole and 14 or 12, whole and -16 or -8)
    levelText:SetText(me.level or "")
    name:SetText(me.name or "")
    name:SetTextColor(r, g, b)
    sub:SetText(string.format("%s %s", me.race or "", me.class or ""))
    zone:SetText(me.zone or "")
    for _, fs in ipairs(headerTexts) do ui.fitText(fs, headerWidth, fs == name and 14 or 10) end
  end

  -- The parts that change while you play: portrait, name, XP and the numbers.
  local function drawLive(me)
    drawHeader(me)
    local atMax = me.maxLevel and me.level and me.level >= me.maxLevel

    local hasXp = not atMax and me.level ~= nil and (me.xpMax or 0) > 0
    xpBar:SetShown(hasXp)
    if hasXp then
      xpBar:SetMinMaxValues(0, me.xpMax)
      xpBar:SetValue(me.xp or 0)
      local text = string.format("%d%% to %d", math.floor(100 * (me.xp or 0) / me.xpMax), me.level + 1)
      if me.levelTime then text = text .. "  ·  " .. ns.formatDuration(me.levelTime) .. " on this level" end
      xpText:SetText(text)
    else
      xpText:SetText("")
    end

    setTile(tiles[1], ui.itemLevelText(me.ilvl), "Item level")
    setTile(tiles[2], me.money and ui.gold(me.money) or nil, accountGold(me))
    setTile(tiles[3], (me.played or 0) > 0 and ns.formatPlayed(me.played) or nil, "Played")

    -- The chart, with the level being played as a paler last bar.
    -- At max level the last ding is old news: no pace line (the level history still has it).
    pace:SetText(atMax and "" or paceLine)
    pace:SetShown(not atMax)
    chart.draw(levels, not atMax and me.levelTime and me.level and { level = me.level + 1, seconds = me.levelTime } or nil)
    local left = not atMax and not ns.IS_RETAIL and ns.timeToMax(levels, db().xpTable, me.level, me.xp, me.xpMax, me.maxLevel)
    estimate:SetText(left and string.format("~%s to %d", ns.formatPlayed(left), me.maxLevel) or "")
  end

  -- The parts that come from the events: level times, today's counts, the chart and the feed.
  local function drawEvents(events, guid)
    levels = ns.levelTimes(events, guid)
    summary = ns.levelSummary(levels)
    local paceParts = {}
    if #levels > 0 then paceParts[#paceParts + 1] = ns.levelText(levels[#levels]) end
    if summary then paceParts[#paceParts + 1] = "average " .. ns.formatDuration(summary.average) end
    paceLine = #paceParts > 0 and table.concat(paceParts, "  ·  ") or "No level times yet. The next ding starts the clock."

    factLines[1]:SetText(summary and string.format("%d timed level%s, average %s", summary.count, summary.count == 1 and "" or "s",
      ns.formatDuration(summary.average)) or "")
    factLines[2]:SetText(summary and summary.count > 1 and string.format("Slowest %s (%d to %d)",
      ns.formatDuration(summary.slowest.seconds), summary.slowest.level - 1, summary.slowest.level) or "")

    -- Your newest moments that go to Discord, with a line (ns.momentLine), any of your characters.
    -- A day's moments of one kind are one item (runs), so more are read than are shown.
    local list, repeats = {}, repeatKills(events)
    for i = #events, 1, -1 do
      if #list >= FEED_MAX * 5 then break end
      local e = type(events[i]) == "table" and postedMoment(events, i, repeats)
      if e and ns.momentLine and ns.momentLine(e) then list[#list + 1] = { e = e } end
    end
    list = runs(list)
    for i = #list, FEED_MAX + 1, -1 do list[i] = nil end
    fillColumn(mine, list)
  end

  -- Friends: each one's newest character, and the newest of their characters' highlights.
  local function drawFriends()
    local latest, happened = {}, {}
    for _, f in ipairs(ns.sharedWithYou and ns.sharedWithYou() or {}) do
      -- Their nickname alone when you gave them one (no battletag), else the battletag.
      local nick = f.tag and ns.friendNickname and ns.friendNickname(f.tag) or ""
      nick = nick ~= "" and nick or nil
      local label = nick or f.label or f.tag
      local c = f.chars and f.chars[1]
      if c then latest[#latest + 1] = { label = label, c = c, at = c.received or c.at or 0 } end
      for _, char in ipairs(f.chars or {}) do
        for _, e in ipairs(ns.friendHighlights(char)) do
          e.char, e.surname, e.classFile, e.guid = char.char, char.surname, char.classFile, char.guid
          if ns.momentLine(e) then happened[#happened + 1] = { e = e, c = char, label = label } end
        end
      end
    end
    table.sort(happened, function(a, b) return a.e.at > b.e.at end)
    happened = runs(happened)
    for i = #happened, FEED_MAX + 1, -1 do happened[i] = nil end
    fillColumn(theirs, happened)

    table.sort(latest, ns.newestFirst)
    shownFriends = math.min(#latest, FRIENDS_SHOWN)
    for i, row in ipairs(friendRows) do
      local f = latest[i]
      if f then
        local c = f.c
        row.who:SetText(ns.fullName(c))
        row.who:SetTextColor(ui.classRgb(c.classFile))
        local who = ((c.level and (c.level .. " ") or "") .. (c.class or "")):gsub("^%s+", ""):gsub("%s+$", "")
        local bits = {}
        if who ~= "" then bits[1] = who end
        if c.zone and c.zone ~= "" then bits[#bits + 1] = c.zone end
        row.what:SetText(table.concat(bits, "  ·  "))
        row.label:SetText(f.label or "")
        row.when:SetText(ns.ago(f.at))
        sizeFriendRow(row, row.fitWidth)
        ui.setPortrait(row.portrait, c)
        row.full = friendTip(c)
        row.open = function() ns.toggleFriendDetails(c, f.label) end
        row:Show()
      else
        row:Hide()
      end
    end
    noFriends:SetShown(#latest == 0)
  end
  -- all: everything (opening the tab, and every SLOW_EVERY redraws for the "ago" times and friends).
  local function draw(all)
    local me = playing()
    local events = db().events or {}
    if all or events ~= seenList or #events ~= seenCount or me.guid ~= seenGuid then
      seenList, seenCount, seenGuid = events, #events, me.guid
      drawEvents(events, me.guid)
      -- Today: with new events, and every slow redraw for quests, gold and gathering.
      todayStats = ns.todayStats(events, db().today, date("%Y-%m-%d"), midnight(), ns.IS_RETAIL)
      for i, fs in ipairs(today) do
        local s = todayStats[i]
        fs:SetText(s and string.format("%s |cff9a9a9a%s|r", ns.todayValue(s), s.name) or "")
      end
    end
    if all then
      drawFriends()
      headerKey = nil -- the live portrait can come late after a login, or change (barber, shapeshift)
    end
    drawLive(me)
    layout()
  end

  ui.onRefresh(p, function() draw(true) end)
  local waited, redraws = 0, 0
  p:SetScript("OnUpdate", function(_, elapsed)
    waited = waited + elapsed
    if waited < REDRAW_EVERY then return end
    waited, redraws = 0, redraws + 1
    draw(redraws % SLOW_EVERY == 0)
  end)
end
