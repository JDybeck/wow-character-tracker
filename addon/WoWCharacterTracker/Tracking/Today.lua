-- Today's numbers per character that aren't events: quests turned in, gold made or lost, item
-- level gained, herbs, veins, skins and fish gathered. WoWCharacterTrackerDB.today[guid] holds one day
-- ({ day = "2026-11-09", ilvlStart, ilvl, moneyStart, money, spent, earned, toAlts, fromAlts, quests,
-- herbs, ore, skins, fish, nodes }) and starts over on the next. ns.todayStats ranks them with the event counts for the Home tab (the
-- app's TodayStats, same order). No game calls at load, so the app's tests load it.
local ADDON, ns = ...

local function dayKey() return date("%Y-%m-%d") end

-- Finished days stay in WoWCharacterTrackerDB.days[guid][day] (the newest KEEP_DAYS), for the app's
-- Stats page and friends (ns.recentDays).
local KEEP_DAYS = 8
local function archive(db, guid, t)
  if type(t) ~= "table" or type(t.day) ~= "string" then return end
  t.nodes = nil -- only needed while the day lasts (countNode)
  db.days = db.days or {}
  local list = db.days[guid] or {}
  list[t.day] = t
  local keys = {}
  for day in pairs(list) do keys[#keys + 1] = day end
  table.sort(keys)
  for i = 1, #keys - KEEP_DAYS do list[keys[i]] = nil end
  db.days[guid] = list
end

-- This character's day, a fresh one after midnight (nil before the saved data has loaded).
local function todayFor(guid)
  local db = WoWCharacterTrackerDB
  if not (db and guid) then return nil end
  db.today = db.today or {}
  local t = db.today[guid]
  local day = dayKey()
  if not t or t.day ~= day then
    archive(db, guid, t)
    t = { day = day }
    db.today[guid] = t
  end
  return t
end

-- A character's days, today's and the finished ones, any order.
function ns.recentDays(guid)
  local db = WoWCharacterTrackerDB or {}
  local out = {}
  for day, t in pairs(db.days and db.days[guid] or {}) do
    if type(t) == "table" then out[#out + 1] = setmetatable({ day = day }, { __index = t }) end
  end
  local t = db.today and db.today[guid]
  if type(t) == "table" and t.day then out[#out + 1] = t end
  return out
end

function ns.todayCount(key)
  local t = todayFor(UnitGUID("player"))
  if t then t[key] = (t[key] or 0) + 1 end
end

-- A quest turned in, unless the game calls it repeatable, daily or weekly (those would only count
-- the same quest again). Which quests were done isn't kept.
local function repeatable(questID)
  local function says(fn, ...)
    if type(fn) ~= "function" then return false end
    local ok, yes = pcall(fn, ...)
    return ok and ns.plain(yes) == true
  end
  return says(C_QuestLog and C_QuestLog.IsRepeatableQuest, questID) or says(QuestIsDaily) or says(QuestIsWeekly)
end

function ns.onQuestTurnedIn(questID)
  questID = ns.plain(questID)
  if type(questID) == "number" and repeatable(questID) then return end
  ns.todayCount("quests")
end

-- The last gold seen this session ({ guid, money }), so each change counts as spent or earned.
local lastMoney
local note -- a line for /wct gather's trace (below)

-- Gold on its way to or from one of your own characters by mail ({ copper, at }): the next change
-- in gold that way is a transfer (toAlts / fromAlts), not spent or earned.
local mailOut, mailIn
local MAIL_WAIT = 60 -- seconds the change may take to show

-- Whether a mail name ("Zeb" or "Zeb-Realm") is one of your own characters.
local function ownName(name)
  name = type(name) == "string" and name:match("^[^-]+")
  if not name or name == "" then return false end
  name = name:lower()
  for _, c in pairs(WoWCharacterTrackerDB and WoWCharacterTrackerDB.chars or {}) do
    if type(c) == "table" and type(c.char) == "string" and c.char:lower() == name then return true end
  end
  return false
end

-- Takes what's pending of a transfer from a change in gold; returns what's left of the change.
local function fromMail(pending, amount)
  if not pending or GetTime() - pending.at > MAIL_WAIT or pending.copper <= 0 then return amount, 0 end
  local taken = math.min(amount, pending.copper)
  pending.copper = pending.copper - taken
  return amount - taken, taken
end

-- Item level and gold now (from the saved snapshot, so values the game can't give right now are
-- skipped); the first of the day is the start. Every change in gold since the last one seen this
-- session adds to the day's spent or earned (copper), so a day that bought a 900g mount and made
-- 600g says both, not only "300g less".
function ns.todaySnapshot(info)
  local guid = info and (info.guid or UnitGUID("player"))
  local t = todayFor(guid)
  if not t then return end
  if type(info.ilvl) == "number" and info.ilvl > 0 then
    t.ilvl = info.ilvl
    t.ilvlStart = t.ilvlStart or info.ilvl
  end
  if type(info.money) == "number" then
    if lastMoney and lastMoney.guid == guid then
      local moved, alts = info.money - lastMoney.money
      if moved > 0 then
        moved, alts = fromMail(mailIn, moved)
        if alts > 0 then t.fromAlts = (t.fromAlts or 0) + alts end
        if moved > 0 then t.earned = (t.earned or 0) + moved end
      elseif moved < 0 then
        moved, alts = fromMail(mailOut, -moved)
        if alts > 0 then t.toAlts = (t.toAlts or 0) + alts end
        if moved > 0 then t.spent = (t.spent or 0) + moved end
      end
    end
    lastMoney = { guid = guid, money = info.money }
    t.money = info.money
    t.moneyStart = t.moneyStart or info.money
  end
end

-- Gold mailed to one of your own characters, or taken from a mail one of them sent, moves between
-- your characters: it's left out of spent and earned. Hooks the mail calls once (PLAYER_LOGIN), so
-- the mailbox and mail addons that use the same calls are both seen.
function ns.todayWatchMail()
  if ns.todayWatchingMail or not hooksecurefunc then return end
  ns.todayWatchingMail = true
  if SendMail and GetSendMailMoney then
    hooksecurefunc("SendMail", function(recipient)
      local copper = ns.plain(GetSendMailMoney())
      if type(copper) == "number" and copper > 0 and ownName(ns.plain(recipient)) then
        mailOut = { copper = copper, at = GetTime() }
        note("mail to own character: " .. copper)
      end
    end)
  end
  local function taking(index)
    if not GetInboxHeaderInfo then return end
    local _, _, sender, _, copper = GetInboxHeaderInfo(index)
    copper = ns.plain(copper)
    if type(copper) == "number" and copper > 0 and ownName(ns.plain(sender)) then
      if mailIn and GetTime() - mailIn.at <= MAIL_WAIT then copper = copper + mailIn.copper end
      mailIn = { copper = copper, at = GetTime() }
      note("mail from own character: " .. copper)
    end
  end
  for _, name in ipairs({ "TakeInboxMoney", "AutoLootMailItem" }) do
    if _G[name] then hooksecurefunc(name, taking) end
  end
end

-- Each change in gold as it happens (PLAYER_MONEY), so buying and selling within seconds of each
-- other still count as spent and earned instead of evening out. The saved character gets it right
-- away too: the fuller save waits a few seconds, and a logout in between (where the game reads 0)
-- left the gold from before the purchase, so the account total counted gold that was gone.
function ns.todayMoney()
  local ok, money = pcall(GetMoney)
  money = ok and ns.plain(money)
  if type(money) ~= "number" then return end
  ns.todaySnapshot({ money = money })
  local guid = UnitGUID("player")
  local saved = guid and WoWCharacterTrackerDB.chars and WoWCharacterTrackerDB.chars[guid]
  if type(saved) == "table" then saved.money = money end
end

-- Once per load (ADDON_LOADED): today's entry holds the last gold seen for each character (every
-- change goes through todaySnapshot), so a saved character that missed its last change (above) gets it.
function ns.repairSavedMoney(db)
  for guid, t in pairs(db.today or {}) do
    local c = db.chars and db.chars[guid]
    if type(c) == "table" and type(t) == "table" and type(t.money) == "number" then c.money = t.money end
  end
end

-- Gathering: the cast says what (by the base spells' names, so any rank and language), the loot
-- window that follows says which node, so a vein mined three times counts once. Either can come first.
-- When no gathering cast goes with a node's loot (a client that casts something else for it), the
-- loot says it: ore or stone from an object is a vein, herbs from one a herb.
-- The window is read at LOOT_READY and again at LOOT_OPENED: with fast auto-loot it can be empty, or
-- never open, by the second one.
local GATHER_SPELLS = { herbs = 2366, ore = 2575, skins = 8613 }
local LOOT_KINDS = { [7] = "ore", [9] = "herbs" } -- Trade Goods (7) subclasses: Metal & Stone, Herb
local gatherNames -- [spell name] = key, filled on first use (the names need the game)
local castIds = {} -- [spellID] = key or false
local pendingCast, pendingLoot -- { key, at } / { source, kind, at }
local lootWindow -- the last loot window: { source, at, counted (true, or the key its loot said), closedAt }
local lastBlindVein -- when a vein was last mined from a window that didn't say which
local BLIND_VEIN = 10 -- seconds between two hits on what is then taken for the same vein

local spellName = ns.spellName

-- The last gathering casts and loot windows, for /wct gather (kept while logged in).
local trace = {}
function note(line)
  trace[#trace + 1] = date("%H:%M:%S") .. " " .. line
  if #trace > 15 then table.remove(trace, 1) end
end
function ns.gatherTrace() return trace end

local function gatherKind(spellID)
  local known = castIds[spellID]
  if known ~= nil then return known or nil end
  -- Every name, or try again next time: a name the game didn't have yet mustn't stay missing.
  if not gatherNames or not gatherNames.complete then
    gatherNames = { complete = true }
    for key, id in pairs(GATHER_SPELLS) do
      local name = spellName(id)
      if name then gatherNames[name] = key else gatherNames.complete = false end
    end
  end
  local name = spellName(spellID)
  local key = name and gatherNames[name]
  if key or gatherNames.complete then castIds[spellID] = key or false end
  return key or nil
end

-- One more of key, unless this node already counted today. The day's nodes are saved with it, so a
-- /reload halfway through a vein doesn't count it twice.
local function countNode(key, source)
  local t = todayFor(UnitGUID("player"))
  if not t then return end
  if source then
    local id = key .. source
    t.nodes = t.nodes or {}
    if t.nodes[id] then return note(key .. ": same node again") end
    t.nodes[id] = true
  elseif key == "ore" then
    local now, last = GetTime(), lastBlindVein
    lastBlindVein = now
    if last and now - last < BLIND_VEIN then return note(key .. ": same node again (unknown source)") end
  end
  note(key .. " counted")
  ns.todayCount(key)
end

-- The open loot window: where it's from (nil when the game doesn't say, or it's empty already) and
-- what its loot says was gathered ("ore", "herbs" or nil).
local function readLoot()
  local source, kind
  for slot = 1, math.max(1, GetNumLootItems and GetNumLootItems() or 0) do
    source = source or (GetLootSourceInfo and ns.plain((GetLootSourceInfo(slot)))) or nil
    if not kind then
      local classID, subclassID = ns.itemClass(GetLootSlotLink and ns.plain(GetLootSlotLink(slot)))
      kind = classID == 7 and LOOT_KINDS[subclassID] or nil
    end
  end
  if type(source) ~= "string" or source == "" then source = nil end
  return source, kind
end

local function fromObject(source) return source ~= nil and source:find("^GameObject%-") ~= nil end

-- Whether a cast's loot can be this window: skins never come from an object, and ore or herbs from
-- a creature only when that's what it holds (some can be mined), else it's just a mob looted after.
local function fits(key, source, kind)
  if not source then return true end
  if key == "skins" then return not fromObject(source) end
  return fromObject(source) or kind == key
end

function ns.onSpellcast(unit, _, spellID)
  if unit ~= "player" or not ns.plain(spellID) then return end
  local key = gatherKind(spellID)
  if not key then return end
  note("cast " .. tostring(spellID) .. " " .. tostring(spellName(spellID)) .. ": " .. key)
  local now = GetTime()
  if pendingLoot and now - pendingLoot.at < 1 and fits(key, pendingLoot.source, pendingLoot.kind) then
    countNode(key, pendingLoot.source)
    if lootWindow then lootWindow.counted = true end
  elseif lootWindow and lootWindow.counted == key and now - lootWindow.at < 1 then
    pendingCast = nil -- this cast's loot came first and counted already
  else
    pendingCast = { key = key, at = now }
    lootWindow = nil -- the next loot is this cast's
  end
  pendingLoot = nil
end

-- LOOT_READY and LOOT_OPENED of one window (either can repeat): the same source, or one of them
-- without any. LOOT_OPENED can come just after the window closed again.
local function sameWindow(source, now)
  local w = lootWindow
  if not w or (w.closedAt and now - w.closedAt >= 1) then return false end
  return not source or not w.source or source == w.source
end

-- LOOT_READY and LOOT_OPENED.
function ns.onGatherLoot()
  local now = GetTime()
  local source, kind = readLoot()
  if not sameWindow(source, now) then lootWindow = { at = now } end
  local w = lootWindow
  w.source = w.source or source
  if w.counted then return end
  if IsFishingLoot and IsFishingLoot() then
    w.counted = true
    return ns.todayCount("fish")
  end
  note("loot " .. (source and source:match("^[^-]+") or "?") .. (kind and (": " .. kind) or ""))
  if pendingCast and now - pendingCast.at < 5 and fits(pendingCast.key, source, kind) then
    w.counted = true
    countNode(pendingCast.key, source)
    pendingCast, pendingLoot = nil, nil
  elseif kind and fromObject(source) then
    w.counted = kind
    countNode(kind, source)
  elseif source or not pendingLoot then
    pendingLoot = { source = source, kind = kind, at = now }
  end
end

function ns.onGatherLootClosed()
  if lootWindow then lootWindow.closedAt = lootWindow.closedAt or GetTime() end
end

-- What Home's TODAY row shows, most important first: { key, name, value } where value is a count,
-- or copper (gold) or item levels (ilvl). events: the account's events; today: db.today; since:
-- midnight. Only stats that aren't 0 (gold can be below: the day's net): a 0 says nothing, and a
-- quiet day shows no TODAY at all.
local ORDER = { "levels", "bosses", "epics", "mounts", "ilvl", "quests", "gold", "herbs", "ore", "skins", "fish" }
local NAMES = { levels = "levels", bosses = "bosses", epics = "epics", mounts = "mounts", ilvl = "item level",
  quests = "quests", gold = "gold", herbs = "herbs", ore = "veins", skins = "skins", fish = "fish" }
-- A count of 1 reads "1 level", "1 boss".
local ONE = { levels = "level", bosses = "boss", epics = "epic", mounts = "mount", quests = "quest",
  herbs = "herb", ore = "vein", skins = "skin" }
ns.TODAY_SHOWN = 4

function ns.todayStats(events, today, day, since, isRetail)
  local v = {}
  for _, key in ipairs(ORDER) do v[key] = 0 end
  for _, e in ipairs(events or {}) do
    if type(e) == "table" and (e.at or 0) >= since then
      if e.kind == "level" or e.kind == nil then v.levels = v.levels + 1
      elseif e.kind == "boss" or e.kind == "keyrun" then v.bosses = v.bosses + 1
      elseif e.kind == "loot" and (e.quality or 0) >= 4 then v.epics = v.epics + 1
      elseif e.kind == "mount" then v.mounts = v.mounts + 1 end
    end
  end
  for _, t in pairs(today or {}) do
    if type(t) == "table" and t.day == day then
      for _, key in ipairs({ "quests", "herbs", "ore", "skins", "fish" }) do v[key] = v[key] + (tonumber(t[key]) or 0) end
      local gained = (tonumber(t.ilvl) or 0) - (tonumber(t.ilvlStart) or 0)
      if gained > 0 then v.ilvl = v.ilvl + gained end
      -- Gold is the day's net: what it has now against what it started with, so a day that spent
      -- more than it made counts as minus.
      v.gold = v.gold + (tonumber(t.money) or 0) - (tonumber(t.moneyStart) or 0)
    end
  end
  if v.ilvl < 0.05 then v.ilvl = 0 end -- rounding left over from averages
  if math.abs(v.gold) < 100 then v.gold = 0 end -- less than a silver either way isn't worth a spot

  local out = {}
  local function add(key) out[#out + 1] = { key = key, name = ns.todayName(key, v[key], isRetail), value = v[key] } end
  for _, key in ipairs(ORDER) do if v[key] ~= 0 then add(key) end end -- only gold can be below 0
  return out
end

-- What a stat is called: gold under one gold is silver ("98 silver"), bosses are keys on Retail,
-- and one of a count is singular ("1 boss").
function ns.todayName(key, value, isRetail)
  if key == "gold" and math.abs(value) < 10000 then return "silver" end
  if key == "bosses" and isRetail then return value == 1 and "key" or "keys" end
  if value == 1 and ONE[key] then return ONE[key] end
  return NAMES[key]
end

-- The value as Home shows it: "+2.5" item levels, gold signed as "+12", "-1,234" (silver under one
-- gold: "+98"), else the count. The name after it says which.
function ns.todayValue(s)
  if s.key == "ilvl" then
    local text = string.format("%.1f", s.value):gsub("%.0$", "")
    return "+" .. text
  end
  if s.key == "gold" then
    local sign, copper = s.value < 0 and "-" or "+", math.abs(s.value)
    if copper < 10000 then return sign .. math.floor(copper / 100) end
    return sign .. ns.groupDigits(math.floor(copper / 10000))
  end
  return tostring(s.value)
end
