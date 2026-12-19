-- Dungeon runs: with the app's "Dungeon runs" on (Settings.lua post.run), a 5-player dungeon's boss
-- kills and loot go into one event, kind "run", and its loot doesn't post on its own. Nor does its
-- end boss when the app's filters.endBossInRun is on (the default); the run's post carries its
-- screenshot. A run starts on entering the dungeon. After its end boss it
-- goes on while the party stays inside (bosses after the end boss, like Sunken Temple's Avatar of
-- Hakkar, are often still killed), and ends on leaving, after a quiet while inside, or on logging
-- out inside a few minutes after the last kill. Without the end boss it ends a while after leaving
-- (a corpse run comes back). Dying after the end boss and running back is the same run too.
-- Kept per character in WoWCharacterTrackerDB.runs, so a /reload inside keeps it going. A run that
-- ended inside isn't followed by a second one for the same visit (WoWCharacterTrackerDB.runsDone).
-- Fields: instance, seconds, bosses ("Name^Name"), drops ("who~itemId~quality~name^...", who is ""
-- for this character), cleared, group, groupSize. Its boss and loot events carry run (its id).
-- Not on Retail, which has Mythic+ runs.
--
-- Raids get a run too (raid = true), whatever the Dungeon runs setting: one summary post at the end
-- of a raid, under the app's Boss kills row, since a boss killed before isn't posted on its own with
-- First kill only on. A raid's loot still posts by itself (ns.runId gives no id), and the group is
-- only its size, as getGroup lists no names for a raid.
local ADDON, ns = ...

local LOOT_AFTER = 180 -- after the end boss: loot and rolls; logging out inside after this ends the run
local QUIET = 900      -- inside after the end boss with nothing new for this long: done
local AWAY = 900       -- out without the end boss (or dead): back by then (a corpse run, a summon) is the same run
local STALE = 7200     -- inside with nothing happening for this long: a new visit
local MAX_DROPS = 40   -- room in the post

local function wanted(raid)
  if ns.IS_RETAIL then return false end
  if raid then return true end
  local post = ns.postRules()
  return type(post) == "table" and post.run == true
end

local function runs()
  WoWCharacterTrackerDB.runs = WoWCharacterTrackerDB.runs or {}
  return WoWCharacterTrackerDB.runs
end

-- Per character: the dungeon whose run ended while still inside it (the rest of that visit is no new run).
local function done()
  WoWCharacterTrackerDB.runsDone = WoWCharacterTrackerDB.runsDone or {}
  return WoWCharacterTrackerDB.runsDone
end

-- The 5-player dungeon or raid we're in, or nil; true as the second value for a raid.
local function dungeonNow()
  if not (IsInInstance and GetInstanceInfo) then return nil end
  local inside, kind = IsInInstance()
  if not inside or (kind ~= "party" and kind ~= "raid") then return nil end
  return ns.plain((GetInstanceInfo())), kind == "raid"
end

-- This character's run, while inside its dungeon.
local function active()
  local guid = UnitGUID and UnitGUID("player")
  local run = guid and WoWCharacterTrackerDB and WoWCharacterTrackerDB.runs and WoWCharacterTrackerDB.runs[guid]
  if run and dungeonNow() == run.instance then return run end
  return nil
end

-- Something happened: the run is alive, and the party is kept while it's there (people leave at the end).
local function touch(run)
  run.lastAt = time()
  if run.clearedAt and C_Timer then C_Timer.After(QUIET + 1, function() ns.checkRun() end) end
  if not ns.getGroup then return end
  local group, size = ns.getGroup() -- not "ns.getGroup and ns.getGroup()": that keeps only the first value
  if group and group ~= "" then run.group, run.groupSize = group, size end
  if run.raid and type(size) == "number" then run.groupSize = math.max(run.groupSize or 0, size) end -- people leave at the end
end

