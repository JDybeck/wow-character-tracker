-- What the addon knows about the character on screen: professions, talents, stats, guild, and the saved snapshot.
local ADDON, ns = ...

-- Numbers like stats can be "secret" on Midnight-era clients (retail 12.x, Forever) at times like a ding or a
-- fight: doing math with them is an error. num() turns those (and anything not a number) into nil,
-- so they're skipped and the snapshot keeps the last readable ones.
local num = ns.plainNumber

-- Primary professions in Classic-style clients. Names are matched in English,
-- so on a non-English client the profession list will come back empty.
local CLASSIC_PROFESSIONS = {
  Alchemy = true, Blacksmithing = true, Enchanting = true, Engineering = true,
  Herbalism = true, Leatherworking = true, Mining = true, Skinning = true, Tailoring = true,
}
-- The primary professions as { name = "Mining", rank = 150, max = 225 } (rank 0 when the game hides
-- it, max nil when it gives none).
function ns.professionRanks()
  local found = {}
  local function add(name, rank, max)
    if name then
      max = num(max)
      found[#found + 1] = { name = name, rank = num(rank) or 0, max = max and max > 0 and max or nil }
    end
  end

  -- Retail and Forever: the two main professions are the first two return values. Forever's skill
  -- list comes back without them, so this goes first wherever it exists.
  if type(GetProfessions) == "function" and type(GetProfessionInfo) == "function" then
    local p1, p2 = GetProfessions()
    for _, idx in ipairs({ p1 or 0, p2 or 0 }) do
      if idx > 0 then
        local name, _, rank, max = GetProfessionInfo(idx)
        add(name, rank, max)
      end
    end
  end
  if #found == 0 and type(GetNumSkillLines) == "function" then
    -- Older Classic-style clients: scan the skill list for primary professions.
    for i = 1, GetNumSkillLines() do
      local name, isHeader, _, rank, _, _, max = GetSkillLineInfo(i)
      if name and not isHeader and CLASSIC_PROFESSIONS[name] then add(name, rank, max) end
    end
  end
  return found
end

-- Returns e.g. "Mining 150/225, Herbalism 75", or "" when there are none (the post then skips the line).
function ns.professionText()
  local parts = {}
  for _, p in ipairs(ns.professionRanks()) do
    parts[#parts + 1] = p.max and string.format("%s %d/%d", p.name, p.rank, p.max) or string.format("%s %d", p.name, p.rank)
  end
  return table.concat(parts, ", ")
end

-- The active talent loadout's config id, its trait tree and the config itself, on clients with
-- modern talents (Retail, Forever). Nil without one; the tree can be nil when the config has none.
local function activeTraitTree()
  if not (C_ClassTalents and C_ClassTalents.GetActiveConfigID and C_Traits and C_Traits.GetConfigInfo) then return nil end
  local configID = C_ClassTalents.GetActiveConfigID()
  if not configID then return nil end
  local config = C_Traits.GetConfigInfo(configID)
  return configID, config and config.treeIDs and config.treeIDs[1], config
end
ns.activeTraitTree = activeTraitTree -- /wct debug

-- Retail point split, e.g. "Class 15 / Fury 12 / Slayer 3".
-- The class and spec trees share one trait tree with one currency each (class first),
-- and the hero tree has its own currency. Returns nil if anything is missing.
local function getRetailTalentSplit(specName)
  local configID, treeID = activeTraitTree()
  if not treeID then return nil end

  local currencies = C_Traits.GetTreeCurrencyInfo(configID, treeID, false) or {}
  if not currencies[1] then return nil end

  local heroName, heroCurrency
  local heroID = C_ClassTalents.GetActiveHeroTalentSpec and C_ClassTalents.GetActiveHeroTalentSpec()
  if heroID then
    local sub = C_Traits.GetSubTreeInfo(configID, heroID)
    if sub then heroName, heroCurrency = sub.name, sub.traitCurrencyID end
  end

  local classSpent, specSpent, heroSpent = 0, 0, 0
  local regular = 0
  for _, c in ipairs(currencies) do
    if heroCurrency and c.traitCurrencyID == heroCurrency then
      heroSpent = c.spent or 0
    else
      regular = regular + 1
      if regular == 1 then classSpent = c.spent or 0
      elseif regular == 2 then specSpent = c.spent or 0 end
    end
  end

  if classSpent + specSpent + heroSpent == 0 then return nil end -- nothing to show yet
  local text = string.format("Class %d / %s %d", classSpent, specName, specSpent)
  if heroName then text = text .. string.format(" / %s %d", heroName, heroSpent) end
  return text
end

-- The classic talent trees, left to right as the talent window shows them.
local CLASSIC_TREES = {
  WARRIOR = { "Arms", "Fury", "Protection" }, PALADIN = { "Holy", "Protection", "Retribution" },
  HUNTER = { "Beast Mastery", "Marksmanship", "Survival" }, ROGUE = { "Assassination", "Combat", "Subtlety" },
  PRIEST = { "Discipline", "Holy", "Shadow" }, SHAMAN = { "Elemental", "Enhancement", "Restoration" },
  MAGE = { "Arcane", "Fire", "Frost" }, WARLOCK = { "Affliction", "Demonology", "Destruction" },
  DRUID = { "Balance", "Feral Combat", "Restoration" },
}

-- Forever (Classic+) keeps the classic three talent trees, but as one modern trait tree with the
-- three side by side. Nodes are grouped into trees by their X position (a wide gap between
-- columns starts the next tree). Returns "Holy 0 / Protection 0 / Retribution 16", the tree with
-- the most points (shown as the spec), and the picked talents as "spellID~rank~maxRank~tree,..."
-- (skipped with skipPicks: events don't keep them, and each pick costs two more lookups).
-- otherConfigID: read that config (the inactive dual spec) on the active one's tree instead.
local function getTraitTalents(skipPicks, otherConfigID)
  if not (C_Traits and C_Traits.GetTreeNodes) then return nil end
  local configID, treeID = activeTraitTree()
  if not treeID then return nil end
  configID = otherConfigID or configID

  local nodes, xs, seen = {}, {}, {}
  for _, nodeID in ipairs(C_Traits.GetTreeNodes(treeID) or {}) do
    local node = C_Traits.GetNodeInfo(configID, nodeID)
    if node and node.posX then
      nodes[#nodes + 1] = node
      if not seen[node.posX] then seen[node.posX] = true; xs[#xs + 1] = node.posX end
    end
  end
  if #nodes == 0 then return nil end
  table.sort(xs)
  -- Columns inside a tree are about 600 apart; trees are 2000+ apart. A lone column off on its own
  -- isn't a tree (hunters have one node far right, at x 102800), so its nodes are left out.
  local groups = {}
  for i, x in ipairs(xs) do
    if i == 1 or x - xs[i - 1] > 1200 then groups[#groups + 1] = {} end
    table.insert(groups[#groups], x)
  end
  local treeOfX, tree = {}, 0
  for _, columns in ipairs(groups) do
    if #columns > 1 then
      tree = tree + 1
      for _, x in ipairs(columns) do treeOfX[x] = tree end
    end
  end
  if tree == 0 then return nil end
  local inTrees = {}
  for _, node in ipairs(nodes) do
    if treeOfX[node.posX] then inTrees[#inTrees + 1] = node end
  end
  nodes = inTrees

  local points, picks, total = {}, {}, 0
  for i = 1, tree do points[i] = 0 end
  for _, node in ipairs(nodes) do
    local ranks = node.ranksPurchased or node.currentRank or 0
    if ranks > 0 then
      local t = treeOfX[node.posX]
      points[t] = points[t] + ranks
      total = total + ranks
      local entryID = not skipPicks and ((node.activeEntry and node.activeEntry.entryID) or (node.entryIDs and node.entryIDs[1]))
      local entry = entryID and C_Traits.GetEntryInfo and C_Traits.GetEntryInfo(configID, entryID)
      local def = entry and entry.definitionID and C_Traits.GetDefinitionInfo and C_Traits.GetDefinitionInfo(entry.definitionID)
      local spellID = def and (def.spellID or def.overriddenSpellID)
      if spellID then picks[#picks + 1] = string.format("%d~%d~%d~%d", spellID, ranks, node.maxRanks or ranks, t) end
    end
  end
  if total == 0 then return nil end

  local _, classFile = UnitClass("player")
  local names = CLASSIC_TREES[classFile or ""] or {}
  -- Wowhead's classic-style calculator code: per tree, every talent in reading order (top row
  -- first, left to right) as its rank, trailing zeros left out, trees joined by "-".
  local byTree = {}
  for i = 1, tree do byTree[i] = {} end
  for _, node in ipairs(nodes) do table.insert(byTree[treeOfX[node.posX]], node) end
  local codes = {}
  for i = 1, tree do
    table.sort(byTree[i], function(a, b) if a.posY ~= b.posY then return (a.posY or 0) < (b.posY or 0) end return a.posX < b.posX end)
    local digits = {}
    for _, node in ipairs(byTree[i]) do digits[#digits + 1] = tostring(math.min(9, node.ranksPurchased or node.currentRank or 0)) end
    codes[i] = (table.concat(digits):gsub("0+$", ""))
  end
  local calc = (table.concat(codes, "-"):gsub("%-+$", ""))

  local parts, best, bestPoints = {}, nil, -1
  for i = 1, tree do
    local name = (tree == 3 and names[i]) or ("Tree " .. i)
    parts[#parts + 1] = string.format("%s %d", name, points[i])
    if points[i] > bestPoints then best, bestPoints = name, points[i] end
  end
  return table.concat(parts, " / "), best, table.concat(picks, ","), calc
end

-- The Retail spec's name ("Blood"), nil on Forever (no specs) or before one is picked.
function ns.specName()
  if not ns.IS_RETAIL or type(GetSpecialization) ~= "function" or type(GetSpecializationInfo) ~= "function" then return nil end
  local spec = GetSpecialization()
  return spec and select(2, GetSpecializationInfo(spec)) or nil
end

-- Returns e.g. "Arms 31 / Fury 20 / Protection 0", or nil when there is nothing to show yet.
-- Also returns the spec name on retail (nil on Classic). skipPicks: see getTraitTalents.
function ns.getTalents(skipPicks)
  if type(GetNumTalentTabs) == "function" and GetNumTalentTabs() > 0 then
    -- Classic: one entry per talent tree with points spent.
    local parts, total = {}, 0
    for i = 1, GetNumTalentTabs() do
      local a, b, c, _, e = GetTalentTabInfo(i)
      local name, points
      if type(a) == "number" then
        name, points = b, e -- newer return order: id, name, description, icon, pointsSpent
      else
        name, points = a, c -- classic era order: name, icon, pointsSpent
      end
      points = points or 0
      total = total + points
      table.insert(parts, string.format("%s %d", name or "?", points))
    end
    if total == 0 then return nil end -- under level 10: nothing to show, so nothing is stored
    return table.concat(parts, " / ")
  elseif ns.IS_RETAIL then
    -- Retail: class, spec and hero trees.
    local specName = ns.specName()
    if not specName then return nil end
    local ok, split = pcall(getRetailTalentSplit, specName)
    if ok and split then return split, specName end
    return nil, specName
  end
  local ok, traits, specName, picks, calc = pcall(getTraitTalents, skipPicks)
  if ok then return traits, specName, picks, calc end
  return nil
end

-- Forever dual spec: each spec group (1 primary, 2 secondary) has its own trait config, and the
-- inactive one reads fine, but nothing lists its id, so each group's id is learned while it is
-- active. known: the saved { [group] = configID }. Returns those ids and the inactive build as
-- { group, talents, spec, talentPicks, talentCalc }, nil until both groups were seen.
function ns.dualSpec(known)
  local SI = C_SpecializationInfo
  if ns.IS_RETAIL or not (SI and SI.GetActiveSpecGroup) then return nil end
  local active = SI.GetActiveSpecGroup()
  local configID = activeTraitTree()
  if (active ~= 1 and active ~= 2) or not configID then return known end
  local configs = { [1] = known and known[1], [2] = known and known[2] }
  configs[active] = configID
  local group = 3 - active
  local other = configs[group]
  if not other or other == configID then return configs end
  local talents, spec, picks, calc = getTraitTalents(false, other)
  if not talents then return configs end
  return configs, { group = group, talents = talents, spec = spec, talentPicks = picks, talentCalc = calc }
end

-- Forever has surnames: UnitName gives the surname where other clients give the realm.
ns.HAS_SURNAMES = C_PlayerInfo and C_PlayerInfo.ShouldDisplaySurname ~= nil

-- Retail (Mythic+ keystones, M+ score, rated PvP; key runs are recorded there instead of end boss
-- kills), told by the interface number: Retail is 100000+ since Dragonflight, Classic clients stay
-- far below (Forever 16001, Era 11500s). Not by API: Forever runs on the modern engine and has
-- C_MythicPlus too.
ns.IS_RETAIL = ((GetBuildInfo and select(4, GetBuildInfo())) or 0) >= 100000
-- Forever blocks GUILD chat that isn't sent from a click or key press (addon.md). Retail not checked.
ns.GUILD_CHAT_NEEDS_CLICK = not ns.IS_RETAIL

local function getSurname()
  if not ns.HAS_SURNAMES then return nil end
  local _, surname = UnitName("player")
  if surname and surname ~= "" then return surname end
  return nil
end

local function getZone()
  local zone = (GetRealZoneText and GetRealZoneText()) or (GetZoneText and GetZoneText())
  if zone == nil or zone == "" then return "an unknown place" end
  return zone
end

-- What kind of place the zone is: dungeon, raid, pvp (battleground or arena), rest (an inn or a
-- city, where the character is resting) or zone. The app tells capital cities from towns by name.
local function getZoneType()
  local inInstance, kind = IsInInstance()
  if inInstance then
    if kind == "raid" then return "raid" end
    if kind == "pvp" or kind == "arena" then return "pvp" end
    return "dungeon"
  end
  if IsResting and IsResting() then return "rest" end
  return "zone"
end

local function getItemLevel()
  if type(GetAverageItemLevel) ~= "function" then return nil end
  local overall, equipped = GetAverageItemLevel()
  local v = num(equipped) or num(overall)
  if v and v > 0 then return math.floor(v * 10 + 0.5) / 10 end
  return nil
end

-- "TANK", "HEALER" or "DAMAGER" on retail, nil where there are no specs.
local function getRole()
  -- Retail only: Forever's single class "spec" always says DAMAGER.
  if not ns.IS_RETAIL or type(GetSpecializationRole) ~= "function" or type(GetSpecialization) ~= "function" then return nil end
  local spec = GetSpecialization()
  if spec then
    local ok, role = pcall(GetSpecializationRole, spec)
    if ok then return role end
  end
  return nil
end

-- Character sheet numbers as "Name~value,...": the primary stats, armor, and what the client has
-- of attack power, spell power, crit, haste, mastery and versatility.
local function getStats()
  if type(UnitStat) ~= "function" then return nil end
  local parts = {}
  local function add(name, value)
    if value and value ~= 0 then parts[#parts + 1] = name .. "~" .. value end
  end
  local function pct(v) v = num(v); return v and v > 0 and string.format("%.1f%%", v) or nil end
  for i, name in ipairs({ "Strength", "Agility", "Stamina", "Intellect", "Spirit" }) do
    local ok, _, effective = pcall(UnitStat, "player", i)
    effective = ok and num(effective)
    if effective then add(name, math.floor(effective)) end
  end
  if UnitArmor then local _, armor = UnitArmor("player"); armor = num(armor); add("Armor", armor and math.floor(armor)) end
  if UnitAttackPower then
    local base, pos, neg = UnitAttackPower("player")
    base, pos, neg = num(base), num(pos), num(neg)
    if base then add("Attack Power", math.floor(base + (pos or 0) + (neg or 0))) end
  end
  if GetSpellBonusDamage then
    local best = 0
    for school = 2, 7 do best = math.max(best, num(GetSpellBonusDamage(school)) or 0) end
    add("Spell Power", best)
  end
  if GetCritChance then add("Crit", pct(GetCritChance())) end
  if GetHaste then add("Haste", pct(GetHaste())) end
  if GetMasteryEffect then add("Mastery", pct((GetMasteryEffect()))) end
  if GetCombatRatingBonus and CR_VERSATILITY_DAMAGE_DONE then
    local vers = num(GetCombatRatingBonus(CR_VERSATILITY_DAMAGE_DONE))
    local bonus = GetVersatilityBonus and num(GetVersatilityBonus(CR_VERSATILITY_DAMAGE_DONE)) or 0
    if vers then add("Versatility", pct(vers + (bonus or 0))) end
  end
  if #parts == 0 then return nil end
  return table.concat(parts, ",")
end

-- The game's talent loadout string (what "Export" in the talent window gives), for Wowhead's
-- talent calculator. Retail has it; nil where the client doesn't.
local function getTalentExport()
  if not (C_Traits and C_Traits.GenerateImportString) then return nil end
  local configID = activeTraitTree()
  if not configID then return nil end
  local ok, s = pcall(C_Traits.GenerateImportString, configID)
  if ok and type(s) == "string" and s ~= "" then return s end
  return nil
end

function ns.isHardcore()
  return C_GameRules and C_GameRules.IsHardcoreActive and C_GameRules.IsHardcoreActive() or false
end

-- Self-found shows as an aura on the player (spell 431567 in Classic Era).
local function isSelfFound()
  if C_UnitAuras and C_UnitAuras.GetPlayerAuraBySpellID then
    return C_UnitAuras.GetPlayerAuraBySpellID(431567) ~= nil
  end
  return false
end

-- "Hardcore", "Self-found", "Hardcore, Self-found" or "Normal", for grouping characters in the app.
local function getRuleset()
  local parts = {}
  if ns.isHardcore() then table.insert(parts, "Hardcore") end
  if isSelfFound() then table.insert(parts, "Self-found") end
  if #parts == 0 then return "Normal" end
  return table.concat(parts, ", ")
end

-- Retail crests as "id~quantity~name,..." (the app shows them with their icons), or nil.
-- Read from the game's own Crests section of the currency window, so only this season's crests
-- show up (older ones stay in your currencies but under other sections). A collapsed Crests
-- section can't be read without changing your window, so then the last known crests are kept.
local function getCrests()
  if not (C_CurrencyInfo and C_CurrencyInfo.GetCurrencyListSize and C_CurrencyInfo.GetCurrencyListInfo) then return nil end
  local parts, inCrests = {}, false
  for i = 1, C_CurrencyInfo.GetCurrencyListSize() do
    local info = C_CurrencyInfo.GetCurrencyListInfo(i)
    if info then
      if info.isHeader then
        if inCrests then break end
        inCrests = info.name ~= nil and info.name:lower():find("crest") ~= nil and info.isHeaderExpanded ~= false
      elseif inCrests then
        local link = C_CurrencyInfo.GetCurrencyListLink and C_CurrencyInfo.GetCurrencyListLink(i)
        local id = link and tonumber(link:match("currency:(%d+)")) or 0
        table.insert(parts, string.format("%d~%d~%s", id, info.quantity or 0, (info.name or "?"):gsub("[~,]", " ")))
      end
    end
  end
  if #parts == 0 then return nil end
  return table.concat(parts, ",")
end

-- Retail: the Mythic Keystone in your bags as "level~mapID~dungeon", "none" without one, nil on
-- other clients (Forever).
local function getKeystone()
  if not (ns.IS_RETAIL and C_MythicPlus and C_MythicPlus.GetOwnedKeystoneChallengeMapID) then return nil end
  local mapID = C_MythicPlus.GetOwnedKeystoneChallengeMapID()
  local level = C_MythicPlus.GetOwnedKeystoneLevel and C_MythicPlus.GetOwnedKeystoneLevel()
  if not mapID or not level or level == 0 then return "none" end
  local name = C_ChallengeMode and C_ChallengeMode.GetMapUIInfo and C_ChallengeMode.GetMapUIInfo(mapID)
  return string.format("%d~%d~%s", level, mapID, ((name or "?"):gsub("[~,;=]", " ")))
end

-- Retail: the current Mythic+ score, nil without one or on other clients (Forever).
local function getMplusScore()
  if not (ns.IS_RETAIL and C_ChallengeMode and C_ChallengeMode.GetOverallDungeonScore) then return nil end
  local score = C_ChallengeMode.GetOverallDungeonScore()
  if type(score) ~= "number" or score <= 0 then return nil end
  return math.floor(score)
end

-- Retail: rated PvP as "bracket~rating,..." (brackets as GetPersonalRatedInfo numbers them,
-- ns.PVP_BRACKETS), only brackets with a rating, nil when there are none.
local function getPvpRatings()
  if not (ns.IS_RETAIL and type(GetPersonalRatedInfo) == "function") then return nil end
  local parts = {}
  for _, bracket in ipairs(ns.PVP_BRACKETS) do
    local index = bracket[1]
    local ok, rating = pcall(GetPersonalRatedInfo, index)
    if ok and type(rating) == "number" and rating > 0 then
      table.insert(parts, string.format("%d~%d", index, rating))
    end
  end
  if #parts == 0 then return nil end
  return table.concat(parts, ",")
end

-- Best guess of total /played right now.
function ns.playedNow()
  if not ns.lastPlayed then return nil end
  return ns.lastPlayed + (time() - ns.lastPlayedAt)
end

-- Played time on the current level so far, nil when its start isn't known (Events.lua keeps it).
function ns.levelTimeNow()
  local guid, played = UnitGUID("player"), ns.playedNow()
  local db = WoWCharacterTrackerDB
  local start = db and db.start and db.start[guid]
  if not (played and start and db.startLevel and db.startLevel[guid] == UnitLevel("player")) then return nil end
  return math.max(0, played - start)
end

-- Guild name, "" when not in one, nil when the game doesn't know yet (right after login).
local function getGuild()
  if not (IsInGuild and IsInGuild()) then return "" end
  local name = GetGuildInfo and GetGuildInfo("player")
  return name
end

-- "eu", "us", "kr", "tw" or "cn": the app needs it to find the Retail character render.
local REGIONS = { "us", "kr", "eu", "tw", "cn" }
local function getRegion()
  local id = GetCurrentRegion and GetCurrentRegion()
  return id and REGIONS[id] or nil
end

-- Runs one piece of character info protected: if the game refuses something (a secret value, a
-- function that isn't ready), only that field is left out instead of losing the whole event.
local function safe(fn, ...)
  if type(fn) ~= "function" then return nil end
  local ok, a, b, c, d = pcall(fn, ...)
  if ok then return a, b, c, d end
  ns.lastInfoError = a -- for /wct debug
  return nil
end

-- Everything we show about the character, both in posts and in the companion app. forEvent: for
-- ns.record, which leaves out the saved snapshot's extras (stats, talent picks and export).
-- A moment's talents, kept for a few seconds: a boss kill and the loot off it record several
-- moments within seconds, and reading the talents walks the whole tree (Forever: every node).
-- Talents can't change in between without TRAIT_CONFIG_UPDATED, CHARACTER_POINTS_CHANGED or
-- PLAYER_SPECIALIZATION_CHANGED, which forget them (ns.talentsChanged).
local EVENT_TALENTS_KEEP = 10
local eventTalents
function ns.talentsChanged() eventTalents = nil end
local function talentsForEvent()
  local now, guid = (GetTime and GetTime()) or time(), UnitGUID("player")
  local c = eventTalents
  if c and c.guid == guid and now >= c.at and now - c.at < EVENT_TALENTS_KEEP then return c.talents, c.spec, nil, c.calc end
  local talents, spec, _, calc = safe(ns.getTalents, true)
  eventTalents = { at = now, guid = guid, talents = talents, spec = spec, calc = calc }
  return talents, spec, nil, calc
end

function ns.characterInfo(forEvent)
  local className, classFile = safe(UnitClass, "player")
  local raceName, raceFile = safe(UnitRace, "player")
  local sex = safe(UnitSex, "player") -- 2 = male, 3 = female
  local talents, spec, picks, calc
  if forEvent then talents, spec, picks, calc = talentsForEvent() else talents, spec, picks, calc = safe(ns.getTalents, forEvent) end
  local info = {
    guid = UnitGUID("player"),
    char = safe(UnitName, "player"),
    surname = safe(getSurname),
    realm = safe(ns.currentRealm, true),
    region = safe(getRegion),
    level = safe(UnitLevel, "player"),
    zone = safe(getZone),
    zoneType = safe(getZoneType),
    professions = safe(ns.professionText),
    recipes = not forEvent and safe(ns.ownRecipeText) or nil, -- saved file and friends only (Recipes.lua)
    reputations = not forEvent and safe(ns.reputationText) or nil, -- saved file only (Reputation.lua)
    talents = talents,
    talentPicks = picks, -- Forever: "spellID~rank~maxRank~tree,..." (saved file only, too long for the grid)
    talentExport = not forEvent and safe(getTalentExport) or nil, -- saved file and check-in only
    talentCalc = calc, -- Forever: Wowhead talent calculator code (short, goes live too)
    stats = not forEvent and safe(getStats) or nil, -- saved file only
    spec = spec,
    role = safe(getRole),
    ilvl = safe(getItemLevel),
    class = className,
    classFile = classFile,
    race = raceName,
    raceFile = raceFile,
    faction = safe(UnitFactionGroup, "player"), -- "Alliance", "Horde", or "Neutral" (a Pandaren before picking)
    sex =(sex == 3) and "female" or "male",
    hardcore = safe(ns.isHardcore) or nil,
    ruleset = safe(getRuleset),
    money = safe(GetMoney), -- copper
    crests = safe(getCrests),
    keystone = safe(getKeystone),
    mplusScore = safe(getMplusScore),
    pvpRatings = safe(getPvpRatings),
    guild = safe(getGuild),
    -- For the app's time-to-max estimate (saved file only).
    xp = num(safe(UnitXP, "player")),
    xpMax = num(safe(UnitXPMax, "player")),
    maxLevel = num(safe(GetMaxPlayerLevel)) or num(MAX_PLAYER_LEVEL),
  }
  -- Secret values can't be saved or sent (and doing anything with them is an error), so none stay.
  if issecretvalue then
    for k, v in pairs(info) do
      if issecretvalue(v) then info[k] = nil end
    end
  end
  return info
end

-- Keeps one up-to-date entry per character in WoWCharacterTrackerDB.chars.
-- Right after login and during logout the game can report no gear, spec or professions yet.
-- Values that come back empty keep what was saved before instead of wiping it.
-- (Ratings read as none until the game has answered RequestRatedInfo, so they keep the last known
-- values too. Money has its own rule below.)
local KEEP_IF_EMPTY = { "ilvl", "spec", "role", "talents", "talentPicks", "talentExport", "talentCalc", "stats", "professions", "recipes", "reputations", "zone", "played", "crests", "mplusScore", "pvpRatings" }

-- atLogout: true from the logout (a ticker passes itself, so only true counts), where 0 money isn't real.
function ns.saveSnapshot(atLogout)
  ns.doing("snapshot")
  local guid = UnitGUID("player")
  if not guid then return end
  local info = ns.characterInfo()
  info.played = ns.playedNow()
  info.levelTime = ns.levelTimeNow()
  info.lastSeen = time()
  local old = WoWCharacterTrackerDB.chars[guid]
  if old then
    -- Talents that can't be read right now (game not ready, logout) keep the old text.
    for _, k in ipairs(KEEP_IF_EMPTY) do
      local v = info[k]
      if v == nil or v == "" or v == 0 or v == "an unknown place" or v == "Unknown" then info[k] = old[k] end
    end
    -- Money: 0 is real (all spent) except at logout, where the game reports 0 for everyone.
    if info.money == nil or (info.money == 0 and atLogout == true) then info.money = old.money end
    -- Guild: "" means no guild (keep that), nil means not known yet.
    if info.guild == nil then info.guild = old.guild end
    -- Level: during logout the game can also report level 1 with that 0 of 0 bar. Levels never go down.
    if old.level and (info.level == nil or (info.level < old.level and (info.xpMax or 0) == 0)) then info.level = old.level end
    -- XP: during logout the game reports 0 of 0, so keep the last known bar, but only one from this
    -- level (0 XP with a real bar is a fresh level and stays).
    if (info.xpMax or 0) == 0 and old.level == info.level then info.xp, info.xpMax = old.xp, old.xpMax end
  end
  -- Dual spec (saved file only). A build that can't be read right now (logout) keeps the saved one,
  -- unless that is the build now active (a swap).
  local okSpec, configs, otherSpec = pcall(ns.dualSpec, old and old.specConfigs)
  info.specConfigs = okSpec and configs or (old and old.specConfigs)
  if okSpec and otherSpec then
    info.otherSpec = otherSpec
  elseif old and old.otherSpec and old.otherSpec.talentCalc ~= info.talentCalc then
    info.otherSpec = old.otherSpec
  end
  -- A saved "spec" that is the class, or a role, means nothing on Forever (it has no specs).
  if info.spec == info.class then info.spec = nil end
  if not ns.IS_RETAIL then info.role = nil end
  WoWCharacterTrackerDB.chars[guid] = info
  if atLogout ~= true then ns.todaySnapshot(info) end -- (at logout the money can read 0)
  -- The XP each level needs on this client, so the app can estimate time to max level.
  if info.level and info.xpMax and info.xpMax > 0 and WoWCharacterTrackerDB.xpTable then
    WoWCharacterTrackerDB.xpTable[info.level] = info.xpMax
  end
end

-- Gold and currency change all the time (every loot, vendor and repair), so they update only those
-- fields of the saved character instead of rebuilding it. Before the first full snapshot, that's it.
function ns.saveMoney()
  local guid = UnitGUID("player")
  local saved = guid and WoWCharacterTrackerDB.chars[guid]
  if not saved then return ns.saveSnapshot() end
  local money = num(safe(GetMoney))
  if money then
    saved.money = money
    ns.todaySnapshot({ guid = guid, money = money })
  end
  local crests = safe(getCrests)
  if crests then saved.crests = crests end
  saved.lastSeen = time()
end
