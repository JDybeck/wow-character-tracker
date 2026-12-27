-- Forever's weekly "In Demand - <what>" quests, from Pix Xizzix in Booty Bay, pay out an Undermine
-- Satchel. It holds one valuable (Gold Nugget 10g, Huge Quartz Gem 20g, Silver Necklace 40g, Gold Ring
-- 100g, per Wowhead) and maybe some materials. Opening it records a "weekly" moment: the valuable,
-- what it sells for, anything else as a bonus (no price), and which week's quest it was from. No
-- valuable seen, no moment: a material is never the moment by itself.
-- The ids are Wowhead's (Forever), as fan sites quoted them in November 2026: not checked in game. A
-- quest whose title starts "In Demand" counts too, and its reward item becomes a satchel, so a new
-- week, or a wrong id here, still works.
local ADDON, ns = ...

local SATCHEL = 271994 -- Undermine Satchel
-- In Demand - Blackrock Legal Records, Ancient Elven Curiosities, Plague Records, Titan Relics.
local IN_DEMAND_QUESTS = { [96075] = true, [96076] = true, [96087] = true, [96088] = true }
local IN_DEMAND_PREFIX = "^In Demand"
-- The four valuables and what they sell for, in copper: by id (Forever's ItemSparse on wago.tools,
-- build 1.60.1.71139) and by name, so they count even before the game has the item. Only these get a price in the report.
local VALUABLES = { [272016] = 100000, [272015] = 200000, [272014] = 400000, [272001] = 1000000 }
local VALUABLE_NAMES = { ["Gold Nugget"] = 100000, ["Huge Quartz Gem"] = 200000, ["Silver Necklace"] = 400000, ["Gold Ring"] = 1000000 }
local KEEP_QUEST = 8 * 86400 -- a quest turned in longer ago than a week (and a bit) isn't this satchel's

local function plain(v)
  if ns.plain then return ns.plain(v) end -- nil for a secret value
  return v
end

local function idOf(link) return type(link) == "string" and tonumber(link:match("item:(%d+)")) or nil end

-- WoWCharacterTrackerDB.weekly[guid] = { quest, questId, at, bags = { itemId, ... } }: this
-- character's last In Demand turn-in, until its satchel is opened (it can be days later, after logouts).
local function saved(guid)
  local db = WoWCharacterTrackerDB
  if not (db and guid) then return nil end
  db.weekly = db.weekly or {}
  return db.weekly, db.weekly[guid]
end

local function isInDemand(questID, title)
  return IN_DEMAND_QUESTS[questID] == true or (type(title) == "string" and title:find(IN_DEMAND_PREFIX) ~= nil)
end