local function finish(guid)
  local run = runs()[guid]
  runs()[guid] = nil
  if not run or (#run.bosses == 0 and #run.drops == 0) then return end
  local ended = run.clearedAt or run.lastAt or run.startedAt
  ns.record("run", {
    instance = run.instance, seconds = math.max(0, ended - run.startedAt),
    bosses = table.concat(run.bosses, "^"), drops = table.concat(run.drops, "^"),
    cleared = run.clearedAt and true or nil, group = run.group, groupSize = run.groupSize, raid = run.raid,
  }, "run:" .. run.id)
  ns.say(string.format("%s saved: %s, %d boss%s, %d item%s.", run.raid and "Raid" or "Dungeon run", run.instance, #run.bosses,
    #run.bosses == 1 and "" or "es", #run.drops, #run.drops == 1 and "" or "s"))
end

-- Starts, keeps or ends this character's run by where they are. From loading screens, the logout
-- (loggingOut) and timers.
function ns.checkRun(loggingOut)
  local guid = UnitGUID and UnitGUID("player")
  if not guid or not WoWCharacterTrackerDB then return end
  local run, now = runs()[guid], time()
  local here, raid = dungeonNow()
  if run then
    local inside = here == run.instance
    local dead = UnitIsDeadOrGhost and UnitIsDeadOrGhost("player")
    local quietFor = now - (run.lastAt or run.startedAt)
    if (here and not inside) or (inside and quietFor >= STALE) then
      finish(guid) -- another dungeon, or a new visit
    elseif inside then
      run.awayAt = nil
      if run.clearedAt and (quietFor >= QUIET or (loggingOut and quietFor >= LOOT_AFTER)) then
        finish(guid)
        done()[guid] = here -- the rest of this visit is no new run
      end
    else
      run.awayAt = run.awayAt or now
      if (run.clearedAt and not dead) or now - run.awayAt >= AWAY or (loggingOut and not dead) then
        finish(guid)
      elseif C_Timer then
        C_Timer.After(AWAY - (now - run.awayAt) + 1, function() ns.checkRun() end)
      end
    end
    run = runs()[guid]
  end
  if WoWCharacterTrackerDB.runsDone and done()[guid] ~= here then done()[guid] = nil end
  if not run and here and wanted(raid) and not loggingOut and not (WoWCharacterTrackerDB.runsDone and done()[guid]) then
    runs()[guid] = { id = now, instance = here, startedAt = now, lastAt = now, bosses = {}, drops = {}, raid = raid or nil }
  end
end

-- The run's id for events that belong to it (and wait for its post), else nil. A raid's loot
-- posts on its own, so it gets none.
function ns.runId()
  local run = active()
  return run and not run.raid and run.id or nil
end

-- From recordBoss: any boss kill. isEnd: the dungeon's last boss. Returns the run's id, or nil.
function ns.runBossDown(name, isEnd)
  if not active() then ns.checkRun() end -- a /reload inside before the loading screen's check
  local run = active()
  if not run then return nil end
  table.insert(run.bosses, name)
  if isEnd and not run.clearedAt then run.clearedAt = time() end
  touch(run)
  return run.id
end

-- "You receive loot: %s." and "%s receives loot: %s." (plus the stack variants) as patterns, with
-- each capture's argument number, so this works in the client's own language.
local patterns = ns.formatPatterns
local SELF = patterns(LOOT_ITEM_SELF_MULTIPLE, LOOT_ITEM_SELF)
local OTHERS = patterns(LOOT_ITEM_MULTIPLE, LOOT_ITEM)

-- The format's arguments by number, from the first pattern that matches, or nil.
local function matchArgs(list, text)
  for _, p in ipairs(list) do
    local caps = { text:match(p.pattern) }
    if #caps > 0 then
      local args = {}
      for i, n in ipairs(p.order) do args[n] = caps[i] end
      return args
    end
  end
  return nil
end

-- From CHAT_MSG_LOOT: rare and better (or followed) loot anyone in the party got, while in a run.
-- Quest items (a boss's head for a weekly quest) aren't loot.
function ns.runLoot(text)
  text = ns.plain(text)
  if type(text) ~= "string" then return end
  local run = active()
  if not run then return end
  local who, link
  local mine = matchArgs(SELF, text)
  if mine then
    who, link = "", mine[1]
  else
    local theirs = matchArgs(OTHERS, text)
    if not theirs then return end
    who, link = ns.withoutRealm(theirs[1]), theirs[2]
  end
  if type(link) ~= "string" then return end
  local itemId = tonumber(link:match("item:(%d+)"))
  local name = link:match("%[(.-)%]")
  if not itemId or not name then return end
  if ns.isQuestItem(link) then return end
  local quality = ns.itemQuality(link)
  if not ns.isFollowed(itemId) and (not quality or quality < 3 or ns.isCraftingMat(link, quality)) then return end
  if #run.drops >= MAX_DROPS then return end
  table.insert(run.drops, table.concat({ who or "", itemId, quality or 0, (name:gsub("[~^]", "")) }, "~"))
  touch(run)
end
