-- Friends' pins on the world map: drawing only, FriendMap.lua knows the positions. Our own data
-- provider and pin template on WorldMapFrame, nothing of Blizzard's replaced. The map's AcquirePin
-- sets right-click pass-through on every pin (SetPassThroughButtons, a known taint source), so our
-- pins skip that and take mouse-over only: clicks reach the map on their own.
local ADDON, ns = ...

local TEMPLATE = "WoWCharacterTrackerFriendPinTemplate"
local SIZE = 24 -- a round picture with no ring (author, 2026-12-21: bigger, no border)
local REFRESH = 5 -- seconds between redraws while the map is open, so pins fade and go
local CIRCLE = "Interface\\CharacterFrame\\TempPortraitAlphaMask"
local WHITE = "Interface\\Buttons\\WHITE8X8"

local provider
local redrawing = false
local mapButton -- shows or hides friends, on the map itself
local testPin -- /wct testpin: a made-up friend, memory only

-- Where a pin falls on the shown map: x, y in 0..1, or nil. Through world coordinates for the maps
-- above the friend's (continent, world); never on dungeon maps.
function ns.pinSpot(pin, shownMapID)
  if pin.mapID == shownMapID then return pin.x, pin.y end
  if not (C_Map and C_Map.GetMapInfo and C_Map.GetWorldPosFromMapPos and C_Map.GetMapPosFromWorldPos and CreateVector2D) then return nil end
  local info = C_Map.GetMapInfo(shownMapID)
  local dungeon = (Enum and Enum.UIMapType and Enum.UIMapType.Dungeon) or 4
  if not info or (info.mapType or dungeon) >= dungeon then return nil end
  local continentID, world = C_Map.GetWorldPosFromMapPos(pin.mapID, CreateVector2D(pin.x, pin.y))
  if not continentID or not world then return nil end
  local _, spot = C_Map.GetMapPosFromWorldPos(continentID, world, shownMapID)
  if not spot or spot.x < 0 or spot.x > 1 or spot.y < 0 or spot.y > 1 then return nil end
  return spot.x, spot.y
end

local function classColor(file)
  local c = file and RAID_CLASS_COLORS and RAID_CLASS_COLORS[file]
  if c then return c.r, c.g, c.b end
  return 0.8, 0.8, 0.8
end

-- The game's round class icon ("classicon-warrior"), or nil on a client without that atlas.
function ns.pinIcon(classFile)
  if type(classFile) ~= "string" or not (GetClassAtlas and C_Texture and C_Texture.GetAtlasInfo) then return nil end
  local atlas = GetClassAtlas(classFile:lower())
  if atlas and C_Texture.GetAtlasInfo(atlas) then return atlas end
  return nil
end

-- A round texture filling the pin.
local function circle(pin)
  local t = pin:CreateTexture(nil, "ARTWORK")
  t:SetAllPoints()
  local mask = pin:CreateMaskTexture()
  mask:SetTexture(CIRCLE, "CLAMPTOBLACKADDITIVE", "CLAMPTOBLACKADDITIVE")
  mask:SetAllPoints(t)
  t:AddMaskTexture(mask)
  return t
end

-- Distances: "meters" or "yards", an In game setting; "auto" (or none) is yards in the Americas
-- region and meters everywhere else.
local YARD = 0.9144
local US_REGION = 1

function ns.distanceUnit()
  local unit = ns.setting and ns.setting("distanceUnit")
  if unit == "meters" or unit == "yards" then return unit end
  local region = GetCurrentRegion and GetCurrentRegion()
  return region == US_REGION and "yards" or "meters"
end

local COMPASS = { "east", "northeast", "north", "northwest", "west", "southwest", "south", "southeast" }

local function world(mapID, x, y)
  local continent, pos = C_Map.GetWorldPosFromMapPos(mapID, CreateVector2D(x, y))
  if continent and pos then return continent, pos.x, pos.y end
  return nil
end