-- The reward panel is open (QUEST_COMPLETE): its title and reward items, kept until the turn-in.
local offered
function ns.onQuestComplete()
  offered = nil
  local id = GetQuestID and plain(GetQuestID()) or nil
  local title = GetTitleText and plain(GetTitleText()) or nil
  if not isInDemand(id, title) then return end
  local bags = {}
  for _, kind in ipairs({ "reward", "choice" }) do
    local count = kind == "reward" and (GetNumQuestRewards and GetNumQuestRewards() or 0) or (GetNumQuestChoices and GetNumQuestChoices() or 0)
    for i = 1, count do
      local itemId = GetQuestItemLink and idOf(plain(GetQuestItemLink(kind, i)))
      if itemId then bags[#bags + 1] = itemId end
    end
  end
  offered = { questId = id, quest = title, bags = bags }
end

local function questTitle(questID)
  if C_QuestLog and C_QuestLog.GetTitleForQuestID then
    local ok, title = pcall(C_QuestLog.GetTitleForQuestID, questID)
    if ok and type(plain(title)) == "string" then return plain(title) end
  end
  if QuestUtils_GetQuestName then
    local ok, title = pcall(QuestUtils_GetQuestName, questID)
    if ok and type(plain(title)) == "string" and plain(title) ~= "" then return plain(title) end
  end
  return nil
end

-- QUEST_TURNED_IN: an In Demand quest is remembered for its satchel.
function ns.onWeeklyTurnedIn(questID)
  questID = plain(questID)
  local o = offered
  offered = nil
  if o and o.questId and o.questId ~= questID then o = nil end
  local title = (o and o.quest) or questTitle(questID)
  if not isInDemand(questID, title) then return end
  local list = saved(UnitGUID("player"))
  if not list then return end
  list[UnitGUID("player")] = { quest = title, questId = questID, at = time(), bags = o and o.bags or {} }
end

local function itemCount(id)
  local f = (C_Item and C_Item.GetItemCount) or GetItemCount
  if not f then return 0 end
  local ok, n = pcall(f, id)
  return ok and tonumber(plain(n)) or 0
end

-- The satchel ids for this character: the known one, and the last In Demand quest's rewards.
local function satchelIds()
  local ids = { [SATCHEL] = true }
  local _, w = saved(UnitGUID("player"))
  for _, id in ipairs(w and w.bags or {}) do ids[id] = true end
  return ids
end

-- { [itemId] = count } of the satchels in the bags, and their total.
local function held(ids)
  local counts, n = {}, 0
  for id in pairs(ids) do
    counts[id] = itemCount(id)
    n = n + counts[id]
  end
  return counts, n
end

-- A loot window is open (LOOT_READY, then LOOT_OPENED). From an item (a container), while a satchel
-- is in the bags: what's in it, kept until the bags show one satchel fewer (then it was the satchel,
-- not another container). Fast auto-loot addons can take the items before this reads the window,
-- so the loot chat lines that follow count too (ns.onWeeklyChatLoot).
local pending
function ns.onWeeklyLootOpened()
  -- LOOT_OPENED right after LOOT_READY is the same window (auto-loot may have emptied it, or the
  -- satchel may already be gone): add to what LOOT_READY saw. Another container opened right
  -- after (a lockbox, a clam) has another source: its items stay out of the satchel's, and the
  -- satchel's own window still counts.
  local source = GetLootSourceInfo and plain((GetLootSourceInfo(1))) or nil
  if type(source) ~= "string" or source == "" then source = nil end -- an emptied window says none
  if source and not source:find("^Item") then pending = nil return end -- a corpse, chest or node
  local same = pending and not pending.done and time() - pending.at <= 2
  if same and source and pending.source and source ~= pending.source then
    pending.foreign = true -- its loot chat lines aren't the satchel's either
    return
  end
  if not same then pending = nil end
  local ids = satchelIds()
  local counts, total = held(ids)
  if not GetNumLootItems or (total == 0 and not same) then return end
  if not same then pending = { items = {}, counts = counts, ids = ids, at = time(), source = source } end
  for slot = 1, GetNumLootItems() do
    local link = GetLootSlotLink and plain(GetLootSlotLink(slot))
    if idOf(link) then
      local _, _, quantity = GetLootSlotInfo(slot)
      ns.addWeeklyItem(link, quantity)
    end
  end
end

