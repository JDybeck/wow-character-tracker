-- The live channel: events go to the app through a small data grid screenshot (see Core.lua's header).
local ADDON, ns = ...

-- Live channel ---------------------------------------------------------------

-- One-letter keys keep the grid small. The app has the same table (Payload.ShortKeys).
local SHORT = {
  id = "i", kind = "k", guid = "g", char = "n", realm = "r", level = "l", at = "a", zone = "z",
  professions = "p", talents = "t", spec = "s", role = "o", ilvl = "v", class = "c", classFile = "C",
  race = "e", raceFile = "E", sex = "x", hardcore = "h", ruleset = "u", seconds = "d", played = "y",
  boss = "b", instance = "I", item = "m", itemId = "M", quality = "q", gold = "G", killer = "K",
  mount = "w", bought = "B", shot = "S", group = "P", groupSize = "Z", money = "N", crests = "R",
  maxLevel = "X", guild = "U", surname = "L", opponent = "O", fled = "F", rating = "T", step = "H", bracket = "D", talentExport = "J", talentCalc = "Q", region = "A", lost = "Y", opponentInfo = "V", keystone = "W", zoneType = "f",
  mplusScore = "j", pvpRatings = "pr", faction = "fa", spellId = "sp", keyLevel = "kl", upgrades = "ku", profession = "pf", boe = "be", mat = "mt", askedKind = "ak", midBoss = "mb", run = "rn", bosses = "bs", drops = "dr", cleared = "cl", achievement = "an", achievementId = "ai", reputation = "rp", factionId = "fi", renown = "rr", quest = "qn", sell = "sv", bag = "sb", extras = "ex", extraIds = "ei", pvp = "pv", picture = "pc", crop = "cr", raid = "rd", -- single letters are used up, so new keys get two
}

-- Too long for the data grid; these only reach the app through the saved file. (The talent
-- code also rides along with the check-in after login, so the Wowhead link shows right away.)
local SAVED_ONLY = { talentPicks = true, talentExport = true, stats = true, xp = true, xpMax = true, recipes = true, reputations = true }

-- Left out: talentExport except on the check-in, and maxLevel unless it's true (a level-up that
-- reached max); elsewhere it holds the level cap (characterInfo), which the app must not read as that.
local function leftOut(k, v, kind)
  if k == "talentExport" then return kind ~= "snapshot" end
  if k == "maxLevel" then return v ~= true end
  return SAVED_ONLY[k]
end

