-- A guild's shared Discord setup, handed over in the game (the Sharing tab's Guild view). The leader's
-- app writes what they offer into Settings.lua (`offers`). A member who opens the view asks the guild
-- (hidden addon messages, nothing in chat), sees who offers what, and clicks Ask to join. The code has
-- the webhook's link in it, so it's never sent to the guild: only to who asked, as a hidden whisper.
-- It waits in the saved file, and the app shows what it does before anything is joined.
local ADDON, ns = ...

local setup = {}
ns.guildSetup = setup

setup.PREFIX = "WCTG"
local PROTOCOL = 1
local CHUNK = 220          -- code letters per message (255 with what goes before them)
local MAX_PARTS = 40
local MAX_OFFERS = 4       -- shown at once
local MAX_QUEUE = 200
local SPACING, RETRY, MAX_TRIES = 0.3, 5, 6
local OFFLINE = 12         -- the game's answer when who it's for has logged out: no use trying again
local LOOK_EVERY = 30      -- seconds between two questions to the guild from here
local LOOK_WAIT = 20       -- after that long without an answer, nobody offers one
local ANSWER_EVERY = 15    -- seconds between two answers to the guild from here
local ASK_WAIT = 40        -- how long an asked code may take
local GIVE_EVERY = 30      -- seconds between two sends of one code to the same player; under ASK_WAIT, so asking again works

if C_ChatInfo and C_ChatInfo.RegisterAddonMessagePrefix then
  pcall(C_ChatInfo.RegisterAddonMessagePrefix, setup.PREFIX)
end

-- What this session's offers go by, so an ask is meant for one player: ours, and another's of the same group.
local token = string.format("%06d", math.random(0, 999999))

