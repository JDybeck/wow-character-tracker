-- Recording what happens: level-ups (with /played), end boss kills (Mythic+ runs on Retail), loot,
-- mounts and hardcore deaths.
local ADDON, ns = ...

-- Last boss of each dungeon and raid (English names, as ENCOUNTER_END reports them). Killing one
-- of these is posted as an end boss kill. In a raid every boss is recorded (recordBoss), these
-- being the final one. The name on the right is only a fallback for the post:
-- the game's own instance name (GetInstanceInfo) is used when there is one.
--
-- KEEP THIS UP TO DATE (check on every release PR, see .github/pull_request_template.md):
-- Forever adds dungeons and raids as it goes. The names must be the game's own encounter names
-- (ENCOUNTER_END reports those, letter case included): wago.tools' DungeonEncounter table for
-- product wowf, with hotfixes on so the new maps have names. A dungeon's last encounter by
-- OrderIndex is its end boss. The game also keeps a "<Boss> Kills (<Dungeon>)" statistic for most
-- (Achievement table, ids around 63570-63593), which agrees where there is one.
-- Checked 2026-11-17 (build 1.60.1.70959): every dungeon has its end boss here. Krol'dok Stronghold
-- and Blackmaw Hold have no kill statistic yet, so theirs come from the encounter order only, not
-- yet seen in game. Hyjal Summit and Barrow Deeps have statistics but no encounters yet.
-- Checked again 2026-12-04 (build 1.60.1.71139, hotfixes on): nothing new to add. Two encounters on
-- an instance with no name yet (map 3002) and a new dungeon map with no encounters yet (Manor
-- Mistmantle) wait until the game names them.
-- Later, if players ask: other languages. Names only match an English client; the encounter id
-- from ENCOUNTER_END would work in every language.
local END_BOSSES = {
  -- Forever's new dungeons (final bosses as the game's kill statistics name them).
  ["Durgen Dirgehammer"] = "The Hall of Thanes",
  ["Rath'mael"] = "Ruins of Lordaeron",
  ["Relic Guardian"] = "Excavation Site: Wetlands", -- no kill statistic yet
  ["Shade of the Archmage"] = "City of Dalaran",
  ["Min'loth the Serpent"] = "The Drowned City", -- no kill statistic yet
  ["Overseer Mugg"] = "Krol'dok Stronghold", -- no kill statistic yet
  ["Blazeroar"] = "Alcaz Prison",
  ["Unbound Spirit"] = "Blackmaw Hold", -- no kill statistic yet
  ["Nanaya"] = "Shaper's Terrace",
  -- Forever's raids (from their kill statistics, in before the raids open).
  ["The Wild King"] = "Hyjal Summit",
  ["Sonya Darkhallow"] = "Barrow Deeps",
  -- Classic dungeons and raids (also in Forever).
  ["Bazzalan"] = "Ragefire Chasm",
  ["Mutanus the Devourer"] = "Wailing Caverns",
  ["Edwin VanCleef"] = "The Deadmines",
  ["Archmage Arugal"] = "Shadowfang Keep",
  ["Aku'mai"] = "Blackfathom Deeps",
  ["Bazil Thredd"] = "The Stockade",
  ["Mekgineer Thermaplugg"] = "Gnomeregan",
  ["Charlga Razorflank"] = "Razorfen Kraul",
  ["Bloodmage Thalnos"] = "Scarlet Monastery Graveyard",
  ["Arcanist Doan"] = "Scarlet Monastery Library",
  ["Herod"] = "Scarlet Monastery Armory",
  ["High Inquisitor Whitemane"] = "Scarlet Monastery Cathedral",
  ["Amnennar the Coldbringer"] = "Razorfen Downs",
  ["Archaedas"] = "Uldaman",
  ["Chief Ukorz Sandscalp"] = "Zul'Farrak",
  ["Princess Theradras"] = "Maraudon",
  ["Shade of Eranikus"] = "Sunken Temple",
  ["Emperor Dagran Thaurissan"] = "Blackrock Depths",
  ["Overlord Wyrmthalak"] = "Lower Blackrock Spire",
  ["General Drakkisath"] = "Upper Blackrock Spire",
  ["Alzzin the Wildshaper"] = "Dire Maul East",
  ["Prince Tortheldrin"] = "Dire Maul West",
  ["King Gordok"] = "Dire Maul North",
  ["Darkmaster Gandling"] = "Scholomance",
  ["Balnazzar"] = "Stratholme (Living side)",
  ["Baron Rivendare"] = "Stratholme (Undead side)",
  ["Onyxia"] = "Onyxia's Lair",
  ["Ragnaros"] = "Molten Core",
  ["Nefarian"] = "Blackwing Lair",
  ["Hakkar"] = "Zul'Gurub",
  ["Ossirian the Unscarred"] = "Ruins of Ahn'Qiraj",
  ["C'thun"] = "Temple of Ahn'Qiraj", -- the game's spelling, lowercase t
  ["Kel'Thuzad"] = "Naxxramas",
}

