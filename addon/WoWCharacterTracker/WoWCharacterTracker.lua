-- The game's events, sent to the parts of the addon that handle them. Loaded last.
local ADDON, ns = ...

local on = {}
local professionsWaiting = false -- skill-ups during a fight, checked when it ends
local reputationsWaiting = false -- reputation gains during a fight, read when it ends

-- The rare chat line about /reload after the bank, mailbox, a vendor or the auction house, or leaving a
-- dungeon (Events.lua remindReload), once the bag scan that follows has run.
local function remindSoon() C_Timer.After(4, ns.remindReload) end

function on.ADDON_LOADED(name)
  if name == "Blizzard_WorldMap" then return ns.attachMapPins() end -- loaded on demand on some clients
  if name ~= ADDON then return end
  local db = WoWCharacterTrackerDB or {}
  WoWCharacterTrackerDB = db
  db.start = db.start or {}               -- [guid] = total played at the start of the current level
  db.startLevel = db.startLevel or {}     -- [guid] = the level that start belongs to
  db.events = db.events or {}             -- level-ups and notable moments
  -- With what's saved once for many of them (EventSets.lua). An addon updated while the game runs gets
  -- its new files only after a full restart of the game; until then there's no such function, and nothing to link.
  if ns.linkEvents then ns.linkEvents(db) end
  -- Only the newest loot, duels and battlegrounds (Shared.lua), unless the app's In game page says keep everything.
  if not ns.setting("keepAllHistory") then ns.trimEvents(db.events) end
  db.chars = db.chars or {}               -- [guid] = latest snapshot of that character
  ns.repairSavedMoney(db)                 -- gold a quick logout left out of the snapshot (Today.lua)
  db.logoutPlayed = db.logoutPlayed or {} -- [guid] = total played at logout
  db.items = db.items or {}               -- [guid] = gear, bags and bank (Inventory.lua)
  db.xpTable = db.xpTable or {}           -- [level] = XP that level needs, on this client
  db.friends = db.friends or {}           -- [battleTag] = what that friend shares (Friends.lua)
  -- What the app's Data page asked to remove (Cleanup.lua), before anything new is recorded.
  ns.cleanupsApplied = ns.applyCleanups(db, ns.setting("cleanup"))
  if db.popup == nil then db.popup = false end
  if ns.guildSetup then ns.guildSetup.forgetHandled() end
  ns.ui.applyTheme() -- the window's look (Ui.lua), before anything is built
  ns.flushBlocked()
end

function on.PLAYER_LOGIN()
  ns.loadShotSettings() -- before any picture is taken
  ns.todayWatchMail() -- gold mailed between your own characters isn't spent or earned (Today.lua)
  -- Forever only, once per account: the stress test's characters (Cleanup.lua). Before onLogin, so
  -- nothing from them is used; the character being played always stays.
  local db = WoWCharacterTrackerDB
  if not ns.IS_RETAIL and not db.stressTestCleaned then
    local removed = ns.cleanStressTest(db, ns.STRESS_TEST_BEFORE, UnitGUID("player"))
    db.stressTestCleaned = time()
    if removed > 0 then ns.say(string.format("Removed %d characters left from the stress test (before November 4).", removed)) end
  end
  if (ns.cleanupsApplied or 0) > 0 then
    ns.say("Removed the saved data you picked on the app's Data page.")
    ns.cleanupsApplied = 0 -- once, not again on a later login in this session
  end
  if ns.guildPosts then ns.guildPosts.start() end -- before onLogin, which uses up logoutPlayed
  ns.onLogin()
  ns.restoreNoteBox()
  ns.createMinimapButton()
  ns.attachMapPins() -- friends on the world map (MapPins.lua)
  ns.ui.hookChatItemTips() -- item links in chat show their tooltip on hover (Ui.lua)
  ns.say("Loaded. Type /wct help for the commands.")
end

function on.PLAYER_LOGOUT() -- also on /reload, right before the game writes the saved file
  ns.stopShots()
  ns.noteSaved() -- (no inventory scan: the game has emptied the bags by now)
  ns.checkRun(true) -- a dungeon run left behind ends here, one still inside goes on after login
  ns.saveCalendar() -- from what the game has loaded (Calendar.lua)
  ns.onLogout()
  local app = WoWCharacterTrackerSettings
  if not ns.packEvents then return end
  ns.packEvents(WoWCharacterTrackerDB, app ~= nil and app.readsEventSets == true and not WoWCharacterTrackerDB.saveFull) -- last: nothing records after this
