-- Sharing characters with Battle.net friends (contacts) who have the addon too. On by default, but
-- nothing goes to anyone until you allow their request or share with them yourself (a contact).
-- What a contact gets is the general choice per category, unless set for them; only from
-- characters that are shared. What a contact sends is kept (WoWCharacterTrackerDB.friends, for the
-- app) only when receiving from them is on. Messages go through Comms.lua, one character's text
-- through FriendData.lua.
local ADDON, ns = ...

local GROUP_EVERY = 120  -- seconds between sends to a contact in your group
local ONLINE_EVERY = 300 -- to one online elsewhere
local HEARTBEAT = 1800   -- sent even when nothing changed
local HELLO_GAP = 10     -- a hello is answered at most this often per game account
local MAX_CHARS = 50     -- characters kept per contact
local TICK = 30

-- What friends get, unless set for one of them. Gold and map position stay off until turned on.
local CATEGORIES = { "gear", "talents", "location", "professions", "reputations", "highlights", "leveling", "gold", "map" }
-- Set like a category, but not data: otherFaction off means a friend playing the other faction
-- gets no map position.
local RULES = { "otherFaction" }
local DEFAULTS = { gear = true, talents = true, location = true, professions = true, reputations = true, highlights = true, leveling = true, gold = false, map = false,
  otherFaction = false }
