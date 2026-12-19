-- The box at login that asks which picture of your character the app should use (the In game
-- setting portraitStyle, LiveGrid.lua ns.portraitStyle): the game's round portrait, see-through, or
-- the armory's. It shows while the app says "ask" (it hasn't been picked since this choice came),
-- with a live preview of the first two, out of combat, right after login. Picked
-- once, here or in the app or the addon's Picture tab, it never shows again. Closing it without a
-- pick asks again at the next login.
local ADDON, ns = ...
local ui = ns.ui
local C = ui.COLOR

-- No background first: it is the standard (the app writes it until another is picked).
ns.PORTRAIT_STYLES = {
  { "clearhd", "No background", "Just your character, no background, sharp. Two bigger ones show at the side of the screen for one frame at login." },
  { "round", "Round", "The game's round portrait. A small one shows at the top of the screen for one frame at login." },
  { "none", "Armory", "Blizzard's armory picture. Nothing shows in game, but it can be days old and new characters may have none." },
}

-- Ultra HD and Max HD (opt-in, not the standard): No background drawn bigger (LiveGrid.lua
-- ns.pictureSize). Max HD: as big as the screen allows, with a flash over most of the screen.
ns.HD_STYLES = {
  { "uhd", "Ultra HD" },
  { "maxhd", "Max HD" },
}

local box

-- Picked: saved like any In game setting, and a picture taken now when one is wanted (the
-- check-in went without one while it was "ask").
local function pick(style)
  ns.editSettings(function(s) s.portraitStyle = style end)
  if box then box:Hide() end
  if style ~= "none" and ns.sendPortrait then ns.sendPortrait() end
  if ns.isClearStyle(style) then ns.framingTip(true) end -- the box doesn't show the framing
end

