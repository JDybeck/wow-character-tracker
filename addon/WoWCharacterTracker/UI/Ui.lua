-- The controls the addon window and the Options page are built from. Each control that shows a
-- setting registers a refresher with the page it's on; ns.ui.refresh(page) runs them.
local ADDON, ns = ...

local ui = {}
ns.ui = ui

-- How wide long lines get before they wrap (the window's content area, with room to spare). Hints
-- follow the window when it's resized (ui.rewrap).
ui.WRAP = 640
-- The addon's windows (main, side panels, recipes, reputations) sit under Blizzard's popups, which
-- are DIALOG: a click on one must never put it over "Delete this item?" or an invite. Only our own
-- prompts (the ask box, a friend's request) are DIALOG.
ui.WINDOW_STRATA = "HIGH"
-- The space above a section's heading: one gap everywhere, so the pages read alike.
ui.SECTION_GAP = 30
local wrapped = setmetatable({}, { __mode = "k" }) -- [font string] = how much narrower than the page

-- Text that wraps at the page's width less inset (and keeps doing so as the window is resized).
function ui.wrap(fs, inset)
  wrapped[fs] = inset or 0
  fs:SetWidth(math.max(200, (ns.pageWidth and ns.pageWidth() or ui.WRAP + 70) - 70 - (inset or 0)))
end

-- The window was resized: wrapping text takes the new width.
function ui.rewrap()
  for fs, inset in pairs(wrapped) do ui.wrap(fs, inset) end
end

-- The app's look: warm dark panels, thin borders, an amber accent. { r, g, b, a }
local COLOR = {
  window = { 0.078, 0.063, 0.047, 0.97 },
  bar = { 0.063, 0.05, 0.039, 1 },
  card = { 0.102, 0.078, 0.063, 1 },
  border = { 0.227, 0.184, 0.141, 1 },
  accent = { 0.94, 0.63, 0.13, 1 },
  primary = { 0.71, 0.33, 0.04, 1 },
  selected = { 0.165, 0.114, 0.055, 1 },
  request = { 0.141, 0.098, 0.047, 1 },
  requestBorder = { 0.42, 0.29, 0.08, 1 },
  good = { 0.18, 0.42, 0.18, 1 },
  bad = { 0.45, 0.2, 0.16, 1 },
  hover = { 1, 1, 1, 0.05 },
}
ui.COLOR = COLOR

-- Themes: the app's Forever and Retail looks (Ui/Theme.cs, the same hex values). Picking one copies its values
-- into COLOR (the tables stay the same, so everything that holds one keeps working) and repaints
-- what's on screen. Kept in WoWCharacterTrackerDB.window.theme. Good, bad and hover stay in every theme.
local function hex(s, alpha)
  return { tonumber(s:sub(2, 3), 16) / 255, tonumber(s:sub(4, 5), 16) / 255, tonumber(s:sub(6, 7), 16) / 255, alpha or 1 }
end

-- From the app's palette: background, card, card header, line, accent, accent text, second deep.
local function look(bg, card, header, line, accent, accentText, deep)
  return { window = hex(card, 0.97), bar = hex(bg), card = hex(header), border = hex(line), accent = hex(accentText),
    primary = hex(accent), selected = hex(line), request = hex(header), requestBorder = hex(deep) }
end

local THEMES = {
  classic = look("#080604", "#120E08", "#19130B", "#2B2216", "#B45309", "#FCD34D", "#713F12"),
  wisp = look("#03080D", "#07121B", "#0B1A26", "#15303F", "#0E7490", "#67E8F9", "#1E3A8A"),
  emerald = look("#030A06", "#08140C", "#0C1D12", "#17331F", "#15803D", "#86EFAC", "#134E4A"),
  ember = look("#0A0503", "#140A06", "#1C0F08", "#35190E", "#C2410C", "#FDBA74", "#7F1D1D"),
  midnight = look("#07040F", "#0E0A1E", "#150F2A", "#241A3D", "#7C3AED", "#C4B5FD", "#581C87"),
  arcane = look("#05061A", "#0B0D28", "#111437", "#1F2452", "#2F5BFF", "#A9C1FF", "#3B0764"),
  silvermoon = look("#0D0507", "#170A0D", "#200E12", "#3A1A20", "#B91C1C", "#FCA5A5", "#78350F"),
}
-- The picker's rows: this game's own looks first, then the other's.
ui.THEMES = { { "classic", "Classic gold" }, { "wisp", "Forever wisp" }, { "emerald", "Emerald Dream" }, { "ember", "Blackrock ember" } }
ui.OTHER_THEMES = { { "midnight", "Midnight" }, { "arcane", "Void arcane" }, { "silvermoon", "Silvermoon" } }
if ns.IS_RETAIL then ui.THEMES, ui.OTHER_THEMES = ui.OTHER_THEMES, ui.THEMES end

-- Class colors, on top of any look: its backgrounds with your class's color as the accent, and each
-- character's card in its own class's color with its race's crest (ui.classLook). As the app's
-- (Ui/ClassPalette.cs, the same steps): the game's colors don't all work as they are, so fills are
-- darkened until white words read on them, and words lightened until they read on the cards.
local FILL_FROM = { ROGUE = { 0.91, 0.76, 0.10 }, PRIEST = { 0.66, 0.72, 0.80 } } -- pale yellow would turn olive, white has no hue

local function mix(a, b, part)
  return { a[1] + (b[1] - a[1]) * part, a[2] + (b[2] - a[2]) * part, a[3] + (b[3] - a[3]) * part, 1 }
end

local function luminance(c)
  local function channel(s) return s <= 0.03928 and s / 12.92 or ((s + 0.055) / 1.055) ^ 2.4 end
  return 0.2126 * channel(c[1]) + 0.7152 * channel(c[2]) + 0.0722 * channel(c[3])
end

local function contrast(a, b)
  local la, lb = luminance(a), luminance(b)
  return (math.max(la, lb) + 0.05) / (math.min(la, lb) + 0.05)
end

-- color mixed towards `towards` in small steps until its contrast with `against` is enough.
local function towardsUntil(color, towards, against, enough)
  for step = 0, 49 do
    local c = mix(color, towards, step / 50)
    if contrast(c, against) >= enough then return c end
  end
  return towards
end

local BLACK, WHITE = { 0, 0, 0, 1 }, { 1, 1, 1, 1 }

local function classTheme(base, classFile)
  local rgb = classFile and RAID_CLASS_COLORS and RAID_CLASS_COLORS[classFile]
  if not rgb then return base end
  local color = { rgb.r, rgb.g, rgb.b, 1 }
  local fill = towardsUntil(FILL_FROM[classFile] or color, BLACK, WHITE, 4.6)
  local t = {}
  for name, value in pairs(base) do t[name] = value end
  t.primary = fill
  t.accent = towardsUntil(color, WHITE, base.card, 5.5)
  t.selected = mix(base.card, fill, 0.35)
  t.requestBorder = mix(base.card, fill, 0.6)
  return t
end

-- Each class's own set of COLOR, for what's about one character (its opened info, its panels). Kept and
-- changed in place, as COLOR is, so ui.box and ui.fill can paint them again. edge: the class's color, soft.
COLOR.edge = COLOR.border
local classSets = {} -- [classFile] = { name = color }

local function setClassColors(set, classFile, base)
  local colors, rgb = COLOR, RAID_CLASS_COLORS[classFile]
  if ui.classColors() then
    colors = classTheme(base, classFile)
    colors.edge = { rgb.r, rgb.g, rgb.b, 0.45 }
  end
  for name, values in pairs(colors) do
    set[name] = set[name] or {}
    for i = 1, 4 do set[name][i] = values[i] or 1 end
  end
end

-- What was painted with which colors, so a theme change can paint it again (weak: frames that go away go).
local painted = setmetatable({}, { __mode = "k" }) -- [texture] = color
local tinted = setmetatable({}, { __mode = "k" })  -- [font string] = color

function ui.theme()
  local key = WoWCharacterTrackerDB and WoWCharacterTrackerDB.window and WoWCharacterTrackerDB.window.theme
  return THEMES[key] and key or "classic"
end

-- Whether Class colors is on: yes, unless turned off (WoWCharacterTrackerDB.window.classColors = false).
function ui.classColors()
  local w = WoWCharacterTrackerDB and WoWCharacterTrackerDB.window
  return not (w and w.classColors == false)
end

function ui.setClassColors(on)
  WoWCharacterTrackerDB.window = WoWCharacterTrackerDB.window or {}
  if on then WoWCharacterTrackerDB.window.classColors = nil else WoWCharacterTrackerDB.window.classColors = false end
  ui.applyTheme()
end

-- The colors for one character: its class's with Class colors on, else the look's (COLOR).
function ui.colorsOf(classFile)
  if not (classFile and RAID_CLASS_COLORS and RAID_CLASS_COLORS[classFile]) then return COLOR end
  if not classSets[classFile] then
    classSets[classFile] = {}
    setClassColors(classSets[classFile], classFile, THEMES[ui.theme()])
  end
  return classSets[classFile]
end

-- Applies the saved theme (save: pick key first). Everything painted so far changes with it.
function ui.applyTheme(key)
  if key and THEMES[key] and WoWCharacterTrackerDB then
    WoWCharacterTrackerDB.window = WoWCharacterTrackerDB.window or {}
    WoWCharacterTrackerDB.window.theme = key
  end
  local colors = THEMES[ui.theme()]
  if ui.classColors() then colors = classTheme(colors, UnitClass and select(2, UnitClass("player"))) end
  for name, values in pairs(colors) do
    for i, v in ipairs(values) do COLOR[name][i] = v end
  end
  for classFile, set in pairs(classSets) do setClassColors(set, classFile, THEMES[ui.theme()]) end
  for texture, c in pairs(painted) do texture:SetColorTexture(c[1], c[2], c[3], c[4] or 1) end
  for fs, c in pairs(tinted) do fs:SetTextColor(c[1], c[2], c[3]) end
end

-- The addon's own windows: the main one, recipes and reputations (side panels go with the main one,
-- as its children). Their size and whether a fight closes them are picked on the Settings tab, kept
-- in WoWCharacterTrackerDB.window.
local windows = {}
ui.SCALES = { { 0.8, "80%" }, { 0.9, "90%" }, { 1, "100%" }, { 1.1, "110%" }, { 1.25, "125%" } }

function ui.windowScale()
  local s = WoWCharacterTrackerDB and WoWCharacterTrackerDB.window and tonumber(WoWCharacterTrackerDB.window.scale)
  for _, choice in ipairs(ui.SCALES) do
    if choice[1] == s then return s end
  end
  return 1
end

-- A window just built: it takes the picked size, now and on every change. f.onScaled(f), if set,
-- runs after a change (the main window saves its position).
function ui.addWindow(f)
  windows[#windows + 1] = f
  f:SetScale(ui.windowScale())
end

-- A distance in UIParent's units (UIParent:GetRight()) in frame's own, which differ once it's scaled.
function ui.inUnitsOf(frame, v)
  return v * ((UIParent.GetEffectiveScale and UIParent:GetEffectiveScale()) or 1) / ((frame.GetEffectiveScale and frame:GetEffectiveScale()) or 1)
end

-- Saves scale (one of SCALES) and sizes the windows built so far, each staying where it is on screen.
function ui.setWindowScale(scale)
  if not WoWCharacterTrackerDB then return end
  WoWCharacterTrackerDB.window = WoWCharacterTrackerDB.window or {}
  WoWCharacterTrackerDB.window.scale = scale
  local new = ui.windowScale()
  for _, f in ipairs(windows) do
    local old, left, top = f:GetScale() or 1, f:GetLeft(), f:GetTop()
    f:SetScale(new)
    if left and top then
      f:ClearAllPoints()
      f:SetPoint("TOPLEFT", UIParent, "BOTTOMLEFT", left * old / new, top * old / new)
    end
    if f.onScaled then f.onScaled(f) end
  end
end

-- PLAYER_REGEN_DISABLED: a fight starts, and the windows close if the Settings tab says so.
function ui.closeForCombat()
  local saved = WoWCharacterTrackerDB and WoWCharacterTrackerDB.window
  if not (saved and saved.closeInCombat) then return end
  for _, f in ipairs(windows) do f:Hide() end
end

-- A font string in one of the theme's colors (headings in the accent).
function ui.tint(fs, c)
  tinted[fs] = c
  fs:SetTextColor(c[1], c[2], c[3])
end

-- A class's color as r, g, b (white when unknown).
function ui.classRgb(classFile)
  local c = RAID_CLASS_COLORS and classFile and RAID_CLASS_COLORS[classFile]
  if c then return c.r, c.g, c.b end
  return 1, 1, 1
end

-- The same color as a "|cffRRGGBB" chat escape, for text that starts in the class color.
function ui.classHex(classFile)
  local r, g, b = ui.classRgb(classFile)
  return string.format("|cff%02x%02x%02x", r * 255, g * 255, b * 255)
end

-- "12g 34s 56c" from copper.
function ui.gold(copper)
  copper = math.floor(copper)
  return string.format("%dg %ds %dc", math.floor(copper / 10000), math.floor(copper / 100) % 100, copper % 100)
end

function ui.fill(texture, c)
  painted[texture] = c
  texture:SetColorTexture(c[1], c[2], c[3], c[4] or 1)
end

local SIDES = { "TOP", "BOTTOM", "LEFT", "RIGHT" }

-- A flat background and, with border, a 1 px edge, from plain textures (the same on every client).
-- Calling it again on the same frame recolors it.
function ui.box(frame, bg, border)
  frame.boxBg = frame.boxBg or frame:CreateTexture(nil, "BACKGROUND")
  ui.fill(frame.boxBg, bg)
  frame.boxBg:SetAllPoints()
  if not border then return end
  frame.boxEdges = frame.boxEdges or {}
  for i, side in ipairs(SIDES) do
    local t = frame.boxEdges[i]
    if not t then
      t = frame:CreateTexture(nil, "BORDER")
      frame.boxEdges[i] = t
      if i <= 2 then
        t:SetPoint(side .. "LEFT")
        t:SetPoint(side .. "RIGHT")
        t:SetHeight(1)
      else
        t:SetPoint("TOP" .. side)
        t:SetPoint("BOTTOM" .. side)
        t:SetWidth(1)
      end
    end
    ui.fill(t, border)
  end
end

local refreshers = setmetatable({}, { __mode = "k" }) -- [page] = { fn, ... }

function ui.onRefresh(parent, fn)
  local list = refreshers[parent]
  if not list then
    list = {}
    refreshers[parent] = list
  end
  list[#list + 1] = fn
end

function ui.refresh(parent)
  for _, fn in ipairs(refreshers[parent] or {}) do fn() end
end

-- Smooth scrolling: every scroll frame in the addon moves the same distance per wheel notch and
-- glides there instead of jumping (Blizzard's template jumps half the frame's height per notch).
-- Notches given while it glides add up, so a fast spin goes further. Anything else that moves the
-- frame (the scroll bar, its arrows, code) stops the glide where it is.
ui.SCROLL_STEP = 48 -- pixels per wheel notch
local GLIDE = 16 -- how fast it catches up, per second (about a sixth of a second to settle)

local function scrollRange(frame)
  return math.max(0, frame:GetVerticalScrollRange() or 0)
end

-- Frames gliding now, moved each frame by one driver (the template's own scripts stay untouched).
local gliding = {}
local driver

-- One step of frame's glide; true once it has arrived (or something else moved it).
local function glide(frame, elapsed)
  local target = math.max(0, math.min(frame.wctTarget or 0, scrollRange(frame)))
  local now = frame:GetVerticalScroll() or 0
  if math.abs(now - (frame.wctSet or now)) > 1 then return true end -- moved by something else
  -- At least a pixel a frame: the scroll bar can round the offset, which would stall a smaller step.
  local diff = target - now
  local step = math.max(1, math.abs(diff) * math.min(1, elapsed * GLIDE))
  local y = math.abs(diff) <= step and target or now + (diff > 0 and step or -step)
  frame.wctSet = y
  frame:SetVerticalScroll(y)
  return y == target
end

local function stopGlide(frame)
  gliding[frame], frame.wctTarget, frame.wctSet = nil, nil, nil
end

local function onDriverUpdate(self, elapsed)
  for frame in pairs(gliding) do
    if not frame:IsVisible() or glide(frame, elapsed or 0) then stopGlide(frame) end
  end
  if not next(gliding) then self:Hide() end
end

-- Scrolls frame by delta wheel notches (1 up, -1 down), gliding. False when it can't move that
-- way (at its end, or nothing to scroll), so a nested list can hand the wheel on.
function ui.scrollBy(frame, delta)
  local now = frame:GetVerticalScroll() or 0
  local from = gliding[frame] and frame.wctTarget or now
  local target = math.max(0, math.min(from - delta * ui.SCROLL_STEP, scrollRange(frame)))
  if math.abs(target - from) < 0.5 then return gliding[frame] ~= nil end
  if not gliding[frame] then frame.wctSet = now end
  frame.wctTarget = target
  gliding[frame] = true
  if not driver then
    driver = CreateFrame("Frame")
    driver:SetScript("OnUpdate", onDriverUpdate)
  end
  driver:Show()
  return true
end

-- Jumps frame to y (0: the top) at once, stopping any glide.
function ui.scrollTo(frame, y)
  stopGlide(frame)
  if frame.SetVerticalScroll then frame:SetVerticalScroll(math.max(0, math.min(y or 0, scrollRange(frame)))) end
end

-- A UIPanelScrollFrameTemplate scroll frame that scrolls smoothly (see above).
function ui.scrollFrame(parent)
  local frame = CreateFrame("ScrollFrame", nil, parent, "UIPanelScrollFrameTemplate")
  frame:EnableMouseWheel(true)
  frame:SetScript("OnMouseWheel", function(self, delta) ui.scrollBy(self, delta) end)
  return frame
end

-- A field from the .toc (## Version, ## Author), or "" when the client can't say.
local function tocField(field)
  local metadata = (C_AddOns and C_AddOns.GetAddOnMetadata) or GetAddOnMetadata
  return metadata and tostring(metadata(ADDON, field) or "") or ""
end

-- "v0.33.2", or "".
function ui.version()
  local v = tocField("Version")
  return v ~= "" and ("v" .. v) or ""
end

function ui.author()
  local name = tocField("Author")
  return name ~= "" and ("by " .. name) or ""
end

-- The game's own tooltip for an item, next to owner: item is an id (with enchantId, if known) or a
-- whole "item:..." link from chat. anchor: the game's ANCHOR_ name, ANCHOR_RIGHT by default.
function ui.itemTip(owner, item, enchantId, anchor)
  if not (GameTooltip and item) then return end
  GameTooltip:SetOwner(owner, anchor or "ANCHOR_RIGHT")
  GameTooltip:SetHyperlink(type(item) == "string" and item or ("item:" .. item .. ":" .. (enchantId or "")))
  GameTooltip:Show()
end

-- Item links in chat show that tooltip on hover too (normally it takes a click). Hooked, never
-- replaced, so the chat frames' own handlers run as before.
function ui.hookChatItemTips()
  if ui.chatTipsHooked then return end
  ui.chatTipsHooked = true
  for i = 1, (NUM_CHAT_WINDOWS or 0) do
    local frame = _G["ChatFrame" .. i]
    if frame and frame.HookScript then
      frame:HookScript("OnHyperlinkEnter", function(self, link)
        if type(link) == "string" and link:match("^item:") then ui.itemTip(self, link, nil, "ANCHOR_CURSOR") end
      end)
      frame:HookScript("OnHyperlinkLeave", ns.hideTip)
    end
  end
end

-- How wide a font string's text is on one line, whatever width it was given (0 = unbounded).
function ui.textWidth(fs)
  if fs.GetUnboundedStringWidth then return fs:GetUnboundedStringWidth() or 0 end
  local w = fs:GetWidth()
  fs:SetWidth(0)
  local text = fs:GetStringWidth() or 0
  fs:SetWidth(w or 0)
  return text
end

-- Keeps a line inside its box: the text at its own size when it fits, else a point smaller at a
-- time down to minSize, and cut short ("...") if it still doesn't.
function ui.fitText(fs, width, minSize)
  fs:SetWordWrap(false)
  fs:SetWidth(width)
  local font, size, flags = fs:GetFont()
  if not (font and size) then return end
  fs.fullSize = fs.fullSize or size
  size = fs.fullSize
  fs:SetFont(font, size, flags)
  while size > (minSize or 9) and ui.textWidth(fs) > width do
    size = size - 1
    fs:SetFont(font, size, flags)
  end
end

-- The window's fonts: the game's templates a point bigger (its Small ones are 10 px, hard to read at
-- a glance), and the grey Disable ones a lighter grey that keeps 4.5:1 on lit buttons and while the
-- window fades. ui.font("GameFontHighlightSmall", extra) names the window's copy of a template, extra
-- points bigger still (Home's); without CreateFont (tests) it's the template itself. A template that's
-- a font family (a font per alphabet, so Cyrillic and Asian names draw) is copied as a family:
-- SetFont on a copy would leave it one font, and those names would draw as boxes.
ui.FONT_BUMP = 1
ui.HINT_GREY = 0.65
local ALPHABETS = { "roman", "korean", "simplifiedchinese", "traditionalchinese", "russian" }
local fonts = {} -- [template .. "+" .. points] = the copy's name, or false when it can't be made

local function familyCopy(name, base, points)
  if not (CreateFontFamily and base.GetFontObjectForAlphabet) then return nil end
  local members = {}
  for _, alphabet in ipairs(ALPHABETS) do
    local font = base:GetFontObjectForAlphabet(alphabet)
    local path, size, flags
    if font then path, size, flags = font:GetFont() end
    if path and size then members[#members + 1] = { alphabet = alphabet, file = path, height = size + points, flags = flags or "" } end
  end
  if #members == 0 then return nil end
  return CreateFontFamily(name, members)
end

function ui.font(template, extra)
  local points = ui.FONT_BUMP + (extra or 0)
  local key = template .. "+" .. points
  local made = fonts[key]
  if made ~= nil then return made or template end
  local base = _G[template]
  if not (CreateFont and base and base.GetFont) then
    fonts[key] = false
    return template
  end
  local name = "WoWCharacterTracker" .. template .. points
  local f = familyCopy(name, base, points)
  if not f then
    f = CreateFont(name)
    f:CopyFontObject(base)
    local path, size, flags = base:GetFont()
    if path and size then f:SetFont(path, size + points, flags or "") end
  end
  f:SetTextColor(base:GetTextColor())
  if base.GetShadowOffset then f:SetShadowOffset(base:GetShadowOffset()) end
  if base.GetShadowColor then f:SetShadowColor(base:GetShadowColor()) end
  if template:find("^GameFontDisable") then f:SetTextColor(ui.HINT_GREY, ui.HINT_GREY, ui.HINT_GREY) end
  fonts[key] = name
  return name
end

-- A font string in template's window font (ui.font), extra points bigger.
function ui.text(parent, template, s, extra)
  local fs = parent:CreateFontString(nil, "ARTWORK", template and ui.font(template, extra))
  fs:SetJustifyH("LEFT")
  fs:SetText(s or "")
  return fs
end

function ui.checkbox(parent, label, tip, get, set)
  local cb = CreateFrame("CheckButton", nil, parent, "UICheckButtonTemplate")
  cb:SetSize(26, 26)
  local l = ui.text(cb, "GameFontHighlight", label)
  l:SetPoint("LEFT", cb, "RIGHT", 4, 1)
  if tip then
    local t = ui.text(cb, "GameFontDisableSmall", tip)
    t:SetPoint("TOPLEFT", l, "BOTTOMLEFT", 0, -2)
    ui.wrap(t, 40)
    cb.tip = t
  end
  cb:SetScript("OnClick", function(self) set(self:GetChecked() and true or false) end)
  ui.onRefresh(parent, function() cb:SetChecked(get()) end)
  return cb
end

-- A one-line box holding text to copy (a link: WoW can't open one). A click selects it all for
-- Ctrl+C; typing can't change it; Esc or Enter lets go.
function ui.copyBox(parent, text, width)
  local box = CreateFrame("EditBox", nil, parent)
  box:SetSize(width, 22)
  box:SetAutoFocus(false)
  box:SetFontObject(ui.font("GameFontHighlightSmall"))
  box:SetTextInsets(6, 6, 0, 0)
  ui.box(box, COLOR.bar, COLOR.border)
  box:SetText(text)
  box:SetCursorPosition(0)
  box:SetScript("OnEditFocusGained", function(self) self:HighlightText() end)
  box:SetScript("OnMouseUp", function(self) self:HighlightText() end)
  box:SetScript("OnTextChanged", function(self, user)
    if user then
      self:SetText(text)
      self:HighlightText()
    end
  end)
  box:SetScript("OnEscapePressed", function(self) self:ClearFocus() end)
  box:SetScript("OnEnterPressed", function(self) self:ClearFocus() end)
  return box
end

-- A one-line box to type in. Enter or leaving it saves: save(text, key) gets what was typed and the
-- box.key it had when typing started (what it's for, so a box reused for another friend saves to the
-- one it was typed for); Esc puts back what it had. ui.showInput sets what it shows from outside.
function ui.inputBox(parent, width, maxLetters, save)
  local box = CreateFrame("EditBox", nil, parent)
  box:SetSize(width, 22)
  box:SetAutoFocus(false)
  box:SetMaxLetters(maxLetters)
  box:SetFontObject(ui.font("GameFontHighlightSmall"))
  box:SetTextInsets(6, 6, 0, 0)
  ui.box(box, COLOR.bar, COLOR.border)
  box.saved = ""
  local function commit(self)
    local text = self:GetText() or ""
    if text ~= self.saved then
      self.saved = text
      save(text, self.editing)
    end
  end
  box:SetScript("OnEnterPressed", function(self) self:ClearFocus() end)
  box:SetScript("OnEditFocusGained", function(self) self.editing = self.key end)
  box:SetScript("OnEditFocusLost", commit)
  box:SetScript("OnEscapePressed", function(self)
    self:SetText(self.saved)
    self:ClearFocus()
  end)
  return box
end

-- Shows text in an inputBox for key. Typing in it for another key is saved to that one first
-- (leaving it saves); typing for this key is left alone.
function ui.showInput(box, key, text)
  if box:HasFocus() then
    if box.editing == key then return end
    box:ClearFocus()
  end
  box.key, box.saved = key, text or ""
  box:SetText(box.saved)
end

-- "primary": filled amber, for the one thing to do; "selected": a picked tab; else quiet and outlined.
function ui.styleButton(b, style)
  if style == "primary" then ui.box(b, COLOR.primary, COLOR.accent)
  elseif style == "selected" then ui.box(b, COLOR.selected, COLOR.accent)
  else ui.box(b, COLOR.card, COLOR.border) end
  b:SetNormalFontObject(ui.font(style == "selected" and "GameFontNormalSmall" or "GameFontHighlightSmall"))
end

function ui.button(parent, label, width, onClick, style)
  local b = CreateFrame("Button", nil, parent)
  b:SetSize(width, 22)
  b:SetFontString(b:CreateFontString(nil, "ARTWORK", ui.font("GameFontHighlightSmall")))
  b:SetDisabledFontObject(ui.font("GameFontDisableSmall"))
  local hover = b:CreateTexture(nil, "HIGHLIGHT")
  ui.fill(hover, COLOR.hover)
  hover:SetAllPoints()
  ui.styleButton(b, style)
  b:SetText(label)
  b:SetScript("OnClick", onClick)
  return b
end

-- A row of buttons where one is picked (presets, reload reminders). items: { { key, label }, ... };
-- get() says the picked key (a key not among them picks none), set(key) picks one. Returns the row;
-- row.buttons[i] is item i's button, for labels that change (counts); row.draw() shows a pick made elsewhere.
function ui.choice(parent, items, get, set, width)
  local row = CreateFrame("Frame", nil, parent)
  local w = width or 104
  row:SetSize(#items * (w + 6), 24)
  local buttons = {}
  local function draw()
    local now = get()
    for _, b in ipairs(buttons) do ui.styleButton(b, b.key == now and "selected" or nil) end
  end
  for i, item in ipairs(items) do
    local b = ui.button(row, item[2], w, function()
      set(item[1])
      draw()
    end)
    b.key = item[1]
    b:SetHeight(24)
    b:SetPoint("LEFT", row, "LEFT", (i - 1) * (w + 6), 0)
    buttons[i] = b
  end
  row.buttons, row.draw = buttons, draw
  ui.onRefresh(parent, draw)
  return row
end

-- A drop-down list: a button showing the picked item's label; a click opens the list under it, a
-- pick (or a click on the button again) closes it. items, get and set as for ui.choice.
local DROPDOWN_ROWS = 20
function ui.dropdown(parent, items, get, set, width)
  local w = width or 140
  local b = ui.button(parent, "", w, nil)
  b:SetHeight(24)
  local list = CreateFrame("Frame", nil, b)
  list:SetFrameStrata("DIALOG")
  -- A long list goes in columns of at most DROPDOWN_ROWS, so it stays on the screen.
  local rows = math.min(#items, DROPDOWN_ROWS)
  local cols = math.ceil(#items / rows)
  rows = math.ceil(#items / cols) -- even columns
  list:SetSize(cols * (w - 4) + 4, rows * 22 + 4)
  -- Down from the button's left edge; a list of columns too wide for the page there opens to the
  -- left instead, ending under the button's right edge.
  local function place()
    list:ClearAllPoints()
    local left, right = b:GetLeft(), parent.GetRight and parent:GetRight()
    if cols > 1 and left and right and left + list:GetWidth() > right then
      list:SetPoint("TOPRIGHT", b, "BOTTOMRIGHT", 0, -2)
    else
      list:SetPoint("TOPLEFT", b, "BOTTOMLEFT", 0, -2)
    end
  end
  place()
  ui.box(list, COLOR.window, COLOR.border)
  list:Hide()
  -- The label with the addon's fold arrow (ui.setToggle), up while the list is open.
  local function draw()
    local now, label = get(), items[1][2]
    for _, item in ipairs(items) do
      if item[1] == now then label = item[2] end
    end
    ui.setToggle(b, label, list:IsShown())
  end
  for i, item in ipairs(items) do
    local row = ui.button(list, item[2], w - 4, function()
      list:Hide()
      set(item[1])
      draw()
    end)
    local col, r = math.floor((i - 1) / rows), (i - 1) % rows
    row:SetPoint("TOPLEFT", list, "TOPLEFT", 2 + col * (w - 4), -2 - r * 22)
  end
  b:SetScript("OnClick", function()
    if not list:IsShown() then place() end
    list:SetShown(not list:IsShown())
    draw()
  end)
  b:SetScript("OnHide", function() list:Hide() end)
  list:SetScript("OnHide", function() draw() end)
  b.draw = draw
  ui.onRefresh(parent, draw)
  return b
end

-- A plain slider from min (0 when not given) to 100 in steps of step (5 when not given) (the game's
-- slider templates differ between clients). show: how the value reads beside it (a percentage when
-- not given).
function ui.slider(parent, label, get, set, min, show, step)
  step = step or 5
  local s = CreateFrame("Slider", nil, parent)
  s:SetOrientation("HORIZONTAL")
  s:SetSize(220, 17)
  s:SetMinMaxValues(min or 0, 100)
  s:SetValueStep(step)
  if s.SetObeyStepOnDrag then s:SetObeyStepOnDrag(true) end
  s:EnableMouse(true)
  s:SetThumbTexture("Interface\\Buttons\\UI-SliderBar-Button-Horizontal")
  local track = s:CreateTexture(nil, "BACKGROUND")
  track:SetColorTexture(1, 1, 1, 0.15)
  track:SetHeight(6)
  track:SetPoint("LEFT")
  track:SetPoint("RIGHT")
  local l = ui.text(s, "GameFontHighlight", label)
  l:SetPoint("BOTTOMLEFT", s, "TOPLEFT", 0, 4)
  local value = ui.text(s, "GameFontHighlightSmall")
  value:SetPoint("LEFT", s, "RIGHT", 10, 0)
  s:SetScript("OnValueChanged", function(_, v)
    v = math.floor(v / step + 0.5) * step
    value:SetText(show and show(v) or v .. "%")
    set(v)
  end)
  ui.onRefresh(parent, function() s:SetValue(get()) end)
  return s
end

-- A small level times chart: a bar per level (the last `count`), the slowest in the
-- accent color (chart.colors', the character's class's, when set), the time on hover. chart.draw(levels)
-- takes { level, seconds } oldest first.
local MUTED = { 0.55, 0.5, 0.45, 0.6 }

local function showBarTip(self)
  if not (GameTooltip and self.text) then return end
  GameTooltip:SetOwner(self, "ANCHOR_TOP")
  GameTooltip:SetText(self.text, 1, 1, 1)
  GameTooltip:Show()
end
local hideBarTip = ns.hideTip

function ui.levelChart(parent, count, height, step)
  local chart = CreateFrame("Frame", nil, parent)
  chart:SetSize(count * step, height)
  local base = chart:CreateTexture(nil, "BACKGROUND")
  ui.fill(base, COLOR.border)
  base:SetHeight(1)
  base:SetPoint("BOTTOMLEFT")
  base:SetPoint("BOTTOMRIGHT")
  local bars = {}
  for i = 1, count do
    local b = CreateFrame("Frame", nil, chart)
    b:SetWidth(step - 3)
    b:EnableMouse(true)
    b.fill = b:CreateTexture(nil, "ARTWORK")
    b.fill:SetAllPoints()
    b:SetScript("OnEnter", showBarTip)
    b:SetScript("OnLeave", hideBarTip)
    bars[i] = b
  end
  -- chart.fit(width, maxStep): from then on the bars share `width` (each at most maxStep apart), so a
  -- few levels don't leave the line running on empty past them. Without it: `step` apart, `count` wide.
  function chart.fit(width, maxStep) chart.fitWidth, chart.maxStep = width, maxStep end
  -- now: { level, seconds } for the level being played (time so far), drawn as a paler last bar.
  function chart.draw(levels, now)
    local shown = {}
    local room = now and count - 1 or count
    for i = math.max(1, #levels - room + 1), #levels do shown[#shown + 1] = levels[i] end
    local summary = ns.levelSummary(shown)
    local slowest = math.max(summary and summary.slowest.seconds or 1, now and now.seconds or 1)
    if now then shown[#shown + 1] = now end
    local barStep = step
    if chart.fitWidth and #shown > 0 then
      barStep = math.max(4, math.min(chart.maxStep or step, math.floor((chart.fitWidth + 3) / #shown)))
      chart:SetWidth(#shown * barStep - 3) -- the base line ends with the last bar
    end
    for i, b in ipairs(bars) do
      b:SetWidth(barStep - 3)
      b:ClearAllPoints()
      b:SetPoint("BOTTOMLEFT", chart, "BOTTOMLEFT", (i - 1) * barStep, 1)
      local l = shown[i]
      if l then
        b:SetHeight(math.max(2, (height - 2) * l.seconds / slowest))
        local marked = l == now or (summary ~= nil and l == summary.slowest)
        local c = marked and (chart.colors or COLOR).accent or MUTED
        b.fill:SetColorTexture(c[1], c[2], c[3], l == now and 0.35 or (c[4] or 1))
        b.text = l == now and string.format("%d to %d so far: %s", l.level - 1, l.level, ns.formatDuration(l.seconds))
          or string.format("%d to %d: %s", l.level - 1, l.level, ns.formatDuration(l.seconds))
        b:Show()
      else
        b:Hide()
      end
    end
  end
  return chart
end

-- Under anchor, or at the top of the page without one.
function ui.heading(parent, s, anchor, gap)
  local h = ui.text(parent, "GameFontNormal", s)
  ui.tint(h, COLOR.accent)
  if anchor then h:SetPoint("TOPLEFT", anchor, "BOTTOMLEFT", 2, gap or -ui.SECTION_GAP)
  else h:SetPoint("TOPLEFT", parent, "TOPLEFT", 16, -14) end
  return h
end

function ui.hint(parent, s, anchor)
  local h = ui.text(parent, "GameFontDisableSmall", s)
  h:SetPoint("TOPLEFT", anchor, "BOTTOMLEFT", 0, -4)
  ui.wrap(h)
  return h
end

-- Checkboxes in two columns, under anchor. get(key) and set(key, on). Returns the last row's box.
function ui.checkGrid(parent, items, anchor, get, set)
  local lastLeft, last = anchor, anchor
  for i, item in ipairs(items) do
    local key = item[1]
    local cb = ui.checkbox(parent, item[2], nil, function() return get(key) end, function(on) set(key, on) end)
    if i % 2 == 1 then
      cb:SetPoint("TOPLEFT", lastLeft, "BOTTOMLEFT", i == 1 and -2 or 0, i == 1 and -6 or -2)
      lastLeft = cb
    else
      cb:SetPoint("LEFT", lastLeft, "LEFT", 270, 0)
    end
    last = lastLeft
  end
  return last
end

-- Checkboxes in a table under anchor: a row per item (its name on the left), a column per entry of
-- columns ({ key, title }). get(column, key) and set(column, key, on). Returns the last row's name.
-- opts (optional): first (the names' width), width (each column's), has(column, key) false = a dash
-- instead of a box, for a place that moment can't go.
function ui.checkTable(parent, items, columns, anchor, get, set, opts)
  opts = opts or {}
  local FIRST, WIDTH = opts.first or 230, opts.width or 110
  local header = ui.text(parent, "GameFontNormalSmall", opts.title or "What")
  header:SetPoint("TOPLEFT", anchor, "BOTTOMLEFT", 0, -10)
  for c, column in ipairs(columns) do
    local title = ui.text(parent, "GameFontNormalSmall", column[2])
    title:SetPoint("LEFT", header, "LEFT", FIRST + (c - 1) * WIDTH, 0)
  end
  local last = header
  for _, item in ipairs(items) do
    local name = ui.text(parent, "GameFontHighlight", item[2])
    name:SetPoint("TOPLEFT", last, "BOTTOMLEFT", 0, -14)
    for c, column in ipairs(columns) do
      local x = FIRST + (c - 1) * WIDTH
      if opts.has and not opts.has(column[1], item[1]) then
        local dash = ui.text(parent, "GameFontDisable", "-")
        dash:SetPoint("LEFT", name, "LEFT", x + 6, 0)
      else
        local cb = ui.checkbox(parent, "", nil, function() return get(column[1], item[1]) end, function(on) set(column[1], item[1], on) end)
        cb:SetPoint("LEFT", name, "LEFT", x - 4, 0)
      end
    end
    last = name
  end
  return last
end

-- A label with a row of choices beside it, under anchor (x: how far in from anchor's left).
function ui.labeledChoice(p, anchor, x, gap, label, items, get, set, width)
  local text = ui.text(p, "GameFontHighlight", label)
  text:SetPoint("TOPLEFT", anchor, "BOTTOMLEFT", x, gap)
  local row = ui.choice(p, items, get, set, width)
  row:SetPoint("LEFT", text, "LEFT", 130, 0)
  return text, row
end

-- The gap above a heading under a checkbox: its tip line takes room below the box.
function ui.gapAfter(cb) return cb.tip and -(ui.SECTION_GAP + 14) or nil end

-- How tall a fit page's content is: from its top to the lowest thing shown on it, plus a margin.
-- page.fitParts: frames on it holding a view of their own (a tab's switch), sized to theirs first.
function ui.fitHeight(page)
  local top = page:GetTop()
  if not top then return end -- not laid out yet
  for _, part in ipairs(page.fitParts or {}) do
    if part:IsShown() then ui.fitHeight(part) end
  end
  local lowest = top
  local function lower(r)
    if r:IsShown() then
      local bottom = r:GetBottom()
      if bottom and bottom < lowest then lowest = bottom end
    end
  end
  for _, r in ipairs({ page:GetRegions() }) do lower(r) end
  for _, r in ipairs({ page:GetChildren() }) do lower(r) end
  if lowest < top then page:SetHeight(math.floor(top - lowest + 20)) end
end

-- A character's picture, round: the app's portrait of it (Portraits.lua, a slot file in the
-- Portraits folder), over its class icon. The class icon shows while there's no portrait, and also
-- when a slot file came after the game started (the game only reads it after a restart, and until
-- then it draws nothing). Your current character without one gets its live portrait.
local PORTRAITS = "Interface\\AddOns\\WoWCharacterTracker\\Portraits\\"
local CLASS_CIRCLES = "Interface\\TargetingFrame\\UI-Classes-Circles"

function ns.portraitSlot(guid)
  local index = WoWCharacterTrackerPortraits
  local slot = type(index) == "table" and guid and index[guid]
  return type(slot) == "number" and slot or nil
end

-- A character's picture as a texture path, or nil without one (their map pins show it too, MapPins.lua).
function ns.portraitFile(guid)
  local slot = ns.portraitSlot(guid)
  return slot and (PORTRAITS .. slot) or nil
end

-- Whether a character's picture is see-through (the character alone, trimmed): shown whole, with
-- no ring around it (WoWCharacterTrackerPortraitsWhole in Portraits.lua, from the app).
function ns.portraitWhole(guid)
  local whole = WoWCharacterTrackerPortraitsWhole
  return ns.portraitSlot(guid) ~= nil and type(whole) == "table" and whole[guid] == true
end

-- The room a portrait and its gap take before the text on a friend's card.
ui.CARD_PORTRAIT = 58

-- One round picture: the character's face, or their class icon in its place when we have no face.
function ui.portrait(parent, size)
  local f = CreateFrame("Frame", nil, parent)
  f:SetSize(size, size)
  f.icon = f:CreateTexture(nil, "ARTWORK")
  f.icon:SetAllPoints()
  return f
end

function ui.setPortrait(f, c)
  local t, file = f.icon, c and ns.portraitFile(c.guid)
  t:SetTexCoord(0, 1, 0, 1)
  if file then
    t:SetTexture(file)
    t:Show()
  elseif c and c.guid and UnitGUID and c.guid == UnitGUID("player") and SetPortraitTexture and pcall(SetPortraitTexture, t, "player") then
    t:Show()
  else
    t:SetShown(ui.classIcon(t, c and c.classFile))
  end
end

-- A class's round icon on texture (the same circles the portraits sit on), or false when unknown.
function ui.classIcon(texture, classFile)
  local coords = classFile and CLASS_ICON_TCOORDS and CLASS_ICON_TCOORDS[classFile]
  if not coords then return false end
  texture:SetTexture(CLASS_CIRCLES)
  texture:SetTexCoord(coords[1], coords[2], coords[3], coords[4])
  return true
end

-- A left-to-right (down: top-to-bottom) fade of one color on texture, from alpha `from` to alpha `to`. Retail and the
-- newer classic clients take color objects, older ones SetGradientAlpha; whichever works.
function ui.gradient(texture, r, g, b, from, to, down)
  local way = down and "VERTICAL" or "HORIZONTAL"
  if down then from, to = to, from end -- the game counts from the bottom
  texture:SetTexture("Interface\\Buttons\\WHITE8X8")
  texture:SetVertexColor(1, 1, 1, 1)
  if CreateColor and texture.SetGradient
    and pcall(texture.SetGradient, texture, way, CreateColor(r, g, b, from), CreateColor(r, g, b, to)) then
    return
  end
  if texture.SetGradientAlpha then
    texture:SetGradientAlpha(way, r, g, b, from, r, g, b, to)
  else
    texture:SetColorTexture(r, g, b, (from + to) / 2)
  end
end

-- Race crests, for Class colors. With the app: the race's shield (the app puts them in
-- Portraits\Crests and lists them in WoWCharacterTrackerCrests, Portraits.lua). Without: the game's own
-- emblem of the race, a square icon, so its middle is cut round and only its light parts are drawn.
local EMBLEMS = {
  Human = "Human", Dwarf = "Dwarf", NightElf = "NightElf", Gnome = "Gnome", Draenei = "Draenei",
  Orc = "Orc", Scourge = "Scourge", Tauren = "Tauren", Troll = "Troll", BloodElf = "BloodElf",
}
local ROUND = "Interface\\CharacterFrame\\TempPortraitAlphaMask"
-- The Alliance's and the Horde's crests: in the top left of the game's PvP textures. For a race without
-- a crest (Forever's Skyborne), and right after a character row's name (ui.setFactionBadge).
local FACTION_CRESTS = { Alliance = true, Horde = true }
local FACTION_TEXTURE, FACTION_PART = "Interface\\TargetingFrame\\UI-PVP-", 0.59375

-- A crest on frame, `size` wide, hidden until ui.setCrest gives it a race. Its place is the caller's.
function ui.crest(frame, layer, sub)
  local t = frame:CreateTexture(nil, layer, nil, sub)
  t:Hide()
  return t
end

-- Shows the crest of c's race on t, or its side's for a race without one, size wide and at most height
-- high: a lower one shows the crest's middle. Nothing without Class colors, or when neither is known.
function ui.setCrest(t, c, size, height, alpha)
  local shields = type(WoWCharacterTrackerCrests) == "table" and WoWCharacterTrackerCrests or {}
  local emblem = EMBLEMS[c.raceFile or ""]
  local side = FACTION_CRESTS[c.faction] and c.faction
  local shield = shields[c.raceFile or ""] and c.raceFile or (not emblem and shields[side or ""] and side) or nil
  if shield then emblem, side = nil, nil elseif emblem then side = nil end
  if not (ui.classColors() and (shield or emblem or side)) then
    t:Hide()
    return
  end
  height = math.min(size, height or size)
  t:SetSize(size, height)
  local cut = (1 - height / size) / 2
  if shield then
    t:SetTexture(PORTRAITS .. "Crests\\" .. shield)
    t:SetTexCoord(0, 1, cut, 1 - cut)
    t:SetBlendMode("BLEND")
  elseif side then
    t:SetTexture(FACTION_TEXTURE .. side)
    t:SetTexCoord(0, FACTION_PART, FACTION_PART * cut, FACTION_PART * (1 - cut))
    t:SetBlendMode("BLEND")
  else
    -- False when this client doesn't have it.
    if t:SetTexture("Interface\\Icons\\INV_Misc_Tournaments_Symbol_" .. emblem) == false then
      t:Hide()
      return
    end
    t:SetTexCoord(0.06, 0.94, 0.06 + 0.88 * cut, 0.94 - 0.88 * cut)
    t:SetBlendMode("ADD")
  end
  if t.SetDesaturation then t:SetDesaturation(emblem and 1 or 0.55) else t:SetDesaturated(true) end
  -- The emblem's round cut, as big as the whole crest, so a low one is cut at its sides too.
  local parent = t:GetParent()
  if emblem and not t.round and parent and parent.CreateMaskTexture then
    t.round = parent:CreateMaskTexture()
    t.round:SetTexture(ROUND, "CLAMPTOBLACKADDITIVE", "CLAMPTOBLACKADDITIVE")
    t.round:SetPoint("CENTER", t, "CENTER", 0, 0)
  end
  if t.round then
    t.round:SetSize(size, size)
    if emblem and not t.isRound then t:AddMaskTexture(t.round) end
    if not emblem and t.isRound then t:RemoveMaskTexture(t.round) end
    t.isRound = emblem and true or false
  end
  t:SetAlpha(alpha)
  t:Show()
end

-- A character's card (ui.box) with Class colors on: its class's color on the edge and fading in from
-- the left, and its race's crest, crestX from the card's left (nil: no crest). Off, it has the
-- plain edge. edge: an edge that always wins (a picked card's). crest: how big and how high it
-- is (ui.rowLook's), else cut to the card.
local CREST = 170
function ui.classLook(card, c, height, crestX, edge, crest)
  local on = ui.classColors() and c ~= nil and c.classFile ~= nil
  ui.box(card, COLOR.card, edge or (on and ui.colorsOf(c.classFile).edge) or COLOR.border)
  if on and not card.glow then
    card.glow = card:CreateTexture(nil, "BACKGROUND", nil, 1)
    card.glow:SetPoint("TOPLEFT", card, "TOPLEFT", 1, -1)
    card.glow:SetPoint("BOTTOMRIGHT", card, "BOTTOM", 0, 1)
    card.raceCrest = ui.crest(card, "BACKGROUND", 2)
  end
  if not card.glow then return end
  card.glow:SetShown(on)
  if on then
    local r, g, b = ui.classRgb(c.classFile)
    ui.gradient(card.glow, r, g, b, 0.13, 0)
  end
  if on and crestX then
    local size = crest and crest.size or CREST
    card.raceCrest:SetPoint("TOPLEFT", card, "TOPLEFT", crestX - (size - CREST) / 2, -1) -- it grows from its middle
    ui.setCrest(card.raceCrest, c, size, crest and crest.height or height - 2, 0.16)
  else
    card.raceCrest:Hide()
  end
end

-- A window or side panel about one character on bg: with Class colors on, its class's
-- color on the edge and fading down from the top. Returns the character's colors (ui.colorsOf).
function ui.classPanel(panel, classFile, bg)
  local colors = ui.colorsOf(classFile)
  local on = ui.classColors() and colors ~= COLOR
  ui.box(panel, bg, colors.edge)
  if on and not panel.topGlow then
    panel.topGlow = panel:CreateTexture(nil, "BACKGROUND", nil, 1)
    panel.topGlow:SetPoint("TOPLEFT", panel, "TOPLEFT", 1, -1)
    panel.topGlow:SetPoint("TOPRIGHT", panel, "TOPRIGHT", -1, -1)
    panel.topGlow:SetHeight(70)
  end
  if panel.topGlow then panel.topGlow:SetShown(on) end
  if on then
    local r, g, b = ui.classRgb(classFile)
    ui.gradient(panel.topGlow, r, g, b, 0.13, 0, true)
  end
  return colors
end

-- Grows or shrinks something over a moment (GROW seconds), on timer (a frame): step(value) on each
-- frame from `from` to `to`, quick first, then easing out, and done() at the end.
local GROW = 0.15
local function grow(timer, from, to, step, done)
  local spent = 0
  timer:SetScript("OnUpdate", function(self, elapsed)
    spent = math.min(GROW, spent + elapsed)
    step(to + (from - to) * (1 - spent / GROW) ^ 3)
    if spent >= GROW then
      self:SetScript("OnUpdate", nil)
      done()
    end
  end)
end

-- The same for a character's row (newCharRow in Window.lua): the crest in the gap before the class,
-- where the row is wide enough to have one. info: the opened character's info (newExpansion there),
-- which reaches up behind the row and has the one frame around both, so the row (rowHeight high) shows none itself.
-- The crest grows with the picture: from the row's cut of it to all of it, down into the info.
ui.OPEN_CREST = 230
function ui.rowLook(row, c, height, info, rowHeight)
  local x = (row:GetWidth() or 0) - 540
  local open = info ~= nil
  local function lay(share) -- 0: closed, 1: all of it
    row.crestShare = share
    local cut = (rowHeight or height) - 2
    local size = CREST + (ui.OPEN_CREST - CREST) * share
    local high = open and math.min(cut + (size - cut) * share, height - 2) or cut
    ui.classLook(info or row, c, height, x >= 100 and x or nil, nil, { size = size, height = high })
    if open and row.glow then
      row.glow:Hide()
      row.raceCrest:Hide()
    end
  end
  local want = open and 1 or 0
  local same = row.crestOf == c.guid and row.crestWant ~= nil
  local turned = same and row.crestWant ~= want and row:IsVisible() -- opened or closed just now
  row.crestOf, row.crestWant = c.guid, want
  row.layCrest = lay -- a redraw while it grows: the rest of the way with what the row shows now
  if turned or (same and row.crestGrowing) then
    lay(row.crestShare)
    if turned then
      row.crestTimer = row.crestTimer or CreateFrame("Frame", nil, row)
      row.crestGrowing = true
      grow(row.crestTimer, row.crestShare, want, function(share) row.layCrest(share) end, function() row.crestGrowing = nil end)
    end
  else
    if row.crestTimer then row.crestTimer:SetScript("OnUpdate", nil) end
    row.crestGrowing = nil
    lay(want)
  end
  if row.stripe then row.stripe:SetShown(not open) end
  if row.boxBg then row.boxBg:SetShown(not open) end
  for _, edge in ipairs(row.boxEdges or {}) do edge:SetShown(not open) end
end

-- A row's picture `face` wide, hanging from the row's top, with the name and info beside it.
local function layFace(row, face)
  local x = 16 + face + row.faceGap
  row.face = face
  row.portrait:SetWidth(face)
  row.portrait:SetHeight(face)
  row.portrait:SetPoint("TOPLEFT", row, "TOPLEFT", 16, -row.faceTop)
  row.nameText:SetPoint("TOPLEFT", row, "TOPLEFT", x, -12)
  row.infoText:SetPoint("TOPLEFT", row, "TOPLEFT", x, -row.infoY)
  row.infoText:SetWidth(math.max(50, (row:GetWidth() or 600) - 366 - x)) -- up to the class
  if row.extra then
    row.extra:SetPoint("TOPLEFT", row, "TOPLEFT", x, -47)
    row.extra:SetWidth(math.max(50, (row:GetWidth() or 600) - 366 - x))
  end
end

-- How big an opened character's picture is: it grows out of its row, down into the info. nil: it has
-- none from the app (a class icon), and stays as it is.
ui.OPEN_FACE = 112
function ui.openFace(c) return c.guid and ns.portraitSlot and ns.portraitSlot(c.guid) and ui.OPEN_FACE or nil end

-- Sizes a row's picture for c: closed wide, or grown when it's open. A click grows or shrinks it over
-- a moment; a row now showing someone else just gets its size.
function ui.sizeFace(row, c, height, closed, open)
  local want = open and ui.openFace(c) or closed
  row.faceTop = math.floor((height - closed) / 2)
  local same = row.faceOf == c.guid and row.faceWant ~= nil
  if same and row.faceWant == want and row.growing then return end -- a redraw while it grows
  local from = same and row.faceWant ~= want and row:IsVisible() and row.face or nil
  row.faceOf, row.faceWant = c.guid, want
  if not from then
    row.growing = nil
    row.portrait:SetScript("OnUpdate", nil)
    layFace(row, want)
    return
  end
  row.growing = true
  grow(row.portrait, from, want, function(face) layFace(row, face) end, function() row.growing = nil end)
end

-- Your characters' rows on the Characters tab: compact (54 high) when the list fills the page,
-- roomy when there's space to spare: a bigger portrait and pills, and a third line with what else we
-- know (guild, gold, played). Only what has a value shows. Returns the row's height. The pictures
-- are bigger than a friend's row's (44): the app's 128 px files have the pixels (2026-12-21).
ui.CHAR_ROW, ui.CHAR_ROW_ROOMY = 54, 70
-- open: its info is unfolded (the picture grows).
function ui.sizeCharRow(row, roomy, c, open)
  local h = roomy and ui.CHAR_ROW_ROOMY or ui.CHAR_ROW
  row.faceGap, row.infoY = roomy and 12 or 10, 30
  row:SetHeight(h)
  if row.stripe then row.stripe:SetHeight(h - 14) end
  local pill = roomy and 42 or 36
  row.level:SetSize(pill, roomy and 24 or 20)
  row.ilvl:SetSize(pill, roomy and 24 or 20)
  row.level:SetPoint("LEFT", row, "RIGHT", roomy and -212 or -200, 0)
  row.ilvl:SetPoint("LEFT", row, "RIGHT", roomy and -164 or -158, 0)
  if not row.extra then
    row.extra = ui.text(row, "GameFontDisableSmall")
    row.extra:SetWordWrap(false)
  end
  ui.sizeFace(row, c, h, roomy and 62 or 48, open)
  local parts = {}
  row.says = {}
  if roomy and c then
    if type(c.guild) == "string" and c.guild ~= "" then parts[#parts + 1] = "<" .. c.guild .. ">" end
    if (tonumber(c.money) or 0) >= 10000 then parts[#parts + 1], row.says.Gold = ns.formatGold(c.money), true end
    if (tonumber(c.played) or 0) > 0 and ns.formatPlayed then parts[#parts + 1], row.says.Played = ns.formatPlayed(c.played) .. " played", true end
  end
  row.extra:SetText(table.concat(parts, "  ·  "))
  row.extra:SetShown(#parts > 0)
  if not open then ui.rowLook(row, c, h) end -- open: with its info (drawExpansion in Window.lua)
  return h
end

-- The party leader's crown after a main character's name (yours, or a friend's own pick), "Main
-- character" on hover. A small frame, for the tooltip; a click on it is the row's click.
local CROWN = "Interface\\GroupFrame\\UI-Group-LeaderIcon"
-- The crown takes the mouse for its tip, so it passes the row's hover on (no highlight flicker).
local function rowScript(self, name, ...)
  local row = self:GetParent()
  local script = row and row:GetScript(name)
  if script then script(row, ...) end
end
local function crownTip(self)
  rowScript(self, "OnEnter")
  if not GameTooltip then return end
  GameTooltip:SetOwner(self, "ANCHOR_TOP")
  GameTooltip:SetText("Main character", 1, 0.82, 0)
  GameTooltip:Show()
end
local function crownClick(self, button) rowScript(self, "OnMouseUp", button) end
local function crownLeave(self)
  ns.hideTip()
  rowScript(self, "OnLeave")
end
function ui.setMainCrown(row, main)
  if not row.crown then
    local f = CreateFrame("Frame", nil, row)
    f:SetSize(16, 16)
    f:SetPoint("LEFT", row.nameText, "RIGHT", 4, 0)
    f:EnableMouse(true)
    f.icon = f:CreateTexture(nil, "OVERLAY")
    f.icon:SetAllPoints()
    f.icon:SetTexture(CROWN)
    f:SetScript("OnEnter", crownTip)
    f:SetScript("OnLeave", crownLeave)
    f:SetScript("OnMouseUp", crownClick)
    row.crown = f
  end
  row.crown:SetShown(main == true)
end

-- The faction crest after the name, about as tall as it, after the crown when there is one. Hidden
-- when the faction isn't known.
function ui.setFactionBadge(row, faction)
  if not row.faction then
    row.faction = row:CreateTexture(nil, "OVERLAY")
    row.faction:SetSize(16, 16)
    row.faction:SetTexCoord(0, FACTION_PART, 0, FACTION_PART)
  end
  row.faction:ClearAllPoints()
  if row.crown and row.crown:IsShown() then row.faction:SetPoint("LEFT", row.crown, "RIGHT", 2, 0)
  else row.faction:SetPoint("LEFT", row.nameText, "RIGHT", 3, 0) end
  local known = FACTION_CRESTS[faction] == true
  if known then row.faction:SetTexture(FACTION_TEXTURE .. faction) end
  row.faction:SetShown(known)
end

-- The unfolded info under a character row (Window.lua's drawExpansion) -----------------------------
-- Facts as icon tiles, professions with a skill bar each, and icons on the buttons. Only facts with a
-- value are passed in, so nothing shows empty.

local ICONS = "Interface\\Icons\\"
ui.FACT_ICONS = {
  Gold = "INV_Misc_Coin_01", Realm = "INV_Misc_Map_01", Ruleset = "Ability_Warrior_Challange",
  Talents = "INV_Misc_Book_11", Played = "INV_Misc_PocketWatch_01", ["Total leveling"] = "INV_Misc_PocketWatch_02",
  ["Last level"] = "Spell_Holy_BorrowedTime", Average = "Spell_Nature_TimeStop", Slowest = "Spell_Nature_Slow",
  Progress = "INV_Misc_Note_01", ["This level"] = "Spell_Holy_BorrowedTime", ["To max level"] = "INV_Misc_Rune_01",
}
ui.PROFESSION_ICONS = {
  Alchemy = "Trade_Alchemy", Blacksmithing = "Trade_BlackSmithing", Enchanting = "Trade_Engraving", Engineering = "Trade_Engineering",
  Herbalism = "Trade_Herbalism", ["Herb Gathering"] = "Trade_Herbalism", Leatherworking = "Trade_LeatherWorking", Mining = "Trade_Mining",
  Skinning = "INV_Misc_Pelt_Wolf_01", Tailoring = "Trade_Tailoring", Jewelcrafting = "INV_Misc_Gem_01", Inscription = "INV_Inscription_Tradeskill01",
  Cooking = "INV_Misc_Food_15", Fishing = "Trade_Fishing", ["First Aid"] = "Spell_Holy_SealOfSacrifice", Archaeology = "Trade_Archaeology",
  Highlights = "INV_Misc_Note_02", Reputations = "INV_Misc_Note_06", Gear = "INV_Chest_Chain_05",
}
function ui.iconPath(name) return name and (ICONS .. name) or nil end

local function icon(parent, size)
  local t = parent:CreateTexture(nil, "ARTWORK")
  t:SetSize(size, size)
  t:SetTexCoord(0.08, 0.92, 0.08, 0.92)
  return t
end

local function newFactTile(parent)
  local t = CreateFrame("Frame", nil, parent)
  t.icon = icon(t, 26)
  t.icon:SetPoint("TOPLEFT", t, "TOPLEFT", 0, -1)
  t.labelText = ui.text(t, "GameFontDisableSmall")
  t.labelText:SetPoint("TOPLEFT", t, "TOPLEFT", 34, 0)
  t.valueText = ui.text(t, "GameFontHighlightSmall")
  t.valueText:SetPoint("TOPLEFT", t, "TOPLEFT", 34, -14)
  t.valueText:SetWordWrap(false)
  return t
end

-- facts: { { label, value, icon?, wide? } } in a grid of `cols` columns, `width` wide, from (x, y) in
-- parent; a wide one takes a whole row, and so does one whose value would be cut short in a column
-- (a narrow window: "About 5d 12h played to level 60" gets the room instead of "..."). Every tile is
-- FACT_TILE high, so rows line up. pool keeps the tiles between draws. Returns the y under the grid.
ui.FACT_TILE, ui.FACT_GAP = 28, 8
function ui.factTiles(parent, pool, facts, x, y, width, cols)
  local colWidth = math.floor((width - (cols - 1) * 10) / cols)
  local rowTop, col = y, 0
  for i, f in ipairs(facts) do
    local t = pool[i] or newFactTile(parent)
    pool[i] = t
    t.labelText:SetText(f[1])
    t.valueText:SetText(f[2])
    local wide = f[4] or (cols > 1 and (ui.textWidth(t.valueText) > colWidth - 36 or ui.textWidth(t.labelText) > colWidth - 34))
    if (col > 0 and (wide or col >= cols)) then rowTop, col = rowTop + ui.FACT_TILE + ui.FACT_GAP, 0 end
    local w = wide and width or colWidth
    t.valueText:SetWidth(w - 36)
    local tex = f[3] or ui.FACT_ICONS[f[1]]
    t.icon:SetTexture(tex and (tex:find("\\") and tex or ICONS .. tex) or (ICONS .. "INV_Misc_QuestionMark"))
    t:SetSize(w, ui.FACT_TILE)
    t:ClearAllPoints()
    t:SetPoint("TOPLEFT", parent, "TOPLEFT", x + col * (colWidth + 10), -rowTop)
    t:Show()
    col = wide and cols or col + 1
  end
  for i = #facts + 1, #pool do pool[i]:Hide() end
  return #facts > 0 and (rowTop + ui.FACT_TILE) or y
end

-- A character's average item level (the game's GetAverageItemLevel, equipped) as a whole number,
-- rounded to the nearest so it matches the app (MapPins.lua rounds the same way); nil without one.
function ui.itemLevelText(ilvl)
  ilvl = tonumber(ilvl)
  if not ilvl or ilvl <= 0 then return nil end
  return tostring(math.floor(ilvl + 0.5))
end

-- What a character wears, as one line of icons in their quality's color: hover one for the item, click
-- for the whole list. Sized so all of them fit in width; at most ui.GEAR_ICON.
ui.GEAR_ICON = 30
local function gearIconClick(self) if self.open then self.open() end end
local function gearIconEnter(self) ui.itemTip(self, self.itemId, self.enchantId) end
local function newGearIcon(parent)
  local b = CreateFrame("Button", nil, parent)
  b.edge = b:CreateTexture(nil, "BORDER")
  b.edge:SetAllPoints()
  b.icon = icon(b, 10)
  b.icon:ClearAllPoints()
  b.icon:SetPoint("TOPLEFT", b, "TOPLEFT", 1, -1)
  b.icon:SetPoint("BOTTOMRIGHT", b, "BOTTOMRIGHT", -1, 1)
  local hover = b:CreateTexture(nil, "HIGHLIGHT")
  ui.fill(hover, COLOR.hover)
  hover:SetAllPoints()
  b:SetScript("OnEnter", gearIconEnter)
  b:SetScript("OnLeave", ns.hideTip)
  b:SetScript("OnClick", gearIconClick)
  return b
end
-- items: ns.friendGear's; color(id): an item's quality color. Returns the y under the line (y: no gear).
function ui.gearIcons(parent, pool, items, x, y, width, open, color)
  local size = #items > 0 and math.min(ui.GEAR_ICON, math.floor((width + 4) / #items) - 4) or 0
  for i, item in ipairs(items) do
    local b = pool[i] or newGearIcon(parent)
    pool[i] = b
    b.itemId, b.enchantId, b.open = item.id, item.enchantId, open
    b.icon:SetTexture(ns.itemIcon(item.id) or (ICONS .. "INV_Misc_QuestionMark"))
    b.edge:SetColorTexture(color(item.id))
    b:SetSize(size, size)
    b:ClearAllPoints()
    b:SetPoint("TOPLEFT", parent, "TOPLEFT", x + (i - 1) * (size + 4), -y)
    b:Show()
  end
  for i = #items + 1, #pool do pool[i]:Hide() end
  return #items > 0 and (y + size) or y
end

-- A highlight's icon when it has no item of its own, by its kind.
ui.HIGHLIGHT_ICONS = {
  boss = "INV_Misc_Bone_HumanSkull_01", keyrun = "INV_Misc_Key_03", mplus = "INV_Misc_Key_03", duel = "Ability_DualWield",
  makgora = "Ability_DualWield", bg = "INV_BannerPVP_02", pvp = "INV_BannerPVP_02", death = "Ability_Rogue_FeignDeath",
  profession = "INV_Misc_Book_11", reputation = "INV_Misc_Note_06",
}
function ui.highlightIcon(kind) return ICONS .. (ui.HIGHLIGHT_ICONS[kind] or "INV_Misc_Note_01") end

-- The columns of character rows, named over them like the app's: class, level, item level, last seen.
-- Made on parent; place(row width, x, y) puts them over rows there (roomy: ui.sizeCharRow's).
function ui.charColumns(parent)
  local heads = {}
  for i, name in ipairs({ "CLASS", "LEVEL", "ITEM LEVEL", "LAST SEEN" }) do heads[i] = ui.text(parent, "GameFontDisableSmall", name) end
  function heads.place(width, x, y, roomy)
    for i, from in ipairs({ 360, roomy and 212 or 200, roomy and 164 or 158 }) do
      heads[i]:SetPoint("TOPLEFT", parent, "TOPLEFT", x + width - from, -y)
    end
    heads[4]:SetPoint("TOPRIGHT", parent, "TOPLEFT", x + width - 12, -y)
  end
  function heads.show(on) for i = 1, 4 do heads[i]:SetShown(on) end end
  return heads
end

-- "Tailoring 240/300, Enchanting 273/300" as { name, rank, max } (rank alone when there's no max).
function ui.parseProfessions(text)
  local out = {}
  for part in string.gmatch(type(text) == "string" and text or "", "[^,]+") do
    local name, rank, max = part:match("^%s*(.-)%s+(%d+)/(%d+)%s*$")
    if not name then name, rank = part:match("^%s*(.-)%s+(%d+)%s*$") end
    if name and name ~= "" then out[#out + 1] = { name = name, rank = tonumber(rank), max = tonumber(max) } end
  end
  return out
end

local function newProfessionRow(parent)
  local r = CreateFrame("Frame", nil, parent)
  r:SetHeight(ui.FACT_TILE)
  r.icon = icon(r, 26)
  r.icon:SetPoint("LEFT", r, "LEFT", 0, 0)
  r.name = ui.text(r, "GameFontHighlightSmall")
  r.name:SetPoint("TOPLEFT", r, "TOPLEFT", 34, -1)
  r.rank = ui.text(r, "GameFontDisableSmall")
  r.rank:SetPoint("TOPRIGHT", r, "TOPRIGHT", 0, -1)
  r.track = r:CreateTexture(nil, "BORDER")
  ui.fill(r.track, COLOR.border)
  r.track:SetHeight(4)
  r.track:SetPoint("BOTTOMLEFT", r, "BOTTOMLEFT", 34, 3)
  r.track:SetPoint("BOTTOMRIGHT", r, "BOTTOMRIGHT", 0, 3)
  r.bar = r:CreateTexture(nil, "ARTWORK")
  r.bar:SetHeight(4)
  r.bar:SetPoint("BOTTOMLEFT", r, "BOTTOMLEFT", 34, 3)
  -- With known recipes the row opens them: a hover wash and a tip say so.
  r.hover = r:CreateTexture(nil, "BACKGROUND")
  r.hover:SetPoint("TOPLEFT", r, "TOPLEFT", -4, 2)
  r.hover:SetPoint("BOTTOMRIGHT", r, "BOTTOMRIGHT", 4, -2)
  r.hover:Hide()
  r:SetScript("OnEnter", function(self)
    if not self.open then return end
    self.hover:Show()
    if GameTooltip then
      GameTooltip:SetOwner(self, "ANCHOR_TOP")
      GameTooltip:SetText(string.format("Show %s recipes", self.profession or ""), 1, 0.82, 0)
      GameTooltip:Show()
    end
  end)
  r:SetScript("OnLeave", function(self)
    self.hover:Hide()
    ns.hideTip()
  end)
  r:SetScript("OnMouseUp", function(self, button)
    if self.open and button ~= "RightButton" then self.open(self.profession) end
  end)
  return r
end

-- A row per profession: its icon, name, rank and a bar to its max. Returns the y under them.
-- recipes: { [profession] = known recipe count }; such a row shows the count and a click calls
-- open(profession), so the meter is the way into the recipes (no second button for it).
-- colors: the character's (ui.colorsOf).
function ui.professionRows(parent, pool, list, x, y, width, colors, recipes, open)
  for i, p in ipairs(list) do
    local r = pool[i] or newProfessionRow(parent)
    pool[i] = r
    r:SetWidth(width)
    ui.fill(r.bar, colors.accent)
    ui.fill(r.hover, colors.selected)
    r.icon:SetTexture(ICONS .. (ui.PROFESSION_ICONS[p.name] or "INV_Misc_QuestionMark"))
    local count = recipes and recipes[p.name]
    local was = r.profession
    r.profession, r.open = p.name, (count and open) or nil
    r:EnableMouse(r.open ~= nil)
    -- A redraw under the mouse: drop the hover and a tip that's about another profession (or none).
    if (not r.open or was ~= p.name) and GameTooltip and GameTooltip.GetOwner and GameTooltip:GetOwner() == r then GameTooltip:Hide() end
    if not r.open then r.hover:Hide() end
    r.name:SetText(r.open and string.format("%s (%d)", p.name, count) or p.name)
    r.rank:SetText(p.max and string.format("%d / %d", p.rank, p.max) or tostring(p.rank or ""))
    local share = (p.max and p.max > 0 and p.rank) and math.min(1, p.rank / p.max) or 0
    r.bar:SetShown(share > 0)
    r.bar:SetWidth(math.max(1, (width - 34) * share))
    r:ClearAllPoints()
    r:SetPoint("TOPLEFT", parent, "TOPLEFT", x, -y)
    r:Show()
    y = y + ui.FACT_TILE + ui.FACT_GAP
  end
  for i = #list + 1, #pool do pool[i]:Hide() end
  return y
end

-- "Discipline 35 / Holy 0 / Shadow 16" -> "Discipline 35  ·  Shadow 16" (no empty trees).
function ui.talentText(text)
  if type(text) ~= "string" then return nil end
  local parts = {}
  for part in string.gmatch(text, "[^/]+") do
    local name, points = part:match("^%s*(.-)%s+(%d+)%s*$")
    if name and tonumber(points) > 0 then parts[#parts + 1] = name .. " " .. points
    elseif not name and part:match("%S") then parts[#parts + 1] = part:match("^%s*(.-)%s*$") end
  end
  return #parts > 0 and table.concat(parts, "  ·  ") or nil
end

-- An icon at the left of a button, its label beside it (nil: no icon, the label centered).
function ui.buttonIcon(b, texture)
  if not b.leftIcon then
    b.leftIcon = icon(b, 14)
    b.leftIcon:SetPoint("LEFT", b, "LEFT", 5, 0)
  end
  local fs = b:GetFontString()
  if fs then
    fs:ClearAllPoints()
    if texture then fs:SetPoint("LEFT", b, "LEFT", 24, 0) else fs:SetPoint("CENTER", b, "CENTER", 0, 0) end
  end
  if texture then b.leftIcon:SetTexture(texture:find("\\") and texture or ICONS .. texture) end
  b.leftIcon:SetShown(texture ~= nil)
end

-- A button as wide as its label (and icon) needs. Returns the width.
function ui.fitButton(b)
  local fs = b:GetFontString()
  local w = math.max(70, math.ceil(fs and ui.textWidth(fs) or 0) + (b.leftIcon and b.leftIcon:IsShown() and 36 or 24))
  b:SetWidth(w)
  return w
end

-- A small arrow (a texture, not "v" or "^") after a button's label: down to unfold, up to fold.
-- The label stays the button's text, the arrow sits right after it.
local ARROW = "Interface\\Buttons\\UI-MicroStream-Yellow"
function ui.arrow(parent, size)
  local t = parent:CreateTexture(nil, "OVERLAY")
  t:SetSize(size or 12, size or 12)
  t:SetTexture(ARROW)
  return t
end
function ui.pointArrow(t, open)
  if open then t:SetTexCoord(0, 1, 1, 0) else t:SetTexCoord(0, 1, 0, 1) end
end
function ui.setToggle(b, label, open)
  b:SetText(label)
  if not b.arrow then
    b.arrow = ui.arrow(b, 12)
    local fs = b:GetFontString()
    if fs then
      fs:ClearAllPoints()
      fs:SetPoint("CENTER", b, "CENTER", -8, 0)
      b.arrow:SetPoint("LEFT", fs, "RIGHT", 4, 0)
    else
      b.arrow:SetPoint("RIGHT", b, "RIGHT", -6, 0)
    end
  end
  ui.pointArrow(b.arrow, open)
  b.open = open
end