-- How far a friend is from you in yards and which way, or nil unless you're both on one continent.
-- East and north come from your map's own edges, so no world axis order is assumed.
function ns.friendDistance(myMapID, myX, myY, pin)
  if not (C_Map and C_Map.GetWorldPosFromMapPos and CreateVector2D) then return nil end
  local mine, ax, ay = world(myMapID, myX, myY)
  local theirs, bx, by = world(pin.mapID, pin.x, pin.y)
  if not mine or mine ~= theirs then return nil end
  local dx, dy = bx - ax, by - ay
  local yards = math.sqrt(dx * dx + dy * dy)
  local _, wx, wy = world(myMapID, 0, 0.5)
  local _, ex, ey = world(myMapID, 1, 0.5)
  local _, nx, ny = world(myMapID, 0.5, 0)
  local _, sx, sy = world(myMapID, 0.5, 1)
  if not (wx and ex and nx and sx) then return yards, nil end
  local east = dx * (ex - wx) + dy * (ey - wy)
  local north = dx * (nx - sx) + dy * (ny - sy)
  local eastLen = math.sqrt((ex - wx) ^ 2 + (ey - wy) ^ 2)
  local northLen = math.sqrt((nx - sx) ^ 2 + (ny - sy) ^ 2)
  if eastLen == 0 or northLen == 0 then return yards, nil end
  local angle = math.deg((math.atan2 or math.atan)(north / northLen, east / eastLen))
  return yards, COMPASS[math.floor((angle + 22.5) / 45) % 8 + 1]
end

-- "1,250"
local function grouped(n)
  local s = tostring(n)
  while true do
    local done
    s, done = s:gsub("^(%d+)(%d%d%d)", "%1,%2")
    if done == 0 then return s end
  end
end

-- "About 350 m northeast", "About 1.2 km south", "About 1,250 yd west", "Right next to you".
function ns.distanceText(yards, direction, unit)
  if yards < 15 then return "Right next to you" end
  local text
  if unit == "yards" then
    text = grouped(math.floor(yards / 10 + 0.5) * 10) .. " yd"
  else
    local meters = yards * YARD
    if meters >= 1000 then
      text = string.format("%.1f km", meters / 1000)
    else
      text = math.floor(meters / 10 + 0.5) * 10 .. " m"
    end
  end
  return "About " .. text .. (direction and (" " .. direction) or "")
end

-- The distance line for a pin, or nil when you're not on its continent (or in an instance).
function ns.pinDistance(pin)
  if not ns.myMapPosition then return nil end
  local ok, mapID, x, y = pcall(ns.myMapPosition)
  if not ok or not mapID then return nil end
  local yards, direction = ns.friendDistance(mapID, x, y, pin)
  return yards and ns.distanceText(yards, direction, ns.distanceUnit()) or nil
end