-- An item that came out of the satchel. Seen in the window and in a chat line, it's one item: the
-- larger count of the two.
function ns.addWeeklyItem(link, count)
  local p = pending
  local id = idOf(link)
  if not (p and id) or p.ids[id] then return end
  count = tonumber(plain(count)) or 1
  for _, it in ipairs(p.items) do
    if idOf(it.link) == id then
      it.count = math.max(it.count, count)
      return
    end
  end
  p.items[#p.items + 1] = { link = link, count = count }
  if C_Item and C_Item.RequestLoadItemDataByID then pcall(C_Item.RequestLoadItemDataByID, id) end
end

-- CHAT_MSG_LOOT: "You receive loot: [Gold Ring]." while a satchel is being opened.
function ns.onWeeklyChatLoot(text)
  local p = pending
  if not p or p.foreign or time() - p.at > 10 or not ns.selfLootLink then return end
  ns.addWeeklyItem(ns.selfLootLink(plain(text)))
end

-- What a valuable sells for (the game's price, else the known one); nil for anything else.
local function valuablePrice(link)
  local known = VALUABLES[idOf(link)] or VALUABLE_NAMES[link:match("%[(.-)%]") or ""]
  if not known then return nil end
  local price = select(11, ns.itemInfo(link))
  return (type(price) == "number" and price > 0) and price or known
end

local function quality(link)
  return (ns.itemQuality and ns.itemQuality(link)) or 1
end

-- The valuable (the dearest, should there be two) and its price, and the rest as a bonus, without
-- a price. Only the four valuables make a moment (owner's rule): nil when none came out.
function ns.weeklyReward(items)
  local best, bestPrice
  for _, it in ipairs(items) do
    local price = valuablePrice(it.link)
    if price and (not best or price > bestPrice) then best, bestPrice = it, price end
  end
  if not best then return nil end
  local extras, links, ids = {}, {}, {}
  for _, it in ipairs(items) do
    if it ~= best then
      local name = it.link:match("%[(.-)%]") or "?"
      extras[#extras + 1] = it.count > 1 and string.format("%s x%d", name, it.count) or name
      ids[#ids + 1] = tostring(idOf(it.link))
      links[#links + 1] = it.count > 1 and string.format("%sx%d", it.link, it.count) or it.link
    end
  end
  return best, quality(best.link), bestPrice, extras, links, ids
end

-- Whether an item is one that just came out of a satchel: "satchel" once the satchel is known to
-- be opened, "pending" while it still might be another container. Its own loot moment waits for
-- the answer (Events.lua): a bonus item is named in the satchel's post, not posted by itself.
local lastOpened
function ns.weeklyItemState(itemId)
  local function has(p)
    for _, it in ipairs(p.items) do
      if idOf(it.link) == itemId then return true end
    end
    return false
  end
  if lastOpened and time() - lastOpened.at <= 15 and has(lastOpened) then return "satchel" end
  local p = pending
  -- Opened, and the moment is recorded a second later (recordOpened): "satchel" when a valuable
  -- came out, so it's named there only. Without one there's no moment to name it: it posts itself.
  if p and time() - p.at <= 60 and has(p) then
    if not p.done then return "pending" end
    return ns.weeklyReward(p.items) and "satchel" or nil
  end
  return nil
end

local function recordOpened(p, opened)
  local best, q, price, extras, links, ids = ns.weeklyReward(p.items)
  if not best then return end -- no valuable seen: nothing to tell, and its items post on their own
  local name = best.link:match("%[(.-)%]")
  if not name then return end
  lastOpened = { items = p.items, at = time() } -- named in this moment's post: not posted again
  local list, w = saved(UnitGUID("player"))
  if w and time() - (w.at or 0) > KEEP_QUEST then w = nil end
  if list then list[UnitGUID("player")] = nil end
  local now = time()
  local e = ns.record("weekly", {
    item = name, itemId = idOf(best.link), quality = q, sell = price,
    quest = w and w.quest or nil, bag = (ns.itemInfo(opened)) or (opened == SATCHEL and "Undermine Satchel") or nil,
    extras = #extras > 0 and table.concat(extras, "^") or nil,
    extraIds = #ids > 0 and table.concat(ids, "^") or nil, -- in the same order, for the post's links
    at = now,
  }, string.format("weekly:%d:%d", idOf(best.link), now))
  if e and ns.say then
    ns.say(string.format("Weekly satchel: %s, sells for %s.%s", best.link, ns.goldText(price),
      #links > 0 and (" Bonus: " .. table.concat(links, ", ") .. ".") or ""))
  end
end

-- After the loot window closes or the bags change: one satchel fewer means it was opened. The
-- moment is recorded a second later, so loot chat lines that come after the bags change count too.
function ns.checkWeeklySatchel()
  local p = pending
  if not p or p.done then return end
  if time() - p.at > 60 then pending = nil return end
  local counts = held(p.ids)
  local opened
  for id, before in pairs(p.counts) do
    if (counts[id] or 0) < before then opened = id end
  end
  if not opened then return end
  p.done = true
  local function finish()
    if pending == p then pending = nil end
    recordOpened(p, opened)
  end
  if C_Timer and C_Timer.After then C_Timer.After(1, finish) else finish() end
end

-- "100g", "12g 50s", "75s" from copper: what a vendor pays, in the chat line and the post.
function ns.goldText(copper)
  copper = math.floor(tonumber(copper) or 0)
  local g, s = math.floor(copper / 10000), math.floor(copper / 100) % 100
  if g > 0 and s > 0 then return string.format("%dg %ds", g, s) end
  if g > 0 then return string.format("%dg", g) end
  if s > 0 then return string.format("%ds", s) end
  return string.format("%dc", copper % 100)
end
