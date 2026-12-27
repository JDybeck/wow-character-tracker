-- Moments of guild members without the app, posted to the guild's Discord by a guild member who has it
-- (hidden addon messages, GuildSetup.lua's). Both sides turn it on: the member in the Sharing tab's Guild
-- view, the helper in the app (Settings.lua `helps`). No screenshot goes along, and never the webhook.
--
-- Never posted twice, so a lost post is preferred to a double one:
--  1. The member asks the guild who can help (NEED). Helpers answer (HELP), and the first one is written on
--     the moment (e.relay) before anything is sent. From then on it goes to that helper or to nobody.
--  2. The helper keeps each moment by its id once (WoWCharacterTrackerDB.guildPosts), and the app
--     remembers the ids it posted.
--  3. The member's own app, should they get it later, skips every moment with e.relay on it.
--  4. After a crash the saved file is from before some helpers were written down. What still waited in it is
--     given up then (checked against the game's own played time).
-- e.relay: "wait" (no helper yet), the helper's id, or "none" (given up). e.relayDone: the helper has it.
local ADDON, ns = ...

local posts = {}
ns.guildPosts = posts
local setup = ns.guildSetup

local CHUNK = 200            -- bytes of a moment per message
local MAX_PARTS = 20
local MAX_BYTES = CHUNK * MAX_PARTS - 200 -- letters aren't split, so parts can be a little short
local ROUND = 10             -- moments per round
local NEED_EVERY, NEED_MOST = 60, 900 -- seconds between two rounds; doubles while nobody answers
local NEED_IDS = 10          -- helpers asked for by id in one round
local MAX_TRIES = 5          -- sends of one moment per session
local SETTLE = 150           -- seconds after login before moments from the saved file may go
local PLAYED_SLACK = 120     -- a loading screen's worth; less than SETTLE, or rule 4 leaks
local MEMBER_KEEP, HELPER_KEEP = 7 * 86400, 14 * 86400 -- the helper remembers longer than the member tries
local MAX_KEPT, MAX_PER_DAY = 300, 60

-- What a post can show. Numbers and switches are read back as such, the rest is text.
local FIELDS = { "id", "kind", "guid", "char", "surname", "realm", "region", "level", "at", "class", "classFile", "race",
  "raceFile", "sex", "faction", "hardcore", "ruleset", "spec", "role", "ilvl", "zone", "zoneType", "professions", "maxLevel", "seconds", "played",
  "boss", "midBoss", "raid", "instance", "groupSize", "item", "itemId", "quality", "boe", "mat", "mount", "spellId", "bought",
  "killer", "pvp", "gold", "opponent", "opponentInfo", "fled", "profession", "rating", "step", "bracket",
  "achievement", "achievementId", "reputation", "factionId", "renown", "sell", "quest", "bag", "extras", "extraIds",
  "keyLevel", "upgrades", "cleared", "bosses", "group", "drops" } -- the long ones last: they go first when it's too long
local NUMBER, SWITCH, KNOWN, KINDS = {}, {}, {}, {}
for _, k in ipairs({ "level", "at", "ilvl", "seconds", "played", "groupSize", "itemId", "quality", "spellId", "gold", "rating",
  "step", "achievementId", "factionId", "renown", "sell", "keyLevel", "upgrades" }) do NUMBER[k] = true end
for _, k in ipairs({ "hardcore", "maxLevel", "midBoss", "raid", "boe", "mat", "bought", "fled", "cleared", "pvp" }) do SWITCH[k] = true end
for _, k in ipairs(FIELDS) do KNOWN[k] = true end
for _, k in ipairs({ "level", "loot", "mount", "boss", "run", "keyrun", "death", "died", "duel", "makgora", "bg", "profession",
  "achievement", "reputation", "weekly", "mplus", "pvp" }) do KINDS[k] = true end

local function db() return WoWCharacterTrackerDB or {} end
local function changed() if setup.onChange then setup.onChange() end end

-- One moment as text ------------------------------------------------------------------------------

-- "key=value;key=value", `\` and `;` escaped. No | (WoW's escape character) and no control characters.
local function encode(e)
  local out, size = {}, 0
  for _, k in ipairs(FIELDS) do
    local v = e[k]
    if v ~= nil and v ~= false and v ~= "" then
      v = tostring(v):gsub("[|%c]", ""):gsub("\\", "\\\\"):gsub(";", "\\s")
      local part = k .. "=" .. v
      if size + #part + 1 <= MAX_BYTES then
        out[#out + 1] = part
        size = size + #part + 1
      end
    end
  end
  return table.concat(out, ";")
end

-- nil when it isn't a moment that can be posted.
local function decode(text)
  local e = {}
  for part in text:gmatch("[^;]+") do
    local k, v = part:match("^(%a+)=(.*)$")
    if k and KNOWN[k] then
      v = v:gsub("[|%c]", ""):gsub("\\(.)", function(c) return c == "s" and ";" or c end)
      if NUMBER[k] then
        v = tonumber(v)
        if v and v - v == 0 then e[k] = v end -- not NaN or infinite
      elseif SWITCH[k] then e[k] = v == "true" or nil
      else e[k] = v end
    end
  end
  if not (KINDS[e.kind] and e.at and type(e.guid) == "string" and e.guid:find("^Player%-") and type(e.char) == "string") then return nil end
  if type(e.id) ~= "string" or e.id:sub(1, #e.guid + 1) ~= e.guid .. ":" then return nil end
  return e
end

-- Parts of at most CHUNK bytes, never cut inside a letter.
local function split(text)
  local parts, from = {}, 1
  while from <= #text do
    local to = math.min(from + CHUNK - 1, #text)
    while to < #text and to > from do
      local after = text:byte(to + 1)
      if after < 0x80 or after > 0xBF then break end
      to = to - 1
    end
    parts[#parts + 1] = text:sub(from, to)
    from = to + 1
  end
  return parts
end

-- The member ----------------------------------------------------------------------------------------

-- Ticked for the guild I'm in now: another guild gets a new question.
function posts.on()
  local guild, on = setup.myGuild(), db().guildPostsOn
  return guild ~= nil and type(on) == "table" and on[guild] == true and not ns.hasApp()
end

local token = string.format("%06d", math.random(0, 999999)) -- what answers to me go by
local pending = {}        -- this character's moments without relayDone, oldest first
local fresh, sentRound = {}, {} -- [e] = recorded since login; [e] = the round it was last sent in
local tries, sent, seq = {}, {}, 0 -- [e.id] = sends; [number] = { e, to }
local asking, needAt, wait = false, nil, NEED_EVERY
local timerAt
local settled = false     -- moments from the saved file may go (rule 4)
local lastHelper

local function dueNow()
  local list, guild = {}, setup.myGuild()
  local count = {} -- by helper, so the ones for a helper who is away don't hold up the rest
  for _, e in ipairs(pending) do
    if not e.relayDone and e.relay ~= "none" and (e.relay ~= "wait" or fresh[e] or settled) and (tries[e.id] or 0) < MAX_TRIES
      and time() - e.at < MEMBER_KEEP and (e.guild == nil or e.guild == guild) and (count[e.relay] or 0) < ROUND then
      count[e.relay] = (count[e.relay] or 0) + 1
      list[#list + 1] = e
    end
  end
  return list
end

local round
local function schedule(delay)
  local at = GetTime() + delay
  if timerAt and timerAt <= at then return end
  timerAt = at
  C_Timer.After(delay, function()
    if timerAt ~= at then return end
    timerAt = nil
    round()
  end)
end

-- Asks who can help with what waits: "-" anyone, or the ids of the helpers that have some already.
function round()
  if not posts.on() then return end
  local due = dueNow()
  if #due == 0 then return end
  if needAt and GetTime() - needAt < NEED_EVERY then return schedule(needAt + NEED_EVERY - GetTime()) end
  local ids, seen = {}, {}
  for _, e in ipairs(due) do
    if e.relay == "wait" and not seen["-"] then seen["-"], ids[1] = true, "-" end
  end
  for _, e in ipairs(due) do
    local id = e.relay
    if id ~= "wait" and not seen[id] and #ids < NEED_IDS then seen[id], ids[#ids + 1] = true, id end
  end
  asking, needAt = true, GetTime()
  setup.send("NEED", token .. ":" .. table.concat(ids, ","))
  schedule(wait)
  wait = math.min(wait * 2, NEED_MOST) -- back to NEED_EVERY when someone answers
end

local function hand(e, to)
  local parts = split(encode(e))
  if #parts > MAX_PARTS then e.relay = "none" return end
  seq = seq + 1
  tries[e.id] = (tries[e.id] or 0) + 1
  sent[seq] = { e = e, to = to }
  for i, part in ipairs(parts) do setup.send("POST", string.format("%s%d:%d:%d:%s", token, seq, i, #parts, part), to) end
end

-- A helper answered, on the guild's channel. What has no helper yet gets this one for good.
function setup.on.HELP(channel, from, body)
  local tok, id = body:match("^(%d+):(%w+)$")
  if channel ~= "GUILD" or tok ~= token or not asking or id == "none" or id == "wait" or not posts.on() then return end
  wait = NEED_EVERY
  if timerAt and timerAt > GetTime() + NEED_EVERY then timerAt = nil schedule(NEED_EVERY) end
  for _, e in ipairs(dueNow()) do
    if e.relay == "wait" then e.relay = id end -- before anything is sent
    if e.relay == id and sentRound[e] ~= needAt then
      sentRound[e] = needAt
      hand(e, from)
    end
  end
  changed()
end

function setup.on.GOT(channel, from, body)
  local mine, n = body:match("^(%d%d%d%d%d%d)(%d+)$")
  local s = mine == token and sent[tonumber(n)]
  if channel ~= "WHISPER" or not s or not setup.samePlayer(from, s.to) then return end
  s.e.relayDone = true
  sent[tonumber(n)] = nil
  lastHelper = setup.short(from)
  for i = #pending, 1, -1 do
    if pending[i].relayDone then table.remove(pending, i) end
  end
  if #pending > 0 then schedule(5) end -- round() keeps its own distance
  changed()
end

-- Every recorded moment (ns.addEvent), after the incognito check there.
function posts.moment(e)
  if not posts.on() or not KINDS[e.kind] or e.lost or (e.midBoss and not e.raid) or type(e.id) ~= "string" then return end
  e.relay, fresh[e] = "wait", true
  pending[#pending + 1] = e
  schedule(5) -- a kill and its loot in one round
end

function posts.set(on)
  local guild = setup.myGuild()
  if not guild then return end
  local d = db()
  d.guildPostsOn = d.guildPostsOn or {}
  d.guildPostsOn[guild] = on or nil
  if not on then -- what has a helper keeps its mark, so nothing else posts it
    for _, e in ipairs(pending) do
      if e.relay == "wait" then e.relay = "none" end
    end
    pending = {}
  end
  changed()
end

function posts.waiting()
  local n = 0
  for _, e in ipairs(pending) do
    if e.relay ~= "none" and time() - e.at < MEMBER_KEEP then n = n + 1 end
  end
  return n
end
function posts.lastHelper() return lastHelper end

-- At login, before Events.lua's onLogin uses up logoutPlayed.
local savedPlayed, loginAt
local decided = false -- whether the saved file is known to be the latest, or taken not to be

local function giveUpWaiting()
  for i = #pending, 1, -1 do
    if pending[i].relay == "wait" and not fresh[pending[i]] then
      pending[i].relay = "none"
      table.remove(pending, i)
    end
  end
end

function posts.start()
  local d, guid = db(), UnitGUID("player")
  savedPlayed, loginAt = d.logoutPlayed and d.logoutPlayed[guid], GetTime()
  for _, e in ipairs(d.events or {}) do
    if type(e) == "table" and e.relay then
      if e.relay == "wait" and (ns.hasApp() or time() - e.at >= MEMBER_KEEP) then
        e.relay = "none"
      elseif e.guid == guid and e.relay ~= "none" and not e.relayDone and not ns.hasApp() then
        pending[#pending + 1] = e
      end
    end
  end
  if #pending > 0 then
    schedule(30) -- the guild's name can take a while
    -- Some clients (Forever) may not answer the addon's /played: then nothing shows there was no crash.
    C_Timer.After(SETTLE + 30, function()
      if decided then return end
      decided = true
      giveUpWaiting()
      changed()
    end)
  end
  -- The helper's side: what's old enough that nobody sends it again.
  local kept = {}
  for _, e in ipairs(type(d.guildPosts) == "table" and d.guildPosts or {}) do
    if type(e) == "table" and time() - (e.got or 0) < HELPER_KEEP then kept[#kept + 1] = e end
  end
  d.guildPosts = #kept > 0 and kept or nil
end

-- The first loading screen. After a /reload the saved file is from just now, so there's nothing to check.
function posts.entered(reloading)
  if decided or not reloading then return end
  decided, settled = true, true
end

-- The game's own played time. Much more than what was saved at the last logout: the game was closed
-- without saving, and what waits here may have been handed over since.
function posts.played(total)
  if decided or not loginAt then return end
  decided = true
  if not savedPlayed or total - savedPlayed > PLAYED_SLACK + (GetTime() - loginAt) then return giveUpWaiting() end
  C_Timer.After(math.max(0, loginAt + SETTLE - GetTime()), function()
    settled = true
    if #dueNow() > 0 then schedule(5) end
  end)
end

-- The helper ----------------------------------------------------------------------------------------

local heard = {}      -- [name] = heard on the guild's channel this session: a member
local answers = {}    -- [token] = "any" while an answer to anyone's call waits
local partial = {}    -- [name] = { key, parts, got }

-- What the app posts for this guild's members (its `helps`: { [moment] = true }), while I'm in it.
local function takes()
  local guild, helps = setup.myGuild(), ns.setting("helps")
  local list = guild and type(helps) == "table" and helps[guild]
  return type(list) == "table" and ns.hasApp() and list or nil
end
function posts.helping() return takes() ~= nil end

-- The group's moment it counts as (the app's GuildPosts.KeyOf).
local function keyOf(e)
  if e.kind == "level" then return e.maxLevel and "maxlevel" or "level" end
  if e.kind == "loot" then return (e.quality or 0) >= 4 and "epic" or "rare" end
  if e.kind == "run" and e.raid then return "boss" end
  if e.kind == "died" and e.pvp then return "pvpdied" end
  return e.kind
end

-- What this account goes by, on whichever character: a retry finds it again.
local function helperId()
  local d = db()
  if type(d.helperId) ~= "string" then d.helperId = string.format("h%06d%06d", math.random(0, 999999), math.random(0, 999999)) end
  return d.helperId
end

local function blocked(name) return db().guildPostsBlocked and db().guildPostsBlocked[setup.short(name)] == true end

-- No room for more from them: then no answer either, so another helper gets the moment.
local function full(from)
  local kept, today = db().guildPosts or {}, 0
  for _, had in ipairs(kept) do
    if had.from == setup.short(from) and time() - (had.got or 0) < 86400 then today = today + 1 end
  end
  return #kept >= MAX_KEPT or today >= MAX_PER_DAY
end

function setup.on.NEED(channel, from, body)
  local tok, ids = body:match("^(%d+):([%w,%-]+)$")
  if channel ~= "GUILD" or not tok or tok == token then return end
  if not posts.helping() or blocked(from) or answers[tok] then return end
  heard[from] = true
  if full(from) then return end
  local mine = ("," .. ids .. ","):find("," .. helperId() .. ",", 1, true) ~= nil
  if not mine and not ("," .. ids .. ","):find(",-,", 1, true) then return end
  answers[tok] = mine and "mine" or "any"
  C_Timer.After(mine and 0.2 or 0.5 + math.random() * 3, function()
    local still = answers[tok]
    answers[tok] = nil
    if still and posts.helping() then setup.send("HELP", tok .. ":" .. helperId()) end
  end)
end

-- Another helper was first: no need for a second answer.
local memberHelp = setup.on.HELP
function setup.on.HELP(channel, from, body)
  local tok = channel == "GUILD" and body:match("^(%d+):")
  if tok and answers[tok] == "any" then answers[tok] = nil end
  memberHelp(channel, from, body)
end

-- True when it's taken care of: kept for the app, or nothing the group posts.
local function keep(e, from)
  local d = db()
  -- Their own character, in this guild (the channel showed that), and not one of mine.
  if setup.short(from) ~= e.char and setup.short(from) ~= e.char .. " " .. (e.surname or "") then return false end
  if (d.chars and d.chars[e.guid]) or time() - e.at > HELPER_KEEP or e.at - time() > 3600 then return false end
  if not takes()[keyOf(e)] then return true end
  for _, had in ipairs(d.guildPosts or {}) do
    if had.id == e.id then return true end -- sent again, the answer got lost
  end
  if full(from) then return false end
  d.guildPosts = d.guildPosts or {}
  e.guild, e.from, e.got = setup.myGuild(), setup.short(from), time()
  d.guildPosts[#d.guildPosts + 1] = e
  return true
end

function setup.on.POST(channel, from, body)
  local key, part, total, chunk = body:match("^(%d+):(%d+):(%d+):(.+)$")
  part, total = tonumber(part), tonumber(total)
  if channel ~= "WHISPER" or not key or not posts.helping() or blocked(from) then return end
  local member
  for name in pairs(heard) do member = member or setup.samePlayer(name, from) and name end
  if not member or total < 1 or total > MAX_PARTS or part < 1 or part > total then return end
  local p = partial[member]
  if not p or p.key ~= key or p.total ~= total then -- one at a time, they come in order
    p = { key = key, total = total, parts = {}, got = 0 }
    partial[member] = p
  end
  if not p.parts[part] then p.parts[part], p.got = chunk, p.got + 1 end
  if p.got < total then return end
  partial[member] = nil
  local e = decode(table.concat(p.parts))
  if e and keep(e, member) then
    setup.send("GOT", key, member)
    changed()
  end
end

-- Who sent some lately, the blocked first and then the newest: { name, count, blocked }.
function posts.people()
  local list, byName = {}, {}
  local kept = db().guildPosts or {}
  for i = #kept, 1, -1 do
    local name = kept[i].from or "?"
    if not byName[name] then
      byName[name] = { name = name, count = 0, blocked = blocked(name) }
      list[#list + 1] = byName[name]
    end
    byName[name].count = byName[name].count + 1
  end
  for name in pairs(db().guildPostsBlocked or {}) do
    if not byName[name] then list[#list + 1] = { name = name, count = 0, blocked = true } end
  end
  for i, who in ipairs(list) do who.order = i end
  table.sort(list, function(x, y)
    if x.blocked ~= y.blocked then return x.blocked end
    return x.order < y.order
  end)
  return list
end

-- Blocked: nothing more is taken from them. What the app has read already may be posted.
function posts.block(name, on)
  local d = db()
  d.guildPostsBlocked = d.guildPostsBlocked or {}
  d.guildPostsBlocked[name] = on or nil
  changed()
end