end

-- Snapshot every 5 minutes, but not mid-fight (the next tick or the logout catches up).
local function snapshotTick()
  if not (InCombatLockdown and InCombatLockdown()) then ns.saveSnapshot() end
end

local enteredWorld = false
function on.PLAYER_ENTERING_WORLD(isInitialLogin, isReloadingUi)
  if ns.guildPosts and not enteredWorld then ns.guildPosts.entered(isReloadingUi) end
  local inInstance = IsInInstance and IsInInstance() or false
  ns.forgetLayer()
  ns.watchLayer(not inInstance) -- the layer's events, only out in the world (Layer.lua)
  C_Timer.After(2, ns.applyGameSettings)
  ns.sayAppUpdate(isInitialLogin)
  ns.remindSharing(isInitialLogin)
  -- Once per login or /reload, not on every loading screen (bags, gear and professions don't change
  -- by zoning; their own events keep them current). Gear and spec info can take a few seconds.
  if not enteredWorld then
    enteredWorld = true
    C_Timer.After(1, ns.askPortraitStyle) -- right away, until a picture style is picked (PortraitChoice.lua)
    C_Timer.After(1, ns.startPictureTips) -- a chat line now and then on framing and sharper pictures (PortraitChoice.lua)
    C_Timer.After(1, ns.loginPortrait) -- the app's picture of the character, while the screen is still settling (LiveGrid.lua)
    C_Timer.After(10, ns.saveSnapshot)
    C_Timer.After(10, ns.scanInventory)
    C_Timer.After(12, ns.checkProfessions) -- the baseline, and anything learned while logged out
    C_Timer.After(14, ns.checkReputations) -- the same for reputations
    C_Timer.After(15, ns.checkIn)
    C_Timer.After(20, ns.startFriends) -- after the snapshot, which is what friends get
    C_Timer.After(25, ns.requestCalendar) -- the app's Upcoming list (Calendar.lua)
    if ns.IS_RETAIL and type(RequestRatedInfo) == "function" then RequestRatedInfo() end -- answered with PVP_RATED_STATS_UPDATE
  end
  if not ns.snapshotTicker and C_Timer.NewTicker then ns.snapshotTicker = C_Timer.NewTicker(300, snapshotTick) end
  -- The rare /reload line in chat (Events.lua remindReload) when leaving a dungeon.
  if ns.wasInInstance and not inInstance then remindSoon() end
  ns.wasInInstance = inInstance
  ns.checkRun() -- into or out of a dungeon (Runs.lua)
  ns.checkBattleground() -- out of a battleground: ready for the next one
end

function on.PLAYER_REGEN_ENABLED()
  ns.flushLive() -- live events that came during the fight, as one grid
  ns.processShots() -- data grids held back during combat
  ns.backAlive() -- a picture that waited for the character to be alive, if a fight held it up
  ns.flushAnnouncements() -- guild/group messages held back during combat
  ns.showNextAsk() -- and the box offering to post a highlight
  ns.showNextFriendRequest() -- a friend's request that came during the fight
  if professionsWaiting then
    professionsWaiting = false
    ns.checkProfessions()
  end
  if reputationsWaiting then
    reputationsWaiting = false
    ns.checkReputations()
  end
  if ns.popupLevel then
    local level = ns.popupLevel
    ns.popupLevel = nil
    ns.offerPost(level)
  end
end

function on.PLAYER_REGEN_DISABLED()
  ns.ui.closeForCombat() -- the Settings tab's "Close in combat"
  ns.pauseCountdown() -- the picture's countdown starts over after the fight (PortraitChoice.lua)
end

-- Level times
function on.PLAYER_LEVEL_UP(level) ns.onLevelUp(level) end
function on.TIME_PLAYED_MSG(total, thisLevel)
  ns.onTimePlayed(total, thisLevel)
  if ns.guildPosts then ns.guildPosts.played(total) end
end

-- Moments
function on.ENCOUNTER_END(_, encounterName, _, _, success)
  if success == 1 or success == true then ns.recordBoss(encounterName) end
end
function on.CHAT_MSG_LOOT(text)
  ns.onWeeklyChatLoot(text) -- what came out of the weekly satchel, with fast auto-loot (Weekly.lua); first, so recordLoot knows
  ns.recordLoot(text)
  ns.runLoot(text) -- the dungeon run's list, the party's loot too (Runs.lua)
