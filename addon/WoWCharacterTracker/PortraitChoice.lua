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
        ns.aimPortrait(spot.model)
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

-- Settings > Picture: the style; how close the camera is, the pose it holds and which way the
-- character faces (per character), beside a preview of what a No background picture takes, held
-- still like the picture; how often a new one is taken, and one now. Returns the lowest control.
local ZOOM_PREVIEW = 168 -- as tall as the three sliders and the buttons beside it

local function aimed(model)
  pcall(function()
    model:ClearModel()
    model:SetUnit("player")
    ns.aimPortrait(model)
    ns.turnPortrait(model)
    ns.posePortrait(model) -- still, on the frame the picture takes
  end)
end

function ns.buildPictureSettings(p)
  local title = ui.heading(p, "Character picture")
  local hint = ui.hint(p, "The app takes it from a screenshot when you log in.", title)
  local styles = {}
  for i, style in ipairs(ns.PORTRAIT_STYLES) do styles[i] = { style[1], style[2] } end
  local styleLabel = ui.labeledChoice(p, hint, 0, -14, "Style", styles, ns.portraitStyle,
    function(key)
      ns.editSettings(function(s) s.portraitStyle = key end)
      if key ~= "none" then ns.sendPortrait() end
      ui.refresh(p) -- Framing shows for the No background styles only
    end, 130) -- room for "No background, small"

  -- The preview, and beside it How close, Pose and Turn.
  local zoomTitle = ui.heading(p, "Framing", styleLabel, -(ui.SECTION_GAP - 4))
  local zoomHint = ui.hint(p, "For No background pictures, saved for this character. How close: lower shows more of your character.", zoomTitle)
  local spot = CreateFrame("Frame", nil, p)
  spot:SetSize(ZOOM_PREVIEW, ZOOM_PREVIEW)
  spot:SetPoint("TOPLEFT", zoomHint, "BOTTOMLEFT", 0, -10)
  ui.box(spot, C.card, C.border)
  local ok, model = pcall(CreateFrame, "PlayerModel", nil, spot)
  if ok and model then
    model:SetPoint("TOPLEFT", 1, -1)
    model:SetPoint("BOTTOMRIGHT", -1, 1)
    -- Loaded only while it's on screen: the window closed (or another view) unloads it.
    spot:SetScript("OnShow", function() aimed(model) end)
    spot:SetScript("OnHide", function() pcall(model.ClearModel, model) end)
  else
    model = nil
  end
  local slider = ui.slider(p, "How close",
    function() return math.floor(ns.portraitZoom() * 100 + 0.5) end,
    function(v)
      ns.setPortraitZoom(v / 100)
      if model then pcall(model.SetPortraitZoom, model, ns.portraitZoom()) end
    end, math.floor(ns.PORTRAIT_ZOOM_MIN * 100 + 0.5))
  slider:SetPoint("TOPLEFT", spot, "TOPRIGHT", 20, -18)
  -- Animation: which one the pose is a moment of, right of the sliders.
  local animLabel = ui.text(p, "GameFontHighlight", "Animation")
  animLabel:SetPoint("BOTTOMLEFT", slider, "TOPRIGHT", 70, 4)
  local anim = ui.dropdown(p, ns.PORTRAIT_ANIMS, ns.portraitAnim, function(id)
    ns.setPortraitAnim(id)
    if model then pcall(ns.posePortrait, model) end
  end, 110)
  anim:SetPoint("TOPLEFT", animLabel, "BOTTOMLEFT", 0, -6)
  -- Pose: which moment of the standing animation the picture holds.
  local pose = ui.slider(p, "Pose",
    function() return ns.portraitPose() end,
    function(v)
      ns.setPortraitPose(v)
      if model then pcall(ns.posePortrait, model) end
    end)
  pose:SetPoint("TOPLEFT", slider, "BOTTOMLEFT", 0, -30)
  -- Turn: which way the character faces, straight at you in the middle.
  local turn = ui.slider(p, "Turn",
    function() return ns.portraitTurn() end,
    function(v)
      ns.setPortraitTurn(v)
      if model then pcall(ns.turnPortrait, model) end
    end, nil, function(v)
      if v == 50 then return "Straight" end
      return v < 50 and "Left" or "Right"
    end)
  turn:SetPoint("TOPLEFT", pose, "BOTTOMLEFT", 0, -30)
  local reset = ui.button(p, "Default", 80, function()
    ns.setPortraitZoom(nil)
    ns.setPortraitPose(nil)
    ns.setPortraitTurn(nil)
    ns.setPortraitAnim(nil)
    anim.draw()
    if model then pcall(ns.posePortrait, model) end
    slider:SetValue(math.floor(ns.portraitZoom() * 100 + 0.5))
    pose:SetValue(0)
    turn:SetValue(50)
  end)
  reset:SetPoint("TOPLEFT", turn, "BOTTOMLEFT", 0, -14)
  -- One now, whatever the interval (also /wct picture), to see the new framing in the app.
  local now = ui.button(p, "Take a new picture now", 170, function() ns.takePortraitNow() end)
  now:SetPoint("LEFT", reset, "RIGHT", 10, 0)
  local framing = { zoomTitle, zoomHint, spot, slider, animLabel, anim, pose, turn, reset, now }

  -- How often the No background picture is taken again at login (per character, or one for all).
  -- Round pictures go every login, so it's for the No background styles too.
  local everyLabel, everyRow = ui.labeledChoice(p, spot, 0, -22, "New picture", ns.PORTRAIT_EVERY, ns.portraitEvery,
    function(days) ns.setPortraitEvery(days) end, 104)
  local shared = ui.checkbox(p, "Same for all characters", "How often a new picture is taken at login.",
    ns.portraitEveryShared, function(on)
      ns.setPortraitEveryShared(on)
      ui.refresh(p)
    end)
  shared:SetPoint("TOPLEFT", everyLabel, "BOTTOMLEFT", -4, -10)
  -- Round: one now, under the style (the only thing it has).
  local roundNow = ui.button(p, "Take a new picture now", 170, function() ns.takePortraitNow() end)
  roundNow:SetPoint("TOPLEFT", styleLabel, "BOTTOMLEFT", 0, -16)
  for _, w in ipairs({ everyLabel, everyRow, shared }) do framing[#framing + 1] = w end

  ui.onRefresh(p, function()
    local style = ns.portraitStyle()
    local clear = style == "clear" or style == "clearhd"
    for _, w in ipairs(framing) do w:SetShown(clear) end
    roundNow:SetShown(style == "round")
  end)
  return shared
end
