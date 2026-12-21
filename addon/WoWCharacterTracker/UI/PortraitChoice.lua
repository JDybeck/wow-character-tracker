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
  if style ~= "none" and ns.sendPortrait then ns.sendPortrait(false, true) end
  if ns.isClearStyle(style) then ns.framingTip(true) end -- the box doesn't show the framing
end

-- Links in our own chat lines: |Haddon:WoWCharacterTracker:<what>|h, the game's link type for addons
-- (only in lines we print, it can't be sent to others). The game passes a click on to its EventRegistry.
local LINK_COLOR = "|cff82c5ff" -- as a friend's name (Friends.lua)
local LINK_CLICKED = {
  picture = function() ns.openPictureTab() end,
  stophd = function()
    WoWCharacterTrackerDB.hdReminderOff = true
    ns.say("No more reminders about sharper pictures. The styles stay on the Picture tab (/wct frame).")
  end,
}
local function chatLink(what, label)
  return string.format("%s|Haddon:%s:%s|h[%s]|h|r", LINK_COLOR, ADDON, what, label)
end
if EventRegistry and EventRegistry.RegisterCallback then
  EventRegistry:RegisterCallback("SetItemRef", function(_, link)
    local kind, addon, what = strsplit(":", link)
    if kind == "addon" and addon == ADDON and LINK_CLICKED[what] then LINK_CLICKED[what]() end
  end, ns)
end
-- The command beside it, for a game where the link does nothing.
local function pictureLink() return chatLink("picture", "Open the Picture tab") .. " (/wct frame)" end

-- The picture tips in chat, only with the app, never in a fight or Incognito, and at most one line
-- every 2 hours of play whichever it is (saved, so a relog doesn't bring one back early).
local TIP_EVERY, TIP_CHECK = 2 * 3600, 300
local function tipsAllowed()
  return type(WoWCharacterTrackerDB) == "table" and ns.hasApp() and not (ns.incognitoActive and ns.incognitoActive())
end
local function tipDue()
  return not (InCombatLockdown and InCombatLockdown()) and time() - (tonumber(WoWCharacterTrackerDB.framingTipAt) or 0) >= TIP_EVERY
end

-- The framing tip: while the style is No background, on moving, zooming, turning and posing the
-- picture on the Picture tab. Not before 5 minutes into a session. Once the framing has been
-- changed (LiveGrid.lua charSet) it stops for good. The lines take turns.
local TIPS = {
  "Strike a pose! Your character picture can be moved, zoomed, turned and posed.",
  "Not happy with your close-up? Drag your character around, zoom in or pick a pose.",
  "Want a cooler picture in the app and on Discord? Try a pose, a turn or a dance.",
}

function ns.framingTip(now)
  if not tipsAllowed() or not ns.isClearStyle(ns.portraitStyle()) then return end
  local db = WoWCharacterTrackerDB
  if db.framingTipDone or not (now or tipDue()) then return end
  local n = (tonumber(db.framingTipNext) or 0) % #TIPS + 1
  db.framingTipAt, db.framingTipNext = time(), n
  ns.say(TIPS[n] .. " " .. pictureLink())
end

-- The sharper picture reminder: once a day while the style is neither Ultra HD nor Max HD, a
-- little after login. Its second link stops it for good.
local HD_AFTER, HD_EVERY = 20, 24 * 3600
function ns.hdReminder()
  if not tipsAllowed() then return end
  local db, style = WoWCharacterTrackerDB, ns.portraitStyle()
  if style == "uhd" or style == "maxhd" or style == "ask" or ns.setting("portraitStyle") == nil then return end
  if db.hdReminderOff or time() - (tonumber(db.hdReminderAt) or 0) < HD_EVERY or not tipDue() then return end
  db.hdReminderAt, db.framingTipAt = time(), time()
  ns.say("Your character picture can be sharper. Try Ultra HD or Max HD: " .. pictureLink() .. " " .. chatLink("stophd", "Don't remind me"))
end

function ns.startPictureTips()
  if ns.framingTicker or not C_Timer.NewTicker then return end
  C_Timer.After(HD_AFTER, ns.hdReminder)
  ns.framingTicker = C_Timer.NewTicker(TIP_CHECK, function()
    ns.hdReminder()
    ns.framingTip(false)
  end)
end

-- The countdown before a picture (off unless picked on the Picture tab, for all characters): a small
-- box in the middle of the screen with the seconds left and a Not now button. LiveGrid.lua
-- ns.sendPortrait starts it, and takes the picture when it runs out.
ns.PICTURE_COUNTDOWNS = { { 0, "Off" }, { 3, "3 sec" }, { 5, "5 sec" }, { 10, "10 sec" } }
function ns.pictureCountdown()
  return type(WoWCharacterTrackerDB) == "table" and tonumber(WoWCharacterTrackerDB.pictureCountdown) or 0
end
function ns.setPictureCountdown(seconds)
  WoWCharacterTrackerDB.pictureCountdown = seconds > 0 and seconds or nil
end

local countBox
local counting -- the countdown that's running: { atLogin, asked }

-- Ends the countdown and hides its box; returns what was counting.
local function endCountdown()
  local was = counting
  counting = nil
  if countBox then countBox:Hide() end
  return was
end

local function buildCountBox()
  if countBox then return countBox end
  countBox = CreateFrame("Frame", nil, UIParent)
  countBox:SetSize(220, 112)
  countBox:SetFrameStrata("DIALOG")
  countBox:EnableMouse(true)
  countBox:SetPoint("CENTER")
  ui.box(countBox, C.window, C.border)
  local title = ui.text(countBox, "GameFontNormal", "Taking your picture in")
  title:SetPoint("TOP", 0, -12)
  countBox.left = ui.text(countBox, "GameFontNormalHuge", "", 6)
  countBox.left:SetPoint("TOP", title, "BOTTOM", 0, -8)
  local notNow = ui.button(countBox, "Not now", 100, function()
    local was = endCountdown()
    if was then ns.pictureNotNow(was.asked) end
  end)
  notNow:SetPoint("BOTTOM", 0, 10)
  countBox:Hide()
  return countBox
end

-- One asked for while another counts down joins it.
function ns.countDownToPicture(atLogin, asked)
  if counting then
    counting.asked = asked or counting.asked
    return
  end
  local mine = { atLogin = atLogin, asked = asked }
  counting = mine
  local f = buildCountBox()
  local function tick(left)
    if counting ~= mine then return end -- Not now, or a fight
    if left <= 0 then
      endCountdown() -- the box is gone before anything of the picture starts
      ns.sendPortrait(mine.atLogin, mine.asked, true)
      return
    end
    f.left:SetText(tostring(left))
    C_Timer.After(1, function() tick(left - 1) end)
  end
  tick(ns.pictureCountdown())
  f:Show()
end

-- A fight starts (PLAYER_REGEN_DISABLED): out of the way, and again after it.
function ns.pauseCountdown()
  local was = endCountdown()
  if was then ns.pictureAfterFight(was.asked) end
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
  pcall(ns.loadPlayer, model) -- still, on the frame the picture takes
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
  local model = ns.characterModel(spot, true) -- the picture's kind (LiveGrid.lua)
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
    end
    spot:SetScript("OnShow", onShow)
    -- Built on the tab's first open, the page is already showing: no OnShow comes, and the
    -- preview stayed empty until Default (author, 2026-12-18). Loaded now instead.
    if spot:IsVisible() then onShow() end
    -- The framing again once the model has loaded: set before, the camera can miss it.
    -- On the frame after and once more a moment later, as a second Default did: after a fresh
    -- load the first framing landed wrong (empty, off at the edge, too close) and the next one right.
    pcall(model.SetScript, model, "OnModelLoaded", function(self)
      self.loaded, self.unitLoaded = true, true
      -- The game's camera read for this look once a session (LiveGrid.lua learnCamera), then ours set.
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
    local before = ns.portraitWeapons()
    ns.setPortraitAnim(id)
    if model then
      -- Weapons that change with it: loaded again (a ranged weapon put in hand stays until then).
      if ns.portraitWeapons() ~= before then aimed(model) else pcall(ns.posePortrait, model) end
    end
    if weapons then weapons.draw() end -- weapons follow the animation until picked
  end, 110)
  anim:SetPoint("TOPLEFT", animLabel, "BOTTOMLEFT", 0, -6)
  -- Weapons: away, out, or the ranged weapon in hand (where the game's model frames can do that,
  -- and the character has one).
  if model and model.SetSheathed then
    local items = { { "away", "Sheathed" }, { "out", "Melee" } }
    if model.dressUp and model.TryOn and ns.hasRangedWeapon() then items[3] = { "ranged", "Ranged" } end
    weapons = ui.choice(p, items, ns.portraitWeapons,
      function(key)
        ns.setPortraitWeapons(key)
        aimed(model) -- loaded again: a ranged weapon put in hand stays until then
      end, 80)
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
    ns.setPortraitWeapons(nil)
    if weapons then weapons.draw() end
    ns.setPortraitMove(nil)
    anim.draw()
    ui.refresh(p) -- the sliders show the defaults
    -- Loaded again and framed afresh: framed without a reload, the camera stayed aimed where the
    -- model was moved to (the character off to the side).
    if model then aimed(model) end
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
  local now = ui.button(p, "Take a new picture now", 170, function() ns.takePortraitNow(true) end)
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
  -- The countdown before a picture, for every style taken in game: under these, or under Round's
  -- button (placed on refresh, below).
  local countLabel, countRow = ui.labeledChoice(p, hideUi, 4, -30, "Countdown", ns.PICTURE_COUNTDOWNS, ns.pictureCountdown, ns.setPictureCountdown, 70)
  local countHint = ui.hint(p, "Counts down in the middle of the screen before a picture, with a Not now button.", countLabel)
  countHint:SetPoint("TOPLEFT", countLabel, "BOTTOMLEFT", 0, -10)
  -- Home's live model: this framing (zoom and turn), or the standard close-up facing you.
  local homeStandard = ui.checkbox(p, "Use standard for Home", "Home shows your character close up and facing you, not with this framing.",
    ns.portraitHomeStandard, function(on)
      ns.setPortraitHomeStandard(on)
      ui.refresh(p) -- Home animation is for this framing only
    end)
  homeStandard:SetPoint("TOPLEFT", countHint, "BOTTOMLEFT", -4, -16)
  -- Not standard: which animation Home plays (the same list and drop-down as the picture's).
  local homeAnimItems = { { ns.HOME_SAME, "Same as picture" } }
  for _, a in ipairs(ns.PORTRAIT_ANIMS) do homeAnimItems[#homeAnimItems + 1] = a end
  local homeAnimLabel = ui.text(p, "GameFontHighlight", "Home animation")
  homeAnimLabel:SetPoint("TOPLEFT", homeStandard, "BOTTOMLEFT", 4, -30)
  local homeAnim = ui.dropdown(p, homeAnimItems, ns.homeAnimChoice, function(id) ns.setHomeAnimChoice(id) end, 130)
  homeAnim:SetPoint("LEFT", homeAnimLabel, "RIGHT", 10, 0)
  -- Round: one now, under the style (the only thing it has).
  local roundNow = ui.button(p, "Take a new picture now", 170, function() ns.takePortraitNow(true) end)
  roundNow:SetPoint("TOPLEFT", styleLabel, "BOTTOMLEFT", 0, -16)
  for _, w in ipairs({ everyLabel, everyRow, shared, hideUi, homeStandard, homeAnimLabel, homeAnim }) do framing[#framing + 1] = w end

  ui.onRefresh(p, function()
    local style = ns.portraitStyle()
    local clear = ns.isClearStyle(style)
    for _, w in ipairs(framing) do w:SetShown(clear) end
    homeAnimLabel:SetShown(clear and not ns.portraitHomeStandard())
    homeAnim:SetShown(clear and not ns.portraitHomeStandard())
    roundNow:SetShown(style == "round")
    for _, w in ipairs({ countLabel, countRow, countHint }) do w:SetShown(clear or style == "round") end
    countLabel:ClearAllPoints()
    if clear then countLabel:SetPoint("TOPLEFT", hideUi, "BOTTOMLEFT", 4, -30)
    else countLabel:SetPoint("TOPLEFT", roundNow, "BOTTOMLEFT", 0, -22) end
  end)
  return shared
end