-- The tooltip of a pin (a row of ns.friendPins), as { text, r, g, b } lines after the label: the
-- character (with what they share: spec, item level, XP, professions), the zone, how far away (only
-- on your continent), another layer or realm, and how old the position is.
function ns.pinLines(f, zone, distance)
  local c = f.shared or {}
  local lines = {}
  local function add(text, r, g, b) lines[#lines + 1] = { text, r, g, b } end
  local className = c.class or (LOCALIZED_CLASS_NAMES_MALE and f.classFile and LOCALIZED_CLASS_NAMES_MALE[f.classFile])
  local level = f.level or c.level
  local r, g, b = classColor(f.classFile)
  local name = c.char and ns.fullName(c) or f.character or "?"
  local what = ""
  for _, part in ipairs({ c.spec, className }) do
    if part and part ~= "" then what = what .. " " .. part end
  end
  add(string.format("%s, level %s%s", name, tostring(level or "?"), what), r, g, b)
  if zone then add(zone, 0.8, 0.8, 0.8) end
  if distance then add(distance, 0.8, 0.8, 0.8) end
  local facts = {}
  local ilvl = tonumber(c.ilvl) -- rounded like ui.itemLevelText (Ui.lua), which this file can't reach
  if ilvl and ilvl > 0 then facts[#facts + 1] = "Item level " .. math.floor(ilvl + 0.5) end
  local percent = ns.levelPercent(c, level) -- nil when what they shared is from another level
  if percent then facts[#facts + 1] = string.format("%d%% into level %d", percent, level) end
  if #facts > 0 and c.at then facts[#facts + 1] = "updated " .. ns.ago(c.at) end
  if #facts > 0 then add(table.concat(facts, "  ·  "), 0.9, 0.9, 0.9) end
  if c.professions and c.professions ~= "" then add(c.professions, 0.9, 0.9, 0.9) end
  -- Orange where you can't meet them, green on your own layer.
  if f.realmNote then
    if f.otherRealm then add(f.realmNote, 1, 0.6, 0.2) else add(f.realmNote, 0.45, 0.85, 0.5) end
  end
  local ago = ns.ago(time() - (f.age or 0))
  add(f.faded and ("Last seen " .. ago) or ago, 0.6, 0.6, 0.6)
  return lines
end

-- Filled in once the map's own mixins exist (attach); the XML template names it.
WoWCharacterTrackerFriendPinMixin = {}
local Pin = WoWCharacterTrackerFriendPinMixin

local function buildPin()
  Mixin(Pin, MapCanvasPinMixin)

  function Pin:OnLoad()
    self:SetSize(SIZE, SIZE)
    self:UseFrameLevelType("PIN_FRAME_LEVEL_GROUP_MEMBER")
    self:SetScalingLimits(1, 1.0, 1.2)
    self.icon = circle(self)
  end

  -- Round, with no ring: the character's picture when the app sent one, else the class icon, else a
  -- class colored dot. Another realm or layer: greyed out.
  function Pin:OnAcquired(friend, x, y)
    self.friend = friend
    self:SetPosition(x, y)
    local r, g, b = classColor(friend.classFile)
    local picture = ns.portraitFile(friend.guid)
    local atlas = not picture and ns.pinIcon(friend.classFile)
    if picture then
      self.icon:SetTexture(picture)
      self.icon:SetTexCoord(0, 1, 0, 1)
      self.icon:SetVertexColor(1, 1, 1)
    elseif atlas then
      self.icon:SetAtlas(atlas)
      self.icon:SetVertexColor(1, 1, 1)
    else
      self.icon:SetTexture(WHITE)
      self.icon:SetTexCoord(0, 1, 0, 1) -- a reused pin may still have the atlas's
      self.icon:SetVertexColor(r, g, b)
    end
    if self.icon.SetDesaturated then self.icon:SetDesaturated(friend.otherRealm and true or false) end
    self:SetAlpha(friend.faded and 0.45 or 1)
  end

  -- Blizzard's sets pass-through buttons (see the top); ours has no clicks to pass.
  function Pin:CheckMouseButtonPassthrough() end

  function Pin:OnMouseEnter()
    local f = self.friend
    if not (f and GameTooltip) then return end
    GameTooltip:SetOwner(self, "ANCHOR_RIGHT")
    GameTooltip:SetText(f.label, 1, 1, 1)
    local info = C_Map.GetMapInfo and C_Map.GetMapInfo(f.mapID)
    for _, line in ipairs(ns.pinLines(f, info and info.name, ns.pinDistance(f))) do
      GameTooltip:AddLine(line[1], line[2], line[3], line[4])
    end
    GameTooltip:Show()
  end

  function Pin:OnMouseLeave()
    if GameTooltip then GameTooltip:Hide() end
  end
end

local function buildProvider()
  local p = CreateFromMixins(MapCanvasDataProviderMixin)
  function p:RemoveAllData() self:GetMap():RemoveAllPinsByTemplate(TEMPLATE) end
  function p:RefreshAllData()
    self:RemoveAllData()
    local map = self:GetMap()
    local shown = map and map:GetMapID()
    if not shown or not ns.mapShows("friends") then return end
    local pins = ns.friendPins and ns.friendPins() or {}
    if testPin then pins[#pins + 1] = testPin end
    for _, friend in ipairs(pins) do
      local x, y = ns.pinSpot(friend, shown)
      if x then map:AcquirePin(TEMPLATE, friend, x, y) end
    end
  end
  return p
end

-- The button on the map -----------------------------------------------------------------------
-- In the map's top right corner, where the game has its own round buttons (filters and the map pin
-- on Retail) and other addons add theirs: the first free place from the right.
local BACKING = "Interface\\Minimap\\UI-Minimap-Background" -- the game's dark disc: our logo is see-through
local PLACE = 32       -- one button's width
local PLACES = 8
local BUTTON_LEVEL = 9000 -- above the map's pins, which go up in the thousands

-- The small frames sitting on the map now, as { left, right, bottom, top } on the screen.
local function buttonsOnMap()
  local out = {}
  for _, f in ipairs({ WorldMapFrame:GetChildren() }) do
    if f ~= mapButton and not (f.IsForbidden and f:IsForbidden()) and f:IsShown() then
      local left, bottom, width, height = f:GetScaledRect()
      if left and width > 0 and width <= 2 * PLACE * f:GetEffectiveScale() and height <= 2 * PLACE * f:GetEffectiveScale() then
        out[#out + 1] = { left, left + width, bottom, bottom + height }
      end
    end
  end
  return out
end

local function placeButton()
  local area = WorldMapFrame.ScrollContainer or WorldMapFrame
  local left, bottom, width, height = area:GetScaledRect()
  local place = 0
  if left then
    local scale, taken = mapButton:GetEffectiveScale(), buttonsOnMap()
    local top = bottom + height - 2 * scale
    local function free(n)
      local r = left + width - (4 + n * PLACE) * scale
      local l = r - PLACE * scale
      for _, b in ipairs(taken) do
        -- A pixel of overlap is still next to each other.
        if b[1] < r - 1 and b[2] > l + 1 and b[3] < top - 1 and b[4] > top - PLACE * scale + 1 then return false end
      end
      return true
    end
    while place < PLACES and not free(place) do place = place + 1 end
  end
  mapButton:ClearAllPoints()
  mapButton:SetPoint("TOPRIGHT", area, "TOPRIGHT", -4 - place * PLACE, -2)
end

local function buttonTooltip()
  local on = ns.mapShows("friends")
  GameTooltip:SetOwner(mapButton, "ANCHOR_LEFT")
  GameTooltip:SetText("Friends on the map", 1, 1, 1)
  GameTooltip:AddLine(on and "Shown. Click to hide them." or "Hidden. Click to show them.")
  if not on then GameTooltip:AddLine("Friends you share your position with still see you.", 0.6, 0.6, 0.6) end
  GameTooltip:Show()
end

-- Full color while friends show, logo and ring grey while hidden; gone when no friend could be on the map.
local function drawButton()
  if not mapButton then return end
  mapButton:SetShown(testPin ~= nil or ns.friendsCanBeOnMap())
  local on = ns.mapShows("friends")
  mapButton.icon:SetDesaturated(not on)
  mapButton.icon:SetAlpha(on and 1 or 0.4)
  mapButton.border:SetDesaturated(not on)
  if GameTooltip and GameTooltip:IsOwned(mapButton) then buttonTooltip() end
end

local function createButton()
  mapButton = ns.roundButton("WoWCharacterTrackerMapButton", WorldMapFrame, ns.ICON)
  -- A little bigger than on the minimap: the logo is wide, so it still fits the ring.
  mapButton.icon:SetDrawLayer("ARTWORK")
  mapButton.icon:SetSize(22, 22)
  mapButton.icon:SetPoint("TOPLEFT", 5, -5)
  local backing = mapButton:CreateTexture(nil, "BACKGROUND")
  backing:SetSize(24, 24)
  backing:SetPoint("CENTER", mapButton.icon, "CENTER")
  backing:SetTexture(BACKING)
  mapButton:SetFrameLevel(BUTTON_LEVEL)
  mapButton:SetScript("OnClick", function() ns.setMapShows("friends", not ns.mapShows("friends")) end)
  mapButton:SetScript("OnEnter", buttonTooltip)
  mapButton:SetScript("OnLeave", function() GameTooltip:Hide() end)
end

local function redraw()
  if not (provider and WorldMapFrame:IsShown()) then
    redrawing = false
    return
  end
  ns.friendPinsChanged()
  C_Timer.After(REFRESH, redraw)
end

local function startRedrawing()
  if redrawing then return end
  redrawing = true
  C_Timer.After(REFRESH, redraw)
end

local function mapOpened()
  drawButton()
  placeButton()
  ns.setMapOpen(true)
  startRedrawing()
end

-- FriendMap.lua: a position came or went, or friends were hidden or shown.
function ns.friendPinsChanged()
  if not (provider and WorldMapFrame and WorldMapFrame:IsShown()) then return end
  provider:RefreshAllData()
  drawButton()
end

-- A test friend a little east of you, to try the map without anyone online. True when placed, false
-- when removed, nil without a position (an instance).
function ns.toggleTestPin()
  if testPin then
    testPin = nil
    ns.friendPinsChanged()
    return false
  end
  local ok, mapID, x, y = pcall(ns.myMapPosition)
  if not ok or not mapID then return nil end
  local _, classFile = UnitClass("player")
  testPin = { label = "Test pin", character = "Test friend", classFile = classFile, level = UnitLevel("player"),
    mapID = mapID, x = math.min(1, x + 0.03), y = y, age = 0 }
  ns.friendPinsChanged()
  return true
end

-- Adds the pins to the world map once it exists (PLAYER_LOGIN, or when Blizzard_WorldMap loads).
function ns.attachMapPins()
  if provider or not (WorldMapFrame and WorldMapFrame.AddDataProvider and MapCanvasDataProviderMixin and MapCanvasPinMixin
    and Mixin and CreateFromMixins) then return false end
  buildPin()
  provider = buildProvider()
  WorldMapFrame:AddDataProvider(provider)
  createButton()
  WorldMapFrame:HookScript("OnShow", mapOpened)
  WorldMapFrame:HookScript("OnHide", function() ns.setMapOpen(false) end)
  if WorldMapFrame:IsShown() then mapOpened() end
  return true
end
