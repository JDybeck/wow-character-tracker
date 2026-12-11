-- The box at login that asks which picture of your character the app should use (the In game
-- setting portraitStyle, LiveGrid.lua ns.portraitStyle): the game's round portrait, see-through, or
-- the armory's. It shows while the app says "ask" (it hasn't been picked since this choice came),
-- with a live preview of the first two, out of combat, right after login. Picked
-- once, here or in the app or the addon's Settings tab, it never shows again. Closing it without a
-- pick asks again at the next login.
local ADDON, ns = ...
local ui = ns.ui
local C = ui.COLOR

ns.PORTRAIT_STYLES = {
  { "round", "Round", "The game's round portrait. A small one shows at the top of the screen for one frame at login." },
  { "clear", "No background, small", "Just your character, no background. Two small ones show at the side of the screen for one frame at login." },
  { "clearhd", "No background", "Just your character, no background, sharp. Two bigger ones show at the side of the screen for one frame at login." },
  { "none", "Armory", "Blizzard's armory picture. Nothing shows in game, but it can be days old and new characters may have none." },
}

local box

-- Picked: saved like any In game setting, and a picture taken now when one is wanted (the
-- check-in went without one while it was "ask").
local function pick(style)
  ns.editSettings(function(s) s.portraitStyle = style end)
  if box then box:Hide() end
  if style ~= "none" and ns.sendPortrait then ns.sendPortrait() end
end

local CARD_W, PREVIEW = 140, 64

local function buildBox()
  if box then return box end
  box = CreateFrame("Frame", nil, UIParent)
  box:SetSize(#ns.PORTRAIT_STYLES * (CARD_W + 10) + 10, 270)
  box:SetFrameStrata("DIALOG")
  box:SetClampedToScreen(true)
  box:EnableMouse(true)
  box:SetPoint("TOP", UIParent, "TOP", 0, -140)
  ui.box(box, C.window, C.border)

  local title = ui.text(box, "GameFontNormal", "Your character's picture in the app")
  title:SetPoint("TOPLEFT", 12, -10)
  local line = ui.text(box, "GameFontHighlightSmall", "The app takes it from a screenshot at login. You can change it later in Settings.")
  line:SetPoint("TOPLEFT", title, "BOTTOMLEFT", 0, -4)
  local close = ui.button(box, "x", 22, function() box:Hide() end)
  close:SetPoint("TOPRIGHT", -8, -8)

  for i, style in ipairs(ns.PORTRAIT_STYLES) do
    local card = CreateFrame("Frame", nil, box)
    card:SetSize(CARD_W, 168)
    card:SetPoint("TOPLEFT", box, "TOPLEFT", 10 + (i - 1) * (CARD_W + 10), -52)
    ui.box(card, C.card, C.border)

    -- The previews: the game's portrait, and the 3D model on the box's own background.
    local spot = CreateFrame("Frame", nil, card)
    spot:SetSize(PREVIEW, PREVIEW)
    spot:SetPoint("TOP", card, "TOP", 0, -8)
    if style[1] == "round" then
      spot.tex = spot:CreateTexture(nil, "ARTWORK")
      spot.tex:SetAllPoints()
    elseif style[1] == "clear" or style[1] == "clearhd" then
      local ok, model = pcall(CreateFrame, "PlayerModel", nil, spot)
      if ok and model then
        model:SetAllPoints()
        spot.model = model
      end
    else
      spot.tex = spot:CreateTexture(nil, "ARTWORK")
      spot.tex:SetAllPoints()
      spot.armory = true
    end
    card.spot = spot

    local name = ui.text(card, "GameFontNormal", style[2])
    name:SetPoint("TOP", spot, "BOTTOM", 0, -6)
    local about = ui.text(card, "GameFontHighlightSmall", style[3])
    about:SetPoint("TOPLEFT", card, "TOPLEFT", 8, -(8 + PREVIEW + 26))
    about:SetPoint("RIGHT", card, "RIGHT", -8, 0)
    about:SetJustifyH("LEFT")
    local b = ui.button(card, "Use this", CARD_W - 16, function() pick(style[1]) end, i == 1 and "primary" or nil)
    b:SetPoint("BOTTOM", card, "BOTTOM", 0, 8)
    box["card" .. i] = card
  end
  -- How often this character's picture is taken again at login (LiveGrid.lua ns.portraitEvery):
  -- per character, changed later in the Settings tab.
  local every = ui.text(box, "GameFontHighlight", "New picture")
  every:SetPoint("BOTTOMLEFT", box, "BOTTOMLEFT", 12, 16)
  local choice = ui.choice(box, ns.PORTRAIT_EVERY, ns.portraitEvery, ns.setPortraitEvery, 88)
  choice:SetPoint("LEFT", every, "LEFT", 100, 0)
  box.every = choice
  box:Hide()
  return box
end

-- Fills the previews with how you look now.
local function preview(f)
  for i = 1, #ns.PORTRAIT_STYLES do
    local spot = f["card" .. i].spot
    if spot.model then
      pcall(function()
        spot.model:ClearModel()
        spot.model:SetUnit("player")
        spot.model:SetPortraitZoom(1)
        spot.model:SetRotation(0)
      end)
    elseif spot.armory then
      local _, classFile = UnitClass("player")
      ui.classIcon(spot.tex, classFile)
    elseif SetPortraitTexture then
      pcall(SetPortraitTexture, spot.tex, "player")
    end
  end
end

-- Asks when it's still to be picked, with the app on the other end (only an app that offers the
-- choice writes "ask"). In a fight it waits for the fight to end.
function ns.askPortraitStyle()
  if ns.portraitStyle() ~= "ask" or not ns.hasApp() then return end
  if InCombatLockdown() then
    C_Timer.After(5, ns.askPortraitStyle)
    return
  end
  local f = buildBox()
  preview(f)
  f.every.draw()
  f:Show()
end