-- "k=value;k=value": short keys, empty values left out, true as 1, and the id without the
-- character's GUID in front (it's in g already). Characters that would break it are %XX, line
-- breaks too (they separate the events of one grid).
local function encode(t)
  local parts = {}
  for k, v in pairs(t) do
    if type(v) ~= "table" and v ~= "" and v ~= false and not leftOut(k, v, t.kind) then
      if v == true then v = 1 end
      if k == "id" and t.guid and type(v) == "string" and v:sub(1, #t.guid) == t.guid then v = v:sub(#t.guid + 1) end
      if k == "sex" then v = (v == "female") and "f" or "m" end
      if k == "guid" and type(v) == "string" then v = v:gsub("^Player%-", "") end -- the app puts it back
      local s = tostring(v):gsub("[%%;=#|\n]", function(c) return string.format("%%%02X", c:byte()) end)
      table.insert(parts, (SHORT[k] or k) .. "=" .. s)
    end
  end
  table.sort(parts)
  return table.concat(parts, ";")
end

-- The grid: 160 cells across, 2 pixels each, black or white, saved as a high-quality JPEG (fast for the game to write; tested to read back cleanly). Row 0
-- and column 0 alternate white/black so the app can measure the cell size in the picture; the
-- other cells hold the bits (black = 1): a magic byte (0xC9: this layout, short keys, one event
-- per line), the payload length (2 bytes), the payload, and a 2-byte checksum. (0xC8 was one event
-- per grid, 0xC7 the older 128 x 5 px layout with long keys; the app still reads both.)
local GRID_COLS = 160
local CELL = 2
local MAGIC = 0xC9

-- The grid's bytes as one string; drawGrid reads the bits straight from it (a table of 0/1 per bit
-- was eight numbers per byte, for every event).
local function toBits(data)
  local sum = 0
  for i = 1, #data do sum = (sum + data:byte(i)) % 65536 end
  return string.char(MAGIC, math.floor(#data / 256), #data % 256) .. data .. string.char(math.floor(sum / 256), sum % 256)
end

-- Bit n (1-based, most significant first) of the bytes, 0 past the end.
local function bitAt(bytes, n)
  local b = bytes:byte(math.floor((n - 1) / 8) + 1)
  if not b then return 0 end
  return math.floor(b / 2 ^ (7 - (n - 1) % 8)) % 2
end

-- Which screen corner the grid sits in (Settings.lua gridCorner): row 0 and column 0 (the clock) are always
-- at that corner, so the grid is mirrored for the right and bottom corners. The label and the portrait sit
-- on the inner side. The app tries every corner.
local function corner()
  local c = ns.setting("gridCorner")
  if c == "TOPRIGHT" or c == "BOTTOMLEFT" or c == "BOTTOMRIGHT" then return c end
  return "TOPLEFT"
end

local grid, gridWhite, gridPortrait, gridLabel
-- Where the portrait goes, in screen pixels from the grid's corner, right of its 160 columns with
-- room for the label. The app cuts it out at this same spot (GridDecoder.CropPortrait), so it stays put.
local PORTRAIT_X, PORTRAIT_SIZE = 160 * 2 + 4 + 230 + 4, 64
local gridTextures = {}

-- A frame without a parent stays visible when the UI is hidden (Alt+Z). Its scale is set so one
-- unit is one screen pixel.
local function gridFrame()
  if grid then return grid end
  grid = CreateFrame("Frame", nil, nil)
  grid:SetFrameStrata("TOOLTIP")
  grid:SetFrameLevel(10000)
  grid:EnableMouse(false)
  grid:Hide()
  gridWhite = grid:CreateTexture(nil, "BACKGROUND")
  gridWhite:SetColorTexture(1, 1, 1, 1)
  gridWhite:SetAllPoints()

  -- A small label next to the grid so players know what the flicker in the corner is (Settings.lua
  -- gridLabel = false hides it). It sits beside the 160 columns with a gap, outside what the app reads.
  gridLabel = CreateFrame("Frame", nil, grid)
  gridLabel:SetSize(150, 16)
  local bg = gridLabel:CreateTexture(nil, "BACKGROUND")
  bg:SetColorTexture(0.05, 0.05, 0.08, 0.8)
  bg:SetAllPoints()
  local title = gridLabel:CreateFontString(nil, "OVERLAY")
  title:SetFont(STANDARD_TEXT_FONT or "Fonts\\FRIZQT__.TTF", 10, "")
  title:SetTextColor(1, 0.82, 0)
  title:SetPoint("CENTER")
  title:SetText("Character Tracker  /wct")

  -- The character's portrait (what the unit frame shows), at a fixed spot beside the grid, only in
  -- the check-in shot after login: the app cuts it out and uses it as the character's picture.
  -- (drawGrid places it, and the label, on the inner side of the corner in use.)
  local portraitFrame = CreateFrame("Frame", nil, grid)
  portraitFrame:SetSize(PORTRAIT_SIZE, PORTRAIT_SIZE)
  -- Black behind it: a portrait that didn't draw leaves a flat black spot, which the app takes as
  -- no picture (GridDecoder.CropPortrait), instead of whatever UI or world was behind the spot
  -- becoming the character's picture. The app cuts the corners off, so the black never shows.
  local backing = portraitFrame:CreateTexture(nil, "BACKGROUND")
  backing:SetColorTexture(0, 0, 0, 1)
  backing:SetAllPoints()
  gridPortrait = portraitFrame:CreateTexture(nil, "ARTWORK")
  gridPortrait:SetAllPoints()
  portraitFrame:Hide()
  gridPortrait.frame = portraitFrame
  return grid
end

local function showPortrait(on)
  if not gridPortrait then return end
  if on and SetPortraitTexture and pcall(SetPortraitTexture, gridPortrait, "player") then
    gridPortrait.frame:Show()
    return true
  end
  gridPortrait.frame:Hide()
  return false
end

local function pixelScale()
  local _, height = 0, 0
  if type(GetPhysicalScreenSize) == "function" then _, height = GetPhysicalScreenSize() end
  if not height or height <= 0 then height = 1080 end
  return 768 / height
end

-- The picture of the character the check-in shot carries, an In game setting (portraitStyle):
-- "round", the game's round portrait (gridPortrait); "clearhd" (No background, as big as the
-- Framing preview, ns.clearSize), see-through: the character drawn twice as a 3D model, on black above and on white below, inside a
-- magenta box, and the app works out the character alone from the two (GridDecoder, same numbers),
-- the box halfway down the screen's edge on the grid's side, away from the middle of the screen,
-- its models loaded unseen (alpha 0) and out of combat only; "none", no picture (the app shows the
-- armory's); "ask" until the player picks one in the box at login (PortraitChoice.lua), and no
-- picture meanwhile. Without the setting (an older app, a game without in-game portraits) it's
-- "round", as before.
-- "uhd" (Ultra HD) and "maxhd" (Max HD), opt-in and being tested, are the same picture with its
-- models scaled up (ns.pictureSize).
local CLEAR_SIZES = { clearhd = true, uhd = true, maxhd = true }
function ns.isClearStyle(style) return CLEAR_SIZES[style] == true end
-- The Framing preview's model, in its own units (PortraitChoice.lua).
ns.PREVIEW_MODEL = 166

-- What a model shows goes with both its frame's effective scale and its size in its own units (seen
-- in /wct picture: the camera's distance followed the model's scale, and with the same camera a
-- bigger frame showed more around the character). So the picture's models are the preview's very
-- size and effective scale (remembered when the preview shows, as the window can be scaled; the
-- UI's until then), which makes them as many pixels as the preview too.
function ns.rememberPreviewScale(model)
  local ok, scale = pcall(model.GetEffectiveScale, model)
  if ok and type(scale) == "number" and scale > 0 and type(WoWCharacterTrackerDB) == "table" then
    WoWCharacterTrackerDB.previewScale = scale
  end
end

local function previewScale()
  local saved = type(WoWCharacterTrackerDB) == "table" and tonumber(WoWCharacterTrackerDB.previewScale)
  if saved and saved > 0 then return saved end
  return UIParent and UIParent.GetEffectiveScale and UIParent:GetEffectiveScale() or 1
end

-- The picture's square in screen pixels (the app is told it with the crop).
function ns.clearSize()
  return math.floor(ns.PREVIEW_MODEL * previewScale() / pixelScale() + 0.5)
end

-- Ultra HD and Max HD (opt-in, being tested): the same framing at more pixels. The models keep the
-- preview's size in their own units (so the same view), only their scale goes up.
-- Ultra HD ("uhd"): stacked like No background, twice its pixels and at least UHD_PX, as long as the
-- two squares fit in UHD_FIT of the screen's height: 480 px at 1080p, 622 at 1440p.
-- Max HD ("maxhd"): the two squares side by side (ns.pictureWide), each as big as fits in UHD_FIT of
-- the screen's height and, both together with the gap between them, of its width: 625 px at 1080p, 834 at 1440p (16:9). The
-- most one screenshot can give, with a flash over most of the screen.
-- Both at most UHD_MAX (what the app reads), and never smaller than No background.
local UHD_PX, UHD_FIT, UHD_MAX = 512, 0.9, 2000
local function screenSize()
  local width, height = 0, 0
  if type(GetPhysicalScreenSize) == "function" then width, height = GetPhysicalScreenSize() end
  if not height or height <= 0 then height = 1080 end
  if not width or width <= 0 then width = math.floor(height * 16 / 9) end
  return width, height
end
ns.uhdSize = function()
  local _, height = screenSize()
  local base = ns.clearSize()
  local fit = math.floor((height * UHD_FIT - 3 * 4) / 2) -- 4 = CLEAR_PAD
  return math.max(base, math.min(math.max(UHD_PX, 2 * base), fit, UHD_MAX))
end
-- A model isn't cut off at its frame's sides: side by side, each one drew into the other's square
-- (seen in game 2026-12-18, the shoulder ~40% of the square past its edge, holes in the picture).
-- So the squares are WIDE_GAP of a square apart, the gap left empty (only the box's frame is magenta).
local WIDE_GAP = 0.75
function ns.wideGap(size) return math.floor(size * WIDE_GAP + 0.5) end
ns.maxhdSize = function()
  local width, height = screenSize()
  local fit = math.min(math.floor(height * UHD_FIT) - 2 * 4, math.floor((width * UHD_FIT - 2 * 4) / (2 + WIDE_GAP)))
  return math.max(ns.clearSize(), math.min(fit, UHD_MAX))
end
-- Side by side (black left, white right) instead of stacked.
function ns.pictureWide(style) return style == "maxhd" end

-- The picture's square in screen pixels for a style (No background: the preview's).
function ns.pictureSize(style)
  if style == "uhd" then return ns.uhdSize() end
  if style == "maxhd" then return ns.maxhdSize() end
  return ns.clearSize()
end

local CLEAR_PAD, CLEAR_WAIT = 4, 4 -- unseen while loading, so a slow load right after the loading screen can take its time
local CLEAR_SETTLE = 0.5 -- after the models say loaded, before the shot
-- A model still not loaded is loaded again this often (at most CLEAR_WAIT). Right after login the
-- first load often never said it was done: the shot waited the whole CLEAR_WAIT, fell back to the
-- round portrait and took the real one 15 s later, so the login picture came ~20 s in (shot log,
-- 2026-12-22: loaded 4.0-5.1 s with the retry right after). The preview loads again the same way.
local CLEAR_RELOAD = 0.75
local STILL_WAIT = 15 -- at most, for the character to stop moving before the shot
-- Frames on screen before the shot's. Since the models load with a pixel column on screen their
-- camera has settled by then, but a model is drawn where it was the frame before: shot in the frame
-- the box came in, the character sat off to the side, cut off at the square's edge.
local CLEAR_ON_SCREEN = 2
-- The same for the round portrait: shown in the frame the box came in, the game hadn't drawn the
-- portrait yet and the shot had what was behind the spot (seen: other addons' buttons as pictures).
local ROUND_ON_SCREEN = 2

-- Where the model's camera is (and what it looks at), as one string, to tell when it stops
-- easing into place; nil where the game can't say.
local function cameraAt(m)
  local parts = {}
  for _, name in ipairs({ "GetCameraPosition", "GetCameraTarget", "GetPosition" }) do
    if m[name] then
      local ok, a, b, c = pcall(m[name], m)
      if ok and type(a) == "number" then parts[#parts + 1] = string.format("%.3f %.3f %.3f", a, tonumber(b) or 0, tonumber(c) or 0) end
    end
  end
  return #parts > 0 and table.concat(parts, "|") or nil
end

-- Running, jumping or falling: the picture waits for it to stop (STILL_WAIT at most). Not on a flight
-- path: that only stops at the end, and the picture waited the whole 15 s first (2026-12-19).
local function isMoving()
  if UnitOnTaxi and UnitOnTaxi("player") then return false end
  return (GetUnitSpeed and (GetUnitSpeed("player") or 0) > 0) or (IsFalling and IsFalling()) or false
end
ns.isMoving = isMoving

function ns.portraitStyle()
  local style = ns.setting("portraitStyle")
  if style == "clear" then return "clearhd" end -- a removed style still saved in game
  if CLEAR_SIZES[style] or style == "none" or style == "ask" then return style end
  return "round"
end

-- A 3D model of your character. The picture and its preview (posed) are a DressUpModel where the
-- game has one that can sheathe and take a custom camera: it can draw the weapons (a PlayerModel
-- has no SetSheathed on Forever or Retail, and shows them away whatever the character does), and
-- it holds a pose without copying the character's live movement. Its camera only follows ours once
-- made custom (MakeCurrentCameraCustom): without that it ignored the
-- portrait zoom and the character flew off (2026-12-12). Home and the rest stay a PlayerModel.
-- Both kinds of one picture share the same kind, so the picture is what the preview shows.
-- nil if it can't be made.
function ns.characterModel(parent, posed)
  if posed then
    local ok, model = pcall(CreateFrame, "DressUpModel", nil, parent)
    if ok and model then
      if model.SetSheathed and model.MakeCurrentCameraCustom and model.SetCameraPosition then
        model.dressUp = true
        return model
      end
      model:Hide()
    end
  end
  local ok, model = pcall(CreateFrame, "PlayerModel", nil, parent)
  return ok and model or nil
end

-- A DressUpModel's camera made custom, so the camera we set (or the portrait zoom) is the one drawn.
local function customCamera(m)
  if m.dressUp and m.MakeCurrentCameraCustom then pcall(m.MakeCurrentCameraCustom, m) end
end

-- Our own portrait camera. The game's (SetPortraitZoom) aims at wherever the model is at the time
-- and keeps some of that aim afterwards: after a drag, tab switches and Default, the character
-- drifted off to the side, a bit further each time (tested in game 2026-12-13). So the game's
-- camera is read on a freshly loaded model in the middle, at every twentieth of How close (not
-- just the two ends: the game's zoom isn't a straight line between them, a point between showed
-- much closer than the game's), and from then on the camera is set from those numbers. The move is
-- the camera's too, the model stays in the middle: with the model moved, setting our camera again
-- (a tab switch) put the character back in the middle. The picture's models share the preview's
-- numbers (same size and scale, LiveGrid's layoutClear), so they show what it shows; Home's model
-- is bigger and reads its own (m.cameraTag). Per look (a shapeshift form has its own), this session.
local cameraBases = {}
local cameraFailed = {} -- looks whose camera couldn't be read: moved the game's way (movePortrait)
local ZOOM_STEPS = 20
local function lookKey(m)
  local ok, id = pcall(function() return m.GetModelFileID and m:GetModelFileID() end)
  local look
  if ok and id then look = "file" .. tostring(id)
  else
    local form = GetShapeshiftForm and GetShapeshiftForm() or 0
    look = tostring(UnitRace and select(2, UnitRace("player")) or "?") .. ":" .. tostring(form)
  end
  return look .. "@" .. (type(m.cameraTag) == "string" and m.cameraTag or "picture")
end
function ns.knowsCamera(m) return cameraBases[lookKey(m)] ~= nil end
local function canOwnCamera(m)
  return m.GetCameraPosition and m.SetCameraPosition and m.SetCameraTarget and m.SetPortraitZoom and true or false
end

local function readCamera(m)
  local ok, px, py, pz = pcall(m.GetCameraPosition, m)
  local ok2, tx, ty, tz = pcall(m.GetCameraTarget, m)
  if not (ok and ok2) then return nil end
  for _, v in ipairs({ px, py, pz, tx, ty, tz }) do
    if type(v) ~= "number" or v ~= v or math.abs(v) > 1000 then return nil end
  end
  if (px - tx) ^ 2 + (py - ty) ^ 2 + (pz - tz) ^ 2 < 1e-4 then return nil end -- not set up yet
  return { px, py, pz, tx, ty, tz }
end

-- Reads the game's camera along How close on a loaded model (put back in the middle first); false
-- where the game can't say or set it, and the model then keeps the game's camera.
-- Read once per look and size a session, by whichever model loads first (the preview, the picture's
-- or Home's), never again on a model that has had our camera: the readings then carried the old
-- move along (since 0.50.8 the preview loaded, and read, on every open), so the picture and the
-- preview each went their own way, the picture the opposite way of the drag (2026-12-19).
function ns.learnCamera(m)
  if not canOwnCamera(m) then return false end
  if cameraBases[lookKey(m)] then return true end
  if m.SetPosition then m:SetPosition(0, 0, 0) end
  local steps, ok = {}, true
  for i = 0, ZOOM_STEPS do
    customCamera(m)
    m:SetPortraitZoom(i / ZOOM_STEPS)
    customCamera(m) -- the zoom's camera kept as ours, to read
    steps[i] = readCamera(m)
    if not steps[i] then ok = false break end
  end
  -- A camera that didn't move along How close (a model that ignores the zoom) isn't learnt.
  if ok then
    local d = 0
    for k = 1, 6 do d = d + math.abs(steps[ZOOM_STEPS][k] - steps[0][k]) end
    if d < 1e-3 then ok = false end
  end
  -- The game's zoom back to How close: it puts its camera back again a moment later (on show, on
  -- layout), and left at the sweep's last step the preview sat on its closest view (zoom 1),
  -- whatever How close said, while the picture was right (2026-12-13).
  customCamera(m)
  m:SetPortraitZoom(ns.portraitZoom and ns.portraitZoom() or 1)
  customCamera(m)
  if ok then cameraBases[lookKey(m)] = steps end
  cameraFailed[lookKey(m)] = not ok or nil -- tried again on the next load; meanwhile moved the game's way
  return ok
end

-- Sets the camera for How close and the move from what learnCamera read; false if nothing yet.
local function ownCamera(m)
  local steps = m.SetCameraPosition and cameraBases[lookKey(m)]
  if not steps then return false end
  local zoom = math.max(0, math.min(1, ns.portraitZoom and ns.portraitZoom() or 1)) * ZOOM_STEPS
  local i = math.min(ZOOM_STEPS - 1, math.floor(zoom))
  local f, a, b = zoom - i, steps[i], steps[i + 1]
  local y, z = ns.portraitMove()
  -- A scaled-up picture model (Ultra HD, Max HD) has the game's camera that much further off (its
  -- distance follows the model's scale), so the move goes that much further too, or the character
  -- moved only a fraction of the drag: the picture sat near the middle while the preview had it at
  -- the side (author, Max HD, 2026-12-21).
  local grow = m.moveScale or 1
  y, z = y * grow, z * grow
  local c = {}
  for k = 1, 6 do c[k] = a[k] + (b[k] - a[k]) * f end
  -- The camera goes the other way, so the character looks moved as before.
  c[2], c[5] = c[2] - y, c[5] - y
  c[3], c[6] = c[3] - z, c[6] - z
  if m.SetPosition then m:SetPosition(0, 0, 0) end
  customCamera(m)
  m:SetCameraPosition(c[1], c[2], c[3])
  m:SetCameraTarget(c[4], c[5], c[6])
  return true
end
ns.ownCamera = ownCamera

local clearBox, clearModels, clearBacks

local function clearFrame()
  if clearBox then return clearBox end
  clearBox = CreateFrame("Frame", nil, nil) -- no parent: stays up with the UI hidden, like the grid
  clearBox:SetFrameStrata("TOOLTIP")
  clearBox:SetFrameLevel(10000)
  clearBox:EnableMouse(false)
  -- A thin magenta frame around the two squares, CLEAR_PAD wide, for the app to find them by
  -- (GridDecoder.FindClearBox reads only its outer edges). Not a filled box: Max HD's gap between
  -- the squares showed as a third, pink picture (author, 2026-12-21); the game shows through it now.
  for _, edge in ipairs({ { "TOPLEFT", "TOPRIGHT", "y" }, { "BOTTOMLEFT", "BOTTOMRIGHT", "y" },
    { "TOPLEFT", "BOTTOMLEFT", "x" }, { "TOPRIGHT", "BOTTOMRIGHT", "x" } }) do
    local strip = clearBox:CreateTexture(nil, "BACKGROUND", nil, -8)
    strip:SetColorTexture(1, 0, 1, 1)
    strip:SetPoint(edge[1])
    strip:SetPoint(edge[2])
    if edge[3] == "y" then strip:SetHeight(CLEAR_PAD) else strip:SetWidth(CLEAR_PAD) end
  end
  clearModels, clearBacks = {}, {}
  for i, shade in ipairs({ 0, 1 }) do
    local bg = clearBox:CreateTexture(nil, "BACKGROUND", nil, 0)
    bg:SetColorTexture(shade, shade, shade, 1)
    clearBacks[i] = bg
    local model = ns.characterModel(clearBox, true)
    if model then
      -- The framing again once it's loaded: set before, the camera can miss it.
      pcall(model.SetScript, model, "OnModelLoaded", function(self)
        -- Ranged in hand: loaded a second time first, as the preview is. On the first load the
        -- worn gear came in after this, over the ranged weapon, and the picture held the sword
        -- while the preview (loaded three times on show) had the gun (2026-12-19).
        if self.dressUp and not self.reloaded and ns.portraitWeapons() == "ranged" then
          self.reloaded = true
          C_Timer.After(0.1, function() pcall(ns.loadPlayer, self) end)
          return
        end
        self.loaded, self.unitLoaded = true, true
        if not cameraBases[lookKey(self)] then pcall(ns.learnCamera, self) end
        pcall(ns.framePortrait, self)
      end)
      clearModels[i] = model
    end
  end
  clearBox:Hide()
  return clearBox
end

-- The box and the two pictures at size (CLEAR_SIZES): black above white, or side by side (wide,
-- black on the left).
local function layoutClear(size, wide)
  local gap = wide and ns.wideGap(size) or CLEAR_PAD
  if wide then clearBox:SetSize(2 * size + gap + 2 * CLEAR_PAD, size + 2 * CLEAR_PAD)
  else clearBox:SetSize(size + 2 * CLEAR_PAD, 2 * size + 3 * CLEAR_PAD) end
  for i = 1, 2 do
    local step = CLEAR_PAD + (i - 1) * (size + gap)
    clearBacks[i]:ClearAllPoints()
    clearBacks[i]:SetPoint("TOPLEFT", wide and step or CLEAR_PAD, wide and -CLEAR_PAD or -step)
    clearBacks[i]:SetSize(size, size)
    local m = clearModels[i]
    if m then
      m:ClearAllPoints()
      -- At this scale the model is the preview's size in its own units (PREVIEW_MODEL), so the same
      -- view, drawn over size pixels (the preview's own scale for No background). Scaled up (Ultra HD), it
      -- reads its own camera per size (tag "hd<size>"): whether the camera's numbers hold at another
      -- scale isn't known.
      if m.SetScale then m:SetScale(previewScale() / pixelScale() * size / ns.clearSize()) end
      m.cameraTag = size > ns.clearSize() and ("hd" .. size) or nil
      m.moveScale = size / ns.clearSize() -- the scale-up over the preview's model (ownCamera)
      m:SetAllPoints(clearBacks[i])
    end
  end
end

local function hideClear()
  if clearBox then clearBox:Hide() end
end

-- Points a model frame showing "player" at your head and shoulders, like the game's portrait, at
-- this character's picture zoom (ns.portraitZoom, the How close slider on the Picture tab).
function ns.aimPortrait(m)
  customCamera(m)
  m:SetPortraitZoom(ns.portraitZoom and ns.portraitZoom() or 1)
  customCamera(m)
end


-- Starts loading the two models unseen; false when they can't be (no model frames, or a fight).
local function loadClear(size, wide)
  if InCombatLockdown() then return false end
  local box = clearFrame()
  if #clearModels ~= 2 then return false end
  layoutClear(size, wide)
  box:SetScale(pixelScale())
  -- Off the screen while loading but for the models' outer pixel column (showClear brings it in for
  -- the shot): a 3D model ignores alpha, its parent's and its own, so alpha 0 hid only the black and
  -- white backings, and the models showed for most of a second before the shot. Wholly off the
  -- screen, the game doesn't draw a model, and its camera then glided into place only once on
  -- screen, over a varying time (the character too high one shot, too low or gone the next). With
  -- that one column on screen it's drawn, and settles, while loading. The column is the square's
  -- edge, empty but for the rare elbow.
  local side = corner():find("RIGHT") and "RIGHT" or "LEFT"
  box.side = side
  box:ClearAllPoints()
  if wide then
    -- Side by side, an edge column would leave the inner model wholly off the screen: the box sits
    -- below the screen instead, with both models' top pixel row on it (above the head, empty but
    -- for a very close zoom).
    box:SetPoint("TOP" .. side, nil, "BOTTOM" .. side, 0, CLEAR_PAD + 1)
  else
    box:SetPoint(side, nil, side, (side == "LEFT" and -1 or 1) * (size + CLEAR_PAD - 1), 0)
  end
  -- Shown (its edge only) before the models load, so they load as drawn models.
  box:SetAlpha(0)
  box:Show()
  for _, m in ipairs(clearModels) do
    m.loaded, m.reloaded = false, nil
    -- Your current look (forms too), close up like a portrait, held still on the same frame so
    -- the two pictures match pixel for pixel.
    local ok = pcall(ns.loadPlayer, m)
    if not ok then box:Hide() return false end
  end
  return true
end

-- The one frame of the shot: the box at its spot on the screen's edge (where the app looks for it), seen.
local function showClear()
  clearBox:ClearAllPoints()
  clearBox:SetPoint(clearBox.side, nil, clearBox.side, 0, 0)
  clearBox:SetAlpha(1)
end

-- A data grid (and its portrait) is on screen for the frame the game captures only: it goes again
-- at the start of the next frame, not when the game has written the file.
local function hideGrid()
  if grid then grid:Hide() end
  hideClear()
end

local function clearLoaded()
  return clearModels and clearModels[1].loaded and clearModels[2].loaded
end

-- Both models' camera set again from the same numbers, so the black and the white picture match.
-- The model that read the game's camera (learnCamera, on its first load) gets the game's camera
-- put back on it a moment later, as the preview does on show: in the shot that one alone then sat
-- elsewhere, and the app's black/white sum came out as two characters in odd colors (2026-12-15,
-- a fresh login with the Picture tab not yet opened). full: the framing whole (turn, tilt) but no
-- new pose, once both are still; else only our camera, on every frame on screen before the shot.
local function reframeClear(full)
  for _, m in ipairs(clearModels or {}) do
    if full then pcall(ns.framePortrait, m, true)
    elseif m.ownCamera then pcall(ownCamera, m) end
  end
end

-- Draws the bits. Black cells in a row are merged into one texture each, and textures are reused.
local function drawGrid(bits)
  local f = gridFrame()
  f:SetScale(pixelScale())
  local dataCols = GRID_COLS - 1
  local rows = math.ceil(#bits * 8 / dataCols) + 1
  local where = corner()
  local right, bottom = where:find("RIGHT") ~= nil, where:find("BOTTOM") ~= nil
  f:ClearAllPoints()
  f:SetPoint(where, nil, where, 0, 0)
  f:SetSize(GRID_COLS * CELL, rows * CELL)
  -- The label and the portrait on the inner side, level with the corner's edge.
  local edge = bottom and "BOTTOM" or "TOP"
  gridLabel:ClearAllPoints()
  if right then gridLabel:SetPoint(edge .. "RIGHT", f, edge .. "LEFT", -4, 0) else gridLabel:SetPoint(edge .. "LEFT", f, edge .. "RIGHT", 4, 0) end
  gridLabel:SetShown(ns.setting("gridLabel") ~= false)
  gridPortrait.frame:ClearAllPoints()
  if right then gridPortrait.frame:SetPoint(edge .. "RIGHT", f, edge .. "RIGHT", -PORTRAIT_X, 0)
  else gridPortrait.frame:SetPoint(edge .. "LEFT", f, edge .. "LEFT", PORTRAIT_X, 0) end

  local used = 0
  local function black(x, y, cells)
    used = used + 1
    local t = gridTextures[used]
    if not t then
      t = f:CreateTexture(nil, "ARTWORK")
      t:SetColorTexture(0, 0, 0, 1)
      if t.SetSnapToPixelGrid then t:SetSnapToPixelGrid(false); t:SetTexelSnappingBias(0) end
      gridTextures[used] = t
    end
    t:ClearAllPoints()
    -- mirrored for the right and bottom corners, so the clock stays at the screen corner
    local px = right and (GRID_COLS - x - cells) or x
    local py = bottom and (rows - 1 - y) or y
    t:SetPoint("TOPLEFT", f, "TOPLEFT", px * CELL, -py * CELL)
    t:SetSize(cells * CELL, CELL)
    t:Show()
  end

  local function cell(r, c)
    if r == 0 then return c % 2 end      -- clock row: white, black, white...
    if c == 0 then return r % 2 end      -- clock column
    return bitAt(bits, (r - 1) * dataCols + c)
  end

  for r = 0, rows - 1 do
    local c = 0
    while c < GRID_COLS do
      if cell(r, c) == 1 then
        local start = c
        while c < GRID_COLS and cell(r, c) == 1 do c = c + 1 end
        black(start, r, c - start)
      else
        c = c + 1
      end
    end
  end
  for i = used + 1, #gridTextures do gridTextures[i]:Hide() end
end

-- Screenshots are taken one at a time from a queue: a data grid for a batch of events (see
-- sendLive), and a normal screenshot for an event when the app asked for one.
local shotQueue = {}
local shotBusy = false
local shotItem
local savedCVars
-- The game names screenshots by the second (WoWScrnShot_MMDDYY_HHMMSS), so two in the same second
-- share a file and the second one overwrites the first. A ding shot in combat followed by the
-- grid right as combat ended did exactly that. The next shot waits for the clock to move on.
local lastShotSecond = 0
-- When the last event screenshot (not a grid) was taken, for loot that shares it (sharedShot).
local lastEventShot = 0

local getCVar = (C_CVar and C_CVar.GetCVar) or GetCVar
local setCVar = (C_CVar and C_CVar.SetCVar) or SetCVar

-- JPEG while the grid is captured: much faster for the game to write than PNG. screenshotQuality
-- 10 is the game's best quality (about JPEG 100, ~4 MB at 2568x1360); 3 is its default (about
-- JPEG 81, ~0.7 MB), and the black and white 2 px cells read back cleanly far below that (tested
-- down to JPEG 20). The player's own settings come back right after.
-- A shot with the portrait (once per login, and after a new look) is a PNG, since the app keeps
-- that picture: a JPEG smears its colors into blocks.
local function useGridShotSettings(portrait)
  -- Still set from a grid shot that ended in combat: what's saved is the player's own.
  savedCVars = savedCVars or { format = getCVar("screenshotFormat"), quality = getCVar("screenshotQuality") }
  if WoWCharacterTrackerDB then WoWCharacterTrackerDB.shotCVars = savedCVars end -- for ns.loadShotSettings
  -- A picture as TGA where the app reads it: nothing to compress, so the game writes it about a
  -- second quicker than a full-screen PNG. Lossless either way, as the see-through picture needs.
  local tga = WoWCharacterTrackerSettings and WoWCharacterTrackerSettings.readsTga
  pcall(setCVar, "screenshotFormat", portrait and (tga and "tga" or "png") or "jpeg")
  pcall(setCVar, "screenshotQuality", "3")
  if ActionStatus and ActionStatus.UnregisterEvent then ActionStatus:UnregisterEvent("SCREENSHOT_SUCCEEDED") end
end

local function restoreShotSettings()
  if savedCVars then
    if savedCVars.format then pcall(setCVar, "screenshotFormat", savedCVars.format) end
    if savedCVars.quality then pcall(setCVar, "screenshotQuality", savedCVars.quality) end
    savedCVars = nil
    if WoWCharacterTrackerDB then WoWCharacterTrackerDB.shotCVars = nil end
  end
  if ActionStatus and ActionStatus.RegisterEvent then ActionStatus:RegisterEvent("SCREENSHOT_SUCCEEDED") end
end

-- At login: a /reload or logout in a fight right after a picture left the game on that picture's settings,
-- so the player's own are put back now (or once the fight is over, ns.processShots).
function ns.loadShotSettings()
  local own = WoWCharacterTrackerDB and WoWCharacterTrackerDB.shotCVars
  if savedCVars or type(own) ~= "table" then return end
  savedCVars = own
  if not InCombatLockdown() then restoreShotSettings() end
end

-- Game settings the app manages (Settings.lua). Only touched when the app set them (nil = leave
-- the player's own choice alone), and only out of combat.
function ns.applyGameSettings()
  local s = WoWCharacterTrackerSettings
  if not s or s.advancedCombatLog == nil or InCombatLockdown() then return end
  local want = s.advancedCombatLog and "1" or "0"
  if getCVar("advancedCombatLogging") ~= want then
    ns.doing("advancedCombatLogging")
    pcall(setCVar, "advancedCombatLogging", want)
  end
end

-- fn gets how long the frame before it took, in seconds.
local nextFrame = CreateFrame("Frame")
local function onNextFrame(fn)
  nextFrame:SetScript("OnUpdate", function(self, elapsed)
    self:SetScript("OnUpdate", nil)
    fn(elapsed)
  end)
end

-- ns.processShots

-- "Hide chat in screenshots": the chat windows, tabs and buttons are made see-through for the
-- shot and put back after. Only the alpha changes (no Hide/Show on Blizzard frames), which keeps
-- the default UI untouched.
local CHAT_EXTRAS = { "GeneralDockManager", "ChatFrameMenuButton", "ChatFrameChannelButton",
  "ChatFrameToggleVoiceDeafenButton", "ChatFrameToggleVoiceMuteButton", "QuickJoinToastButton",
  "ChatAlertFrame", "FriendsMicroButton" }
local hiddenChat

-- The interface hidden for the character picture the way Alt+Z hides it (SetUIVisibility), not
-- only made see-through: a 3D model ignores its parents' alpha, so another addon's 3D portrait
-- under UIParent still landed on the picture as a dark shadow at alpha 0 (author, 2026-12-19; a
-- quick Alt+Z before the shot gave a clean picture). The picture's own box and models have no
-- parent, so they stay up. Hidden for as short as can be: in the shot's own frame only (the game
-- draws that frame, then captures it, as with the grid) and back the frame after, since it has captured
-- by then (the grid and the models go then too), not when it says the file is written: that was up
-- to a second or more for a PNG, plus CLEAR_SETTLE before (author, 2026-12-21: "hide JUST before,
-- show RIGHT after"). An interface the player hid already is left alone.
-- Hiding the interface closes the open windows (Esc-closable ones), ours too. A friend request or a
-- "Post to Discord?" box that was open comes back once the picture is taken, still waiting for its
-- answer. The addon window only comes back, on the Picture tab, when the picture was taken from
-- there (ns.takePortraitNow(true)); not for /wct picture or one taken at login (author, 2026-12-19).
local uiHidden, reopen
local ANSWER_BOXES = { "WoWCharacterTrackerRequestBox", "WoWCharacterTrackerAskBox" }
local function ourOpenWindows()
  local open = {}
  for _, name in ipairs(ANSWER_BOXES) do
    local f = _G[name]
    if f and f.IsShown and f:IsShown() then open[#open + 1] = f end
  end
  return open
end
local function hideInterface()
  if uiHidden or not UIParent or (UIParent.IsShown and not UIParent:IsShown()) then return uiHidden end
  local open = ourOpenWindows()
  local ok = type(SetUIVisibility) == "function" and pcall(SetUIVisibility, false)
  if not ok and not InCombatLockdown() and UIParent.Hide then ok = pcall(UIParent.Hide, UIParent) end
  uiHidden = ok and true or nil
  if uiHidden then reopen, ns.uiHiddenForPicture = open, true end
  return uiHidden
end

-- After a picture that hid the interface, a chat line once a session saying why and how to keep it
-- up (author, 2026-12-21: a player sees the interface blink away and back with no reason given).
-- Only for a picture the addon took on its own (at login, by the interval): never for one the
-- player asked for (/wct picture, the Picture tab's button, picking a style; ns.pictureAsked), who
-- knows why (author, 2026-12-21).
local saidWhyHidden
function ns.explainHiddenInterface()
  if not ns.uiHiddenForPicture then return end
  ns.uiHiddenForPicture = nil
  if saidWhyHidden or ns.pictureAsked then return end
  saidWhyHidden = true
  ns.say("Your character picture was taken automatically, so the interface was hidden for a split second to keep it off the picture. "
    .. "To keep it up, turn off \"Hide the interface while your picture is taken\" on the Picture tab (/wct frame).")
end
local function showInterface()
  if not uiHidden then return end
  local ok = type(SetUIVisibility) == "function" and pcall(SetUIVisibility, true)
  if not ok then
    if InCombatLockdown() then return end -- UIParent can't be shown in a fight: ns.processShots after it
    ok = UIParent.Show and pcall(UIParent.Show, UIParent)
  end
  if not ok then return end
  uiHidden = nil
  for _, f in ipairs(reopen or {}) do
    if not f:IsShown() then pcall(f.Show, f) end
  end
  reopen = nil
  if ns.pictureFromTab and ns.openPictureTab and not (ns.windowShown and ns.windowShown()) then
    pcall(ns.openPictureTab)
  end
end

-- forPicture: the character picture's shot, which hides the whole interface unless that's turned
-- off (pictureHideUI, on by default: a UI frame or another addon's 3D view landed on the picture).
local function hideChat(forPicture)
  local hideUI, hideChatOn = ns.setting("hideUI") == true, ns.setting("hideChat") == true
  if forPicture then
    if ns.setting("pictureHideUI") ~= false and hideInterface() then return end
    hideUI, hideChatOn = ns.setting("pictureHideUI") ~= false, false
  end
  if not (hideUI or hideChatOn) or hiddenChat then return end
  hiddenChat = {}
  local function fade(f)
    if f and f.GetAlpha and f.SetAlpha then
      hiddenChat[f] = f:GetAlpha()
      f:SetAlpha(0)
    end
  end
  if forPicture then fade(UIParent) return end
  for i = 1, (NUM_CHAT_WINDOWS or 10) do
    fade(_G["ChatFrame" .. i]); fade(_G["ChatFrame" .. i .. "Tab"]); fade(_G["ChatFrame" .. i .. "EditBox"])
    fade(_G["ChatFrame" .. i .. "ButtonFrame"])
  end
  for _, name in ipairs(CHAT_EXTRAS) do fade(_G[name]) end
  -- The whole interface, like Alt+Z: everything Blizzard draws hangs off UIParent. Alpha only, so
  -- this is fine in combat too (nameplates belong to the world and stay).
  if hideUI then fade(UIParent) end
end

local function showChat()
  showInterface()
  if not hiddenChat then return end
  for f, alpha in pairs(hiddenChat) do f:SetAlpha(alpha) end
  hiddenChat = nil
end

-- The last few shots and how they went (kind, ok, in combat, retried, and how long the frame with
-- the screenshot took: that's the hitch a player feels), for /wct debug.
local function logShot(item, ok)
  WoWCharacterTrackerDB.shotLog = ns.appendCapped(WoWCharacterTrackerDB.shotLog or {},
    string.format("%s %s %s%s%s%s%s", date("%H:%M:%S"), item.bits and ("grid " .. (item.kinds or "")):gsub(" $", "") or (item.kind or "event"),
      ok and "ok" or "FAILED", item.inCombat and " in combat" or "", item.retried and " (retry)" or "",
      item.frameMs and string.format(" frame %dms", item.frameMs) or "", item.timing or ""), 20)
end

-- Where a model's character is and how it's seen, for /wct picture: to compare the picture's model
-- with the preview's (ns.previewModel).
function ns.modelInfo(m)
  local function get(fn) local ok, a, b, c = pcall(fn, m) if ok then return a, b, c end end
  local x, y, z = get(m.GetPosition)
  local w, h = m:GetSize()
  local s = string.format("pos %.2f %.2f %.2f, pitch %s, size %dx%d", x or 0, y or 0, z or 0,
    m.GetPitch and string.format("%.2f", get(m.GetPitch) or 0) or "-", w or 0, h or 0)
  local my, mz = ns.portraitMove()
  s = s .. string.format(", saved move %.2f %.2f, zoom %.2f", my, mz, ns.portraitZoom and ns.portraitZoom() or 0)
  s = s .. ", camera " .. (cameraAt(m) or "-") .. (m.ownCamera == true and " (own)" or " (game's)")
  s = s .. ", " .. (m.dressUp and "DressUpModel" or "PlayerModel")
  if m.GetSheathed then
    local ok, away = pcall(m.GetSheathed, m)
    if ok then s = s .. (away and ", weapons away" or ", weapons out") end
    s = s .. (m.rangedOn and ", ranged in hand" or "") .. (m.unitLoaded and "" or ", not loaded")
  end
  if ns.previewModel and ns.previewModel ~= m and ns.previewModel:IsVisible() then
    s = s .. "; preview " .. ns.modelInfo(ns.previewModel)
  end
  return s
end

-- How long a picture took, in steps (seconds from the request): the models loading, waiting for
-- the character to stand still, the shot, and the game's answer once the file is written.
local function pictureTiming(item)
  if not (item.t0 and GetTime) then return nil end
  local function at(t) return t and string.format("%.2f", t - item.t0) or "-" end
  return string.format("loaded %s, still %s, shot %s, saved %s", at(item.loadedAt), at(item.stillAt),
    at(item.shotAt), at(GetTime()))
end

-- ok = false when the game said the screenshot failed or never answered. Each shot is tried once
-- more: an event's own picture first thing after combat (some clients may refuse screenshots
-- mid-fight; the app waits for it), a data grid right away, since its events would otherwise only
-- reach the app with the next /reload or logout (a grid with the picture is sent again its own way,
-- ns.portraitShotFailed). A grid that did get written after all comes twice: the app knows its
-- events by id, so they're still posted once.
function ns.shotDone(ok)
  if not shotBusy then return end
  lastShotSecond = math.max(lastShotSecond, time())
  local item = shotItem
  if item and item.bits then
    hideGrid()
    showChat() -- the interface, if it was hidden for the character picture
    if item.portrait then
      ns.explainHiddenInterface()
      ns.pictureFromTab, ns.pictureAsked = nil, nil
    end
    -- A fight can start between the shot and the game's answer: no CVar changes in combat, so
    -- the player's settings come back once it's over (processShots on PLAYER_REGEN_ENABLED).
    if not InCombatLockdown() then restoreShotSettings() end
  else
    showChat()
  end
  if item then
    if item.portrait and item.bits then
      item.timing = pictureTiming(item)
      if item.timing then item.timing = " (" .. item.timing .. ")" end
      if ns.timeNextPicture and item.timing then
        ns.timeNextPicture = nil
        ns.say("Picture timing in seconds" .. item.timing .. ".")
        if item.modelInfo then ns.say("Picture model: " .. item.modelInfo) end
      end
    end
    -- A picture that went: the login one waits for its character's interval from now (ns.loginPortrait).
    if ok ~= false and item.bits and item.portrait and not item.fellBack and ns.portraitTaken then ns.portraitTaken(item.style) end
    if item.taken and not item.frameMs then item.logWhenTimed = ok ~= false else logShot(item, ok ~= false) end
    -- A grid that carried this session's picture and failed: the check-in carries it again.
    if ok == false and item.bits and item.portrait and ns.portraitShotFailed then ns.portraitShotFailed() end
    if ok == false and not item.retried and not (item.bits and item.portrait) then
      item.retried = true
      if not item.bits then item.afterCombat, item.delay = true, 0.3 end
      table.insert(shotQueue, 1, item)
    end
  end
  shotItem = nil
  shotBusy = false
  C_Timer.After(0.1, ns.processShots)
end

-- The game's answer to a screenshot. One that arrives before the current shot was even taken
-- belongs to an earlier shot that already timed out, so it doesn't end this one.
function ns.onScreenshotEvent(ok)
  if shotItem and not shotItem.taken then return end
  ns.shotDone(ok)
end

local function takeShot(item)
  item.taken = true
  if item.bits and item.portrait and clearModels and clearModels[1] then
    local ok, info = pcall(ns.modelInfo, clearModels[1])
    item.modelInfo = ok and info or nil
  end
  item.shotAt = GetTime and GetTime()
  if not item.bits then lastEventShot = time() end
  Screenshot()
  -- The game captures at the end of this frame, so the next frame's start says how long it held.
  -- The interface (or chat) comes back then too, without waiting for the file to be written.
  onNextFrame(function(elapsed)
    if item.bits then hideGrid() end
    showChat()
    item.frameMs = math.floor((elapsed or 0) * 1000 + 0.5)
    if item.logWhenTimed ~= nil then logShot(item, item.logWhenTimed) end -- the game answered first
  end)
end

-- In combat only normal screenshots are taken (the moment itself); data grids wait until combat
-- ends, so screenshot settings are never changed mid-fight. A retried event shot waits too.
-- Dead or a ghost: the game draws the character as its spirit (a night elf's wisp), so no picture
-- of the character is taken then. One that's due waits for the character to be alive again.
function ns.isGhostly()
  return UnitIsDeadOrGhost and UnitIsDeadOrGhost("player") and true or false
end

-- In combat only event screenshots go (grids wait for PLAYER_REGEN_ENABLED). A grid that carries
-- the character's picture also waits while dead (PLAYER_ALIVE / PLAYER_UNGHOST pick it up), so it
-- never captures the spirit; the rest of the queue goes on meanwhile.
local function nextShot()
  local fight, ghostly = InCombatLockdown(), ns.isGhostly()
  for i, item in ipairs(shotQueue) do
    if item.bits then
      if not fight and not (item.portrait and ghostly) then return table.remove(shotQueue, i) end
    elseif not fight or not item.afterCombat then
      return table.remove(shotQueue, i)
    end
  end
  return nil
end

ns.processShots = function()
  if shotBusy then return end
  if savedCVars and not InCombatLockdown() then restoreShotSettings() end -- left from a grid shot that ended in combat
  if not InCombatLockdown() then showInterface() end -- one a fight kept hidden
  if #shotQueue == 0 then return end
  if time() <= lastShotSecond then
    C_Timer.After(0.25, ns.processShots)
    return
  end
  local item = nextShot()
  if not item then return end -- only grids left, PLAYER_REGEN_ENABLED (or coming back to life) picks them up
  shotItem = item
  shotBusy = true
  item.t0 = GetTime and GetTime()
  item.inCombat = InCombatLockdown() and true or nil
  -- Never wait forever on a screenshot event that doesn't come (that counts as failed). A see-through
  -- portrait may wait CLEAR_WAIT for its models first; the round one doesn't wait.
  local clearWait = item.portrait and CLEAR_SIZES[ns.portraitStyle()] and (CLEAR_WAIT + 2 * CLEAR_SETTLE + STILL_WAIT + 1) or 0
  C_Timer.After(5 + (item.delay or 0) + clearWait, function() if shotItem == item then ns.shotDone(false) end end)

  if item.bits then
    ns.doing("data grid screenshot")
    drawGrid(item.bits)
    local style = item.portrait and ns.portraitStyle() or "none"
    item.style = style
    local clear = CLEAR_SIZES[style] and loadClear(ns.pictureSize(style), ns.pictureWide(style))
    local round = style == "round" or (CLEAR_SIZES[style] and not clear)
    local roundShown = showPortrait(round)
    useGridShotSettings(clear or round)
    -- Everything is put up unseen first (alpha 0: the portrait texture, the see-through models,
    -- at most CLEAR_WAIT for those), then shown and captured in one frame, and hidden the next.
    grid:SetAlpha(0)
    grid:Show()
    -- settled: time since both models said loaded. At the first login of a game session a model
    -- can say so before it has drawn, and the shot then has an empty box: CLEAR_SETTLE more first.
    local waited, settled, moved, reloadAt = 0, 0, 0, CLEAR_RELOAD
    local onScreen
    local function shoot()
      if clear and not onScreen then
        showClear()
        onScreen = 0
      end
      if clear and onScreen < CLEAR_ON_SCREEN and not InCombatLockdown() then
        reframeClear() -- the game moves its camera back on show; a frame drawn later shows ours
        onScreen = onScreen + 1
        onNextFrame(shoot)
        return
      end
      -- The round portrait: on screen (the grid too) a couple of frames before the shot, so the game
      -- has drawn it by then. Set once only (set again, a portrait starts over blank).
      if not clear and roundShown then
        onScreen = onScreen or 0
        if onScreen < ROUND_ON_SCREEN then
          onScreen = onScreen + 1
          grid:SetAlpha(1)
          onNextFrame(shoot)
          return
        end
      end
      grid:SetAlpha(1)
      -- The interface, so nothing of it lands on the picture's squares: in the shot's own frame
      -- only, like the grid (shown in the frame it's captured in), and back the next.
      if clear then hideChat(true) end
      takeShot(item)
    end
    local function ready(elapsed)
      waited = waited + (elapsed or 0)
      if clear and not clearLoaded() and waited < CLEAR_WAIT and not InCombatLockdown() then
        if waited >= reloadAt then -- loaded again, the one that hasn't said so (CLEAR_RELOAD)
          reloadAt = reloadAt + CLEAR_RELOAD
          for _, m in ipairs(clearModels) do
            if not m.loaded then m.reloaded = nil pcall(ns.loadPlayer, m) end
          end
        end
        onNextFrame(ready)
        return
      end
      if clear and not item.loadedAt and GetTime then item.loadedAt = GetTime() end
      -- The game puts what the character is doing (running, jumping) on the model over the held
      -- pose, so the shot waits until it stands still (STILL_WAIT at most), and settles again after.
      -- A DressUpModel holds its pose whatever the character does, so it doesn't wait.
      if clear and clearLoaded() and not clearModels[1].dressUp and isMoving() and moved < STILL_WAIT
        and not InCombatLockdown() then
        moved = moved + (elapsed or 0)
        settled, item.reposed, item.reposedRanged = 0, nil, nil
        onNextFrame(ready)
        return
      end
      -- A ranged weapon tried on in hand loads after the model, and the pose set before it was
      -- lost: the picture had the gun lowered where the preview aimed it (2026-12-19). So twice the
      -- settle time then, and the pose once more halfway.
      local ranged = clear and clearModels and clearModels[1] and clearModels[1].dressUp and ns.portraitWeapons() == "ranged"
      local settle = ranged and 2 * CLEAR_SETTLE or CLEAR_SETTLE
      if clear and clearLoaded() and settled < settle and not InCombatLockdown() then
        if settled == 0 and GetTime then item.stillAt = GetTime() end
        settled = settled + (elapsed or 0)
        -- The pose goes on again once the character stands still, with the settle time still to
        -- come: set on every frame, the models drew nothing (seen: empty squares, shots in a row).
        if not item.reposed then
          item.reposed = true
          reframeClear(true)
          for _, m in ipairs(clearModels) do pcall(ns.posePortrait, m) end
        elseif ranged and not item.reposedRanged and settled >= CLEAR_SETTLE then
          item.reposedRanged = true
          for _, m in ipairs(clearModels) do
            m.rangedOn = nil -- in hand again, should the gear have come in over it
            pcall(ns.dressWeapons, m)
            pcall(ns.posePortrait, m)
          end
        end
        onNextFrame(ready)
        return
      end
      if clear and (not clearLoaded() or InCombatLockdown()) then
        -- Not loaded in time, or a fight started: the game's portrait, drawn unseen once first,
        -- and the see-through one tried again a little later (ns.clearFellBack).
        clear = false
        item.fellBack = true -- the app keeps its see-through picture, so this one doesn't start the interval
        if ns.clearFellBack then ns.clearFellBack() end
        hideClear()
        roundShown = showPortrait(true)
        onNextFrame(shoot)
        return
      end
      shoot()
    end
    onNextFrame(ready)
  else
    C_Timer.After(item.delay or 0.5, function()
      ns.doing("event screenshot")
      hideChat()
      onNextFrame(function() takeShot(item) end)
    end)
  end
end

-- At logout or /reload the next frame never comes, so a grid shot would never finish: none start
-- from now on (what's recorded still goes into the saved file), and the screenshot settings a grid
-- shot changed go back to the player's own.
function ns.stopShots()
  ns.loggingOut = true
  showChat()
  if savedCVars and not InCombatLockdown() then restoreShotSettings() end
end

-- Live events wait a moment and go out together. Every grid is a screenshot, which holds the game
-- for a moment (about a quarter second at 1440p), and moments come in bursts: a boss and its
-- screenshot, two blues off it. So one grid, an event per line, BATCH_QUIET seconds after the
-- latest event and at most BATCH_MAX after the first. A batch that would outgrow the grid
-- (BATCH_BYTES, the app reads 400 px of rows) goes as it is and the event starts the next one.
-- An event's own screenshot is still taken right away; the app finds it by its time.
local BATCH_QUIET, BATCH_MAX, BATCH_BYTES = 3, 10, 3800
local batch, batchBytes, batchStarted, batchPortrait = {}, 0, 0, false
local batchKinds = {} -- the events' kinds, for the shot log (/wct debug)
local batchDue, batchTimer = false, 0

local function queueBatch()
  if #batch == 0 then return end
  table.insert(shotQueue, { bits = toBits(table.concat(batch, "\n")), portrait = batchPortrait, kinds = table.concat(batchKinds, ",") })
  batch, batchBytes, batchPortrait, batchDue, batchKinds = {}, 0, false, false, {}
  ns.processShots()
end

-- The batch, once it's due. In combat it waits (grids do anyway), so the rest of the fight joins
-- it; PLAYER_REGEN_ENABLED calls this again.
function ns.flushLive()
  if not batchDue or (InCombatLockdown and InCombatLockdown()) then return end
  queueBatch()
end

local function scheduleBatch()
  batchTimer = batchTimer + 1
  local mine = batchTimer
  local wait = math.max(0, math.min(BATCH_QUIET, batchStarted + BATCH_MAX - time()))
  C_Timer.After(wait, function()
    if mine ~= batchTimer then return end -- a newer event moved it
    batchDue = true
    ns.flushLive()
  end)
end

-- Whether this session's picture went already (ns.sendPortrait, right after the loading screen):
-- the check-in 15 s later then carries none, so nothing big shows on screen then.
local portraitSent, snapshotSent, portraitRetried = false, false, false
-- A picture was due while dead or a ghost: it's taken once the character is alive (ns.backAlive).
-- waitingAsked: the player asked for that one.
local portraitWaiting, waitingAsked = false, nil
-- A grid that carried this session's picture failed. Before the check-in, the check-in carries it
-- again. After it (the grid waited out a fight), the picture is sent once more on its own.
function ns.portraitShotFailed()
  portraitSent = false
  if not snapshotSent or portraitRetried then return end
  portraitRetried = true
  local function retry()
    if ns.loggingOut then return end
    if InCombatLockdown() then C_Timer.After(5, retry) return end
    ns.sendPortrait()
  end
  C_Timer.After(5, retry)
end

-- Without the app, nobody reads the grid and its screenshots would just pile up. An ignored
-- character (Ignore tracking) sends nothing, not even the check-in.
local function goesLive(guid)
  return not ns.loggingOut and ns.hasApp() and WoWCharacterTrackerDB.live ~= false and type(Screenshot) == "function"
    and not ns.isIgnored(guid)
end

-- The countdown before a picture (PortraitChoice.lua), in seconds; 0 when it's off.
local function countdown() return ns.pictureCountdown and ns.pictureCountdown() or 0 end

-- now: the event goes out right away instead of waiting for others to join it (the picture).
function ns.sendLive(e, now)
  if not goesLive(e.guid) then return end
  if e.kind == "snapshot" then snapshotSent = true end
  if e.kind == "snapshot" and not portraitSent and (ns.isGhostly() or countdown() > 0) then
    -- No picture of the spirit: the check-in goes without one, and it's taken once alive. Nor an
    -- unannounced one with the countdown on: it goes on its own a moment later, counted down.
    e.picture = "none"
    if ns.portraitStyle() ~= "none" and ns.portraitStyle() ~= "ask" then
      portraitWaiting = true
      ns.backAlive()
    end
  elseif e.kind == "portrait" or (e.kind == "snapshot" and not portraitSent) then e.picture = ns.portraitStyle()
  elseif e.kind == "snapshot" then e.picture = "none" end
  -- Taken as it's drawn, as the preview shows it, not centered again by the app.
  -- and the box's size in pixels, the preview's (ns.clearSize)
  -- (",w" when its two squares are side by side, ns.pictureWide)
  local size = CLEAR_SIZES[e.picture or ""] and ns.pictureSize(e.picture)
  e.crop = size and ("0,0,1000," .. size .. (ns.pictureWide(e.picture) and (",w" .. ns.wideGap(size)) or "")) or nil
  local line = encode(e)
  if #batch > 0 and batchBytes + 1 + #line > BATCH_BYTES then queueBatch() end
  if #batch == 0 then batchStarted = time() end
  batchBytes = batchBytes + (#batch > 0 and 1 or 0) + #line
  batch[#batch + 1] = line
  if e and e.kind then batchKinds[#batchKinds + 1] = e.kind end
  -- The check-in and a new look carry the character's picture, unless none is to be taken ("none",
  -- or "ask" until picked); the event says which, so the app doesn't cut one from an empty spot.
  if e.picture and e.picture ~= "none" and e.picture ~= "ask" then batchPortrait = true end
  scheduleBatch()
  if now then
    batchDue = true
    ns.flushLive()
  end
end

-- How long to wait before a normal screenshot, so the moment is on screen (the ding glow, the
-- boss corpse, the death screen).
local SHOT_DELAY = { level = 1.0, boss = 1.5, keyrun = 2.0, loot = 0.3, mount = 0.5, death = 0.2, died = 0.2, pvpdied = 0.2 }

-- Will the app post this event? Settings.lua carries the app's "What gets posted" choices, so
-- the addon only sends events live (and screenshots them) when they'll actually be posted.
-- Without those settings (an older app), everything counts as wanted.

-- A dungeon run's loot, which goes into the run's one post (Runs.lua). So does its end boss when the
-- app says so (filters.endBossInRun, the app's FlavorSettings.HeldForRun): it still gets its
-- screenshot, which the run's post carries (the run is saved minutes later, often on a loading
-- screen). A raid's bosses post on their own.
local function heldForRun(e, post)
  if e.run == nil or not post or post.run ~= true then return false end
  if e.kind == "loot" then return true end
  -- More than a party: a raid's last boss from an addon before raid=true (it carries no midBoss).
  return e.kind == "boss" and not e.midBoss and not e.raid and (tonumber(e.groupSize) or 0) <= 5
    and ns.filters().endBossInRun == true
end

local function wanted(e)
  local post = ns.postRules()
  if not post then return true end
  if e.kind == "ask" then return true end -- the player clicked Post (Ask.lua)
  if post.followed and (e.kind == "loot" or e.kind == "mount") and ns.isFollowed(e.itemId) then return true end
  if e.kind == "loot" and (e.quality or 0) >= 5 then return not e.mat end -- legendary gear: always worth a post, materials never
  if heldForRun(e, post) then return false end
  if e.kind == "run" and e.raid then return post.boss and (e.bosses or "") ~= "" and true or false end -- a raid's summary: Boss kills
  if e.kind == "run" then return post.run == true and (e.cleared or (e.drops or "") ~= "") and true or false end
  if e.maxLevel and post.maxLevel ~= false then return true end -- max level has its own switch
  if e.kind == "level" then
    local l = post.level
    if not l or not l.on then return false end
    return ns.levelPosted(e.level)
  elseif e.kind == "loot" then
    if (e.quality or 0) >= 4 then return post.epic and true or false end
    return (post.rare and (e.boe or not ns.filters().rareBoe)) and true or false -- rareBoe: Bind on Equip only
  elseif e.kind == "keyrun" then -- Mythic+ runs: from a key level, maybe only timed ones
    local k = post.keyrun
    if not k or not k.on or (e.keyLevel or 0) < (k.min or 0) then return false end
    return not k.timed or (e.upgrades or 0) > 0
  end
  if e.kind == "died" then return post[e.pvp and "pvpdied" or "died"] and true or false end -- PvP deaths have their own row
  if e.lost then return false end -- duels and Mak'gora: only wins are posted
  return post[e.kind] and true or false
end
ns.wanted = wanted -- the app's tests check it against FlavorSettings.Wants
function ns.heldForRun(e) return heldForRun(e, ns.postRules()) end -- Home lists those moments too

-- The screenshot box an event goes by: its kind, but a PvP death has its own box ("pvpdied", the
-- app's Moments.ShotOf). Settings from an app before that have no pvpdied: those go by "died" still.
local function shotKind(e)
  if e.kind == "died" and e.pvp then
    local s = ns.setting("screenshot")
    if s and s.pvpdied ~= nil then return "pvpdied" end
  end
  return e.kind
end
ns.shotKind = shotKind -- the app's tests check it against Moments.ShotOf

local function wantsScreenshot(e)
  local s = ns.setting("screenshot")
  return s and s[shotKind(e)] and type(Screenshot) == "function"
end

-- Loot right after a boss kill (or another drop) uses the picture already on its way: one still
-- waiting in the queue, or one taken this second or the last. Every screenshot holds the game for a
-- moment, so a kill and three drops were four hitches a second apart. The app picks the first
-- picture written from 2 s before an event on (Tracker.ScreenshotFileFor), which is that one.
local function sharedShot(kind)
  if kind ~= "loot" then return false end
  if time() - lastEventShot <= 1 then return true end
  if shotItem and not shotItem.bits and not shotItem.taken then return true end
  for _, item in ipairs(shotQueue) do
    if not item.bits then return true end
  end
  return false
end

-- Stores an event in SavedVariables and sends it live, so the app's level history and highlights
-- stay current while you play, whether it gets posted or not. Only events that will be posted get
-- a screenshot (if the app asked for one).
function ns.addEvent(e)
  table.insert(WoWCharacterTrackerDB.events, e)
  -- Incognito (Shared.lua): kept for your own history, but nothing goes out: no live post, chat
  -- line, screenshot or ask box, and the app skips it when the saved file brings it.
  if ns.incognitoActive() then return end
  if ns.announce then ns.announce(e) end -- guild/group chat (Announce.lua)
  if ns.friendMoment then ns.friendMoment(e) end -- to friends within seconds (Friends.lua)
  if ns.guildPosts then ns.guildPosts.moment(e) end -- without the app: to a guild member who posts it (GuildPosts.lua)
  local posted = wanted(e)
  local held = not posted and heldForRun(e, ns.postRules())
  local shot = (posted or (held and e.kind == "boss")) and wantsScreenshot(e) -- a held end boss: for the run's post
  if shot then e.shot = true end
  ns.sendLive(e)
  if shot and not sharedShot(e.kind) then
    table.insert(shotQueue, { delay = SHOT_DELAY[e.kind] or 0.5, kind = e.kind })
    ns.processShots()
  end
  -- not posted by itself: maybe on request (not a run's loot, the run's post has it)
  if not posted and ns.offerAsk and not held then ns.offerAsk(e) end
end

-- One live check-in per login, so the app shows the character (level, gear, zone) right away.
local checkedIn = false
function ns.checkIn()
  if checkedIn or not WoWCharacterTrackerDB or WoWCharacterTrackerDB.live == false then return end
  checkedIn = true
  local e = ns.liveEvent("snapshot")
  e.played = ns.playedNow()
  ns.sendLive(e)
  ns.refreshPortrait(false) -- remembers the look the check-in shows
end

-- The check-in's portrait is the app's picture of the character until the next login, so a new
-- look mid-session (the barbershop, a sex or race change) sends it again: a "portrait" event, which
-- the app only uses for the picture and the character's details (no "logged in", no post).
-- appearanceApplied: the barbershop applied something; otherwise only a changed sex or race counts
-- (UNIT_PORTRAIT_UPDATE also comes for zoning, shapeshifts and more). Before the check-in there's
-- nothing to do: it's still to come and takes the portrait as it is then.
local shownLook
local function currentLook()
  local _, raceFile = UnitRace("player")
  return tostring(UnitSex("player")) .. ":" .. tostring(raceFile)
end
local portraitTimer = 0
function ns.refreshPortrait(appearanceApplied)
  local ok, look = pcall(currentLook)
  if not ok then return end
  if not checkedIn then return end
  if shownLook == nil then shownLook = look return end -- the check-in's
  if not appearanceApplied and look == shownLook then return end
  shownLook = look
  if ns.previewModel then ns.previewModel.needsLoad = true end -- the Framing preview loads the new look next time it shows
  if ns.portraitNever() then ns.lookChanged() return end
  -- One event for a few changes in a row (the barbershop applies them together, the portrait
  -- updates more than once), a few seconds on: right after the barbershop the new look is still
  -- loading, and a see-through shot then caught only a sliver of the model.
  portraitTimer = portraitTimer + 1
  local mine = portraitTimer
  C_Timer.After(3, function()
    if mine ~= portraitTimer or not checkedIn then return end
    ns.sendPortrait()
  end)
end

-- A "portrait" event: a new picture for the app, sent right away. Right after the loading screen at
-- login or /reload (so the picture's one frame comes while the screen is still settling, not 15 s
-- in with the check-in), after a new look, and when a picture style is picked. Not when none is to
-- be taken, and not in a fight (then the check-in carries it). At login (atLogin) not without the
-- portraitStyle setting either (Retail, or an older app): the check-in carries the picture as
-- before, so no extra grid shot is taken. A new look still goes: the check-in has been already.
-- asked: the player asked for this one (ns.pictureAsked until it's taken, kept while it waits for
-- the character to be alive).
-- With the countdown on, that comes first (returns "countdown"), and this runs again at its end
-- (counted), so a death or a changed style in the meantime still counts.
function ns.sendPortrait(atLogin, asked, counted)
  local style = ns.portraitStyle()
  if ns.loggingOut or style == "none" or style == "ask" or InCombatLockdown() then return end
  if atLogin == true and ns.setting("portraitStyle") == nil then return end
  if ns.isGhostly() then
    portraitWaiting = true -- the spirit isn't the character: once alive (ns.backAlive)
    waitingAsked = asked or waitingAsked
    return
  end
  if not counted and countdown() > 0 and goesLive(UnitGUID("player")) then
    portraitSent = true -- the check-in carries none meanwhile, nor after a Not now
    ns.countDownToPicture(atLogin, asked)
    return "countdown"
  end
  local ok, e = pcall(ns.liveEvent, "portrait")
  if not ok or not e or not e.guid then return end
  e.played = ns.playedNow()
  portraitSent = true
  ns.pictureAsked = asked or ns.pictureAsked
  ns.sendLive(e, true)
  return true
end

-- Not now, on the countdown: no picture this time. One the addon wanted by itself is due again at
-- the next login, whatever the interval. The button's and /wct picture's are just called off.
function ns.pictureNotNow(asked)
  ns.pictureFromTab, ns.timeNextPicture = nil, nil
  if asked then
    ns.say("No picture taken.")
    return
  end
  local at, guid = WoWCharacterTrackerDB.portraitAt, UnitGUID("player")
  if type(at) == "table" and guid then at[guid] = nil end
  ns.say("No picture now. It's taken at your next login instead, or any time with /wct picture.")
end

-- A fight started during the countdown: it starts over a few seconds after the fight (ns.backAlive).
function ns.pictureAfterFight(asked)
  portraitWaiting = true
  waitingAsked = asked or waitingAsked
end

-- A new picture on request (/wct picture, the Settings button), whatever the interval, with a chat
-- line saying whether it went or why not.
-- fromTab: the Picture tab's button, which comes back once the picture is taken.
function ns.takePortraitNow(fromTab)
  local style = ns.portraitStyle()
  if style == "none" then
    ns.say("Your character picture comes from the armory. Pick another style on the Picture tab (/wct frame) for one taken in game.")
  elseif style == "ask" then
    ns.say("Pick a picture style on the Picture tab first (/wct frame).")
  elseif InCombatLockdown() then
    ns.say("Not in combat. Try again once the fight is over.")
  elseif ns.isGhostly() then
    ns.sendPortrait(false, true)
    ns.say("Not while dead: the picture is taken once you're alive again.")
  else
    local sent = ns.sendPortrait(false, true)
    if not sent then
      ns.say("Couldn't take a picture right now. Try again in a moment.")
      return
    end
    ns.pictureFromTab = fromTab == true or nil
    -- How long it took and where the model was, in chat: only with /wct picture debug on (testing).
    ns.timeNextPicture = type(WoWCharacterTrackerDB) == "table" and WoWCharacterTrackerDB.pictureDebug == true or nil
    if sent ~= "countdown" then ns.say("Taking a new picture of this character. The app shows it in a moment.") end
  end
end

-- A see-through picture that fell back to the round one: the models didn't load in time (mostly at
-- the first login of a game session, while the game is still streaming them in; a /reload has them
-- at hand) or a fight started. It's tried again a little later, out of combat, at most twice a
-- session, so the app gets the see-through picture without a /reload.
local clearRetries = 0
function ns.clearFellBack()
  if clearRetries >= 2 then return end
  clearRetries = clearRetries + 1
  local asked = ns.pictureAsked -- the retry is still the one the player asked for
  local function retry()
    if ns.loggingOut or not CLEAR_SIZES[ns.portraitStyle()] then return end
    if InCombatLockdown() then C_Timer.After(5, retry) return end
    ns.sendPortrait(false, asked)
  end
  C_Timer.After(5 * clearRetries, retry) -- soon: a login picture that fell back had waited ~5 s already
end

-- Alive again (PLAYER_ALIVE: resurrected before releasing; PLAYER_UNGHOST: back from the spirit).
-- A grid with the picture that waited goes now, and a picture that was due is taken a few seconds
-- on, once the body has loaded again.
local aliveTimer = 0
function ns.backAlive()
  if ns.isGhostly() then return end -- PLAYER_ALIVE also comes on releasing the spirit
  ns.processShots()
  if not portraitWaiting then return end
  aliveTimer = aliveTimer + 1
  local mine = aliveTimer
  C_Timer.After(3, function()
    if mine ~= aliveTimer or not portraitWaiting or ns.loggingOut then return end
    if InCombatLockdown() or ns.isGhostly() then return end -- the next PLAYER_REGEN_ENABLED or resurrection tries again
    local asked = waitingAsked
    portraitWaiting, waitingAsked = false, nil
    ns.sendPortrait(false, asked)
  end)
end

-- How often the No background picture is taken again at login, in days (0: every login, -1: never,
-- only on request), and when it last went, in the saved file (portraitEvery, portraitAt by GUID).
-- Per character, or one setting for all of them (portraitEveryShared, portraitEveryAll). The Round
-- one is small and goes every login. A character whose picture is in another style (portraitStyleAt)
-- takes it at the next login whatever the interval; a character without one, and a new look, too,
-- unless it's Never (then a chat line says how, ns.lookChanged).
ns.PORTRAIT_EVERY = { { 0, "Every login" }, { 1, "Daily" }, { 7, "Weekly" }, { 30, "Monthly" }, { -1, "Never" } }

local function portraitTable(key)
  local db = WoWCharacterTrackerDB
  if type(db) ~= "table" then return nil end
  -- Test builds' framing (drag offsets, Whole body), no longer used.
  db.portraitShift, db.portraitPan, db.portraitFrom, db.portraitCrop, db.portraitView = nil, nil, nil, nil, nil
  if type(db[key]) ~= "table" then db[key] = {} end
  return db[key]
end

local function myGuid() return UnitGUID and UnitGUID("player") end

-- This character's saved value under key (a WoWCharacterTrackerDB table by GUID), and setting it
-- (nil clears it, so a default isn't saved).
local function charGet(key)
  local t, guid = portraitTable(key), myGuid()
  return t and guid and t[guid]
end

-- Only the framing controls change these, so a change also means the player has found them: no
-- more framing tips in chat (PortraitChoice.lua ns.framingTip).
local function charSet(key, v)
  local t, guid = portraitTable(key), myGuid()
  if t and guid then t[guid] = v end
  if type(WoWCharacterTrackerDB) == "table" then WoWCharacterTrackerDB.framingTipDone = true end
end

local function clamp(v, lo, hi) return math.max(lo, math.min(hi, v)) end

-- How close the picture's camera is, per character: 1 is the game's portrait close-up, lower is
-- further back (ZOOM_MIN at most). Until it's moved: NEAR_ZOOM, a gnome FAR_ZOOM, since the
-- camera can end up inside a gnome's hat or head and draw only a slab of it (FAR_ZOOM).
local FAR_RACES = { Gnome = true, Mechagnome = true }
local FAR_ZOOM = 0.8
local NEAR_ZOOM = 0.85 -- the game's own close-up (1) shows only the face
ns.PORTRAIT_ZOOM_MIN = 0 -- the whole body

function ns.portraitZoomDefault()
  local raceFile = UnitRace and select(2, UnitRace("player"))
  return FAR_RACES[raceFile or ""] and FAR_ZOOM or NEAR_ZOOM
end

function ns.portraitZoom()
  local z = tonumber(charGet("portraitZoom"))
  if not z then return ns.portraitZoomDefault() end
  return clamp(z, ns.PORTRAIT_ZOOM_MIN, 1)
end

-- The picture is held still on one frame of the standing animation, so the two models match pixel
-- for pixel: which one is the character's pose (0-100 across the first POSE_MS, the Pose slider in
-- the Picture tab). 0, the animation's start, until it's moved.
local POSE_MS = 3000
function ns.portraitPose()
  return clamp(tonumber(charGet("portraitPose")) or 0, 0, 100)
end

function ns.setPortraitPose(v)
  v = v and clamp(v, 0, 100) or 0
  charSet("portraitPose", v > 0 and v or nil)
end

-- Which way the character faces in the picture: 0-100 all the way round, 50 straight at you and
-- either end its back (the Turn slider), per character.
local TURN_MAX = math.pi
function ns.portraitTurn()
  return clamp(tonumber(charGet("portraitTurn")) or 50, 0, 100)
end

function ns.setPortraitTurn(v)
  v = v and clamp(v, 0, 100) or 50
  charSet("portraitTurn", v ~= 50 and v or nil)
end

function ns.turnPortrait(m)
  m:SetRotation((ns.portraitTurn() - 50) / 50 * TURN_MAX)
end

-- The camera's angle up or down at the character: 0-100 across TILT_MAX either way, 50 level (the
-- Tilt slider), per character. Only where the model can (Model:SetPitch); Home stays level.
local TILT_MAX = math.rad(30)
function ns.portraitTilt() return clamp(tonumber(charGet("portraitTilt")) or 50, 0, 100) end

function ns.setPortraitTilt(v)
  v = v and clamp(v, 0, 100) or 50
  charSet("portraitTilt", v ~= 50 and v or nil)
end

function ns.tiltPortrait(m)
  if m.SetPitch then m:SetPitch((ns.portraitTilt() - 50) / 50 * TILT_MAX) end
end

-- Which animation the pose is a moment of (the Animation list), per character: Stand until it's
-- picked. A model without it (a shapeshift form) shows its Stand. The game's animation ids: fights
-- and spells first, then emotes, then sitting and lying. Saved ids stay valid, so only add.
ns.PORTRAIT_ANIMS = {
  { 0, "Stand" }, { 26, "Combat" }, { 27, "Combat 2H" }, { 25, "Combat fists" }, { 29, "Combat bow" },
  { 48, "Combat gun" }, { 108, "Combat throw" }, { 56, "Combat ability" }, { 9, "Wounded" }, { 17, "Attack" },
  { 18, "Attack 2H" }, { 87, "Attack off-hand" }, { 16, "Punch" }, { 95, "Kick" }, { 57, "Strike" },
  { 58, "Strike 2H" }, { 126, "Whirlwind" }, { 59, "Shield bash" }, { 24, "Shield block" }, { 21, "Parry" },
  { 22, "Parry 2H" }, { 30, "Dodge" }, { 46, "Shoot bow" }, { 49, "Shoot gun" }, { 107, "Throw" },
  { 55, "Battle shout" }, { 14, "Stunned" }, { 51, "Spell ready" }, { 52, "Spell charge" }, { 31, "Spell wind-up" },
  { 53, "Cast" }, { 54, "Cast around" }, { 124, "Channel" }, { 125, "Channel around" }, { 120, "Stealth" },
  { 60, "Talk" }, { 64, "Talk !" }, { 65, "Talk ?" }, { 66, "Bow" }, { 67, "Wave" }, { 68, "Cheer" },
  { 80, "Applaud" }, { 69, "Dance" }, { 70, "Laugh" }, { 81, "Shout" }, { 74, "Roar" }, { 82, "Flex" },
  { 84, "Point" }, { 113, "Salute" }, { 73, "Rude" }, { 76, "Kiss" }, { 83, "Shy" }, { 77, "Cry" },
  { 79, "Beg" }, { 78, "Chicken" }, { 61, "Eat" }, { 75, "Kneel" }, { 97, "Sit" }, { 103, "Chair" },
  { 100, "Sleep" },
}
local ANIM_IDS = {}
for _, a in ipairs(ns.PORTRAIT_ANIMS) do ANIM_IDS[a[1]] = true end

function ns.portraitAnim()
  local id = tonumber(charGet("portraitAnim")) or 0
  return ANIM_IDS[id] and id or 0
end

function ns.setPortraitAnim(id)
  charSet("portraitAnim", (id and id ~= 0 and ANIM_IDS[id]) and id or nil)
end

-- Where the character is moved to in front of the portrait camera (a drag on the
-- preview), in model units across (y) and up (z), per character. The model itself moves, so it's
-- drawn whole wherever it goes, and the preview and the picture both get it from framePortrait.
local MOVE_MAX = 1.5
function ns.portraitMove()
  local p = charGet("portraitMove")
  if type(p) ~= "table" then return 0, 0 end
  return clamp(tonumber(p.y) or 0, -MOVE_MAX, MOVE_MAX), clamp(tonumber(p.z) or 0, -MOVE_MAX, MOVE_MAX)
end

-- nil: back to the middle.
function ns.setPortraitMove(y, z)
  if not y or (y == 0 and z == 0) then charSet("portraitMove", nil) return end
  charSet("portraitMove", { y = clamp(y, -MOVE_MAX, MOVE_MAX), z = clamp(z, -MOVE_MAX, MOVE_MAX) })
end

-- The model where the move puts it.
function ns.movePortrait(m)
  if m.ownCamera == true and ownCamera(m) then return end -- the camera moves instead
  if not m.SetPosition then return end
  -- Where our camera can be used but isn't read yet, the model stays in the middle until
  -- learnCamera has read it: the game's camera keeps some aim from a moved model, and a reading
  -- taken off one carried the move into every framing after it (picture off, 2026-12-19).
  local key = lookKey(m)
  if canOwnCamera(m) and not cameraBases[key] and not cameraFailed[key] then m:SetPosition(0, 0, 0) return end
  local y, z = ns.portraitMove()
  local grow = m.moveScale or 1 -- as in ownCamera
  m:SetPosition(0, y * grow, z * grow)
end

-- Home's live model in the standard close-up (the game's portrait, facing you), not this
-- character's framing: one choice for all characters.
function ns.portraitHomeStandard()
  return type(WoWCharacterTrackerDB) == "table" and WoWCharacterTrackerDB.homeStandard == true
end

function ns.setPortraitHomeStandard(on)
  if type(WoWCharacterTrackerDB) == "table" then WoWCharacterTrackerDB.homeStandard = on and true or nil end
end

-- The animation Home's live model plays (not standard): one of ns.PORTRAIT_ANIMS for all characters,
-- or HOME_SAME (the default) for each character's picture animation.
ns.HOME_SAME = -1
function ns.homeAnimChoice()
  local v = type(WoWCharacterTrackerDB) == "table" and tonumber(WoWCharacterTrackerDB.homeAnim)
  return v and ANIM_IDS[v] and v or ns.HOME_SAME
end

function ns.setHomeAnimChoice(id)
  if type(WoWCharacterTrackerDB) ~= "table" then return end
  WoWCharacterTrackerDB.homeAnim = (id and ANIM_IDS[id]) and id or nil
end

local function homeAnim()
  local v = ns.homeAnimChoice()
  return v == ns.HOME_SAME and ns.portraitAnim() or v
end

-- All of this character's framing on a model showing "player": zoom, where it's moved to, turn,
-- tilt, weapons, and the animation and moment it's held at. The picture, its preview and the Home
-- card all go through here. closeUp: the Home card, with this framing too unless "Use standard for
-- Home" is on (then the game's close-up, facing you), playing its Home animation.
function ns.framePortrait(m, moving, closeUp)
  if closeUp and ns.portraitHomeStandard() then
    local raceFile = UnitRace and select(2, UnitRace("player"))
    m:SetPortraitZoom(FAR_RACES[raceFile or ""] and FAR_ZOOM or 1) -- the game's own close-up
    if m.SetPosition then m:SetPosition(0, 0, 0) end
    m:SetRotation(0)
    if m.SetAnimation then m:SetAnimation(0) end
    return
  end
  -- In the middle before the zoom: the zoom aims the camera at where the model is, so on a model
  -- moved already (Home's, shown again) the move stacked up, further each time.
  m.ownCamera = ownCamera(m) == true or nil -- zoom and move
  if not m.ownCamera then
    if m.SetPosition then m:SetPosition(0, 0, 0) end
    ns.aimPortrait(m)
    ns.movePortrait(m)
  end
  ns.turnPortrait(m)
  ns.tiltPortrait(m)
  if closeUp and m.SetAnimation then m:SetAnimation(homeAnim()) end -- Home plays it, looping
  if not moving then
    ns.dressWeapons(m)
    ns.posePortrait(m)
  end
end

-- The ranged weapon (bow, gun, crossbow, thrown, wand in the ranged slot) and the hand it's held
-- in: bows in the left (off) hand, the rest in the right. nil without one (or on Retail, which has
-- no ranged slot).
local RANGED_SLOT, BOW = 18, 2
local function rangedWeapon()
  local link = GetInventoryItemLink and GetInventoryItemLink("player", RANGED_SLOT)
  if not link or not GetItemInfoInstant then return nil end
  local _, _, _, _, _, classID, subID = GetItemInfoInstant(link)
  if classID ~= 2 then return nil end -- a relic, idol or totem isn't held
  return link, subID == BOW and "SECONDARYHANDSLOT" or "MAINHANDSLOT"
end
function ns.hasRangedWeapon() return rangedWeapon() ~= nil end

-- The picture's weapons, per character: "away", "out" (melee) or "ranged" (the ranged weapon in
-- hand, where there is one). nil until picked, and then they follow the animation: ranged for the
-- bow, gun and throwing ones, out for the other fighting ones, away for the rest.
local WEAPONS_OUT, WEAPONS_RANGED = {}, {}
for _, id in ipairs({ 26, 27, 56, 9, 17, 18, 87, 57, 58, 126, 59, 24, 21, 22, 30 }) do WEAPONS_OUT[id] = true end
for _, id in ipairs({ 29, 48, 108, 46, 49, 107 }) do WEAPONS_RANGED[id] = true end
function ns.portraitWeapons()
  local v = charGet("portraitSheathe")
  if v ~= "out" and v ~= "away" and v ~= "ranged" then
    local anim = ns.portraitAnim()
    v = WEAPONS_RANGED[anim] and "ranged" or WEAPONS_OUT[anim] and "out" or "away"
  end
  if v == "ranged" and not rangedWeapon() then v = "out" end
  return v
end

-- "away", "out" or "ranged"; nil: follow the animation.
function ns.setPortraitWeapons(key)
  charSet("portraitSheathe", (key == "away" or key == "out" or key == "ranged") and key or nil)
end

-- The weapons on a model that can show them (a DressUpModel): away or drawn, and for ranged the
-- ranged weapon put in its hand, as the game only draws the melee ones. Once per load (ns.loadPlayer),
-- and only once the character has loaded (m.unitLoaded, set by OnModelLoaded): tried on before, the
-- load dressed the model in your own gear again and the picture held the sword (2026-12-19).
function ns.dressWeapons(m)
  if not m.SetSheathed then return end
  local weapons = ns.portraitWeapons()
  m:SetSheathed(weapons == "away")
  if weapons ~= "ranged" or not (m.dressUp and m.TryOn) then return end
  local link, hand = rangedWeapon()
  if not link or m.rangedOn == link or not m.unitLoaded then return end
  m.rangedOn = link
  for _, slot in ipairs({ 16, 17, RANGED_SLOT }) do pcall(m.UndressSlot, m, slot) end
  pcall(m.TryOn, m, link, hand)
end

-- Loads your character afresh on a model (its weapons as you wear them), then frames it.
function ns.loadPlayer(m)
  m.rangedOn, m.unitLoaded = nil, false
  m:ClearModel()
  m:SetUnit("player")
  ns.dressWeapons(m) -- before the framing, so a ranged weapon starts loading first
  ns.framePortrait(m)
end

-- Holds a model showing "player" still at this character's animation and pose.
function ns.posePortrait(m)
  if m.FreezeAnimation then m:FreezeAnimation(ns.portraitAnim(), 0, math.floor(ns.portraitPose() / 100 * POSE_MS)) end
end

-- nil: back to the default.
function ns.setPortraitZoom(z)
  if z then z = clamp(z, ns.PORTRAIT_ZOOM_MIN, 1) end
  charSet("portraitZoom", (z and math.abs(z - ns.portraitZoomDefault()) > 0.001) and z or nil)
end

function ns.portraitEveryShared()
  return type(WoWCharacterTrackerDB) == "table" and WoWCharacterTrackerDB.portraitEveryShared == true
end

function ns.portraitEvery()
  if ns.portraitEveryShared() then return tonumber(WoWCharacterTrackerDB.portraitEveryAll) or 0 end
  local every, guid = portraitTable("portraitEvery"), myGuid()
  return every and guid and tonumber(every[guid]) or 0
end

function ns.setPortraitEvery(days)
  if ns.portraitEveryShared() then
    WoWCharacterTrackerDB.portraitEveryAll = days ~= 0 and days or nil
    return
  end
  local every, guid = portraitTable("portraitEvery"), myGuid()
  if every and guid then every[guid] = days ~= 0 and days or nil end
end

-- One setting for every character: it starts from this character's.
function ns.setPortraitEveryShared(on)
  local db = WoWCharacterTrackerDB
  if type(db) ~= "table" then return end
  if on and not db.portraitEveryShared then
    local mine = ns.portraitEvery()
    db.portraitEveryAll = mine ~= 0 and mine or nil
  end
  db.portraitEveryShared = on and true or nil
end

-- The interval only holds back a No background picture: the round one is small enough to go
-- every login.
local function intervalFor(style) return CLEAR_SIZES[style] and ns.portraitEvery() or 0 end

-- Never: no picture without being asked.
function ns.portraitNever() return intervalFor(ns.portraitStyle()) < 0 end

-- Head or shoulders changed (or a new look with Never picked) on a No background style: a chat line on
-- how to take a new picture, since gear alone doesn't take one (a hat taken off stayed in the
-- picture until the next one was due). At most once every 10 minutes, not for the gear put on at login.
local lastLookLine = 0
function ns.lookChanged()
  if not checkedIn or not CLEAR_SIZES[ns.portraitStyle()] or time() - lastLookLine < 600 then return end
  lastLookLine = time()
  ns.say("Your look changed. Type /wct picture for a new character picture in the app.")
end

-- When, and in which style (portraitStyleAt by GUID), this character's picture was last taken.
function ns.portraitTaken(style)
  local at, styles, guid = portraitTable("portraitAt"), portraitTable("portraitStyleAt"), myGuid()
  if at and guid then at[guid] = time() end
  if styles and guid then styles[guid] = style end
end

-- Right after the loading screen at login or /reload: the picture, unless this character's was taken
-- within its interval; then the check-in carries none either.
function ns.loginPortrait()
  local days = intervalFor(ns.portraitStyle())
  if days < 0 then
    portraitSent = true -- Never: the check-in carries none either
    return
  end
  local at = days > 0 and portraitTable("portraitAt")
  local last = at and at[myGuid() or ""]
  -- A picture taken in another style (picked since, here or in the app; or kept from before styles
  -- were remembered) is taken again whatever the interval: picking Max HD didn't change a character's
  -- picture until its interval ran out (2026-12-21).
  local styles = days > 0 and portraitTable("portraitStyleAt")
  local sameStyle = styles and styles[myGuid() or ""] == ns.portraitStyle()
  -- A character the app has no picture of (a new PC, a cleared folder) takes it whatever the interval.
  if last and sameStyle and time() - last < days * 86400 and (not ns.portraitSlot or ns.portraitSlot(myGuid())) then
    portraitSent = true
    return
  end
  ns.sendPortrait(true)
end

-- An event that only goes live, never into the saved file (the check-in, /wct test), with
-- everything characterInfo knows (the check-in carries the talent export).
function ns.liveEvent(kind)
  local e = ns.characterInfo()
  e.kind, e.at = kind, time()
  e.id = ns.eventId(e.guid, kind, e.at)
  return e
end