local MAP_RATES = { [5] = true, [60] = true, [300] = true } -- seconds between two map position readings
ns.SHARE_CATEGORIES = CATEGORIES
ns.SHARE_RULES = RULES
-- What the share boxes tick: the categories, then the rules.
ns.SHARE_CHOICES = { unpack(CATEGORIES) }
for _, k in ipairs(RULES) do ns.SHARE_CHOICES[#ns.SHARE_CHOICES + 1] = k end

-- This session only.
local helloSent = {} -- [account] = true: HI went out
local heard = {}     -- [account] = true: they sent something, so they have the addon
local lastSent = {}  -- [account] = { at, key }: the character being played, last sent
local saidNo = {}    -- [tag] = true: NO went out
local asked = {}     -- [tag] = when we last asked them
local told = {}      -- [tag] = the ask we already said "shared with you" for

-- Tells the window's Friends tab to redraw (Window.lua sets ns.friendsChanged).
local function changed()
  if ns.friendsChanged then ns.friendsChanged() end
end

-- The same, once for a burst: a friend's alts arrive one DATA after another, and the whole tab
-- would otherwise be redrawn for each.
local CHANGED_WAIT = 0.3
local changedPending = false
local function changedSoon()
  if not (C_Timer and C_Timer.After) then return changed() end
  if changedPending then return end
  changedPending = true
  C_Timer.After(CHANGED_WAIT, function()
    changedPending = false
    changed()
  end)
end

-- Nicknames -----------------------------------------------------------------------------------
-- Set in the app (Settings.lua friendNames, with friendNameAt) or here (WoWCharacterTrackerDB
-- .friendNames[tag] = { name, at }, which the app reads back); the newer one wins, like notes. "" = none.
local MAX_NICKNAME = 32

local function appNameAt(tag)
  local s = WoWCharacterTrackerSettings
  return s and s.friendNameAt and tonumber(s.friendNameAt[tag]) or 0
end

function ns.friendNickname(tag)
  local game = WoWCharacterTrackerDB and WoWCharacterTrackerDB.friendNames and WoWCharacterTrackerDB.friendNames[tag]
  if type(game) == "table" and (tonumber(game.at) or 0) > appNameAt(tag) then return tostring(game.name or "") end
  local names = WoWCharacterTrackerSettings and WoWCharacterTrackerSettings.friendNames
  local name = names and names[tag]
  return type(name) == "string" and name or ""
end

-- Sets (or with "" clears) tag's nickname, newer than the app's.
function ns.setFriendNickname(tag, name)
  name = ns.cutLetters(strtrim((tostring(name or ""):gsub("|", ""))), MAX_NICKNAME)
  local db = WoWCharacterTrackerDB
  db.friendNames = db.friendNames or {}
  db.friendNames[tag] = { name = name, at = math.max(time(), appNameAt(tag) + 1) }
  changed()
  return name
end

-- The order of the Friends tab (the addon's grid and the app's): BattleTags, first is top left.
-- Set here by dragging (WoWCharacterTrackerDB.friendOrder = { tags = { ... }, at }) or in the app
-- (Settings.lua friendOrder with friendOrderAt); the newer one wins. Friends not in it come after.
function ns.friendOrder()
  local game = WoWCharacterTrackerDB and WoWCharacterTrackerDB.friendOrder
  local s = WoWCharacterTrackerSettings
  local appAt = s and tonumber(s.friendOrderAt) or 0
  if type(game) == "table" and type(game.tags) == "table" and (tonumber(game.at) or 0) > appAt then return game.tags end
  return (s and type(s.friendOrder) == "table") and s.friendOrder or {}
end

-- The saved order with the shown friends (visible, in their new order) put in the places the shown
-- ones had: friends not shown here (only in the app, or another game's) keep theirs. New ones
-- take places at the end. The app's FriendOrder.Merge does the same.
function ns.mergeFriendOrder(saved, visible)
  local shown, known = {}, {}
  for _, tag in ipairs(visible) do shown[tag] = true end
  for _, tag in ipairs(saved) do known[tag] = true end
  local out, slots = {}, {}
  for _, tag in ipairs(saved) do
    out[#out + 1] = tag
    if shown[tag] then slots[#slots + 1] = #out end
  end
  for _, tag in ipairs(visible) do
    if not known[tag] then
      out[#out + 1] = tag
      slots[#slots + 1] = #out
    end
  end
  for i, slot in ipairs(slots) do out[slot] = visible[i] end
  return out
end

function ns.setFriendOrder(visible)
  local s = WoWCharacterTrackerSettings
  local appAt = s and tonumber(s.friendOrderAt) or 0
  WoWCharacterTrackerDB.friendOrder = { tags = ns.mergeFriendOrder(ns.friendOrder(), visible), at = math.max(time(), appAt + 1) }
end

-- Sharing settings ----------------------------------------------------------------------------
-- Changed in game (WoWCharacterTrackerDB.share) or by the app (Settings.lua share): the newest
-- `at` wins, like notes. Its own time, not the In game settings' one, so an app that doesn't
-- write `share` can't reset it.
local function fromApp() return WoWCharacterTrackerSettings and WoWCharacterTrackerSettings.share end

local function normalize(s)
  s.contacts, s.chars, s.blocked = s.contacts or {}, s.chars or {}, s.blocked or {}
  s.defaults = s.defaults or {}
  for k, v in pairs(DEFAULTS) do
    if s.defaults[k] == nil then s.defaults[k] = v end
  end
  if s.newChars == nil then s.newChars = true end
  if s.enabled == nil then s.enabled = true end -- on, so friends can ask; only Allow shares
  if not MAP_RATES[s.mapRate] then s.mapRate = 5 end
  return s
end

function ns.shareSettings()
  local game, app = WoWCharacterTrackerDB and WoWCharacterTrackerDB.share, fromApp()
  if app and (not game or (app.at or 0) > (game.at or 0)) then return normalize(app) end
  return normalize(game or {})
end

-- Changes sharing settings: edit gets a copy of all of them, saved with a time newer than the app's.
function ns.editShare(edit)
  local s = ns.copy(ns.shareSettings())
  edit(s)
  local app = fromApp()
  s.at = math.max(time(), (app and app.at or 0) + 1)
  WoWCharacterTrackerDB.share = s
end

-- The categories and rules a contact gets: their own choice where there is one, else the general one.
function ns.allowedFor(s, contact)
  local out = {}
  for _, list in ipairs({ CATEGORIES, RULES }) do
    for _, k in ipairs(list) do
      local own = contact and contact[k]
      if own == nil then out[k] = s.defaults[k] == true else out[k] = own == true end
    end
  end
  return out
end

-- Removed on the app's Characters page (Settings.lua removed = { [guid] = when }) and not played since.
local function removedInApp(guid)
  local removed = WoWCharacterTrackerSettings and WoWCharacterTrackerSettings.removed
  local at = removed and removed[guid]
  if not at then return false end
  local char = WoWCharacterTrackerDB and WoWCharacterTrackerDB.chars and WoWCharacterTrackerDB.chars[guid]
  return not char or (char.lastSeen or 0) <= at
end

-- One of your characters goes to friends: its own choice, else the one for new characters. Never
-- one removed in the app, or one with Ignore tracking on.
function ns.isCharShared(s, guid)
  if not guid or removedInApp(guid) or ns.isIgnored(guid) then return false end
  local v = s.chars[guid]
  if v == nil then return s.newChars ~= false end
  return v == true
end

-- Battle.net friends ------------------------------------------------------------------------
-- The class file name ("MAGE") of a game account: the game's, else found from its class name.
local function classFileOf(g)
  if g.classFilename then return g.classFilename end
  for _, names in ipairs({ LOCALIZED_CLASS_NAMES_MALE or {}, LOCALIZED_CLASS_NAMES_FEMALE or {} }) do
    for file, name in pairs(names) do
      if name == g.className then return file end
    end
  end
  return nil
end

-- Each game account of a Battle.net friend that is online in this same game: { tag, account, guid,
-- bnet, accountName, character, classFile, level, zone, faction, realm }.
function ns.friendsOnline()
  local out = {}
  if not (BNGetNumFriends and C_BattleNet and C_BattleNet.GetFriendAccountInfo) then return out end
  local wow = BNET_CLIENT_WOW or "WoW"
  for i = 1, (BNGetNumFriends() or 0) do
    local info = C_BattleNet.GetFriendAccountInfo(i)
    if info and info.battleTag then
      for j = 1, (C_BattleNet.GetFriendNumGameAccounts(i) or 0) do
        local g = C_BattleNet.GetFriendGameAccountInfo(i, j)
        if g and g.isOnline and g.clientProgram == wow and g.wowProjectID == WOW_PROJECT_ID and g.gameAccountID then
          out[#out + 1] = { tag = info.battleTag, account = g.gameAccountID, guid = g.playerGuid, bnet = info.bnetAccountID,
            accountName = info.accountName, character = g.characterName, classFile = classFileOf(g), level = g.characterLevel, zone = g.areaName,
            faction = g.factionName, realm = g.realmName }
        end
      end
    end
  end
  return out
end

local function online()
  local ok, list = pcall(ns.friendsOnline)
  return ok and list or {}
end

-- The BattleTag behind a game account that sent us something, or nil (not a friend online here).
-- They're remembered, so the friends list is read again only for an account not seen yet, not for
-- every message; ns.friendsTick starts over (every TICK, and when the friends list changes), so a
-- friend who went offline or was removed doesn't stay known.
local tagByAccount = {}
local function tagOf(account)
  local tag = tagByAccount[account]
  if tag then return tag end
  for _, f in ipairs(online()) do tagByAccount[f.account] = f.tag end
  return tagByAccount[account]
end

local function version() return ns.addonVersion() end

-- Sending -------------------------------------------------------------------------------------
-- The newest highlights per character (ns.FRIEND_HIGHLIGHTS of them), kept up to date like
-- ns.hasEvent's ids: events are appended, so only new ones are read; another or shorter list
-- (trimmed, cleaned up) is read again.
-- Level times per character come along the same way ([guid][level] = { level, seconds, at }), and
-- the moments counted per day for the Stats page ([guid][day][key] = n, ns.dayCountKey).
local recentHighlights, recentLevels, dayCounts, highlightsList, highlightsCounted = {}, {}, {}, nil, 0
local function readEvents()
  local events = WoWCharacterTrackerDB.events or {}
  if events ~= highlightsList or #events < highlightsCounted then
    recentHighlights, recentLevels, dayCounts, highlightsList, highlightsCounted = {}, {}, {}, events, 0
  end
  for i = highlightsCounted + 1, #events do
    local e = events[i]
    if ns.isFriendHighlight(e) and e.guid and not ns.inIncognito(e.at, true) then -- incognito with friends paused: never shared
      local key = ns.dayCountKey(e)
      if key then
        local days = dayCounts[e.guid] or {}
        local day = date("%Y-%m-%d", e.at)
        days[day] = days[day] or {}
        days[day][key] = (days[day][key] or 0) + 1
        dayCounts[e.guid] = days
      end
      local list = recentHighlights[e.guid] or {}
      list[#list + 1] = e
      table.sort(list, ns.newestFirst)
      list[ns.FRIEND_HIGHLIGHTS + 1] = nil
      recentHighlights[e.guid] = list
    elseif type(e) == "table" and (e.kind == nil or e.kind == "level") and e.guid and type(e.level) == "number" and type(e.seconds) == "number" and e.seconds > 0
      and not ns.inIncognito(e.at, true) then
      recentLevels[e.guid] = recentLevels[e.guid] or {}
      recentLevels[e.guid][e.level] = { level = e.level, seconds = e.seconds, at = e.at }
    end
  end
  highlightsCounted = #events
end

local function levelsOf(guid)
  local out = {}
  for _, l in pairs(recentLevels[guid] or {}) do out[#out + 1] = l end
  return out
end

-- The snapshot of the character being played with the XP bar as it is now (the snapshot is only saved
-- every few minutes), stamped now; other characters' snapshots as they are.
local function withLiveXp(guid, char)
  if guid ~= UnitGUID("player") or not (UnitXP and UnitXPMax and UnitLevel) then return char end
  local xp, xpMax, level = ns.plain(UnitXP("player")), ns.plain(UnitXPMax("player")), ns.plain(UnitLevel("player"))
  if type(xp) ~= "number" or type(xpMax) ~= "number" or xpMax <= 0 or level ~= char.level then return char end
  if xp == char.xp and xpMax == char.xpMax then return char end
  return setmetatable({ xp = xp, xpMax = xpMax, lastSeen = time() }, { __index = char })
end

-- While set (one friends tick, one round of moments), texts already encoded, by character and what
-- the contact may see: contacts with the same choices get the same text, so it's encoded once
-- per round instead of once per contact.
local textMemo

-- What a contact may see, as a short key ("1101..."), for textMemo.
local function allowedKey(allowed)
  local out = {}
  for _, list in ipairs({ CATEGORIES, RULES }) do
    for _, k in ipairs(list) do out[#out + 1] = allowed[k] and "1" or "0" end
  end
  return table.concat(out)
end

-- One of your characters as a contact may see it, and its change key; nil without a snapshot.
local function charText(guid, contact)
  local db = WoWCharacterTrackerDB
  local char = db.chars and db.chars[guid]
  if not char then return nil end
  local allowed = ns.allowedFor(ns.shareSettings(), contact)
  -- (Only within the same second: one left behind by an error never serves an old text.)
  local memo = textMemo and textMemo.at == time() and textMemo
  local memoKey = memo and (guid .. ":" .. allowedKey(allowed))
  local done = memoKey and memo[memoKey]
  if done then return done[1], done[2] end
  char = withLiveXp(guid, char)
  readEvents()
  -- Your main goes along when the friend may see that character (shared, not removed or ignored).
  local main = ns.ownMain()
  if main and not ns.isCharShared(ns.shareSettings(), main) then main = nil end
  local text, key = ns.encodeFriendChar(guid, char, db.items and db.items[guid], allowed,
    recentHighlights[guid], levelsOf(guid), ns.recentDays and ns.recentDays(guid), dayCounts[guid], main)
  if memoKey then memo[memoKey] = { text, key } end
  return text, key
end

-- The character being played, to one contact: when due (GROUP_EVERY or ONLINE_EVERY since the
-- last one, and changed or HEARTBEAT old), or right away when forced.
local function sendCurrent(f, contact, inGroup, force)
  local me = UnitGUID("player")
  if not ns.isCharShared(ns.shareSettings(), me) then return end
  -- Not due yet: return before encoding, which is the costly part (up to 12 KB of text).
  local last, now = lastSent[f.account], time()
  if not force and last and now - last.at < (inGroup and GROUP_EVERY or ONLINE_EVERY) then return end
  local text, key = charText(me, contact)
  if not text then return end
  if not force and last and key == last.key and now - last.at < HEARTBEAT then return end
  lastSent[f.account] = { at = now, key = key }
  ns.comms.send(f.account, "DATA", text)
end

-- Every TICK seconds, and soon after a friend comes online: hello to contacts newly online, and
-- the character being played to those that are due.
function ns.friendsTick()
  tagByAccount = {}
  local s = ns.shareSettings()
  if not s.enabled or next(s.contacts) == nil then return end -- nobody to send to: don't read the friends list
  local group = ns.groupGuids()
  textMemo = { at = time() }
  for _, f in ipairs(online()) do
    local contact = s.contacts[f.tag]
    if contact and not s.blocked[f.tag] then
      if not helloSent[f.account] then
        helloSent[f.account] = true
        ns.comms.send(f.account, "HI", version())
      elseif heard[f.account] and contact.share then
        sendCurrent(f, contact, f.guid ~= nil and group[f.guid] == true, false)
      end
    end
  end
  textMemo = nil
end

-- A new moment (a highlight or a level time) goes to contacts within seconds instead of waiting for
-- the next due send (up to GROUP_EVERY or ONLINE_EVERY plus a TICK, so friends saw your loot minutes
-- late). It's the same DATA as always, and it still waits out combat and boss fights in Comms.lua.
local MOMENT_WAIT = 3  -- seconds after a moment, so a burst of loot goes as one send
local MOMENT_GAP = 20  -- at least this long between two sends to one contact
local momentDue = {}   -- [account] = true: has a moment it hasn't been sent yet
local momentWaiting = false

local function isMoment(e)
  if type(e) ~= "table" then return false end
  if ns.isFriendHighlight(e) then return true end
  return (e.kind == nil or e.kind == "level") and type(e.level) == "number" and type(e.seconds) == "number" and e.seconds > 0
end

local function scheduleMoments(wait)
  if momentWaiting then return end
  momentWaiting = true
  C_Timer.After(wait, function()
    momentWaiting = false
    ns.sendMoments()
  end)
end

-- Sends the character being played to every contact with a moment due, or waits for the ones that
-- had a send less than MOMENT_GAP ago (or still have one queued) and tries again.
function ns.sendMoments()
  local s = ns.shareSettings()
  if not s.enabled then momentDue = {} return end
  local now, wait = time(), nil
  textMemo = { at = time() }
  for _, f in ipairs(online()) do
    local contact = s.contacts[f.tag]
    if momentDue[f.account] and contact and contact.share and heard[f.account] and not s.blocked[f.tag] then
      local last = lastSent[f.account]
      local left = last and MOMENT_GAP - (now - last.at) or 0
      if left <= 0 and ns.comms.queued(f.account, "DATA") then left = MOMENT_WAIT end -- the older one goes first
      if left > 0 then
        wait = math.min(wait or left, left)
      else
        momentDue[f.account] = nil
        sendCurrent(f, contact, false, true)
      end
    end
  end
  textMemo = nil
  if wait then scheduleMoments(wait) else momentDue = {} end
end

-- Called for every recorded event (ns.addEvent), after the incognito check there.
function ns.friendMoment(e)
  if not isMoment(e) or e.guid ~= UnitGUID("player") then return end
  if ns.inIncognito and ns.inIncognito(e.at, true) then return end -- friends paused: never shared
  local s = ns.shareSettings()
  if not s.enabled or next(s.contacts) == nil then return end
  for _, f in ipairs(online()) do momentDue[f.account] = true end
  scheduleMoments(MOMENT_WAIT)
end

local ticker
function ns.startFriends()
  if ticker or not (C_Timer and C_Timer.NewTicker) then return end
  ticker = C_Timer.NewTicker(TICK, ns.friendsTick)
  ns.friendsTick()
end

-- One chat line a minute after a real login (never on /reload) while sharing is on but nothing
-- reaches any friend: you share with nobody, or not this character. Turning sharing off stops it.
function ns.remindSharing(isInitialLogin)
  if isInitialLogin ~= true then return end
  C_Timer.After(60, ns.maybeShareTip)
end

function ns.maybeShareTip()
  local s = ns.shareSettings()
  if not s.enabled then return end
  local anyone = false
  for tag, c in pairs(s.contacts) do
    if c.share and not s.blocked[tag] then anyone = true end
  end
  if not anyone then
    ns.say("You're not sharing with any friends yet. Battle.net friends with the addon can see each other's characters, "
      .. "level times, gear and talents: /wct, Friends tab, or /wct friends share <BattleTag>.")
  elseif not ns.isCharShared(s, UnitGUID("player")) and not ns.isIgnored(UnitGUID("player")) then
    ns.say("This character isn't shared with your friends. /wct, Sharing tab, Share this character.")
  end
end

-- Who has the addon ---------------------------------------------------------------------------
-- PING asks a friend's addon to say PONG, invisibly. Each game account is pinged once a session.
local FIND_EVERY = 60 -- seconds between two PONGs to one account
local PING_WAIT = 4   -- seconds without an answer, once the PING went, before it's "no addon"

local pinged = {}       -- [account] = true: PING went out
local silent = {}       -- [account] = true: no answer to it in PING_WAIT
local answeredPing = {} -- [account] = when we last said PONG

-- No answer counts only PING_WAIT after the PING really went: while that PING still waits to go out
-- (a boss fight, the chat lockdown), the wait starts over. Only its own: other traffic
-- behind it (map, DATA) kept everyone on "Checking..." for minutes.
local function pingQueued(account) return ns.comms.queued(account, "PING") end

local function waitForAnswer(account, sentAlready)
  C_Timer.After(PING_WAIT, function()
    if heard[account] then return end
    local queued = pingQueued(account)
    if queued or not sentAlready then return waitForAnswer(account, not queued) end
    silent[account] = true
    changed()
  end)
end

-- Pings every friend online here that hasn't been pinged yet this session. A friend who came online
-- since the last look is pinged right away; nobody is pinged twice.
function ns.findOnlineFriends()
  for _, f in ipairs(online()) do
    local account = f.account
    if not pinged[account] and not heard[account] and ns.comms.send(account, "PING", "") then
      pinged[account] = true
      waitForAnswer(account, not pingQueued(account))
    end
  end
end

-- true once they sent anything this session, false when a PING went unanswered, nil before we know.
local function hasAddon(account)
  if heard[account] then return true end
  if silent[account] then return false end
  return nil
end

local function answerPing(account)
  local now = time()
  if answeredPing[account] and now - answeredPing[account] < FIND_EVERY then return end
  answeredPing[account] = now
  ns.comms.send(account, "PONG", version())
end

-- Receiving -----------------------------------------------------------------------------------
local function friendEntry(tag)
  local db = WoWCharacterTrackerDB
  db.friends = db.friends or {}
  local e = db.friends[tag] or {}
  e.chars = e.chars or {}
  db.friends[tag] = e
  return e
end

-- Keeps a friend's character, at most MAX_CHARS per contact (the ones seen longest ago go).
local function keep(tag, char)
  local e = friendEntry(tag)
  char.received = time()
  e.chars[char.guid] = char
  e.seen, e.refused = time(), nil
  local guids = {}
  for guid in pairs(e.chars) do guids[#guids + 1] = guid end
  if #guids <= MAX_CHARS then return end
  table.sort(guids, function(x, y) return (e.chars[x].at or 0) > (e.chars[y].at or 0) end)
  for i = MAX_CHARS + 1, #guids do e.chars[guids[i]] = nil end
end

-- Their addon's version, kept only when it looks like one ("0.33.0").
local function noteVersion(f, contact, body)
  if not contact.receive then return end
  local e = friendEntry(f.tag)
  e.protocol, e.seen = nil, time()
  if type(body) == "string" and #body <= 16 and body:match("^[%w%.%-]+$") then e.version = body end
end

local on = {} -- [kind] = what to do with a message of that kind
local answeredHi = {} -- [account] = when we last answered their hello

-- Another file's handler for a kind (FriendMap.lua: WATCH and POS), called like these: (f, contact,
-- body), only for contacts, only with sharing on.
function ns.onFriendKind(kind, handler) on[kind] = handler end

-- A contact came online, reloaded or switched character: always answered (within HELLO_GAP), since
-- their addon sends us nothing until it hears from us. The character being played goes along at
-- most once per GROUP_EVERY, so a contact saying hello over and over can't flood us (or Battle.net).
local sendCharList -- below, with the requests
local sendingAlts = {} -- [account] = true while alts go out one per frame; "list" when CHARS waits for them
local holdGift     -- below: data from someone whose request waits for an answer

function on.HI(f, contact, body)
  noteVersion(f, contact, body)
  local now = time()
  if answeredHi[f.account] and now - answeredHi[f.account] < HELLO_GAP then return end
  answeredHi[f.account] = now
  ns.comms.send(f.account, "HEY", version())
  if not contact.share then return end
  local last = lastSent[f.account]
  if not (last and now - last.at < GROUP_EVERY) then sendCurrent(f, contact, false, true) end
  -- The list always (small): their HAVE check catches up alts they didn't get, also right after an ask.
  sendCharList(f)
end

-- The answer to our hello (never answered back, so no ping-pong).
function on.HEY(f, contact, body)
  noteVersion(f, contact, body)
  if contact.share and not lastSent[f.account] then
    sendCurrent(f, contact, false, true)
    sendCharList(f)
  end
end

-- Which characters they still share: anything else we kept from them goes (hidden, removed, deleted).
function on.CHARS(f, contact, body)
  if not contact.receive then return end
  local still = {}
  for guid in string.gmatch(body or "", "[^,]+") do still[guid] = true end
  local e = friendEntry(f.tag)
  for guid in pairs(e.chars) do
    if not still[guid] then e.chars[guid] = nil end
  end
  changed()
end

-- "<label> shared <name> with you (what)." once per ask, for the first character that comes after it.
local function noteArrival(tag, char)
  local at = asked[tag]
  if not at or told[tag] == at or time() - at > 300 then return end
  told[tag] = at
  if not ns.friendNoticesOn() then return end
  local name = ns.friendNickname(tag)
  ns.say(string.format("%s shared %s with you (%s). More of their characters follow if they share them.",
    name ~= "" and name or tag, ns.friendNameLink(tag, char), ns.theirShareSummary(friendEntry(tag).chars) or "only the basics"))
end

-- Friends' moments in your chat --------------------------------------------------------------
local MOMENT_RECENT = 3600 -- older ones happened while you weren't around: not news
local MOMENT_LINES = 3     -- per character per update, the rest as "and N more"

-- The request pop-ups waiting to show, oldest first, and the one showing (see ns.offerFriendRequest).
local waitingRequests = {}
local showing

-- What you get from friends: "all"; "quiet", where what they share is kept but nothing tells you
-- (no moments in chat, no "shared ... with you", no request pop-ups: requests wait on the Friends
-- tab); or "none", where nothing they send is kept, or shown on the map, and requests are dropped.
-- Your own sharing goes on as before either way. The Sharing tab's Friends view, or /wct friends from.
-- WoWCharacterTrackerDB.fromFriends: nil (all), "quiet" or "none".
function ns.fromFriends()
  local v = WoWCharacterTrackerDB.fromFriends
  return (v == "quiet" or v == "none") and v or "all"
end

-- Whether friends may tell you something now: "all", and no Incognito that keeps them out (its
-- "friends too" box works both ways: they don't get your highlights, you don't get their notifications).
function ns.friendNoticesOn()
  if ns.fromFriends() ~= "all" then return false end
  local w = ns.incognitoActive and ns.incognitoActive()
  return not (w and w.friends)
end

function ns.setFromFriends(v)
  WoWCharacterTrackerDB.fromFriends = (v == "quiet" or v == "none") and v or nil
  if v == "none" then
    for i = #waitingRequests, 1, -1 do waitingRequests[i] = nil end -- nothing waits in silence
  end
  ns.showNextFriendRequest() -- what waited while it was quiet, if that's over
  if ns.friendPinsChanged then ns.friendPinsChanged() end
  changed()
end

-- /wct friends chat on/off; on unless turned off (or all notifications from friends are).
function ns.friendChatOn() return WoWCharacterTrackerDB.friendChat ~= false and ns.friendNoticesOn() end

-- A friend's character's highlights and level-ups as events, newest first.
local function momentsOf(char)
  local out = ns.friendHighlights(char)
  for _, l in ipairs(ns.friendLevels(char)) do
    if l.at then
      out[#out + 1] = { kind = "level", level = l.level, seconds = l.seconds, at = l.at,
        maxLevel = type(char.maxLevel) == "number" and l.level >= char.maxLevel or nil }
    end
  end
  table.sort(out, ns.newestFirst)
  return out
end

-- A friend's character's name as a link that opens a Battle.net whisper to them, the way a friend's
-- name in the game's own Battle.net chat does: it reaches them on whichever character, realm or
-- faction they're playing (a character whisper only reaches that character, on a realm and faction
-- we can whisper). The game handles the click (shift-click is off for these, so the account id
-- never goes out in chat). In their class color; the plain name when they aren't online right now.
function ns.friendNameLink(tag, char)
  local label = ns.fullName(char)
  local f
  for _, o in ipairs(online()) do
    if o.tag == tag and o.bnet and o.accountName then f = o break end
  end
  local secret = f and issecretvalue and (issecretvalue(f.accountName) or issecretvalue(f.bnet))
  if not f or secret then return label end
  local color = RAID_CLASS_COLORS and char.classFile and RAID_CLASS_COLORS[char.classFile]
  local hex = color and color.colorStr and ("|c" .. color.colorStr) or "|cff82c5ff" -- else Battle.net blue
  return string.format("%s|HBNplayer:%s:%s:0:BN_WHISPER:|h[%s]|h|r", hex, f.accountName, tostring(f.bnet), label)
end

-- What a friend's character did since the copy we kept, as "Name (friend): line" in chat, oldest
-- first. Nothing for a character we had no copy of: its whole history isn't news.
function ns.sayFriendMoments(tag, old, char)
  if not old or not ns.friendChatOn() then return end
  local seen = momentsOf(old)[1]
  local since = math.max(seen and seen.at or 0, time() - MOMENT_RECENT)
  local lines = {}
  for _, e in ipairs(momentsOf(char)) do
    if e.at <= since then break end
    local line = ns.momentLine and ns.momentLine(e)
    if line then lines[#lines + 1] = line end
  end
  if #lines == 0 then return end
  local name = ns.friendNickname(tag)
  local who = string.format("%s (%s)", ns.friendNameLink(tag, char), name ~= "" and name or tag:match("^[^#]+"))
  for i = math.min(#lines, MOMENT_LINES), 1, -1 do ns.say(who .. ": " .. lines[i]) end
  if #lines > MOMENT_LINES then ns.say(string.format("%s: and %d more.", who, #lines - MOMENT_LINES)) end
end

function on.DATA(f, contact, body)
  if not contact.receive then return end
  local char = ns.decodeFriendChar(body)
  if not char then return end
  local had = WoWCharacterTrackerDB.friends and WoWCharacterTrackerDB.friends[f.tag]
  local old = had and had.chars and had.chars[char.guid]
  keep(f.tag, char)
  -- After keeping it: a line that can't be worded (an odd field from another version) costs only the chat line.
  local ok, err = pcall(ns.sayFriendMoments, f.tag, old, char)
  if not ok then ns.lastCommsError = tostring(err) end
  noteArrival(f.tag, char)
  changedSoon()
end

-- Their addon speaks another protocol: the app shows that one of you needs to update.
function on.VERSION(f, contact, protocol)
  if contact.receive then friendEntry(f.tag).protocol = tonumber(protocol) end
end

-- They said Never to our request.
function on.NO(f)
  friendEntry(f.tag).refused = time()
end

-- Everything from Comms.lua, from friends online here. Any message says they have the addon, and a
-- PING gets a PONG (only that) even with sharing off. Otherwise off means off. A blocked friend is
-- told no once a session when they ask; everything else needs them to be a contact, except a
-- request (on.REQ, below) and the characters someone sends along with theirs (holdGift).
-- What brings their things in (rather than asks for ours): dropped while you take in nothing.
local FROM_THEM = { REQ = true, DATA = true, CHARS = true, HAVE = true, POS = true, LAYER = true }

ns.comms.onReceive = function(account, kind, body)
  local tag = tagOf(account)
  if not tag then return end
  if not heard[account] then
    heard[account] = true
    changed()
  end
  if kind == "PING" then return answerPing(account) end
  -- Every hello and answer carries their addon's version: a newer one means an update is out.
  if kind == "HI" or kind == "HEY" or kind == "PONG" then ns.noteAddonVersion(body) end
  local s = ns.shareSettings()
  if not s.enabled or kind == "PONG" then return end
  if FROM_THEM[kind] and ns.fromFriends() == "none" then return end -- what they ask of us still gets an answer
  local f = { tag = tag, account = account }
  if s.blocked[tag] then
    if kind == "REQ" and not saidNo[tag] then
      saidNo[tag] = true
      ns.comms.send(account, "NO", "")
    end
    return
  end
  local contact = s.contacts[tag]
  if kind == "REQ" then
    if on.REQ then on.REQ(f, contact, body) end
  elseif kind == "DATA" and not (contact and contact.receive) then
    holdGift(tag, body)
  elseif contact and on[kind] then
    on[kind](f, contact, body)
  end
end

-- Requests ------------------------------------------------------------------------------------
local REQUEST_COOLDOWN = 30 -- between two requests to, or from, the same contact
local NOT_NOW_FOR = 600     -- after Not now, their next request shows again once this is over
local REFUSED_FOR = 86400   -- after their Never, asking again waits this long (they may unblock you)
local SHARES = "+shares"    -- in a request's body: the asker sends their characters along

local requested = {} -- [tag] = when they last asked us
local notNow = {}    -- [tag] = when we said Not now
local altsSent = {}  -- [tag] = true: the alts went out this session
local wantAnswered = {} -- [account] = when we last answered their WANT
local haveAnswered = {} -- [account] = when we last answered their HAVE

-- "Zebbe (Zeb#2222)" with a nickname, else the BattleTag.
local function label(tag)
  local name = ns.friendNickname(tag)
  if name ~= "" then return string.format("%s (%s)", name, tag) end
  return tag
end

local function accountsOf(tag)
  local out = {}
  for _, f in ipairs(online()) do
    if f.tag == tag then out[#out + 1] = f.account end
  end
  return out
end

-- Your shared characters other than the one being played.
local function sharedAlts()
  local s, me, out = ns.shareSettings(), UnitGUID("player"), {}
  for guid in pairs(WoWCharacterTrackerDB.chars or {}) do
    if guid ~= me and ns.isCharShared(s, guid) then out[#out + 1] = guid end
  end
  table.sort(out)
  return out
end

-- The GUIDs of every character we share (CHARS), so the friend drops the ones we don't anymore,
-- then each alt's snapshot time (HAVE "guid~at,..."): the friend asks (WANT) for the ones it has
-- an older copy of, so alts played while they were offline catch up. Older addons ignore HAVE.
sendCharList = function(f)
  -- After the alts still going out, as when they were all queued at once: HAVE ahead of them would
  -- have the friend ask (WANT) for alts already on their way.
  if sendingAlts[f.account] then sendingAlts[f.account] = "list" return end
  local alts, me = sharedAlts(), UnitGUID("player")
  local list, stamps = {}, {}
  for i, guid in ipairs(alts) do
    list[i] = guid
    stamps[i] = guid .. "~" .. math.floor(WoWCharacterTrackerDB.chars[guid].lastSeen or 0)
  end
  if me and ns.isCharShared(ns.shareSettings(), me) then list[#list + 1] = me end
  ns.comms.send(f.account, "CHARS", table.concat(list, ","))
  if #stamps > 0 then ns.comms.send(f.account, "HAVE", table.concat(stamps, ",")) end
end

-- Their alts we have no copy of, or another one than they have now. At most once per HELLO_GAP per
-- account: each answer is a WANT of up to MAX_CHARS guids, so a flood of HAVEs mustn't fill our queue.
function on.HAVE(f, contact, body)
  if not contact.receive then return end
  local now = time()
  if haveAnswered[f.account] and now - haveAnswered[f.account] < HELLO_GAP then return end
  haveAnswered[f.account] = now
  local got = WoWCharacterTrackerDB.friends and WoWCharacterTrackerDB.friends[f.tag]
  local chars, wants = got and got.chars or {}, {}
  for guid, at in string.gmatch(body or "", "([^,~]+)~(%d+)") do
    local have = chars[guid]
    if #wants < MAX_CHARS and guid:match("^Player%-%d+%-%x+$") and not (have and have.at == tonumber(at)) then
      wants[#wants + 1] = guid
    end
  end
  if #wants > 0 then ns.comms.send(f.account, "WANT", table.concat(wants, ",")) end
end

-- Sends these alts' DATA to one contact, one alt per frame: encoding is the costly part, and
-- up to MAX_CHARS of them at once would hitch the game. Messages go out SPACING apart anyway, so
-- nobody waits longer. Stops when the send queue is full (the rest would be refused anyway) and
-- after max sent; then runs done, if given.
local function sendAlts(f, contact, guids, max, done)
  local i, n = 0, 0
  sendingAlts[f.account] = sendingAlts[f.account] or true
  local function step()
    i = i + 1
    local guid = guids[i]
    if not guid or n >= max or ns.comms.room() <= 0 then
      local listWaits = sendingAlts[f.account] == "list"
      sendingAlts[f.account] = nil
      if done then done() elseif listWaits then sendCharList(f) end
      return
    end
    local text = charText(guid, contact)
    if text then
      n = n + 1
      ns.comms.send(f.account, "DATA", text)
    end
    C_Timer.After(0, step)
  end
  step()
end

-- The alts a contact asked for, if we share them, at most once per REQUEST_COOLDOWN.
function on.WANT(f, contact, body)
  if not contact.share then return end
  local now = time()
  if wantAnswered[f.account] and now - wantAnswered[f.account] < REQUEST_COOLDOWN then return end
  wantAnswered[f.account] = now
  local s, me, guids = ns.shareSettings(), UnitGUID("player"), {}
  for guid in string.gmatch(body or "", "[^,]+") do
    if guid ~= me and ns.isCharShared(s, guid) then guids[#guids + 1] = guid end
  end
  sendAlts(f, contact, guids, MAX_CHARS)
end

-- Everything a contact may see, for one who asked: the character being played, the alts once a
-- session, then the list of what we share (after the alts, so HAVE doesn't ask for them again).
-- unsure: they may drop the alts (ours sent along with an ask, before they answered), so they
-- aren't counted as sent and go again next time.
local function answer(f, contact, unsure)
  sendCurrent(f, contact, false, true)
  if altsSent[f.tag] then return sendCharList(f) end
  if not unsure then altsSent[f.tag] = true end
  sendAlts(f, contact, sharedAlts(), math.huge, function() sendCharList(f) end)
end

-- Makes tag a contact whose characters we keep, and shares ours with them too when share is true
-- (what they get follows the general choice until set for them). Turns sharing with friends on.
local function addContact(tag, share)
  if not ns.shareSettings().enabled then ns.say("Sharing with friends is now on (/wct friends off turns it off).") end
  ns.editShare(function(s)
    s.enabled = true
    local c = s.contacts[tag] or {}
    c.receive = true
    if share then c.share = true end
    s.contacts[tag] = c
  end)
  return ns.shareSettings().contacts[tag]
end

-- The categories and rules a request asks for ("map,gold,otherFaction"), known ones only, in
-- CATEGORIES then RULES order. Older addons send an empty body and ignore what they don't know.
local function wantsOf(body)
  local want, out = {}, {}
  for k in tostring(body or ""):gmatch("[^,]+") do want[k] = true end
  for _, list in ipairs({ CATEGORIES, RULES }) do
    for _, k in ipairs(list) do
      if want[k] then out[#out + 1] = k end
    end
  end
  return out
end

local function asSet(list)
  local out = {}
  for _, k in ipairs(list or {}) do out[k] = true end
  return out
end

-- A friend asks for our characters: answered when we share with them, else asked about in a popup.
-- Asking for categories they don't get yet (map position, gold) asks about those, even when we share.
function on.REQ(f, contact, body)
  local now = time()
  if requested[f.tag] and now - requested[f.tag] < REQUEST_COOLDOWN then return end
  requested[f.tag] = now
  local wants = wantsOf(body)
  f.shares = tostring(body or ""):find(SHARES, 1, true) ~= nil
  if contact and contact.share then
    answer(f, contact)
    local allowed, missing = ns.allowedFor(ns.shareSettings(), contact), {}
    for _, k in ipairs(wants) do
      if not allowed[k] then missing[#missing + 1] = k end
    end
    if #missing == 0 then return end
    f.wants, f.more = missing, true
  else
    f.wants = wants
  end
  if not (notNow[f.tag] and now - notNow[f.tag] < NOT_NOW_FOR) then ns.offerFriendRequest(f) end
end

-- "wants to see your characters", "... with your map position" or "asks to also see your gold",
-- and "and shares theirs with you" when they send theirs along.
local function asks(f)
  local what = #(f.wants or {}) > 0 and ns.shareSummary(asSet(f.wants)) or nil
  if f.more then return "asks to also see your " .. (what or "characters") end
  local line = what and ("wants to see your characters, with your " .. what) or "wants to see your characters"
  if f.shares then line = line .. ", and shares theirs with you" end
  return line
end

-- The popup: one at a time, never in combat (PLAYER_REGEN_ENABLED shows the next one). The Friends
-- tab lists the same requests (ns.pendingRequests).

function ns.offerFriendRequest(f)
  if showing and showing.tag == f.tag then return end
  for _, w in ipairs(waitingRequests) do
    if w.tag == f.tag then return end
  end
  f.at = f.at or time()
  table.insert(waitingRequests, f)
  ns.showNextFriendRequest()
  changed()
end

-- Requests waiting for an answer, oldest first: { tag, account, label, at, wants, more, shares, asks }.
function ns.pendingRequests()
  local out = {}
  local function add(f)
    out[#out + 1] = { tag = f.tag, account = f.account, label = label(f.tag), at = f.at, wants = f.wants, more = f.more,
      shares = f.shares, asks = asks(f) }
  end
  if showing then add(showing) end
  for _, w in ipairs(waitingRequests) do add(w) end
  return out
end

-- How many requests wait, without building the list (the Friends badge asks every second).
function ns.pendingRequestCount()
  return (showing and 1 or 0) + #waitingRequests
end

-- The request from tag that waits for an answer (showing or queued), or nil.
local function requestFrom(tag)
  if showing and showing.tag == tag then return showing end
  for _, w in ipairs(waitingRequests) do
    if w.tag == tag then return w end
  end
  return nil
end

local function giftCount(f)
  local n = 0
  for _ in pairs(f and f.gifts or {}) do n = n + 1 end
  return n
end

-- A character someone sent with their request, before we keep anything from them: held with the
-- request (memory only) and kept if we allow it. Without a waiting request it's dropped.
holdGift = function(tag, body)
  local f = requestFrom(tag)
  if not f then return end
  local char = ns.decodeFriendChar(body)
  if not char then return end
  f.gifts = f.gifts or {}
  if not f.gifts[char.guid] and giftCount(f) >= MAX_CHARS then return end
  f.gifts[char.guid] = char
  if ns.refreshRequestBox then ns.refreshRequestBox(f) end
  changed()
end

-- Your characters friends would get: the shared ones, the one being played included.
local function sharedCount()
  local n, me = #sharedAlts(), UnitGUID("player")
  if me and ns.isCharShared(ns.shareSettings(), me) then n = n + 1 end
  return n
end

-- What the request box shows for f: { label, line, more, chars (how many of yours they'd get),
-- choices (the categories Allow gives them: your general choice, or what you set for them before,
-- plus what they asked for), general, gifts (how many of theirs came along) }.
function ns.requestInfo(f)
  local s = ns.shareSettings()
  local choices = ns.allowedFor(s, s.contacts[f.tag])
  for _, k in ipairs(f.wants or {}) do choices[k] = true end
  return { label = label(f.tag), line = label(f.tag) .. " " .. asks(f) .. ".", more = f.more == true, chars = sharedCount(),
    choices = choices, general = ns.allowedFor(s, nil), gifts = giftCount(requestFrom(f.tag) or f) }
end

-- Shows a request: the window's own box (Window.lua, with the choices), else a Blizzard popup.
local function showRequest(f)
  if ns.showRequestBox then return ns.showRequestBox(f) end
  return ns.popup("CHARACTERTRACKER_FRIEND_REQUEST", {
    text = "%s (Character Tracker)",
    button1 = "Allow", button2 = "Not now", button3 = "Block",
    OnAccept = function(_, data) ns.answerFriendRequest(data, "allow") end,
    OnCancel = function(_, data) ns.answerFriendRequest(data, "notnow") end,
    OnAlt = function(_, data) ns.answerFriendRequest(data, "never") end,
    -- Closed without an answer (another popup took its place): the next one may show.
    OnHide = function(_, data)
      if showing == data then
        showing = nil
        ns.showNextFriendRequest()
      end
    end,
  }, ns.requestInfo(f).line, f)
end

local function hideRequest()
  if ns.hideRequestBox then ns.hideRequestBox() end
  if StaticPopup_Hide then StaticPopup_Hide("CHARACTERTRACKER_FRIEND_REQUEST") end
end

function ns.showNextFriendRequest()
  if showing or #waitingRequests == 0 or not ns.friendNoticesOn() then return end -- muted: the Friends tab lists them
  if InCombatLockdown and InCombatLockdown() then return end
  showing = table.remove(waitingRequests, 1)
  local dialog = showRequest(showing)
  if not dialog then -- the game had no room for it: try again in a moment
    table.insert(waitingRequests, 1, showing)
    showing = nil
    C_Timer.After(5, ns.showNextFriendRequest)
  end
end

-- Allow with choices (category or rule -> on, from the request box): only what differs from your
-- general choice is kept for them, so the rest still follows it.
local function keepChoices(tag, choices)
  if not choices then return end
  ns.editShare(function(s)
    local c = s.contacts[tag]
    for _, list in ipairs({ CATEGORIES, RULES }) do
      for _, k in ipairs(list) do
        if choices[k] ~= nil then
          local picked = choices[k] == true
          if picked == (s.defaults[k] == true) then c[k] = nil else c[k] = picked end
        end
      end
    end
  end)
end

-- Allow shares with them, Not now waits for the next session, Never blocks them and tells their
-- addon to stop asking. From the request box (f is the one showing) or the Friends tab's list (a
-- copy), which closes the box when it's theirs. choices: see keepChoices.
function ns.answerFriendRequest(f, choice, choices)
  local waiting = f and (requestFrom(f.tag) or f)
  local gifts, theyShare = waiting and waiting.gifts, waiting and waiting.shares
  if not f or (showing and showing.tag == f.tag) then
    local fromList = f and showing ~= f
    showing = nil
    if fromList then hideRequest() end
  end
  if f then
    for i = #waitingRequests, 1, -1 do
      if waitingRequests[i].tag == f.tag then table.remove(waitingRequests, i) end
    end
    if choice == "allow" then
      addContact(f.tag, true)
      -- From the list there are no choices: what they asked for comes along.
      if not choices and #(f.wants or {}) > 0 then choices = ns.requestInfo(f).choices end
      keepChoices(f.tag, choices)
      local s = ns.shareSettings()
      local contact = s.contacts[f.tag]
      for _, char in pairs(gifts or {}) do keep(f.tag, char) end
      answer(f, contact)
      -- They share theirs: a hello gets their list, so what didn't come along (or was dropped) follows.
      if theyShare then ns.comms.send(f.account, "HI", version()) end
      ns.say(string.format("%s can now see your shared characters (%s). Change it on the Friends tab (/wct).",
        label(f.tag), ns.shareSummary(ns.allowedFor(s, contact))))
    elseif choice == "never" then
      ns.editShare(function(s) s.blocked[f.tag] = true end)
      saidNo[f.tag] = true
      ns.comms.send(f.account, "NO", "")
    else
      notNow[f.tag] = time()
    end
  end
  ns.showNextFriendRequest()
  changed()
end

-- /wct friends ---------------------------------------------------------------------------------
-- The Battle.net friend's BattleTag as the game writes it, from what was typed (any case), or nil.
function ns.findFriendTag(typed)
  typed = typed and typed:lower()
  if not typed or typed == "" or not (BNGetNumFriends and C_BattleNet and C_BattleNet.GetFriendAccountInfo) then return nil end
  for i = 1, (BNGetNumFriends() or 0) do
    local info = C_BattleNet.GetFriendAccountInfo(i)
    if info and info.battleTag and info.battleTag:lower() == typed then return info.battleTag end
  end
  return nil
end

local HELP = {
  "/wct friends lists your contacts and what they get.",
  "/wct friends on or off turns sharing with Battle.net friends on or off.",
  "/wct friends ask <BattleTag> [map gold otherfaction ...] asks a friend for their characters, or for more of them, like their map position (otherfaction: even while you play the other faction).",
  "/wct friends share <BattleTag> shares your characters with them.",
  "/wct friends set all gear/talents/location/professions/reputations/highlights/leveling/gold/map on/off changes what friends get. Gold and map (your spot on their world map) are off until you turn them on.",
  "/wct friends set <BattleTag> gear/talents/location/professions/reputations/highlights/leveling/gold/map on/off/default changes it for one friend.",
  "/wct friends set all/<BattleTag> otherfaction on/off/default: on lets friends playing the other faction see you on the map too.",
  "/wct friends maprate live/1m/5m sets how often friends' maps get your position.",
  "/wct friends stop <BattleTag> stops sharing with them, remove <BattleTag> forgets them and what they sent.",
  "/wct friends hide or unhide keeps this character from friends, or shares it again.",
  "/wct friends unblock <BattleTag> lets someone you blocked ask again.",
  "/wct friends name <BattleTag> <nickname> gives a friend a nickname (here and in the app), without one clears it.",
  "/wct friends chat on or off: friends' level-ups, boss kills, loot and other moments in your chat as they come in.",
  "/wct friends from all, quiet or none: quiet keeps what friends share without telling you (no chat lines or request pop-ups, requests wait on the Friends tab), none takes in nothing from them.",
  "/wct friends versions lists which addon version each friend has.",
}

-- What set takes: a category or a rule, its key exact (IS_CHOICE) or typed in any case (CHOICE_BY_WORD).
local IS_CHOICE, CHOICE_BY_WORD = {}, {}
for _, list in ipairs({ CATEGORIES, RULES }) do
  for _, k in ipairs(list) do IS_CHOICE[k], CHOICE_BY_WORD[k:lower()] = true, k end
end

local SUMMARY_NAMES = { map = "map position", leveling = "level times" }

-- otherFaction only says something next to map: "map position (both factions)" with it on, and
-- "map position for the other faction" when asked for on its own (map isn't in a request's set).
local function picked(allowed)
  local out = {}
  for _, k in ipairs(CATEGORIES) do
    if allowed[k] then
      out[#out + 1] = (k == "map" and allowed.otherFaction) and "map position (both factions)" or (SUMMARY_NAMES[k] or k)
    end
  end
  if allowed.otherFaction and allowed.map == nil then out[#out + 1] = "map position for the other faction" end
  return #out > 0 and table.concat(out, ", ") or "only the basics"
end
-- "gear, talents, professions" from { category = on }, for the request box, its chat line and /wct friends.
ns.shareSummary = picked

-- What a friend shares with you as a summary ("professions", "only the basics") from the characters
-- they sent (ns.friendSharedCategories), nil without any.
function ns.theirShareSummary(chars)
  if not chars or next(chars) == nil then return nil end
  return picked(ns.friendSharedCategories(chars))
end

local function listContacts()
  local s, me = ns.shareSettings(), UnitGUID("player")
  ns.say(string.format("Sharing with friends is %s. This character is %s. Friends get: %s.", s.enabled and "on" or "off",
    ns.isCharShared(s, me) and "shared" or "hidden", picked(s.defaults)))
  local onlineTags = {}
  for _, f in ipairs(online()) do onlineTags[f.tag] = true end
  local any = false
  for tag, c in pairs(s.contacts) do
    any = true
    local got = WoWCharacterTrackerDB.friends and WoWCharacterTrackerDB.friends[tag]
    local count = 0
    for _ in pairs(got and got.chars or {}) do count = count + 1 end
    ns.say(string.format("%s%s: %s, %s, %d of their characters here.", label(tag), onlineTags[tag] and " (online)" or "",
      c.share and ("gets " .. picked(ns.allowedFor(s, c))) or "gets nothing",
      c.receive and "theirs kept" or "theirs not kept", count))
  end
  if not any then ns.say("No contacts yet. /wct friends ask <BattleTag> or /wct friends share <BattleTag>.") end
end

-- /wct friends versions: the addon version each friend last said hello with, older ones marked.
local function listVersions()
  local mine = ns.addonVersion()
  ns.say("Your addon: " .. (mine ~= "" and mine or "unknown") .. ".")
  local tags = {}
  for tag, got in pairs(WoWCharacterTrackerDB.friends or {}) do
    if got.version or got.protocol then tags[#tags + 1] = tag end
  end
  table.sort(tags, function(x, y) return label(x):lower() < label(y):lower() end)
  for _, tag in ipairs(tags) do
    local got = WoWCharacterTrackerDB.friends[tag]
    local note = ""
    if got.protocol then note = ", speaks another protocol"
    elseif ns.isNewerVersion(mine, got.version) then note = ", older than yours"
    elseif ns.isNewerVersion(got.version, mine) then note = ", newer than yours" end
    ns.say(string.format("%s: %s%s%s.", label(tag), got.version or "unknown", note,
      got.seen and (", heard " .. ns.ago(got.seen)) or ""))
  end
  if #tags == 0 then ns.say("No friend has said which version they have yet.") end
end

-- Says message and returns it, for the Friends tab.
local function tell(message)
  ns.say(message)
  return message
end

-- Asks tag for their characters, and for the categories in wants (a list, optional). give: what you
-- share with them (category -> on, like the request box's choices), sent right along so their box
-- says so and Allow keeps yours; nil shares nothing (or what you already share with them).
local function ask(tag, wants, give)
  local now = time()
  if asked[tag] and now - asked[tag] < REQUEST_COOLDOWN then return tell("Asked " .. label(tag) .. " a moment ago.") end
  local got = WoWCharacterTrackerDB.friends and WoWCharacterTrackerDB.friends[tag]
  if got and got.refused and now - got.refused < REFUSED_FOR then return tell(label(tag) .. " said no to sharing.") end
  local accounts = accountsOf(tag)
  if #accounts == 0 then
    addContact(tag, false)
    return tell(label(tag) .. " isn't online in this game right now.")
  end
  local contact = addContact(tag, give ~= nil)
  if give then
    keepChoices(tag, give)
    contact = ns.shareSettings().contacts[tag]
  end
  asked[tag] = now
  local list = wantsOf(table.concat(wants or {}, ","))
  local body = ns.copy(list)
  if contact.share then body[#body + 1] = SHARES end
  for _, account in ipairs(accounts) do
    ns.comms.send(account, "REQ", table.concat(body, ","))
    if contact.share then answer({ tag = tag, account = account }, contact, true) end
  end
  local what = #list > 0 and (" for " .. picked(asSet(list))) or ""
  local yours = contact.share and (", and sent them yours (" .. picked(ns.allowedFor(ns.shareSettings(), contact)) .. ")") or ""
  return tell("Asked " .. label(tag) .. what .. yours .. ". You'll see here when theirs arrive.")
end

-- What the ask box starts with for tag: { label, give (what they'd get from you, rules included:
-- what you set for them, else your general choice) }.
function ns.askInfo(tag)
  local s = ns.shareSettings()
  return { label = label(tag), give = ns.allowedFor(s, s.contacts[tag]) }
end

local function share(tag)
  addContact(tag, true)
  ns.friendsTick()
  return tell(label(tag) .. " gets your shared characters once they keep yours (they asked you or share with you). To be sure, use Ask to swap: they get a popup.")
end

-- One contact's own choice for a category: true, false, or nil for what all friends get.
function ns.setContactCategory(tag, key, value)
  if not IS_CHOICE[key] or not ns.shareSettings().contacts[tag] then return false end
  ns.editShare(function(s) s.contacts[tag][key] = value end)
  changed()
  return true
end

-- Like all friends, then on, then off, then like all friends again (the app's chips do the same).
function ns.cycleContactCategory(tag, key)
  local c = ns.shareSettings().contacts[tag]
  if not c then return false end
  local nextValue
  if c[key] == nil then nextValue = true elseif c[key] == true then nextValue = false end
  return ns.setContactCategory(tag, key, nextValue)
end

-- Share with a contact or stop. Returns what it said.
function ns.setContactShare(tag, yes)
  if yes then return share(tag) end
  if not ns.shareSettings().contacts[tag] then return nil end
  ns.editShare(function(s) s.contacts[tag].share = false end)
  changed()
  return tell(label(tag) .. " doesn't get your characters anymore.")
end

-- Keep what a contact sends, or not.
function ns.setContactReceive(tag, yes)
  if not ns.shareSettings().contacts[tag] then return end
  ns.editShare(function(s) s.contacts[tag].receive = yes end)
  changed()
end

-- What a contact gets, for the Friends tab's sharing panel: nil when tag isn't a contact.
-- categories: { key, own (true, false or nil = like all friends), general, on, rule } for CATEGORIES,
-- then RULES (rule = true). theirs: what they share with you (ns.friendSharedCategories), theirCount:
-- how many of their characters you have.
function ns.contactSharing(tag)
  local s = ns.shareSettings()
  local c = s.contacts[tag]
  if not c then return nil end
  local got = WoWCharacterTrackerDB.friends and WoWCharacterTrackerDB.friends[tag]
  local theirCount = 0
  for _ in pairs(got and got.chars or {}) do theirCount = theirCount + 1 end
  local allowed, categories = ns.allowedFor(s, c), {}
  for _, k in ipairs(CATEGORIES) do
    categories[#categories + 1] = { key = k, own = c[k], general = s.defaults[k] == true, on = allowed[k] }
  end
  for _, k in ipairs(RULES) do
    categories[#categories + 1] = { key = k, own = c[k], general = s.defaults[k] == true, on = allowed[k], rule = true }
  end
  return { tag = tag, label = label(tag), nickname = ns.friendNickname(tag), share = c.share == true, receive = c.receive == true,
    categories = categories, summary = picked(allowed), theirs = ns.friendSharedCategories(got and got.chars), theirCount = theirCount }
end

-- /wct friends set all|<BattleTag> <category or rule> <on|off|default>
local function set(typed, what, value)
  local word = (what or ""):lower()
  local key = CHOICE_BY_WORD[word]
  value = (value or ""):lower()
  local general = (typed or ""):lower() == "all"
  if not key or not (value == "on" or value == "off" or (value == "default" and not general)) then
    ns.say(HELP[5])
    ns.say(HELP[6])
    return ns.say(HELP[7])
  end
  if general then
    ns.editShare(function(s) s.defaults[key] = value == "on" end)
    return ns.say(string.format("Friends now get %s: %s.", word, value))
  end
  local tag = ns.findFriendTag(typed)
  if not tag then return ns.say((typed or "That") .. " isn't on your Battle.net friends list.") end
  if not ns.shareSettings().contacts[tag] then return ns.say(label(tag) .. " isn't a contact. /wct friends share " .. tag .. " adds them.") end
  local own
  if value ~= "default" then own = value == "on" end
  ns.setContactCategory(tag, key, own)
  ns.say(string.format("%s: %s is now %s.", label(tag), word, value == "default" and "the same as for all friends" or value))
end

local RATE_WORDS = { live = 5, ["1m"] = 60, ["5m"] = 300 }
local RATE_NAMES = { [5] = "live", [60] = "once a minute", [300] = "every 5 minutes" }

local TAG_COMMANDS = { ask = true, share = true, stop = true, remove = true, unblock = true, name = true }

function ns.friendsCommand(args)
  local cmd, rest = strtrim(args or ""):match("^(%S*)%s*(.-)$")
  cmd = (cmd or ""):lower()
  if cmd == "" then return listContacts() end
  if cmd == "versions" then return listVersions() end
  if cmd == "on" or cmd == "off" then
    ns.editShare(function(s) s.enabled = cmd == "on" end)
    return ns.say("Sharing with friends is now " .. cmd .. ".")
  end
  if cmd == "hide" or cmd == "unhide" then
    local me = UnitGUID("player")
    if me then ns.editShare(function(s) s.chars[me] = cmd == "unhide" end) end
    return ns.say(cmd == "hide" and "Friends won't get this character anymore." or "Friends get this character again.")
  end
  if cmd == "chat" and (rest:lower() == "on" or rest:lower() == "off") then
    WoWCharacterTrackerDB.friendChat = rest:lower() == "on"
    return ns.say("Friends' moments in chat are now " .. rest:lower() .. ".")
  end
  local FROM_SAID = {
    all = "You get everything from friends again, with notifications.",
    quiet = "Friends' characters still come in, without notifications. Requests wait on the Friends tab (/wct).",
    none = "Nothing from friends comes in now, and their requests are dropped. /wct friends from all turns it back on.",
  }
  if cmd == "from" and FROM_SAID[rest:lower()] then
    ns.setFromFriends(rest:lower())
    return ns.say(FROM_SAID[rest:lower()])
  end
  if cmd == "maprate" then
    local rate = RATE_WORDS[rest:lower()]
    if not rate then return ns.say(HELP[8]) end
    ns.editShare(function(s) s.mapRate = rate end)
    return ns.say("Friends' maps now get your position " .. RATE_NAMES[rate] .. ".")
  end
  local typed, what, value = rest:match("^(%S+)%s*(%S*)%s*(%S*)$")
  if cmd == "set" then return set(typed, what, value) end
  if not TAG_COMMANDS[cmd] then
    for _, line in ipairs(HELP) do ns.say(line) end
    return
  end
  local tag = ns.findFriendTag(typed)
  if not tag then return ns.say((typed or "That") .. " isn't on your Battle.net friends list.") end
  if cmd == "ask" then
    local wants, first = {}, true
    for word in rest:gmatch("%S+") do
      if first then
        first = false -- the BattleTag
      else
        local key = CHOICE_BY_WORD[word:lower()]
        if not key then return ns.say(HELP[3]) end
        wants[#wants + 1] = key
      end
    end
    return ask(tag, wants)
  end
  if cmd == "share" then return share(tag) end
  if cmd == "name" then
    local name = ns.setFriendNickname(tag, rest:match("^%S+%s*(.-)$") or "")
    return ns.say(name ~= "" and string.format("%s is now called %s here and in the app.", tag, name)
      or (tag .. " has no nickname now."))
  end
  if cmd == "unblock" then return ns.say(ns.unblockFriend(tag)) end
  if not ns.shareSettings().contacts[tag] then return ns.say(label(tag) .. " isn't a contact. /wct friends share " .. tag .. " adds them.") end
  if cmd == "stop" then return ns.setContactShare(tag, false) end
  ns.editShare(function(s) s.contacts[tag] = nil end)
  if WoWCharacterTrackerDB.friends then WoWCharacterTrackerDB.friends[tag] = nil end
  ns.say(label(tag) .. " is forgotten, with what they sent.")
end

-- The Friends tab (Window.lua) ------------------------------------------------------------------
local INVITE = "I use WoW Character Tracker to share characters with friends: " .. ns.APP_URL
local INVITE_EVERY = 86400 -- one invite a day per friend

local function byLabel(x, y)
  if x.label ~= y.label then return x.label:lower() < y.label:lower() end
  return (x.character or "") < (y.character or "")
end

local function invitedAt(tag)
  local db = WoWCharacterTrackerDB
  return db.invitedAt and db.invitedAt[tag]
end

local function sharesWithYou(tag)
  local got = WoWCharacterTrackerDB.friends and WoWCharacterTrackerDB.friends[tag]
  return got ~= nil and got.chars ~= nil and next(got.chars) ~= nil
end

-- One row per game account of a friend online here, by label.
function ns.onlineFriends()
  local s, out = ns.shareSettings(), {}
  for _, f in ipairs(online()) do
    out[#out + 1] = { tag = f.tag, account = f.account, guid = f.guid, label = label(f.tag), character = f.character,
      classFile = f.classFile, level = f.level, zone = f.zone, faction = f.faction, realm = f.realm, hasAddon = hasAddon(f.account),
      contact = s.contacts[f.tag], sharesWithYou = sharesWithYou(f.tag), blocked = s.blocked[f.tag] == true,
      invitedAt = invitedAt(f.tag) }
  end
  table.sort(out, byLabel)
  return out
end

ns.askFriend = ask
ns.shareWithFriend = share
ns.friendLabel = label

-- The only real chat message the addon sends: one Battle.net whisper with a link, on the player's
-- click, at most once a day per friend and never to one who has the addon. Returns ok, message.
-- Lets someone you said Never to ask again. Returns what to tell the player.
function ns.unblockFriend(tag)
  ns.editShare(function(s) s.blocked[tag] = nil end)
  return label(tag) .. " can ask again."
end

function ns.inviteFriend(tag)
  -- A contact, or someone who shared with you, runs the addon (an older one may not answer PING).
  local known = ns.shareSettings().contacts[tag] or (WoWCharacterTrackerDB.friends and WoWCharacterTrackerDB.friends[tag])
  if known then return false, label(tag) .. " has the addon already." end
  local friend
  for _, f in ipairs(online()) do
    if f.tag == tag then
      if heard[f.account] then return false, label(tag) .. " has the addon already." end
      if not silent[f.account] then return false, "Still checking whether " .. label(tag) .. " has the addon." end
      friend = friend or f
    end
  end
  if not friend then return false, label(tag) .. " isn't online in this game right now." end
  local at = invitedAt(tag)
  if at and time() - at < INVITE_EVERY then return false, "You invited " .. label(tag) .. " today already." end
  local whisper = (C_BattleNet and C_BattleNet.SendWhisper) or BNSendWhisper
  if not (whisper and friend.bnet) then return false, "Can't whisper " .. label(tag) .. " from here." end
  if ns.chatLocked() then
    return false, "Can't whisper right now. Try again after the fight."
  end
  if not pcall(whisper, friend.bnet, INVITE) then return false, "The whisper to " .. label(tag) .. " didn't go." end
  local db = WoWCharacterTrackerDB
  db.invitedAt = db.invitedAt or {}
  db.invitedAt[tag] = time()
  return true, "Invited " .. label(tag) .. "."
end

-- What contacts you keep (receive, not blocked) shared with you: friends by label, characters newest
-- first, the one they marked as their main (ns.friendMain, `main` on the friend) before the rest.
function ns.sharedWithYou()
  local s, out = ns.shareSettings(), {}
  for tag, e in pairs(WoWCharacterTrackerDB.friends or {}) do
    local contact = s.contacts[tag]
    if contact and contact.receive and not s.blocked[tag] then
      local chars = {}
      for _, char in pairs(e.chars or {}) do chars[#chars + 1] = char end
      if #chars > 0 then
        local main = ns.friendMain(e.chars)
        table.sort(chars, function(x, y)
          if (x.guid == main) ~= (y.guid == main) then return x.guid == main end
          if (x.at or 0) ~= (y.at or 0) then return (x.at or 0) > (y.at or 0) end
          return (x.char or "") < (y.char or "")
        end)
        out[#out + 1] = { tag = tag, label = label(tag), chars = chars, main = main }
      end
    end
  end
  table.sort(out, byLabel)
  return out
end

-- Gold and played added up over what friends share: per friend and for all of them. Gold comes with
-- the gold category and played with level times, so a friend who shares neither has none and isn't
-- counted as sharing it. (The app's FriendTotals does the same.) persons: { { tag, chars } } as
-- ns.sharedWithYou gives them; skip(c) true leaves a character out (hidden in the window). Returns
-- { byTag = { [tag] = { money, played, chars } }, money, played, friends, withGold, withPlayed }.
function ns.friendTotals(persons, skip)
  local t = { byTag = {}, money = 0, played = 0, friends = 0, withGold = 0, withPlayed = 0 }
  for _, person in ipairs(persons or {}) do
    local f = { money = 0, played = 0, chars = 0 }
    for _, c in ipairs(person.chars or {}) do
      if not c.notShared and not (skip and skip(c)) then
        f.chars = f.chars + 1
        if type(c.money) == "number" and c.money > 0 then f.money = f.money + c.money end
        if type(c.played) == "number" and c.played > 0 then f.played = f.played + c.played end
      end
    end
    if f.chars > 0 and person.tag and not t.byTag[person.tag] then
      t.byTag[person.tag] = f
      t.friends = t.friends + 1
      t.money, t.played = t.money + f.money, t.played + f.played
      if f.money > 0 then t.withGold = t.withGold + 1 end
      if f.played > 0 then t.withPlayed = t.withPlayed + 1 end
    end
  end
  return t
end

-- One friend's line: "12,345g  ·  6d 4h 12m played". Empty when they share neither.
function ns.friendTotalsLine(t, tag)
  local f = t and t.byTag[tag]
  if not f then return "" end
  local parts = {}
  if f.money > 0 then parts[#parts + 1] = ns.formatGold(f.money) end
  if f.played > 0 then parts[#parts + 1] = ns.formatPlayed(f.played) .. " played" end
  return table.concat(parts, "  ·  ")
end

-- All friends': "All friends: 45,678g, 20d 3h 5m played (2 of 3 share gold)". Empty with nothing to add up.
function ns.allFriendsTotalsLine(t)
  if not t or (t.money == 0 and t.played == 0) then return "" end
  local parts = {}
  if t.money > 0 then parts[#parts + 1] = ns.formatGold(t.money) end
  if t.played > 0 then parts[#parts + 1] = ns.formatPlayed(t.played) .. " played" end
  local line = "All friends: " .. table.concat(parts, ", ")
  local notes = {}
  if t.money > 0 and t.withGold < t.friends then notes[#notes + 1] = string.format("%d of %d share gold", t.withGold, t.friends) end
  if t.played > 0 and t.withPlayed < t.friends then notes[#notes + 1] = string.format("%d of %d share played", t.withPlayed, t.friends) end
  if #notes > 0 then line = line .. " (" .. table.concat(notes, ", ") .. ")" end
  return line
end