-- Events ---------------------------------------------------------------------

-- Our own /played requests would print "Total time played" in chat. While one is out, the chat
-- windows stop listening for the answer; they listen again once it has arrived.
local mutedFrames = {}

function ns.unmutePlayed()
  for _, f in ipairs(mutedFrames) do f:RegisterEvent("TIME_PLAYED_MSG") end
  mutedFrames = {}
end

local function mutePlayed()
  for i = 1, (NUM_CHAT_WINDOWS or 10) do
    local f = _G["ChatFrame" .. i]
    if f and f.IsEventRegistered and f:IsEventRegistered("TIME_PLAYED_MSG") then
      f:UnregisterEvent("TIME_PLAYED_MSG")
      table.insert(mutedFrames, f)
    end
  end
end

-- The last 20 /played requests and answers with times, for /wct debug: shows whether the game
-- answers the addon's own requests on this client.
function ns.notePlayed(text)
  WoWCharacterTrackerDB.playedLog = ns.appendCapped(WoWCharacterTrackerDB.playedLog or {}, date("%H:%M:%S ") .. text, 20)
end

function ns.requestPlayed(reason)
  ns.notePlayed("request: " .. (reason or "?"))
  ns.doing("RequestTimePlayed")
  mutePlayed()
  RequestTimePlayed()
  -- Safety net so the player's own /played is never muted for long.
  C_Timer.After(5, ns.unmutePlayed)
end

-- (Muting the chat windows, not replacing ChatFrame_DisplayTimePlayed: replacing a Blizzard function
-- taints the default UI, which on Classic clients blocks Esc and shows "blocked from an action".)

-- Reload prompts ----------------------------------------------------------------
-- Small boxes that offer a /reload (the game only writes the saved file then, and only a click may reload).
local function askReload(name, text, accept, decline, arg)
  ns.popup(name, { text = text, button1 = accept, button2 = decline, OnAccept = function() ReloadUI() end }, arg)
end

-- Optional (off by default, /wct popup): after a ding, for when the live channel doesn't work on a client.
function ns.offerPost(level)
  if not WoWCharacterTrackerDB.popup then return end
  if InCombatLockdown() then
    ns.popupLevel = level -- show it when combat ends
    return
  end
  askReload("CHARACTERTRACKER_POST", "Ding! Level %d.\n\nReload your UI now to post it to Discord?", "Post now", "Later", level)
end

