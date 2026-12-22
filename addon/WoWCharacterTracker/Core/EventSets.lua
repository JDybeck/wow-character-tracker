-- A smaller saved file: who a moment is about (name, realm, class, guild...) and their build (talents and
-- professions) are the same for hundreds of moments, so the saved file has each of those once, in
-- WoWCharacterTrackerDB.eventSets, and each event says which one it goes by (whoSet, buildSet).
-- In game nothing notices: e.char and the others read through to the set. (pairs(e) doesn't: only an
-- event of this session has all its own fields.) Only when the app says it reads this
-- (Settings.lua readsEventSets); otherwise, or after /wct savefull, events are saved whole.
-- No game calls, so the app's tests load it.
local ADDON, ns = ...

local SETS = {
  whoSet = { "guid", "char", "surname", "realm", "region", "class", "classFile", "race", "raceFile", "sex", "faction",
    "hardcore", "ruleset", "guild", "spec" },
  buildSet = { "talents", "talentCalc", "professions" },
}

-- At load, before anything reads the events.
function ns.linkEvents(db)
  local sets = db.eventSets
  if type(sets) ~= "table" or type(db.events) ~= "table" then return end
  local links = {} -- one metatable per pair of sets
  for _, e in ipairs(db.events) do
    if type(e) == "table" and (e.whoSet or e.buildSet) then
      local key = tostring(e.whoSet) .. ":" .. tostring(e.buildSet)
      if not links[key] then
        local all = {}
        for name in pairs(SETS) do
          local set = type(sets[name]) == "table" and sets[name][e[name]]
          for k, v in pairs(type(set) == "table" and set or {}) do all[k] = v end
        end
        links[key] = { __index = all }
      end
      setmetatable(e, links[key])
    end
  end
end

-- What these fields hold, as one text, so equal sets are found.
local function keyOf(e, fields)
  local out = {}
  for i, k in ipairs(fields) do out[i] = type(e[k]) .. tostring(e[k]) end
  return table.concat(out, "\001")
end

-- At logout, last: the sets are made anew from the events that are left (use), or every event gets
-- its own fields back (not use).
function ns.packEvents(db, use)
  if type(db.events) ~= "table" then return end
  local sets, known = {}, {}
  for name in pairs(SETS) do sets[name], known[name] = {}, {} end
  for _, e in ipairs(db.events) do
    if type(e) == "table" then
      for name, fields in pairs(SETS) do
        if not use then
          for _, k in ipairs(fields) do e[k] = e[k] end -- from the set to its own
          e[name] = nil
        else
          local key = keyOf(e, fields)
          local n = known[name][key]
          if not n then
            local set = {}
            for _, k in ipairs(fields) do set[k] = e[k] end
            n = #sets[name] + 1
            sets[name][n], known[name][key] = set, n
          end
          for _, k in ipairs(fields) do e[k] = nil end
          e[name] = n
        end
      end
      if use then
        -- Only for what still reads events this late.
        local who, build = sets.whoSet[e.whoSet], sets.buildSet[e.buildSet]
        setmetatable(e, { __index = function(_, k) if who[k] ~= nil then return who[k] end return build[k] end })
      end
    end
  end
  db.eventSets = use and #db.events > 0 and sets or nil
end