-- The framing tip: a chat line now and then, while the style is No background, on moving, zooming,
-- turning and posing the picture on the Picture tab (/wct frame). Not before 5 minutes into a
-- session, then at most once every 2 hours of play (saved, so a relog doesn't bring it back early),
-- never in a fight or Incognito. Once the framing has been changed (LiveGrid.lua charSet) it stops
-- for good. The lines take turns.
local TIP_EVERY, TIP_CHECK = 2 * 3600, 300
local TIPS = {
  "Strike a pose! Your character picture can be moved, zoomed, turned and posed. Type /wct frame.",
  "Not happy with your close-up? Drag your character around, zoom in or pick a pose. Type /wct frame.",
  "Want a cooler picture in the app and on Discord? Try a pose, a turn or a dance. Type /wct frame.",
}

function ns.framingTip(now)
  local db = WoWCharacterTrackerDB
  if type(db) ~= "table" or db.framingTipDone or not ns.hasApp() then return end
  local style = ns.portraitStyle()
  if not ns.isClearStyle(style) then return end
  if ns.incognitoActive and ns.incognitoActive() then return end
  if not now and ((InCombatLockdown and InCombatLockdown()) or time() - (tonumber(db.framingTipAt) or 0) < TIP_EVERY) then return end
  local n = (tonumber(db.framingTipNext) or 0) % #TIPS + 1
  db.framingTipAt, db.framingTipNext = time(), n
  ns.say(TIPS[n])
end

-- Once (saved), a chat line that sharper picture styles are there: a little after login, out of a
-- fight and Incognito, with the app and an in-game picture style other than those two.
local HD_NOTICE_AFTER = 20
function ns.hdNotice()
  local db = WoWCharacterTrackerDB
  if type(db) ~= "table" or db.hdNoticeDone or not ns.hasApp() then return end
  local style = ns.portraitStyle()
  if style == "uhd" or style == "maxhd" or style == "ask" or ns.setting("portraitStyle") == nil then return end
  if ns.incognitoActive and ns.incognitoActive() then return end
  if InCombatLockdown and InCombatLockdown() then C_Timer.After(60, ns.hdNotice) return end
  db.hdNoticeDone = true
  ns.say("New: sharper character pictures. Try Ultra HD or Max HD on the Picture tab (/wct frame), or type /wct picture help.")
end

function ns.startHdNotice()
  if C_Timer and C_Timer.After then C_Timer.After(HD_NOTICE_AFTER, ns.hdNotice) end
end

function ns.startFramingTips()
  if ns.framingTicker or not C_Timer.NewTicker then return end
  ns.framingTicker = C_Timer.NewTicker(TIP_CHECK, function() ns.framingTip(false) end)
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
  local line = ui.text(box, "GameFontHighlightSmall", "The app takes it from a screenshot at login. You can change it later on the Picture tab (/wct frame).")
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
    elseif style[1] == "clearhd" then
      local model = ns.characterModel(spot)
      if model then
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
  -- per character, changed later on the Picture tab.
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

-- The Picture tab (Window.lua): the style; how close the camera is, the pose it holds and which way the
-- character faces (per character), beside a preview of what a No background picture takes, held
-- still like the picture; how often a new one is taken, and one now. Returns the lowest control.
local ZOOM_PREVIEW = (ns.PREVIEW_MODEL or 166) + 2 -- as tall as the three sliders and the buttons beside it; the model 1 in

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
  -- Ultra HD is being tested: picked here or in the app, not offered in the login box.
  for _, style in ipairs(ns.HD_STYLES) do styles[#styles + 1] = { style[1], style[2] } end
  local styleLabel = ui.labeledChoice(p, hint, 0, -14, "Style", styles, ns.portraitStyle,
    function(key)
      -- Just the style: the next picture is taken in it (Take a new picture now, or the next login).
      ns.editSettings(function(s) s.portraitStyle = key end)
      ui.refresh(p) -- Framing shows for the No background styles only
    end, 130) -- room for "No background"

  -- The preview, and beside it How close, Pose and Turn.
  local zoomTitle = ui.heading(p, "Framing", styleLabel, -(ui.SECTION_GAP - 4))
  local zoomHint = ui.hint(p, "For No background pictures, saved for this character. Drag to move, scroll to zoom in where the mouse is, right-drag to turn and tilt.", zoomTitle)
  local spot = CreateFrame("Frame", nil, p)
  spot:SetSize(ZOOM_PREVIEW, ZOOM_PREVIEW)
  spot:SetPoint("TOPLEFT", zoomHint, "BOTTOMLEFT", 0, -14)
  ui.box(spot, C.card, C.border)
  local model = ns.characterModel(spot)
  -- Weapons the picture wants, drawn or put away on the live character where the model can't do it
  -- itself (LiveGrid.lua matchLiveWeapons), and the preview loaded again once that's done.
  function spot.matchWeapons()
    if not model then return end
    if model.SetSheathed then
      pcall(model.SetSheathed, model, ns.portraitSheathed())
    elseif ns.matchLiveWeapons(model) then
      C_Timer.After(ns.WEAPONS_WAIT, function() if spot:IsVisible() then aimed(model) end end)
    end
  end
  if model then
    model:SetPoint("TOPLEFT", 1, -1)
    model:SetPoint("BOTTOMRIGHT", -1, 1)
    ns.previewModel = model
    -- Loaded afresh every time it shows, with the saved framing, the way the Default button loads
    -- it: kept loaded between shows, the preview often stayed empty until Default was clicked
    -- (author, 2026-12-18). Right away as Default does, and twice more a moment later, as a second
    -- Default click put right a first load that landed empty.
    local function load()
      if not spot:IsVisible() then return end
      model.needsLoad = nil
      aimed(model)
    end
    local function onShow()
      ns.rememberPreviewScale(model) -- the picture's models take it (LiveGrid.lua)
      spot.cameraFor = 1.5 -- OnUpdate sets our camera again every frame for this long
      load()
      C_Timer.After(0.1, load)
      C_Timer.After(0.5, load)
      spot.matchWeapons()
    end
    spot:SetScript("OnShow", onShow)
    -- Built on the tab's first open, the page is already showing: no OnShow comes, and the
    -- preview stayed empty until Default (author, 2026-12-18). Loaded now instead.
    if spot:IsVisible() then onShow() end
    -- The framing again once the model has loaded: set before, the camera can miss it.
    -- On the frame after and once more a moment later, as a second Default did: after a fresh
    -- load the first framing landed wrong (empty, off at the edge, too close) and the next one right.
    pcall(model.SetScript, model, "OnModelLoaded", function(self)
      self.loaded = true
      -- The game's camera read afresh for this look (LiveGrid.lua learnCamera), then ours set.
      -- Read once, a moment after the load (read on the load's frame, it could be off); framed
      -- on the next frame and again after the reading, and a bit after that, as the game puts
      -- its own camera back a moment later.
      local function frame() if self:IsVisible() then pcall(ns.framePortrait, self) end end
      C_Timer.After(0, frame)
      C_Timer.After(0.3, function()
        if not self:IsVisible() then return end
        pcall(ns.learnCamera, self)
        frame()
        C_Timer.After(0, frame)
        C_Timer.After(0.1, frame)
        C_Timer.After(0.3, frame)
      end)
    end)
    spot:SetScript("OnHide", function(self)
      self.dragFrom, self.turnFrom = nil, nil
      ns.restoreLiveWeapons() -- the character's own weapons back as they were
    end)
  else
    model = nil
  end
  local slider, turn, tilt -- How close, Turn and Tilt, below; the mouse wheel and right-drag move them too
  -- About how many model units the close-up's square spans: fewer the closer the camera.
  local function moveUnits() return 0.5 + 2 * (1 - ns.portraitZoom()) end
  -- How close: the close-up's portrait camera zoom.
  slider = ui.slider(p, "How close",
    function() return math.floor(ns.portraitZoom() * 100 + 0.5) end,
    function(v)
      ns.setPortraitZoom(v / 100)
      if model and model.ownCamera == true then
        pcall(ns.framePortrait, model, true) -- our camera, closer or further
      elseif model then -- the zoom puts the model back in the middle: moved again
        pcall(model.SetPosition, model, 0, 0, 0) -- in the middle first, as framePortrait does
        pcall(model.SetPortraitZoom, model, ns.portraitZoom())
        pcall(ns.movePortrait, model)
      end
    end, math.floor(ns.PORTRAIT_ZOOM_MIN * 100 + 0.5))
  slider:SetPoint("TOPLEFT", spot, "TOPRIGHT", 20, -18)
  -- On the preview: drag to move the character, the mouse wheel to zoom toward the mouse;
  -- right-drag to turn and tilt.
  if model then
    spot:EnableMouse(true)
    spot:EnableMouseWheel(true)
    spot:SetScript("OnMouseWheel", function(_, delta)
      -- closer, and toward the spot under the mouse
      local scale = spot:GetEffectiveScale()
      local cx, cy = GetCursorPosition()
      local inner = spot:GetWidth() - 2
      local u = math.max(0, math.min(1, (cx / scale - spot:GetLeft() - 1) / inner)) - 0.5
      local v = math.max(0, math.min(1, (spot:GetTop() - cy / scale - 1) / inner)) - 0.5
      local my, mz = ns.portraitMove()
      local step = delta * 0.1 * moveUnits()
      ns.setPortraitMove(my - u * step, mz + v * step)
      slider:SetValue(math.floor(ns.portraitZoom() * 100 + 0.5) + delta * 5)
      pcall(ns.movePortrait, model)
    end)
    spot:SetScript("OnMouseDown", function(self, button)
      local scale = self:GetEffectiveScale()
      local x, y = GetCursorPosition()
      if button == "RightButton" then -- turns the character: a drag across the preview, all the way
        self.turnFrom = { x / scale, ns.portraitTurn(), y / scale, ns.portraitTilt() }
        return
      end
      if button ~= "LeftButton" then return end
      local my, mz = ns.portraitMove()
      self.dragFrom = { x / scale, y / scale, my, mz }
    end)
    spot:SetScript("OnMouseUp", function(self, button)
      if button == "RightButton" then self.turnFrom = nil else self.dragFrom = nil end
    end)
    spot:SetScript("OnUpdate", function(self, elapsed)
      -- The model takes up what the character is doing (running) over the held pose: put back
      -- a few times a second while moving and once after, not all the time (the character crept
      -- about the preview while standing still).
      -- Every frame for a moment after showing, when the game is most likely to put its camera back.
      if (self.cameraFor or 0) > 0 then
        self.cameraFor = self.cameraFor - (elapsed or 0)
        if model.ownCamera == true then pcall(ns.movePortrait, model) end
      end
      self.reposeIn = (self.reposeIn or 0) - (elapsed or 0)
      if self.reposeIn <= 0 then
        self.reposeIn = 0.2
        local moving = ns.isMoving and ns.isMoving()
        if moving or self.wasMoving then pcall(ns.posePortrait, model) end
        self.wasMoving = moving
        -- Our camera set again (the same numbers, nothing moves): back from another tab the game
        -- put its default camera back later than any timer after the show caught, until a click
        -- on the preview set ours again (2026-12-13).
        if model.ownCamera == true then pcall(ns.movePortrait, model) end
      end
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
      local units = moveUnits() / (self:GetWidth() - 2)
      ns.setPortraitMove(from[3] + dx * units, from[4] + dy * units)
      pcall(ns.movePortrait, model)
    end)
  end
  -- Animation: which one the pose is a moment of, right of the sliders.
  local animLabel = ui.text(p, "GameFontHighlight", "Animation")
  animLabel:SetPoint("BOTTOMLEFT", slider, "TOPRIGHT", 70, 4)
  local anim, weapons
  anim = ui.dropdown(p, ns.PORTRAIT_ANIMS, ns.portraitAnim, function(id)
    ns.setPortraitAnim(id)
    if model then
      spot.matchWeapons() -- they follow the animation until picked
      pcall(ns.posePortrait, model)
    end
    if weapons then weapons.draw() end -- weapons follow the animation until picked
  end, 110)
  anim:SetPoint("TOPLEFT", animLabel, "BOTTOMLEFT", 0, -6)
  -- Weapons: out or away (by the model, or by the character's own weapons where it can't).
  if model and (model.SetSheathed or ns.weaponsByLive(model)) then
    weapons = ui.choice(p, { { "away", "Sheathed" }, { "out", "Unsheathed" } },
      function() return ns.portraitSheathed() and "away" or "out" end,
      function(key)
        ns.setPortraitSheathed(key == "away")
        spot.matchWeapons()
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
    ns.setPortraitMove(nil)
    anim.draw()
    ui.refresh(p) -- the sliders show the defaults
    -- Loaded again and framed afresh: framed without a reload, the camera stayed aimed where the
    -- model was moved to (the character off to the side).
    if model then
      aimed(model)
      spot.matchWeapons()
    end
  end)
  reset:SetPoint("TOPLEFT", tilt or turn, "BOTTOMLEFT", 0, -14)
  -- Left of Default, under the preview: what to do when the preview stays empty.
  local resetHint = ui.text(p, "GameFontDisableSmall", "Click Default if the character is not seen")
  resetHint:SetJustifyH("RIGHT")
  -- One point and a width: a second point on the preview's LEFT (its middle) pulled the text up
  -- behind the preview.
  resetHint:SetPoint("RIGHT", reset, "LEFT", -10, 0)
  resetHint:SetWidth(ZOOM_PREVIEW + 10) -- the preview's width and the gap beside it
  -- One now, whatever the interval (also /wct picture), to see the new framing in the app.
  local now = ui.button(p, "Take a new picture now", 170, function() ns.takePortraitNow() end)
  now:SetPoint("LEFT", reset, "RIGHT", 10, 0)
  local framing = { zoomTitle, zoomHint, spot, slider, animLabel, anim, pose, turn, reset, resetHint, now }
  if weapons then framing[#framing + 1] = weapons end
  if tilt then framing[#framing + 1] = tilt end

  -- How often the No background picture is taken again at login (per character, or one for all).
  -- Round pictures go every login, so it's for the No background styles too.
  local everyLabel, everyRow = ui.labeledChoice(p, spot, 0, -22, "New picture", ns.PORTRAIT_EVERY, ns.portraitEvery,
    function(days) ns.setPortraitEvery(days) end, 104)
  -- Under the controls beside the preview, which run past it.
  everyLabel:ClearAllPoints()
  everyLabel:SetPoint("TOP", reset, "BOTTOM", 0, -22)
  everyLabel:SetPoint("LEFT", spot, "LEFT")
  local shared = ui.checkbox(p, "Same for all characters", "How often a new picture is taken at login.",
    ns.portraitEveryShared, function(on)
      ns.setPortraitEveryShared(on)
      ui.refresh(p)
    end)
  shared:SetPoint("TOPLEFT", everyLabel, "BOTTOMLEFT", -4, -10)
  -- The interface out of the way for the split second the picture is taken (an In game setting,
  -- LiveGrid.lua hideChat): on unless turned off, as a UI frame or another addon's 3D view landed on it.
  local hideUi = ui.checkbox(p, "Hide the interface while your picture is taken", "For a split second, so none of the interface (or another addon's 3D view) lands on your picture.",
    function() return ns.setting("pictureHideUI") ~= false end,
    function(on) ns.editSettings(function(s) s.pictureHideUI = on end) end)
  hideUi:SetPoint("TOPLEFT", shared, "BOTTOMLEFT", 0, -4)
  -- Home's live model: this framing (zoom and turn), or the standard close-up facing you.
  local homeStandard = ui.checkbox(p, "Use standard for Home", "Home shows your character close up and facing you, not with this framing.",
    ns.portraitHomeStandard, function(on)
      ns.setPortraitHomeStandard(on)
      ui.refresh(p) -- Home animation is for this framing only
    end)
  homeStandard:SetPoint("TOPLEFT", hideUi, "BOTTOMLEFT", 0, -22)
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
  for _, w in ipairs({ everyLabel, everyRow, shared, hideUi, homeStandard, homeAnimLabel, homeAnim }) do framing[#framing + 1] = w end

  ui.onRefresh(p, function()
    local style = ns.portraitStyle()
    local clear = ns.isClearStyle(style)
    for _, w in ipairs(framing) do w:SetShown(clear) end
    homeAnimLabel:SetShown(clear and not ns.portraitHomeStandard())
    homeAnim:SetShown(clear and not ns.portraitHomeStandard())
    roundNow:SetShown(style == "round")
  end)
  return shared
end