end
function on.PLAYER_DEAD() ns.recordDeath() end
-- Alive again: a character picture that was due while dead or a ghost (LiveGrid.lua).
function on.PLAYER_ALIVE() ns.backAlive() end
function on.PLAYER_UNGHOST() ns.backAlive() end
function on.CHAT_MSG_SYSTEM(text) ns.onSystemMessage(text) end -- duels and Mak'gora
function on.DUEL_REQUESTED(name) ns.onDuelRequested(name) end -- remembers the challenger's class and level
function on.CHALLENGE_MODE_START() C_Timer.After(1, ns.inspectGroup) end -- the party's specs, for the run's group
function on.INSPECT_READY(guid) ns.onInspectReady(guid) end
function on.CHALLENGE_MODE_COMPLETED() ns.recordKeyRun() end
function on.PVP_RATED_STATS_UPDATE() ns.checkPvpRatings() end
function on.ACHIEVEMENT_EARNED(id, alreadyEarned) ns.onAchievement(id, alreadyEarned) end
function on.UPDATE_BATTLEFIELD_STATUS() ns.checkBattleground() end
function on.PVP_MATCH_COMPLETE() ns.checkBattleground() end -- retail
-- Skill-ups (weapon skills too, in a stream while fighting), so once per burst, and after a fight.
local professionsSoon = ns.debounce(2, function()
  if InCombatLockdown and InCombatLockdown() then
    professionsWaiting = true
    return
  end
  ns.checkProfessions()
end)
on.SKILL_LINES_CHANGED = professionsSoon
on.CHAT_MSG_SKILL = professionsSoon
-- Reputation gains ("Your reputation with ... has increased") come in bursts with every quest and
-- kill, so once per burst, and after a fight. Not UPDATE_FACTION: reading the list opens its
-- collapsed groups, which fires that again.
local reputationsSoon = ns.debounce(3, function()
  if InCombatLockdown and InCombatLockdown() then
    reputationsWaiting = true
    return
  end
  ns.checkReputations()
end)
on.CHAT_MSG_COMBAT_FACTION_CHANGE = reputationsSoon
on.MAJOR_FACTION_RENOWN_LEVEL_CHANGED = reputationsSoon -- retail renown
-- Recipes: read while a profession window is open (the list updates in bursts while it loads).
local recipesSoon = ns.debounce(1, ns.scanRecipes)
on.TRADE_SKILL_SHOW = recipesSoon
on.TRADE_SKILL_LIST_UPDATE = recipesSoon
function on.NEW_RECIPE_LEARNED(recipeID) ns.addLearnedRecipe(recipeID) end

-- Mounts: bought while a vendor is open, or learned
function on.MERCHANT_SHOW() ns.merchantOpen = true end
function on.MERCHANT_CLOSED()
  C_Timer.After(2, function() ns.merchantOpen = false end) -- the item can arrive just after the window closes
  remindSoon()
end
function on.LEARNED_SPELL_IN_TAB(spellID) ns.onSpellLearned(spellID) end
function on.LEARNED_SPELL_IN_SKILL_LINE(spellID) ns.onSpellLearned(spellID) end
function on.NEW_MOUNT_ADDED(mountID)
  if not (C_MountJournal and C_MountJournal.GetMountInfoByID) then return end
  -- The spell is what Wowhead knows a learned mount by (name and icon for the Discord post).
  local name, spellID = C_MountJournal.GetMountInfoByID(mountID)
  if name then ns.recordMount(name, nil, spellID) end
end

-- The shot queue
function on.SCREENSHOT_SUCCEEDED() ns.onScreenshotEvent(true) end
function on.SCREENSHOT_FAILED() ns.onScreenshotEvent(false) end

