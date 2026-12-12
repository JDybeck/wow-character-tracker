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
local WHOLE_PREVIEW = 300 -- a whole character, big enough to place the light box on

local function aimed(model)
  pcall(function()
    model:ClearModel()
    model:SetUnit("player")
    ns.framePortrait(model) -- still, on the frame the picture takes
  end)
end

function ns.buildPictureSettings(p)
  local title = ui.heading(p, "Character picture")
  local hint = ui.hint(p, "The app takes it from a screenshot when you log in. It shows in the app and on your Discord posts.", title)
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
  local zoomHint = ui.hint(p, "For No background pictures, saved for this character. Close-up: drag to move, scroll to zoom in where the mouse is. Whole body: drag the box to move it, drag its corner or scroll on it to size it, scroll beside it to look closer and drag beside it to look around. Right-drag to turn and tilt.", zoomTitle)
  local spot = CreateFrame("Frame", nil, p)
  spot:SetSize(ZOOM_PREVIEW, ZOOM_PREVIEW)
  local fromRow -- Close-up or Whole body, set up once the preview is (it redraws it)
  spot:SetPoint("TOPLEFT", zoomHint, "BOTTOMLEFT", 0, -44)
  ui.box(spot, C.card, C.border)
  local layoutModel, placeBox -- below, once the light box's pieces are there
  local ok, model = pcall(CreateFrame, "PlayerModel", nil, spot)
  if ok and model then
    model:SetPoint("TOPLEFT", 1, -1)
    model:SetPoint("BOTTOMRIGHT", -1, 1)
    -- Loaded only while it's on screen: the window closed (or another view) unloads it.
    spot:SetScript("OnShow", function()
      aimed(model)
      layoutModel() -- the mode or size may have changed while it was hidden
      placeBox()
    end)
    -- A model's camera follows its frame's size: framed again after a resize (Close-up / Whole
    -- body, a closer look).
    pcall(model.SetScript, model, "OnSizeChanged", function(self)
      if self.RefreshCamera then pcall(self.RefreshCamera, self) end
      pcall(ns.framePortrait, self)
    end)
    -- The framing again once the model has loaded: set before, the camera can miss it (the
    -- character was off the preview after switching tabs).
    pcall(model.SetScript, model, "OnModelLoaded", function(self)
      pcall(ns.framePortrait, self)
      layoutModel()
    end)
    spot:SetScript("OnHide", function(self)
      self.dragFrom, self.turnFrom = nil, nil
      pcall(model.ClearModel, model)
    end)
  else
    model = nil
  end
  local slider, turn, tilt -- How close, Turn and Tilt, below; the mouse wheel and right-drag move them too
  -- How close: with clipping, the close-up view's size (0 the whole render, 100 the closest), kept
  -- around its middle; without, the portrait camera's zoom.
  local clips = spot.SetClipsChildren ~= nil
  local function viewToClose(s) return math.floor((1 - s) / (1 - ns.VIEW_MIN) * 100 + 0.5) end
  slider = ui.slider(p, "How close",
    function()
      if clips then return viewToClose(select(3, ns.portraitView())) end
      return math.floor(ns.portraitZoom() * 100 + 0.5)
    end,
    function(v)
      if clips then
        local x, y, s = ns.portraitView()
        if viewToClose(s) == v then return end -- set by the wheel already
        local new = 1 - v / 100 * (1 - ns.VIEW_MIN)
        ns.setPortraitView(x + (s - new) / 2, y + (s - new) / 2, new)
        if layoutModel then layoutModel() end
        return
      end
      ns.setPortraitZoom(v / 100)
      if model then pcall(model.SetPortraitZoom, model, ns.portraitZoom()) end
    end, clips and 0 or math.floor(ns.PORTRAIT_ZOOM_MIN * 100 + 0.5))
  slider:SetPoint("TOPLEFT", spot, "TOPRIGHT", 20, -18)
  -- Whole body: the light box over the whole character, what's outside it dimmed. It's where the
  -- picture is cut from, as shares of the square (ns.portraitCrop), so it matches at any size.
  -- A closer look (the mouse wheel outside the box): the whole-body render is drawn bigger inside the
  -- preview, cut off at its edge, centered on the box. Only a bigger drawing of the same render, not
  -- a closer camera, so the box stays on the same parts of the character. Not saved.
  local over, lb, dims = nil, nil, {}
  local viewZoom, modelWidth = 1, ZOOM_PREVIEW - 2
  local modelLeft, modelTop = 0, 0 -- where the render sits in the preview, past its 1 px border
  local canClip = spot.SetClipsChildren ~= nil -- without it a bigger drawing would spill out: no closer look
  if canClip then spot:SetClipsChildren(true) end
  function layoutModel()
    if not model then return end
    local inner = (spot:GetWidth() or ZOOM_PREVIEW) - 2
    model:ClearAllPoints()
    if not ns.portraitWholeBody() then
      viewZoom = 1
      if not canClip then
        modelWidth, modelLeft, modelTop = inner, 0, 0
        model:SetPoint("TOPLEFT", 1, -1)
        model:SetPoint("BOTTOMRIGHT", -1, 1)
        return
      end
      -- The view's square of the whole-body render fills the preview (kept on the render, so it
      -- always covers it), as in the picture.
      local x, y, s = ns.portraitView()
      modelWidth = inner / s
      modelLeft, modelTop = -x * modelWidth, -y * modelWidth
      if ns.camView(model) then -- the camera on the view (ns.aimView), as in the picture
        model:SetPoint("TOPLEFT", 1, -1)
        model:SetPoint("BOTTOMRIGHT", -1, 1)
        pcall(ns.aimView, model)
        return
      end
      model:SetSize(modelWidth, modelWidth)
      model:SetPoint("TOPLEFT", spot, "TOPLEFT", 1 + modelLeft, -(1 + modelTop))
      return
    end
    modelWidth = inner * viewZoom
    local x, y, size = ns.portraitCrop()
    local function offset(at) -- the box's middle in the preview's middle, the render covering it
      return math.max(inner - modelWidth, math.min(0, inner / 2 - (at + size / 2) * modelWidth))
    end
    modelLeft, modelTop = offset(x), offset(y)
    model:SetSize(modelWidth, modelWidth)
    model:SetPoint("TOPLEFT", spot, "TOPLEFT", 1 + modelLeft, -(1 + modelTop))
  end
  function placeBox()
    if not over then return end
    local whole = ns.portraitWholeBody()
    over:SetShown(whole)
    if not whole then return end
    local w = modelWidth
    local x, y, size = ns.portraitCrop()
    lb:ClearAllPoints()
    lb:SetPoint("TOPLEFT", over, "TOPLEFT", x * w, -y * w)
    lb:SetSize(size * w, size * w)
    for _, d in ipairs(dims) do d:ClearAllPoints() end
    dims[1]:SetPoint("TOPLEFT", over, "TOPLEFT")
    dims[1]:SetPoint("BOTTOMRIGHT", over, "TOPRIGHT", 0, -y * w)
    dims[2]:SetPoint("TOPLEFT", over, "TOPLEFT", 0, -(y + size) * w)
    dims[2]:SetPoint("BOTTOMRIGHT", over, "BOTTOMRIGHT")
    dims[3]:SetPoint("TOPLEFT", over, "TOPLEFT", 0, -y * w)
    dims[3]:SetPoint("BOTTOMRIGHT", lb, "BOTTOMLEFT")
    dims[4]:SetPoint("TOPLEFT", lb, "TOPRIGHT")
    dims[4]:SetPoint("BOTTOMRIGHT", over, "TOPRIGHT", 0, -(y + size) * w)
  end
  if model then
    over = CreateFrame("Frame", nil, spot)
    over:SetAllPoints(model)
    over:SetFrameLevel((model:GetFrameLevel() or 1) + 2)
    for i = 1, 4 do
      dims[i] = over:CreateTexture(nil, "ARTWORK")
      dims[i]:SetColorTexture(0, 0, 0, 0.55)
    end
    lb = CreateFrame("Frame", nil, over)
    ui.box(lb, { 1, 1, 1, 0.04 }, C.accent)
    -- The grip at its bottom right: drag it to size the box, its top left staying put.
    lb.grip = CreateFrame("Frame", nil, lb)
    lb.grip:SetSize(12, 12)
    lb.grip:SetPoint("BOTTOMRIGHT", 1, -1)
    ui.box(lb.grip, C.accent, C.accent)
  end

  -- On the preview: drag to move the light box (whole body), the mouse wheel to zoom, to size the
  -- box or to look closer; right-drag to turn.
  if model then
    spot:EnableMouse(true)
    spot:EnableMouseWheel(true)
    spot:SetScript("OnMouseWheel", function(_, delta)
      if ns.portraitWholeBody() and lb:IsMouseOver() then
        local x, y, size = ns.portraitCrop()
        local new = size - delta * 0.05
        ns.setPortraitCrop(x + (size - new) / 2, y + (size - new) / 2, new) -- around its middle
        layoutModel()
        placeBox()
      elseif ns.portraitWholeBody() then
        viewZoom = canClip and math.max(1, math.min(4, viewZoom + delta * 0.25)) or 1
        layoutModel()
        placeBox()
      elseif canClip then -- closer toward the spot under the mouse, which stays under it
        local scale = spot:GetEffectiveScale()
        local cx, cy = GetCursorPosition()
        local inner = spot:GetWidth() - 2
        local u = math.max(0, math.min(1, (cx / scale - spot:GetLeft() - 1) / inner))
        local v = math.max(0, math.min(1, (spot:GetTop() - cy / scale - 1) / inner))
        local x, y, s = ns.portraitView()
        local new = math.max(ns.VIEW_MIN, math.min(1, s * (1 - delta * 0.1)))
        ns.setPortraitView(x + u * (s - new), y + v * (s - new), new)
        layoutModel()
        slider:SetValue(viewToClose(new))
      else
        slider:SetValue(math.floor(ns.portraitZoom() * 100 + 0.5) + delta * 5)
      end
    end)
    spot:SetScript("OnMouseDown", function(self, button)
      local scale = self:GetEffectiveScale()
      local x, y = GetCursorPosition()
      if button == "RightButton" then -- turns the character: a drag across the preview, all the way
        self.turnFrom = { x / scale, ns.portraitTurn(), y / scale, ns.portraitTilt() }
        return
      end
      if button ~= "LeftButton" then return end
      if not ns.portraitWholeBody() then -- a close-up: the view moves over the render
        if not canClip then return end
        local vx, vy = ns.portraitView()
        self.dragFrom = { x / scale, y / scale, vx, vy, view = true }
        return
      end
      local a1, a2, side = ns.portraitCrop()
      if lb.grip:IsMouseOver() then
        self.dragFrom = { x / scale, y / scale, a1, a2, size = side }
        return
      end
      -- On the box it moves the box; beside it, the character and its box move in the preview
      -- (a closer look), never past the render's edge.
      self.dragFrom = { x / scale, y / scale, a1, a2, not lb:IsMouseOver(), modelLeft, modelTop }
    end)
    spot:SetScript("OnMouseUp", function(self, button)
      if button == "RightButton" then self.turnFrom = nil else self.dragFrom = nil end
    end)
    spot:SetScript("OnUpdate", function(self)
      local scale = self:GetEffectiveScale()
      local x, y = GetCursorPosition()
      local turning = self.turnFrom
      if turning then
        -- Round and round: past the back it comes in from the other side.
        turn:SetValue(math.floor(turning[2] + (x / scale - turning[1]) * 100 / self:GetWidth() + 0.5) % 100)
        if tilt then -- and up or down: the camera's angle
          tilt:SetValue(math.max(0, math.min(100, math.floor(turning[4] + (y / scale - turning[3]) * 100 / self:GetHeight() + 0.5))))
        end
      end
      local from = self.dragFrom
      if not from then return end
      local dx, dy = x / scale - from[1], y / scale - from[2]
      if from.size then -- the grip: as far as the drag goes right or down, kept on the render
        local grow = math.max(dx, -dy) / modelWidth
        ns.setPortraitCrop(from[3], from[4], math.min(from.size + grow, 1 - math.max(from[3], from[4])))
        placeBox()
      elseif from.view then
        local _, _, s = ns.portraitView()
        ns.setPortraitView(from[3] - dx / modelWidth, from[4] + dy / modelWidth, s)
        layoutModel()
      elseif ns.portraitWholeBody() then
        if from[5] then
          local inner = self:GetWidth() - 2
          modelLeft = math.max(inner - modelWidth, math.min(0, from[6] + dx))
          modelTop = math.max(inner - modelWidth, math.min(0, from[7] - dy))
          model:ClearAllPoints()
          model:SetSize(modelWidth, modelWidth)
          model:SetPoint("TOPLEFT", spot, "TOPLEFT", 1 + modelLeft, -(1 + modelTop))
        else
          local _, _, size = ns.portraitCrop()
          ns.setPortraitCrop(from[3] + dx / modelWidth, from[4] - dy / modelWidth, size)
        end
        placeBox() -- the view stays put while dragging; the next zoom centers on the box again
      end
    end)
  end
  fromRow = ui.choice(p, { { "close", "Close-up" }, { "whole", "Whole body" } },
    function() return ns.portraitWholeBody() and "whole" or "close" end,
    function(key)
      ns.setPortraitWholeBody(key == "whole")
      if model and spot:IsShown() then aimed(model) end
      ui.refresh(p) -- How close is for the close-up only
    end, 100)
  fromRow:SetPoint("TOPLEFT", zoomHint, "BOTTOMLEFT", 0, -10)
  -- Animation: which one the pose is a moment of, right of the sliders.
  local animLabel = ui.text(p, "GameFontHighlight", "Animation")
  animLabel:SetPoint("BOTTOMLEFT", slider, "TOPRIGHT", 70, 4)
  local anim, weapons
  anim = ui.dropdown(p, ns.PORTRAIT_ANIMS, ns.portraitAnim, function(id)
    ns.setPortraitAnim(id)
    if model then
      if model.SetSheathed then pcall(model.SetSheathed, model, ns.portraitSheathed()) end
      pcall(ns.posePortrait, model)
    end
    if weapons then weapons.draw() end -- weapons follow the animation until picked
  end, 110)
  anim:SetPoint("TOPLEFT", animLabel, "BOTTOMLEFT", 0, -6)
  -- Weapons: out or away (where the game's model frames can do that).
  if model and model.SetSheathed then
    weapons = ui.choice(p, { { "away", "Sheathed" }, { "out", "Unsheathed" } },
      function() return ns.portraitSheathed() and "away" or "out" end,
      function(key)
        ns.setPortraitSheathed(key == "away")
        pcall(model.SetSheathed, model, ns.portraitSheathed())
        pcall(ns.posePortrait, model)
      end, 90)
    weapons:SetPoint("TOPLEFT", anim, "BOTTOMLEFT", 0, -10)
  end
  -- Pose: which moment of the standing animation the picture holds.
  local pose = ui.slider(p, "Pose",
    function() return ns.portraitPose() end,
    function(v)
      ns.setPortraitPose(v)
      if model then pcall(ns.posePortrait, model) end
    end, nil, function(v) return string.format("%.1f%%", v) end, 0.1) -- 3 ms a step, as fine as the drag goes
  pose:SetPoint("TOPLEFT", slider, "BOTTOMLEFT", 0, -30)
  -- Turn: which way the character faces, straight at you in the middle.
  turn = ui.slider(p, "Turn",
    function() return ns.portraitTurn() end,
    function(v)
      ns.setPortraitTurn(v)
      if model then pcall(ns.turnPortrait, model) end
    end, nil, function(v)
      local deg = math.floor((v - 50) * 3.6 + 0.5)
      if deg == 0 then return "Straight" end
      if math.abs(deg) >= 176 then return "Back" end
      return math.abs(deg) .. "\194\176 " .. (deg < 0 and "left" or "right")
    end, 1)
  turn:SetPoint("TOPLEFT", pose, "BOTTOMLEFT", 0, -30)
  -- Tilt: the camera's angle up or down, where the game can (Model:SetPitch).
  if model and model.SetPitch then
    tilt = ui.slider(p, "Tilt",
      function() return ns.portraitTilt() end,
      function(v)
        ns.setPortraitTilt(v)
        pcall(ns.tiltPortrait, model)
      end, nil, function(v)
        local deg = math.floor((v - 50) * 0.6 + 0.5)
        if deg == 0 then return "Level" end
        return math.abs(deg) .. "\194\176 " .. (deg < 0 and "down" or "up")
      end, 1)
    tilt:SetPoint("TOPLEFT", turn, "BOTTOMLEFT", 0, -30)
  end
  local reset = ui.button(p, "Default", 80, function()
    ns.setPortraitZoom(nil)
    ns.setPortraitPose(nil)
    ns.setPortraitTurn(nil)
    ns.setPortraitTilt(nil)
    ns.setPortraitAnim(nil)
    ns.setPortraitSheathed(nil)
    if weapons then weapons.draw() end
    ns.setPortraitCrop(nil)
    ns.setPortraitView(nil)
    viewZoom = 1
    layoutModel()
    placeBox()
    anim.draw()
    if model then pcall(ns.posePortrait, model) end
    ui.refresh(p) -- the sliders show the defaults
  end)
  reset:SetPoint("TOPLEFT", tilt or turn, "BOTTOMLEFT", 0, -14)
  -- One now, whatever the interval (also /wct picture), to see the new framing in the app.
  local now = ui.button(p, "Take a new picture now", 170, function() ns.takePortraitNow() end)
  now:SetPoint("LEFT", reset, "RIGHT", 10, 0)
  local framing = { zoomTitle, zoomHint, fromRow, spot, slider, animLabel, anim, pose, turn, reset, now }
  if weapons then framing[#framing + 1] = weapons end
  if tilt then framing[#framing + 1] = tilt end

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
  -- Home's live model: this framing (zoom and turn), or the standard close-up facing you.
  local homeStandard = ui.checkbox(p, "Use standard for Home", "Home shows your character close up and facing you, not with this framing.",
    ns.portraitHomeStandard, function(on)
      ns.setPortraitHomeStandard(on)
      ui.refresh(p) -- Home animation is for this framing only
    end)
  homeStandard:SetPoint("TOPLEFT", shared, "BOTTOMLEFT", 0, -22)
  -- Not standard: which animation Home plays (the same list and drop-down as the picture's).
  local homeAnimItems = { { ns.HOME_SAME, "Same as picture" } }
  for _, a in ipairs(ns.PORTRAIT_ANIMS) do homeAnimItems[#homeAnimItems + 1] = a end
  local homeAnimLabel = ui.text(p, "GameFontHighlight", "Home animation")
  homeAnimLabel:SetPoint("TOPLEFT", homeStandard, "BOTTOMLEFT", 4, -30)
  local homeAnim = ui.dropdown(p, homeAnimItems, ns.homeAnimChoice, function(id) ns.setHomeAnimChoice(id) end, 130)
  homeAnim:SetPoint("LEFT", homeAnimLabel, "RIGHT", 10, 0)
  -- Round: one now, under the style (the only thing it has).
  local roundNow = ui.button(p, "Take a new picture now", 170, function() ns.takePortraitNow() end)
  roundNow:SetPoint("TOPLEFT", styleLabel, "BOTTOMLEFT", 0, -16)
  for _, w in ipairs({ everyLabel, everyRow, shared, homeStandard, homeAnimLabel, homeAnim }) do framing[#framing + 1] = w end

  ui.onRefresh(p, function()
    local style = ns.portraitStyle()
    local clear = style == "clear" or style == "clearhd"
    for _, w in ipairs(framing) do w:SetShown(clear) end
    homeAnimLabel:SetShown(clear and not ns.portraitHomeStandard())
    homeAnim:SetShown(clear and not ns.portraitHomeStandard())
    local whole = ns.portraitWholeBody()
    slider:SetShown(clear and not whole) -- the box sizes a whole-body picture
    local size = whole and WHOLE_PREVIEW or ZOOM_PREVIEW
    -- New picture goes under whichever is lower: the preview (Whole body's big one) or the controls
    -- beside the small close-up one (they run past it).
    everyLabel:ClearAllPoints()
    if whole then
      everyLabel:SetPoint("TOPLEFT", spot, "BOTTOMLEFT", 0, -22)
    else
      everyLabel:SetPoint("TOP", reset, "BOTTOM", 0, -22)
      everyLabel:SetPoint("LEFT", spot, "LEFT")
    end
    if spot:GetWidth() ~= size then
      spot:SetSize(size, size)
      if C_Timer then C_Timer.After(0, function() ui.fitHeight(p:GetParent() or p) end) end
    end
    layoutModel()
    placeBox()
    roundNow:SetShown(style == "round")
  end)
  return shared
end