local offers = {}   -- [token] = { token, id, name, from, at }: what others offer
local asked         -- { token, from, name, at, parts, got, total }: the code on its way
local problem       -- why the last ask came to nothing
local lookedAt, answeredAt, answering
local gave, gaveNames = {}, {} -- [player] = true, [player#offer] = when they got its code; and their names in order

local function myGuild()
  if not (IsInGuild and IsInGuild()) then return nil end
  local name = GetGuildInfo and ns.plain(GetGuildInfo("player"))
  return type(name) == "string" and name ~= "" and name or nil
end

setup.myGuild = myGuild

local function changed() if setup.onChange then setup.onChange() end end

-- "Aria-Firemaw" -> "Aria"
local function short(name) return (name:gsub("%-.*$", "")) end

-- One name can come with the realm in one message and without it in another.
local function samePlayer(a, b)
  if a:find("-", 1, true) and b:find("-", 1, true) then return a == b end
  return short(a) == short(b)
end
setup.short, setup.samePlayer = short, samePlayer

-- What I offer the guild I'm in now: the app wrote it for that guild only.
function setup.mine()
  local guild, list = myGuild(), {}
  if not guild then return list end
  for _, o in ipairs(ns.setting("offers") or {}) do
    if type(o) == "table" and o.guild == guild and type(o.code) == "string" then list[#list + 1] = o end
  end
  return list
end

-- Sending ------------------------------------------------------------------------------------------

local queue, waiting = {}, false -- { text, channel, to, tries }

local function flush()
  if waiting or #queue == 0 then return end
  local wait = RETRY
  local item = queue[1]
  if not ns.chatLocked() and not (IsEncounterInProgress and IsEncounterInProgress()) then
    local ok, result = pcall(C_ChatInfo.SendAddonMessage, setup.PREFIX, item.text, item.channel, item.to)
    if ok and (result == nil or result == true or result == 0) then
      table.remove(queue, 1)
      wait = SPACING
    else
      item.tries = item.tries + 1
      if item.tries >= MAX_TRIES or result == OFFLINE then table.remove(queue, 1) end
    end
  end
  if #queue == 0 then return end
  waiting = true
  C_Timer.After(wait, function()
    waiting = false
    flush()
  end)
end

local function send(kind, body, to)
  if not (C_ChatInfo and C_ChatInfo.SendAddonMessage) or #queue >= MAX_QUEUE then return end
  queue[#queue + 1] = { text = PROTOCOL .. ":" .. kind .. ":" .. body, channel = to and "WHISPER" or "GUILD", to = to, tries = 0 }
  flush()
end
setup.send = send -- GuildPosts.lua's messages go the same way

-- Looking and asking -------------------------------------------------------------------------------

-- Asks the guild who offers a setup. Only when the view is open, and not again and again.
function setup.look()
  if not myGuild() or (lookedAt and GetTime() - lookedAt < LOOK_EVERY) then return end
  lookedAt = GetTime()
  offers = {}
  send("LOOK", "")
  C_Timer.After(LOOK_WAIT + 1, changed)
  changed()
end

-- "looking", "none" or "found".
function setup.state()
  if next(offers) then return "found" end
  return lookedAt and GetTime() - lookedAt <= LOOK_WAIT and "looking" or "none"
end

-- What others offer, by name.
function setup.offers()
  local list = {}
  for _, o in pairs(offers) do list[#list + 1] = o end
  table.sort(list, function(x, y)
    if x.name ~= y.name then return x.name < y.name end
    return x.token < y.token
  end)
  return list
end

-- Whether the app already has this group (joined, or your own).
function setup.joined(id)
  local groups = ns.setting("groups")
  return type(groups) == "table" and groups[id] == true
end

function setup.ask(o)
  if asked or not myGuild() then return end
  problem = nil
  local mine = { token = o.token, from = o.from, name = o.name, at = GetTime(), parts = {}, got = 0 }
  asked = mine
  send("ASK", o.token)
  C_Timer.After(ASK_WAIT, function()
    if asked ~= mine then return end
    asked = nil
    problem = short(mine.from) .. " didn't answer. They may be offline or in a fight. Try again later."
    changed()
  end)
  changed()
end

function setup.asking() return asked end
function setup.problem() return problem end

-- The code that waits for the app: { code, name, from, guild, at }, or nil.
function setup.waiting() return WoWCharacterTrackerDB and WoWCharacterTrackerDB.groupCode end

-- Who got my setup this session, "Aria, Bram".
function setup.gaveTo() return table.concat(gaveNames, ", ") end

-- At login: a code the app has shown (joined or not) goes, so the link doesn't stay in the saved file.
function setup.forgetHandled()
  local w = setup.waiting()
  if w and (type(w) ~= "table" or (tonumber(w.at) or 0) <= (tonumber(ns.setting("groupCodeAt")) or 0)) then
    WoWCharacterTrackerDB.groupCode = nil
  end
end

-- Receiving ----------------------------------------------------------------------------------------

local on = {}
setup.on = on

-- Answers go to the whole guild, so one is enough for everyone who looked in the meantime.
function on.LOOK(channel)
  if channel ~= "GUILD" or answering or #setup.mine() == 0 then return end
  answering = true
  local wait = 0.5 + math.random() * 2
  if answeredAt then wait = math.max(wait, answeredAt + ANSWER_EVERY - GetTime()) end
  C_Timer.After(wait, function()
    answering, answeredAt = false, GetTime()
    for i, o in ipairs(setup.mine()) do
      if i > MAX_OFFERS then break end
      send("OFFER", string.format("%s%d:%s:%s", token, i, o.id, ns.cutLetters(o.name, 40)))
    end
  end)
end

function on.OFFER(channel, from, body)
  local tok, id, name = body:match("^(%d+):(%w+):(.+)$")
  if channel ~= "GUILD" or not tok or tok:sub(1, 6) == token then return end
  local count = 0
  for _ in pairs(offers) do count = count + 1 end
  if not offers[tok] and count >= MAX_OFFERS then return end
  name = ns.cutLetters(name:gsub("[|%c]", ""), 40)
  offers[tok] = { token = tok, id = id, name = name, from = from, at = GetTime() }
  changed()
end

-- On the guild's channel, which only guild members can use: that's the check on who gets the link.
function on.ASK(channel, from, body)
  local index = channel == "GUILD" and body:sub(1, 6) == token and tonumber(body:sub(7))
  local o = index and setup.mine()[index]
  local key = from .. "#" .. tostring(index)
  if not o or (gave[key] and GetTime() - gave[key] < GIVE_EVERY) then return end
  local total = math.ceil(#o.code / CHUNK)
  if total > MAX_PARTS or #queue + total > MAX_QUEUE then return end
  if not gave[from] then gaveNames[#gaveNames + 1] = short(from) end
  gave[from], gave[key] = true, GetTime()
  for part = 1, total do
    send("CODE", string.format("%s:%d:%d:%s", body, part, total, o.code:sub((part - 1) * CHUNK + 1, part * CHUNK)), from)
  end
  changed()
end

-- Only the code that was asked for, from who was asked.
function on.CODE(channel, from, body)
  local tok, part, total, chunk = body:match("^(%d+):(%d+):(%d+):([%w%+/=:]+)$")
  part, total = tonumber(part), tonumber(total)
  if channel ~= "WHISPER" or not asked or tok ~= asked.token or not samePlayer(from, asked.from) then return end
  if total < 1 or total > MAX_PARTS or part < 1 or part > total or (asked.total and asked.total ~= total) then return end
  asked.total = total
  if not asked.parts[part] then
    asked.parts[part] = chunk
    asked.got = asked.got + 1
  end
  if asked.got < total then return end
  local code = table.concat(asked.parts)
  if code:sub(1, 6) == "WCTG1:" then
    WoWCharacterTrackerDB.groupCode = { code = code, name = asked.name, from = short(asked.from), guild = myGuild(),
      at = math.max(time(), (tonumber(ns.setting("groupCodeAt")) or 0) + 1) }
  else
    problem = "What " .. short(asked.from) .. " sent wasn't a group's setup."
  end
  asked = nil
  changed()
end

-- CHAT_MSG_ADDON. Another player's message can't make our code throw.
function setup.receive(prefix, text, channel, sender)
  prefix, text, channel, sender = ns.plain(prefix), ns.plain(text), ns.plain(channel), ns.plain(sender)
  if prefix ~= setup.PREFIX or type(text) ~= "string" or type(sender) ~= "string" then return end
  local protocol, kind, body = text:match("^(%d+):(%u+):(.*)$")
  if tonumber(protocol) ~= PROTOCOL or not on[kind] then return end
  local ok, err = pcall(on[kind], channel, sender, body)
  if not ok then ns.lastCommsError = tostring(err) end
end