-- Gear, bags and the bank (while it's open).
function on.BAG_UPDATE_DELAYED()
  ns.scanInventorySoon()
  ns.checkWeeklySatchel() -- one satchel fewer: it was opened (Weekly.lua)
end
on.PLAYERBANKSLOTS_CHANGED = ns.scanInventorySoon
function on.EQUIPMENT_SETS_CHANGED()
  ns.equipSetsChanged()
  ns.scanInventorySoon()
end
function on.BANKFRAME_OPENED()
  ns.bankOpen = true
  C_Timer.After(0.5, ns.scanBank)
end
function on.BANKFRAME_CLOSED()
  ns.bankOpen = false
  remindSoon()
end
on.MAIL_CLOSED = function() remindSoon() end
on.AUCTION_HOUSE_CLOSED = function() remindSoon() end

-- Flight paths: the reload box when gear or bags changed (Events.lua). The flight has started a
-- moment after control goes or the flight map closes.
local function flightMaybe() C_Timer.After(1.5, ns.onFlightStart) end
on.PLAYER_CONTROL_LOST = flightMaybe
on.TAXIMAP_CLOSED = flightMaybe
function on.PLAYER_CONTROL_GAINED() ns.onFlightEnd() end

-- The character snapshot follows gear, spec, talent and guild changes (once for a whole set swap,
-- which changes every slot)...
local snapshotSoon = ns.debounce(1, function() ns.saveSnapshot() end)
function on.PLAYER_EQUIPMENT_CHANGED(slot)
  snapshotSoon()
  if slot == 1 or slot == 3 then ns.lookChanged() end -- head or shoulders: maybe a new picture (LiveGrid.lua)
  ns.equipSetsChanged()
  ns.scanInventorySoon()
end
-- Talents changed: moments read them fresh again (Character.lua keeps them a few seconds).
local function talentsChanged()
  if ns.talentsChanged then ns.talentsChanged() end
  snapshotSoon()
end
on.PLAYER_SPECIALIZATION_CHANGED = talentsChanged
on.TRAIT_CONFIG_UPDATED = talentsChanged
on.CHARACTER_POINTS_CHANGED = talentsChanged
on.PLAYER_GUILD_UPDATE = snapshotSoon

-- ...and money, which changes a lot (every loot and vendor), so at most every few seconds, and only
-- the money and currency fields.
-- (Today's gold spent and earned counts each change right away, Today.lua.)
local moneyChanged = ns.debounce(3, function() ns.saveMoney() end)
function on.PLAYER_MONEY()
  ns.todayMoney()
  moneyChanged()
end
on.CURRENCY_DISPLAY_UPDATE = moneyChanged

-- Today's quests and gathering (Today.lua).
function on.QUEST_TURNED_IN(questID)
  ns.onQuestTurnedIn(questID)
  ns.onWeeklyTurnedIn(questID) -- Forever's In Demand weekly (Weekly.lua)
end
function on.UNIT_SPELLCAST_SUCCEEDED(unit, castGUID, spellID) ns.onSpellcast(unit, castGUID, spellID) end
-- A new look: the app gets the new portrait (LiveGrid.lua). The barber's changes take a moment to show.
function on.BARBER_SHOP_APPEARANCE_APPLIED() C_Timer.After(2, function() ns.refreshPortrait(true) end) end
function on.UNIT_PORTRAIT_UPDATE(unit) if unit == "player" then ns.refreshPortrait(false) end end
function on.LOOT_OPENED()
  ns.onGatherLoot()
  ns.onWeeklyLootOpened()
end
-- Before auto-loot addons empty the window (they loot on LOOT_READY too).
on.LOOT_READY = on.LOOT_OPENED

function on.CALENDAR_UPDATE_EVENT_LIST() ns.onCalendarUpdate() end

-- The weekly satchel (Weekly.lua): the reward panel, and the loot window closing (gathering too).
function on.QUEST_COMPLETE() ns.onQuestComplete() end
function on.LOOT_CLOSED()
  ns.onGatherLootClosed()
  C_Timer.After(1, ns.checkWeeklySatchel)
end

-- Which layer we're on, from the creatures around us (Layer.lua).
function on.NAME_PLATE_UNIT_ADDED(unit) ns.observeLayer(unit) end
function on.PLAYER_TARGET_CHANGED() ns.observeLayer("target") end
function on.UPDATE_MOUSEOVER_UNIT() ns.observeLayer("mouseover") end

-- Sharing with Battle.net friends (Comms.lua, Friends.lua). The friends list changes in bursts
-- at login, so one look a few seconds after.
function on.BN_CHAT_MSG_ADDON(prefix, text, channel, senderID) ns.comms.receive(prefix, text, channel, senderID) end
on.BN_FRIEND_INFO_CHANGED = ns.debounce(5, function() ns.friendsTick() end)
-- A guild's shared setup (GuildSetup.lua) and its members' posts (GuildPosts.lua).
function on.CHAT_MSG_ADDON(prefix, text, channel, sender) if ns.guildSetup then ns.guildSetup.receive(prefix, text, channel, sender) end end

ns.frame:SetScript("OnEvent", function(_, event, ...)
  local handler = on[event]
  if handler then handler(...) end
end)