-- With gear or bags changed since the last save, now and then one line in chat that a /reload would
-- show them in the app, and that it's only for the app: nothing in game needs it, and logging out
-- catches up too. No setting and no box. Bags change all the time, so it's rare: at most once every
-- 4 hours (kept in the saved file so a /reload doesn't start it over), and only with the app.
-- Said on a flight path (the flight goes on through the loading screen) and at good moments
-- (moment: after the bank, mailbox, a vendor or the auction house, leaving a dungeon).
local saidThisFlight = false
local RELOAD_LINE_EVERY = 4 * 3600

local function reloadLine(text)
  if not ns.hasApp() or not ns.itemsChanged() then return false end
  local last = WoWCharacterTrackerDB.reloadLineAt
  if last and time() - last < RELOAD_LINE_EVERY then return false end
  WoWCharacterTrackerDB.reloadLineAt = time()
  ns.say(text .. " Only for the app, nothing in game needs it: it also catches up when you log out.")
  return true
end

function ns.onFlightStart()
  if saidThisFlight or not (UnitOnTaxi and UnitOnTaxi("player")) then return end
  saidThisFlight = reloadLine("Your gear or bags changed. If you want the app to show them now, /reload while you fly (you keep flying).")
end

function ns.onFlightEnd()
  saidThisFlight = false
end

-- The good moments (WoWCharacterTracker.lua remindSoon).
function ns.remindReload()
  reloadLine("Your gear or bags changed. If you want the app to show them now, type /reload.")
end

local getGroup -- below, with the boss kills

-- Level times ----------------------------------------------------------------
-- WoWCharacterTrackerDB.start[guid] is the total played when the current level began, and
-- startLevel[guid] the level it belongs to; a finished level's time is the difference. The ding is
-- timed right away from the played time already known (ns.playedNow), so posts don't wait on the
-- server; /played answers, when the game sends them, make the next level's start exact.

-- Times a finished level: newStart is the total played when `level` began. If the saved start
-- belongs to the level before, the level is done (also later, at login, when a /reload or logout
-- came before the game answered the ding's /played request). Returns true when the level is
-- accounted for (recorded now or before). live = right at the ding.
local function finishLevel(guid, level, newStart, total, live)
  local oldStart = WoWCharacterTrackerDB.start[guid]
  local startLevel = WoWCharacterTrackerDB.startLevel[guid]
  -- Level 1 always starts at 0 played, so 1 to 2 never needs a baseline (a brand new character's
  -- login answer can go missing, and the addon may have been installed after creating it). Only at
  -- the ding: a later answer on a level 2 character would record a ding from long ago.
  if level == 2 and startLevel ~= 2 and live then oldStart, startLevel = 0, 1 end
  if not (oldStart and newStart >= oldStart and (startLevel == level - 1 or (startLevel == nil and live))) then return false end
  if not ns.hasEvent(guid .. ":" .. level) then
    local seconds = newStart - oldStart
    ns.recordLevel(level, seconds, total)
    ns.say(string.format("Level %d took %s.", level - 1, ns.formatDuration(seconds)))
    if live then ns.offerPost(level) end
  end
  return true
end

-- A ding without a starting point for its level (the addon came in mid-level) is still logged,
-- without a time.
local function logUntimed(guid, level, total)
  if ns.hasEvent(guid .. ":" .. level) then return end
  ns.recordLevel(level, nil, total)
  ns.say(string.format("Level %d logged. Its time is unknown (no starting point for level %d yet).", level, level - 1))
  ns.offerPost(level)
end

local function setStart(guid, level, start)
  WoWCharacterTrackerDB.start[guid] = start
  WoWCharacterTrackerDB.startLevel[guid] = level
end

-- Played time doesn't move while logged out, so where it was at logout is where this session
-- starts. Level times then don't depend on the game answering /played requests, which some clients
-- (Forever) seem to ignore unless the player typed it.
function ns.onLogin()
  local guid = UnitGUID("player")
  local atLogout = WoWCharacterTrackerDB.logoutPlayed[guid]
  WoWCharacterTrackerDB.logoutPlayed[guid] = nil -- only good for the login right after it
  if atLogout then
    ns.lastPlayed, ns.lastPlayedAt = atLogout, time()
  elseif UnitLevel("player") == 1 and not WoWCharacterTrackerDB.chars[guid] then
    ns.lastPlayed, ns.lastPlayedAt = 0, time() -- a brand new character
  end
  C_Timer.After(3, function() ns.requestPlayed("login") end) -- once the world has loaded
end

-- A ding still waiting for its /played answer is logged without a time, so no level goes unrecorded
-- (the answer may never come, and a /reload or logout ends the wait).
local function giveUpWaiting(level)
  if ns.pendingLevel ~= level then return end
  ns.pendingLevel = nil
  logUntimed(UnitGUID("player"), level, nil)
end

function ns.onLogout() -- also on /reload, right before the game writes the saved file
  if ns.pendingLevel then giveUpWaiting(ns.pendingLevel) end
  local played = ns.playedNow()
  if played then WoWCharacterTrackerDB.logoutPlayed[UnitGUID("player")] = played end
  ns.saveSnapshot(true)
end

function ns.onLevelUp(level)
  local guid = UnitGUID("player")
  -- A second ding while the first still waits for its /played answer: log the first now (without a
  -- time when it wasn't timed already), or its own give-up below no longer matches and it's lost.
  if ns.pendingLevel and ns.pendingLevel ~= level then giveUpWaiting(ns.pendingLevel) end
  ns.pendingLevel = level
  local total = ns.playedNow()
  if total then
    if not finishLevel(guid, level, total, total, true) then logUntimed(guid, level, total) end
    setStart(guid, level, total)
  end
  -- Ask the server too, for the exact start of the new level. The answer can be slow or not come at
  -- all, so ask a moment later and again after a while, then log it without a time.
  for _, delay in ipairs({ 1, 15, 45 }) do
    C_Timer.After(delay, function() if ns.pendingLevel == level then ns.requestPlayed("level " .. level) end end)
  end
  C_Timer.After(60, function() giveUpWaiting(level) end)
end

function ns.onTimePlayed(total, thisLevel)
  local guid = UnitGUID("player")
  local newStart = total - thisLevel
  ns.lastPlayed, ns.lastPlayedAt = total, time()
  ns.notePlayed(string.format("answer: total %d, this level %d", total, thisLevel))

  local level = ns.pendingLevel or UnitLevel("player") -- UnitLevel can lag right after a ding
  local live = ns.pendingLevel ~= nil
  if not finishLevel(guid, level, newStart, total, live) and live then logUntimed(guid, level, total) end
  ns.pendingLevel = nil
  setStart(guid, level, newStart)
  ns.saveSnapshot()
  -- Not right away: frames registered during this event could still get this same message.
  C_Timer.After(0.5, ns.unmutePlayed)
end
function ns.recordLevel(level, seconds, played)
  local fields = {
    level = level, -- UnitLevel can lag right after the ding
    seconds = seconds, -- nil when the level's start isn't known
    played = played, -- total /played at the ding
  }
  -- Max level gets a big post (always, whatever the level rule says).
  local maxLevel = (GetMaxPlayerLevel and GetMaxPlayerLevel()) or MAX_PLAYER_LEVEL
  if maxLevel and level >= maxLevel then
    fields.maxLevel = true
    fields.group, fields.groupSize = getGroup()
  end
  ns.record("level", fields, tostring(level))
end

-- Party members' specs (Retail), by name: other players' spec needs an inspect, so the party is
-- inspected when a key starts (everyone is close then), one at a time. GetInspectSpecialization also
-- answers from what the client already knows, so it's asked again when the group is recorded.
-- inspecting: the unit asked about, until its answer comes or 2 s pass. resting: between an answer
-- and the next ask (the server limits how quickly inspects may follow).
local groupSpecs, inspectQueue, inspecting, resting = {}, {}, nil, false

local function specName(unit)
  if not GetInspectSpecialization then return nil end
  local ok, id = pcall(GetInspectSpecialization, unit)
  id = ok and ns.plain(id)
  if type(id) ~= "number" or id <= 0 or not GetSpecializationInfoByID then return nil end
  return ns.plain((select(2, GetSpecializationInfoByID(id))))
end

local function inspectNext()
  inspecting = nil
  while #inspectQueue > 0 do
    local unit = table.remove(inspectQueue, 1)
    if UnitExists(unit) and CanInspect and CanInspect(unit) then
      inspecting = unit
      ns.doing("NotifyInspect")
      NotifyInspect(unit)
      C_Timer.After(2, function() if inspecting == unit then inspectNext() end end) -- no answer: go on
      return
    end
  end
end

function ns.inspectGroup()
  if not (NotifyInspect and IsInGroup and IsInGroup()) or (IsInRaid and IsInRaid()) then return end
  inspectQueue = {}
  for i = 1, 4 do
    local unit = "party" .. i
    local name = UnitExists(unit) and ns.plain(UnitName(unit))
    if name and not groupSpecs[name] then table.insert(inspectQueue, unit) end
  end
  if not inspecting and not resting then inspectNext() end
end

-- guid: who the answer is about. An answer for someone else (the player inspecting someone by hand)
-- isn't credited to the queued unit and doesn't move the queue on.
function ns.onInspectReady(guid)
  local unit = inspecting
  if not unit then return end
  guid = ns.plain(guid)
  if guid and UnitGUID and guid ~= ns.plain(UnitGUID(unit)) then return end
  inspecting, resting = nil, true -- answered: the 2 s timeout lets it be
  local name, spec = ns.plain(UnitName(unit)), specName(unit)
  if name and spec then groupSpecs[name] = spec end
  C_Timer.After(1.5, function()
    resting = false
    inspectNext()
  end)
end

-- The role the group gave a member (the group finder or a role check): TANK, HEALER, DAMAGER, else "".
local function groupRole(unit)
  if not UnitGroupRolesAssigned then return "" end
  local ok, role = pcall(UnitGroupRolesAssigned, unit)
  role = ok and ns.plain(role)
  return (role == "TANK" or role == "HEALER" or role == "DAMAGER") and role or ""
end

-- The other people in the party: "Name~level~CLASSFILE~Class~Race~Realm~Spec" per member (spec on
-- Retail when known), plus "~Role" when the group set one, joined by commas. Raids list only how many
-- there are, since 40 names don't fit a post.
getGroup = function()
  if not IsInGroup or not IsInGroup() then return nil, 1 end
  local size = GetNumGroupMembers and GetNumGroupMembers() or 1
  if IsInRaid and IsInRaid() then return nil, size end
  local members = {}
  for i = 1, 4 do
    local unit = "party" .. i
    if UnitExists(unit) then
      local name, realm = UnitName(unit)
      if ns.HAS_SURNAMES then -- the second value is their surname here, not a realm
        if realm and realm ~= "" then name = name .. " " .. realm end
        realm = nil
      end
      local className, classFile = UnitClass(unit)
      local raceName = UnitRace(unit)
      local spec = (name and groupSpecs[name]) or specName(unit)
      if spec == className then spec = nil end -- a spec named after the class ("Druid") says nothing more
      local fields = { name or "?", UnitLevel(unit) or 0, classFile or "", className or "",
        raceName or "", (realm and realm ~= "") and realm or "", spec or "" }
      local role = groupRole(unit)
      if role ~= "" then table.insert(fields, role) end
      table.insert(members, table.concat(fields, "~"))
    end
  end
  return table.concat(members, ","), size
end
ns.getGroup = getGroup

-- Inside a raid instance (not a dungeon, battleground or the open world).
local function inRaid()
  if not IsInInstance then return false end
  local inside, kind = IsInInstance()
  return inside and kind == "raid" or false
end

function ns.recordBoss(name)
  local now = time()
  if ns.recentBosses[name] and now - ns.recentBosses[name] < 600 then return end
  ns.recentBosses[name] = now

  local group, groupSize = getGroup()
  local instance = END_BOSSES[name]
  -- With dungeon runs summed up (Runs.lua), the kill also goes into the run's post.
  local run = ns.runBossDown and ns.runBossDown(name, instance ~= nil)
  -- In a raid every boss is a moment (each one is a step of the clear); the ones before the last
  -- carry midBoss, so the post says "Down in" rather than "Final boss of".
  local raidBoss = not instance and inRaid()
  -- END_BOSSES is Classic's list; on Retail it only matched old raids soloed for transmog. Retail
  -- records finished Mythic+ runs instead (ns.recordKeyRun). Any other dungeon boss isn't a recorded
  -- moment (first kills and the stream's dungeon alert count end bosses), but can be posted on request.
  if ns.IS_RETAIL or not (instance or raidBoss) then
    if ns.offerAsk and not run then
      ns.offerAsk({ kind = "boss", boss = name, midBoss = true, instance = GetInstanceInfo and GetInstanceInfo() or nil,
        group = group, groupSize = groupSize, at = now, guid = UnitGUID("player") }) -- guid: for the ignore list
    end
    return
  end

  ns.record("boss", { boss = name, instance = (GetInstanceInfo and GetInstanceInfo()) or instance,
    midBoss = raidBoss or nil, raid = inRaid() or nil, group = group, groupSize = groupSize, run = run, at = now }, string.format("boss:%s:%d", name, now))
  ns.say(string.format(raidBoss and "Raid boss down: %s." or "End boss down: %s.", name))
end

-- Mythic+ runs (Retail) --------------------------------------------------------
-- CHALLENGE_MODE_COMPLETED fires for every finished keystone, in time or not (an abandoned key
-- never finishes). Recorded as kind "keyrun": the dungeon (instance), keyLevel, upgrades (1-3 when
-- timed, 0 over time), seconds (the run's time), rating (the overall score after it) and the group.
-- The app decides what gets posted (a lowest key level, timed only).

-- The finished run, from whichever completion API the client has (a table since 11.0).
local function completionInfo()
  local cm = C_ChallengeMode
  if not cm then return nil end
  if cm.GetChallengeCompletionInfo then
    local ok, info = pcall(cm.GetChallengeCompletionInfo)
    if ok and type(info) == "table" then return info end
  end
  if cm.GetCompletionInfo then
    local ok, mapID, level, ms, onTime, upgrades, practice, oldScore, newScore = pcall(cm.GetCompletionInfo)
    if ok then
      return { mapChallengeModeID = mapID, level = level, time = ms, onTime = onTime, keystoneUpgradeLevels = upgrades,
        practiceRun = practice, oldOverallDungeonScore = oldScore, newOverallDungeonScore = newScore }
    end
  end
  return nil
end

function ns.recordKeyRun()
  local info = completionInfo()
  local plain = ns.plain
  if not info or plain(info.practiceRun) then return end
  local mapID, keyLevel = plain(info.mapChallengeModeID), plain(info.level)
  if type(mapID) ~= "number" or type(keyLevel) ~= "number" or keyLevel <= 0 then return end

  local dungeon = C_ChallengeMode.GetMapUIInfo and plain((C_ChallengeMode.GetMapUIInfo(mapID)))
  local up = plain(info.keystoneUpgradeLevels) or 0
  local timed = plain(info.onTime)
  if timed == nil then timed = up > 0 end
  local ms, score = plain(info.time), plain(info.newOverallDungeonScore)
  local group, groupSize = getGroup()
  local now = time()
  ns.record("keyrun", {
    instance = dungeon or (GetInstanceInfo and GetInstanceInfo()) or nil,
    keyLevel = keyLevel,
    upgrades = timed and math.max(1, up) or 0,
    seconds = type(ms) == "number" and math.floor(ms / 1000) or nil,
    rating = (type(score) == "number" and score > 0) and math.floor(score) or nil,
    group = group, groupSize = groupSize, at = now,
  }, string.format("keyrun:%d:%d", mapID, now))
  ns.checkKeyRating(plain(info.oldOverallDungeonScore), score)
  ns.say(string.format("Mythic+ done: +%d %s, %s.", keyLevel, dungeon or "?", timed and ("timed +" .. math.max(1, up)) or "over time"))
end

-- LOOT_ITEM_SELF is "You receive loot: %s." (and a "%sx%d." variant for stacks). Turned into
-- Lua patterns so this works with the client's own language; the item link comes first.
local function patterns(...)
  local list = ns.formatPatterns(...)
  for i, p in ipairs(list) do list[i] = p.pattern end
  return list
end
local LOOT_PATTERNS = patterns(LOOT_ITEM_SELF_MULTIPLE, LOOT_ITEM_SELF)
-- "You receive item: %s." covers vendor purchases and quest rewards, "You create: %s." crafting.
local PUSHED_PATTERNS = patterns(LOOT_ITEM_PUSHED_SELF_MULTIPLE, LOOT_ITEM_PUSHED_SELF, LOOT_ITEM_CREATED_SELF_MULTIPLE, LOOT_ITEM_CREATED_SELF)

local QUALITY_BY_COLOR = { ["ff9d9d9d"] = 0, ["ffffffff"] = 1, ["ff1eff00"] = 2, ["ff0070dd"] = 3, ["ffa335ee"] = 4, ["ffff8000"] = 5, ["ffe6cc80"] = 6 }

local function matchAny(list, text)
  for _, p in ipairs(list) do
    local link = text:match(p)
    if link then return link end
  end
  return nil
end

-- The item link and count (nil for one) in one of our own "You receive loot/item: [x]x2." lines,
-- else nil (Weekly.lua).
function ns.selfLootLink(text)
  if type(text) ~= "string" then return nil end
  for _, list in ipairs({ LOOT_PATTERNS, PUSHED_PATTERNS }) do
    for _, p in ipairs(list) do
      local link, count = text:match(p)
      if link then return link, tonumber(count) end
    end
  end
  return nil
end

local lastItemMountAt, lastMountName, lastMountSpell, lastMountAt = 0, nil, nil, 0

-- itemId when the mount came as an item, spellId when it was learned (the mount journal, or a class
-- mount from a trainer or quest).
function ns.recordMount(name, itemId, spellId)
  local now = time()
  -- The same mount twice in a row (looted and pushed, or a class mount seen both as a learned spell
  -- and by the mount journal), or a mount item and then learning it on clients with a mount journal
  -- (the item and the mount have different names): once. Any other mount, however soon after, counts.
  if (name == lastMountName or (spellId and spellId == lastMountSpell)) and now - lastMountAt < 120 then return end
  if not itemId and now - lastItemMountAt < 120 then
    lastItemMountAt = 0 -- that item's learning; the next one is a mount of its own
    return
  end
  lastMountName, lastMountSpell, lastMountAt = name, spellId, now
  if itemId then lastItemMountAt = now end

  ns.record("mount", { mount = name, itemId = itemId, spellId = spellId, bought = ns.merchantOpen or nil, at = now },
    string.format("mount:%s:%d", name, now))
  ns.say(string.format("New mount: %s.", name))
end

-- Class mounts are learned as spells, from a trainer or a quest, with no item to loot, and clients
-- without a mount journal say nothing else. Spell ids from Forever's and Retail's data (wago.tools):
-- warlock Felsteed and Dreadsteed; paladin Warhorse and Charger, the undead paladin's Forsaken Charger
-- and Skeletal Steed, and the Thalassian ones.
local CLASS_MOUNTS = {
  [5784] = true, [23161] = true,
  [13819] = true, [13820] = true, [1279399] = true, [1279400] = true, [23214] = true, [23215] = true,
  [1296534] = true, [1296537] = true, [370637] = true, [381598] = true, [381599] = true,
  [34769] = true, [34767] = true,
}

-- A spell was just learned (LEARNED_SPELL_IN_TAB, or LEARNED_SPELL_IN_SKILL_LINE on newer clients).
function ns.onSpellLearned(spellId)
  if not CLASS_MOUNTS[spellId] then return end
  local name = (C_Spell and C_Spell.GetSpellName and C_Spell.GetSpellName(spellId))
    or (GetSpellInfo and GetSpellInfo(spellId)) or "Class mount"
  ns.recordMount((name:gsub("^Summon ", "")), nil, spellId) -- "Summon Felsteed" posts as Felsteed
end

-- Mount items are class 15 (miscellaneous), subclass 5 (mount).
local function isMountItem(link)
  local classID, subclassID = ns.itemClass(link)
  return classID == 15 and subclassID == 5
end

-- Anything but weapons (2) and armor (4): can't be worn, so a legendary one (Elementium Bar) isn't
-- worth the always-posted treatment. Not known counts as gear.
local function isNotGear(link)
  local classID = ns.itemClass(link)
  return classID ~= nil and classID ~= 2 and classID ~= 4
end

-- The item's quality from its link: Forever's links name it ("|cnIQ4:"), older ones have the color.
local function qualityFromLink(link)
  local named = link:match("|cnIQ(%d+):")
  if named then return tonumber(named) end
  local color = link:match("|c(%x%x%x%x%x%x%x%x)")
  return color and QUALITY_BY_COLOR[color:lower()]
end

-- An item's quality from the game, else from its link (a drop the game doesn't know yet).
function ns.itemQuality(link)
  local _, _, quality = ns.itemInfo(link)
  return quality or qualityFromLink(link)
end

-- text is hidden from addons during a boss fight on Midnight-era clients (a secret value), so loot
-- from the fight itself can't be seen. retried: the second look at an item the game didn't have yet.
-- waited: the second look at an item that might have come out of the weekly satchel.
function ns.recordLoot(text, retried, waited)
  text = ns.plain(text)
  if type(text) ~= "string" then return end
  local link = matchAny(LOOT_PATTERNS, text)
  local pushed = false
  if not link then
    link = matchAny(PUSHED_PATTERNS, text)
    pushed = true
  end
  if not link then return end

  local itemId = tonumber(link:match("item:(%d+)"))
  local name = link:match("%[(.-)%]")
  if not itemId or not name then return end

  if isMountItem(link) then
    ns.recordMount(name, itemId)
    return
  end
  if ns.isQuestItem(link) then return end
  -- Out of the weekly satchel: named in its post, not one of its own (Weekly.lua). Still unsure
  -- whether it was the satchel or another container: ask again once that's settled.
  local fromSatchel = ns.weeklyItemState and ns.weeklyItemState(itemId)
  if fromSatchel == "satchel" then return end
  if fromSatchel == "pending" and not waited and C_Timer then
    C_Timer.After(3, function() ns.recordLoot(text, retried, true) end)
    return
  end
  -- Items on the app's followed list count at any quality and however they came.
  local followed = ns.isFollowed(itemId)
  if pushed and not followed then return end -- rare loot means looted, not bought or handed out

  -- Quality is the 3rd value, the bind type the 14th (2 = Bind on Equip). Both nil while the game
  -- doesn't have the item yet (asking makes it fetch it), so a new drop gets a second look a moment
  -- later. Still nothing: the quality comes from the link, and it doesn't count as BoE.
  local _, _, quality, _, _, _, _, _, _, _, _, _, _, bindType = ns.itemInfo(link)
  if not quality and not retried and C_Timer then
    C_Timer.After(1, function() ns.recordLoot(text, true, waited) end)
    return
  end
  if not quality then quality = qualityFromLink(link) end
  if not followed and (not quality or quality < 3) then return end -- rare (blue) and better only
  if not followed and ns.isCraftingMat(link, quality) then return end

  local now = time()
  ns.record("loot", { item = name, itemId = itemId, quality = quality, boe = bindType == 2 or nil, mat = isNotGear(link) or nil,
    run = ns.runId and ns.runId() or nil, at = now },
    string.format("loot:%d:%d", itemId, now))
end

-- Profession milestones: a primary profession's skill passing one of Settings.lua's
-- professionSteps. The first reading of a profession only sets its baseline (like the rating
-- milestones), so skill from before the addon, or a profession just learned, posts nothing.
-- Once per character, profession and step (the id).
local DEFAULT_PROFESSION_STEPS = { 75, 150, 225, 300 }
function ns.checkProfessions()
  local guid = UnitGUID("player")
  if not guid or not WoWCharacterTrackerDB then return end
  local steps = (ns.setting("post") or {}).professionSteps or DEFAULT_PROFESSION_STEPS
  WoWCharacterTrackerDB.professions = WoWCharacterTrackerDB.professions or {}
  local known = WoWCharacterTrackerDB.professions[guid] or {}
  WoWCharacterTrackerDB.professions[guid] = known
  for _, p in ipairs(ns.professionRanks()) do
    local old = known[p.name]
    if p.rank > 0 and old then -- a rank of 0 is hidden right now: the baseline stays
      local step = ns.stepPassed(old, p.rank, steps)
      if step then
        ns.recordOnce("profession", { profession = p.name, step = step, rating = p.rank }, string.format("profession:%s:%d", p.name, step))
      end
    end
    if p.rank > 0 then known[p.name] = p.rank end
  end
end

-- Forever's legacy achievements (raids, dungeons, PvP ranks and reputations, adventures), by
-- ACHIEVEMENT_EARNED: only a first time (alreadyEarned false). They have the account flags 0x08020000
-- or 0x10020000 (wago.tools Achievement, build 1.60.1.70959). Hidden ones (0x4, PvP rank trackers)
-- are left out, so are the class level ones (levels post already) and the profession ones (the
-- profession milestones post those), by their top category, which works in every language. Each
-- comes twice (two flag variants), so it's once per character and name. Not on Retail.
local SKIPPED_ACHIEVEMENT_CATEGORIES = { [15568] = true, [15586] = true } -- Classes, Tradeskills

local function hasFlag(flags, flag) return math.floor(flags / flag) % 2 == 1 end

local function topCategory(id)
  if not (GetAchievementCategory and GetCategoryInfo) then return nil end
  local category = GetAchievementCategory(id)
  for _ = 1, 5 do
    local _, parent = GetCategoryInfo(category)
    if not parent or parent <= 0 then break end
    category = parent
  end
  return category
end

function ns.isLegacyAchievement(id, flags)
  if type(flags) ~= "number" or hasFlag(flags, 0x4) then return false end
  if not (hasFlag(flags, 0x8000000) or hasFlag(flags, 0x10000000)) then return false end
  return not SKIPPED_ACHIEVEMENT_CATEGORIES[topCategory(id) or 0]
end

function ns.onAchievement(id, alreadyEarned)
  id, alreadyEarned = ns.plain(id), ns.plain(alreadyEarned)
  if ns.IS_RETAIL or alreadyEarned == true or type(id) ~= "number" or not GetAchievementInfo then return end
  local ok, _, name, _, _, _, _, _, _, flags = pcall(GetAchievementInfo, id)
  if not ok or type(name) ~= "string" or name == "" or not ns.isLegacyAchievement(id, flags) then return end
  if ns.recordOnce("achievement", { achievement = name, achievementId = id }, "achievement:" .. name) then
    ns.say(string.format("Legacy achievement: %s.", name))
  end
end

-- What killed you, from the game's death recap (the combat log is off limits on newer clients): the
-- newest hit, by its time when it has one, else the last listed. An attacker's name, or falling,
-- drowning and so on as "Falling". Nil when the recap is empty or has none. Second: true when the
-- newest hit came from another player or something a player controls.
local function deathCause()
  if not (DeathRecap_HasEvents and DeathRecap_GetEvents) then return nil end
  local ok, events = pcall(function() return DeathRecap_HasEvents() and DeathRecap_GetEvents() end)
  if not ok or type(events) ~= "table" or #events == 0 then return nil end
  local last = events[#events]
  for _, hit in ipairs(events) do
    if hit.timestamp and (not last.timestamp or hit.timestamp > last.timestamp) then last = hit end
  end
  local environment = ns.plain(last.environmentalType)
  if environment then
    environment = tostring(environment)
    return environment:sub(1, 1):upper() .. environment:sub(2):lower()
  end
  local source, sourceGuid, flags = ns.plain(last.sourceName), ns.plain(last.sourceGUID), ns.plain(last.sourceFlags)
  -- A player, or what a player controls (a hunter's pet, a warlock's demon, a totem): the recap's
  -- combat log flags say so (COMBATLOG_OBJECT_CONTROL_PLAYER), the GUID only for players themselves.
  local byPlayer = (type(sourceGuid) == "string" and sourceGuid:find("^Player%-") ~= nil)
    or (type(flags) == "number" and bit and bit.band(flags, 0x100) ~= 0) or false
  return source ~= "" and source or nil, byPlayer
end

-- A death in a battleground or arena counts as PvP whoever got the last hit.
local function inPvpInstance()
  if not IsInInstance then return false end
  local _, kind = IsInInstance()
  return kind == "pvp" or kind == "arena"
end

-- PLAYER_DEAD has been seen firing twice for one death on Forever (a hunter, cause unknown), and a
-- second post would announce a hardcore character dying twice. Nobody dies twice in 10 seconds.
local DEATH_COOLDOWN = 10
local lastDeathAt, deathWaiting = -math.huge, false

local function writeDeath()
  deathWaiting = false
  lastDeathAt = time()
  ns.record("death", { killer = deathCause(), played = ns.playedNow(), gold = GetMoney and GetMoney() or 0 }) -- gold in copper
  ns.saveSnapshot()
end

-- Any other death ("died"): only recorded when the app posts that kind (the Deaths or PvP deaths
-- row), so a character that dies a lot doesn't fill the history for nothing. Without the app: when a
-- guild member's app may post it (GuildPosts.lua), which then goes by what the guild posts.
local function diedWanted(pvp)
  if ns.guildPosts and ns.guildPosts.on() then return true end
  local post = ns.postRules()
  if not post then return false end
  if pvp == nil then return (post.died or post.pvpdied) and true or false end -- not known yet
  return post[pvp and "pvpdied" or "died"] and true or false
end

local function writeDied()
  deathWaiting = false
  lastDeathAt = time()
  local killer, byPlayer = deathCause()
  local pvp = byPlayer or inPvpInstance()
  if not diedWanted(pvp and true or false) then return end
  ns.record("died", { killer = killer, pvp = pvp or nil })
end

function ns.recordDeath()
  if UnitIsFeignDeath and UnitIsFeignDeath("player") then return end
  if not ns.isHardcore() then
    if not diedWanted() then return end
    if deathWaiting or time() - lastDeathAt < DEATH_COOLDOWN then return end
    if deathCause() or not C_Timer then return writeDied() end
    deathWaiting = true
    C_Timer.After(0.5, writeDied)
    return
  end
  if deathWaiting or time() - lastDeathAt < DEATH_COOLDOWN then return end
  -- The recap can land a moment after the event: one short wait when it's still empty.
  if deathCause() or not C_Timer then return writeDeath() end
  deathWaiting = true
  C_Timer.After(0.5, writeDeath)
end
