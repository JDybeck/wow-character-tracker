-- The addon window (/wct, the minimap button): every in-game option in tabs. Settings the game
-- keeps (WoWCharacterTrackerDB) and the In game settings shared with the app (ns.editSettings, the
-- newest change wins) apply right away, including the Sharing tab's table of what goes where. Plain
-- frames only, so it opens in combat.
-- Built on first open, each tab on its first showing.
local ADDON, ns = ...
local ui = ns.ui

local NAME = "WoWCharacterTrackerWindow"
-- The tabs are a bar of icons down the left (Shell.lua, ns.RAIL_WIDTH wide); a header names the page.
local WIDTH, HEIGHT = 760 + ns.RAIL_WIDTH, 590
local TITLE_BAR, TAB_BAR = 40, 0
local AREA_HEIGHT = HEIGHT - TITLE_BAR - TAB_BAR - 8 -- below the title and the tab row

local window, area, version

-- The width tab pages have now: the window can be made wider than WIDTH (the grip, bottom right).
local function pageWidth() return ((window and window:GetWidth()) or WIDTH) - 50 - ns.RAIL_WIDTH end
ns.pageWidth = pageWidth -- Home.lua's
-- The height a page is shown in now (the window can be made taller): Home fills it with moments.
function ns.pageHeight() return ((window and window:GetHeight()) or HEIGHT) - TITLE_BAR - TAB_BAR - 8 end
local tabs = {}  -- [key] = { button, holder, page }
local current

local function isOn(key) return ns.setting(key) ~= false end
local buildShareDefaults -- what all friends get, a section of the Sharing tab (set further down)

local function saved()
  WoWCharacterTrackerDB.window = WoWCharacterTrackerDB.window or {}
  return WoWCharacterTrackerDB.window
end

-- General ---------------------------------------------------------------------------------------
local CORNERS = { "TOPLEFT", "TOPRIGHT", "BOTTOMRIGHT", "BOTTOMLEFT" }
local CORNER_NAMES = { TOPLEFT = "Top left", TOPRIGHT = "Top right", BOTTOMRIGHT = "Bottom right", BOTTOMLEFT = "Bottom left" }

local function currentCorner()
  local c = ns.setting("gridCorner")
  return CORNER_NAMES[c] and c or "TOPLEFT"
end

-- Auto: yards in the Americas region, meters elsewhere (ns.distanceUnit).
local DISTANCE_CHOICES = { { "auto", "Auto" }, { "meters", "Meters" }, { "yards", "Yards" } }

-- Chat ------------------------------------------------------------------------------------------
-- The same kinds and names as the app's In game page (FlavorViewModel.AnnounceNames).
local ANNOUNCE_KINDS = { { "level", "Level-ups" }, { "maxlevel", "Max level" }, { "loot", "Epic loot" }, { "rare", "Rare loot" }, { "followed", "Followed items" },
  { "mount", "Mounts" }, { "duel", "Duel wins" }, { "bg", "Battleground wins" }, { "profession", "Professions" }, { "reputation", "Reputations" } }
for _, kind in ipairs(ns.IS_RETAIL
  and { { "keyrun", "Mythic+ runs" }, { "mplus", "Mythic+ rating" }, { "pvp", "PvP rating" } }
  or { { "boss", "Boss kills" }, { "makgora", "Mak'gora wins" }, { "death", "Deaths" }, { "achievement", "Legacy achievements" }, { "weekly", "Weekly satchel" } }) do
  ANNOUNCE_KINDS[#ANNOUNCE_KINDS + 1] = kind
end

-- Guild chat's kinds are `kinds`, the group's `partyKinds` (missing from before it had its own).
local function announceKinds(a, column)
  return column == "guild" and a.kinds or (a.partyKinds or a.kinds)
end

-- The Sharing tab, like the app's Sharing page: how much gets shared (a preset), a row per moment
-- with a box per place, the level steps and filters, the ask box and Incognito. The moments and
-- presets come from the app (ns.momentRows); an older app has the preset only, and without the
-- app the table has the group chat column alone.
local PRESETS_SHOWN = { { "quiet", "Quiet" }, { "normal", "Normal" }, { "everything", "Everything" } }
local ASK_KINDS = { "boss", "rare", "epic" }
local ASK_SECONDS = { { 5, "5 sec" }, { 10, "10 sec" }, { 15, "15 sec" }, { 30, "30 sec" }, { 60, "60 sec" } }

-- Incognito (Shared.lua, Commands.lua): a while without posts or chat lines, never caught up later.
-- First on the Sharing tab: it's the one thing there you do now rather than set up once.
local INCOGNITO_CHOICES = { { "30m", "30 minutes" }, { "1h", "1 hour" }, { "2h", "2 hours" }, { "4h", "4 hours" } }

local function buildIncognito(p, anchor)
  local title = ui.heading(p, "Incognito", anchor)
  local hint = ui.hint(p, ns.hasApp() and "Nothing is posted or said in chat for a while, and none of it is posted later."
    or "Nothing is said in chat for a while. Your own history keeps it.", title)
  local friendsToo = false
  local last
  for _, choice in ipairs(INCOGNITO_CHOICES) do
    local b = ui.button(p, choice[2], 90, function()
      ns.goIncognito(ns.INCOGNITO_TIMES[choice[1]], friendsToo)
      ui.refresh(p)
      if ns.drawIncognitoChip then ns.drawIncognitoChip() end -- Shell.lua's, in the header
    end)
    if last then b:SetPoint("LEFT", last, "RIGHT", 6, 0) else b:SetPoint("TOPLEFT", hint, "BOTTOMLEFT", 0, -8) end
    last = b
  end
  local off = ui.button(p, "End now", 90, function()
    ns.goIncognito(nil)
    ui.refresh(p)
    if ns.drawIncognitoChip then ns.drawIncognitoChip() end
  end, "primary")
  off:SetPoint("LEFT", last, "RIGHT", 12, 0)
  local status = ui.text(p, "GameFontHighlightSmall")
  status:SetPoint("LEFT", off, "RIGHT", 10, 0)
  local friends = ui.checkbox(p, "Friends too: they don't see it, and you get no pop-ups", nil,
    function()
      local w = ns.incognitoActive()
      if w then return w.friends == true end
      return friendsToo
    end,
    function(on)
      friendsToo = on
      local w = ns.incognitoActive()
      if w then w.friends = on end
    end)
  friends:SetPoint("TOPLEFT", hint, "BOTTOMLEFT", -2, -36)
  -- A card of its own: the one thing on the tab you do now rather than set up once.
  local band = p:CreateTexture(nil, "BACKGROUND")
  ui.fill(band, ui.COLOR.card)
  band:SetPoint("TOPLEFT", title, "TOPLEFT", -10, 10)
  band:SetPoint("BOTTOMLEFT", friends, "BOTTOMLEFT", -8, -10)
  band:SetPoint("RIGHT", p, "RIGHT", -16, 0)
  local stripe = p:CreateTexture(nil, "BORDER")
  ui.fill(stripe, ui.COLOR.accent)
  stripe:SetWidth(3)
  stripe:SetPoint("TOPLEFT", band, "TOPLEFT")
  stripe:SetPoint("BOTTOMLEFT", band, "BOTTOMLEFT")
  ui.onRefresh(p, function()
    local w = ns.incognitoActive()
    off:SetShown(w ~= nil)
    status:SetText(w and ("Incognito until " .. date("%H:%M", w["until"])) or "")
  end)
  return friends
end

-- "Posts at levels 5, 10, 15, 20, 25, 30, 31, 32 and so on." (the app's LevelPreview)
local function levelPreview()
  local post = ns.postRules() or {}
  if not (post.level and post.level.on) then return "Level-ups aren't posted." end
  local levels = {}
  for level = 2, 100 do
    if #levels >= 12 then break end
    if ns.levelPosted(level) then levels[#levels + 1] = level end
  end
  return #levels == 0 and "No levels match." or ("Posts at levels " .. table.concat(levels, ", ") .. " and so on.")
end

-- The app's level steps and filters (ns.filters, an In game setting): what gets posted, the Home
-- tab's moments and the chat lines follow them.
local LEVEL_BOXES = { { "split", "Up to level" }, { "before", "post every" }, { "after", "levels, then every" } }

local function buildFilters(p, anchor)
  local title = ui.heading(p, "Level steps and filters", anchor)
  local last
  for i, box in ipairs(LEVEL_BOXES) do
    local key = box[1]
    local label = ui.text(p, "GameFontHighlight", box[2])
    if last then label:SetPoint("LEFT", last, "RIGHT", 8, 0) else label:SetPoint("TOPLEFT", title, "BOTTOMLEFT", 0, -12) end
    local input = ui.inputBox(p, 40, 3, function(text)
      local n = tonumber(text)
      if n then ns.editSettings(function(s) s.filters[key] = math.max(1, math.min(100, math.floor(n))) end) end
      ui.refresh(p)
    end)
    input:SetPoint("LEFT", label, "RIGHT", 6, 0)
    ui.onRefresh(p, function() ui.showInput(input, key, tostring(ns.filters()[key] or 1)) end)
    last = input
    if i == #LEVEL_BOXES then
      local tail = ui.text(p, "GameFontHighlight", "level(s)")
      tail:SetPoint("LEFT", input, "RIGHT", 6, 0)
    end
  end
  local preview = ui.text(p, "GameFontDisableSmall")
  preview:SetPoint("TOPLEFT", title, "BOTTOMLEFT", 0, -40)
  ui.onRefresh(p, function() preview:SetText(levelPreview()) end)

  local rareBoe = ui.checkbox(p, "Rares: Bind on Equip only", nil,
    function() return ns.filters().rareBoe == true end,
    function(on) ns.editSettings(function(s) s.filters.rareBoe = on end) end)
  rareBoe:SetPoint("TOPLEFT", preview, "BOTTOMLEFT", -2, -8)
  if ns.IS_RETAIL then return rareBoe end -- Retail posts Mythic+ runs, not end bosses
  local firstKill = ui.checkbox(p, "End bosses: first kill only", nil,
    function() return ns.filters().firstKill ~= false end,
    function(on) ns.editSettings(function(s) s.filters.firstKill = on end) end)
  firstKill:SetPoint("LEFT", rareBoe, "RIGHT", 200, 0)
  -- With Dungeon runs posted: the end boss goes into the run's post instead of its own (the app's RunTakesEndBoss).
  local endBoss = ui.checkbox(p, "End boss in the dungeon run's post",
    "With Dungeon runs posted, the end boss kill isn't posted on its own: the run's post has it, with its screenshot. Off: both are posted.",
    function() return ns.filters().endBossInRun == true end,
    function(on) ns.editSettings(function(s) s.filters.endBossInRun = on end) end)
  endBoss:SetPoint("TOPLEFT", rareBoe, "BOTTOMLEFT", 0, -4)
  return endBoss
end

-- The chat places (guild while it works, ns.GUILD_CHAT_ON, and the group) under anchor; returns the last box.
local function buildChatPlaces(p, anchor)
  local places = { { "party", "Party / raid chat" } }
  if ns.GUILD_CHAT_ON then table.insert(places, 1, { "guild", "Guild chat" }) end
  return ui.checkGrid(p, places, anchor,
    function(key) return (ns.setting("announce") or {})[key] == true end,
    function(key, on) ns.editSettings(function(s) s.announce[key] = on end) end)
end

-- A chat column's box (Group, and Guild once it works again): on while that chat is on (announce.party
-- or .guild) and the kind is in its list. The column is the only switch for the chat: ticking a box
-- turns it on with its list (what a preset or the app set, like the app's own switch does), and
-- unticking the last turns it off.
local function chatOn(column, kind)
  local a = ns.setting("announce") or {}
  local kinds = announceKinds(a, column)
  return a[column] == true and kinds ~= nil and kinds[kind] == true
end
local function setChat(column, kind, on)
  ns.editSettings(function(s)
    local a = s.announce
    if a.partyKinds == nil then a.partyKinds = ns.copy(a.kinds or {}) end -- the group's own list
    a.kinds = a.kinds or {}
    local kinds = announceKinds(a, column)
    kinds[kind] = on or nil
    local any = false
    for _, ticked in pairs(kinds) do any = any or ticked == true end
    a[column] = any
  end)
end

-- The app's Sharing table: a row per moment (ns.momentRows), Discord, Screenshot, Group and Ask
-- first, and Guild after Group while guild chat works (ns.GUILD_CHAT_ON). Stream alerts and the Test buttons stay in the app.
local MOMENT_COLUMNS = { { "post", "Discord" }, { "shot", "Screenshot" }, { "party", "Group" }, { "ask", "Ask first" } }

local function buildMomentTable(p, anchor, rows)
  local byKey, items = {}, {}
  for _, row in ipairs(rows) do
    byKey[row.key] = row
    items[#items + 1] = { row.key, row.name }
  end
  -- Which kind each column keys on: the moment for Discord, the shared screenshot, chat and ask kinds.
  local function kind(column, key)
    local row = byKey[key]
    if column == "post" then return key end
    if column == "shot" then return row.shot end
    if column == "ask" then return row.ask end
    return row.announce
  end
  local function get(column, key)
    local k = kind(column, key)
    if column == "post" then return ((ns.setting("posts") or {})[k]) == true end
    if column == "shot" then return ((ns.setting("screenshot") or {})[k]) == true end
    if column == "ask" then return ((ns.setting("ask") or {})[k]) == true end
    return chatOn(column, k)
  end
  local function set(column, key, on)
    local k = kind(column, key)
    if column == "party" or column == "guild" then
      setChat(column, k, on) -- can turn the chat on or off: every box in its column follows
    else
      ns.editSettings(function(s)
        s.posts = s.posts or {}
        local list = column == "post" and s.posts or (column == "shot" and s.screenshot or s.ask)
        if column == "post" or column == "shot" then list[k] = on else list[k] = on or nil end
      end)
    end
    ui.refresh(p) -- a screenshot box can stand for two rows (rare and epic loot), and the preset follows
  end
  local columns = MOMENT_COLUMNS
  if ns.GUILD_CHAT_ON then -- its column after Group, the only switch for guild chat too (setChat)
    columns = { MOMENT_COLUMNS[1], MOMENT_COLUMNS[2], MOMENT_COLUMNS[3], { "guild", "Guild" }, MOMENT_COLUMNS[4] }
  end
  return ui.checkTable(p, items, columns, anchor, get, set,
    { title = "Moment", first = 210, width = 105, has = function(column, key) return kind(column, key) ~= nil end })
end

-- How long the ask box stays (askSeconds, the app's choices).
local function buildAskSeconds(p, anchor, x)
  local label = ui.text(p, "GameFontHighlight", "The ask box stays")
  label:SetPoint("TOPLEFT", anchor, "BOTTOMLEFT", x or 0, -18)
  local choice = ui.choice(p, ASK_SECONDS, function() return tonumber(ns.setting("askSeconds")) or 10 end,
    function(n) ns.editSettings(function(s) s.askSeconds = n end) end, 64)
  choice:SetPoint("LEFT", label, "RIGHT", 10, 0)
  return label
end

-- How much gets shared: the preset. With the app's presets it goes in right away and follows the
-- table; from an older app the app applies it on sync.
local function buildPresets(p, anchor)
  local title = ui.heading(p, "How much gets shared", anchor)
  local hint = ui.hint(p, "Pick one, or choose per moment below.", title)
  local presets = ui.choice(p, PRESETS_SHOWN, ns.currentPreset, function(key)
    ns.applyPreset(key)
    ui.refresh(p) -- the table's boxes and the filters
  end)
  presets:SetPoint("TOPLEFT", hint, "BOTTOMLEFT", 0, -10)
  local custom = ui.text(p, "GameFontDisableSmall", "Custom")
  custom:SetPoint("LEFT", presets, "RIGHT", 6, 0)
  ui.onRefresh(p, function() custom:SetShown(ns.currentPreset() == "custom") end)
  return presets
end

-- Said once, at the bottom of the Sharing tab, instead of under every heading.
local function syncNote(p, anchor, x)
  local note = ui.text(p, "GameFontDisableSmall", "Changes here reach the app on your next /reload or logout, and the app's reach the game the same way. The newest change wins.")
  note:SetPoint("TOPLEFT", anchor, "BOTTOMLEFT", x or 0, -ui.SECTION_GAP)
  ui.wrap(note)
end

-- What gets posted and said in chat (the app's Sharing page, Incognito on top).
local function buildPostsView(p)
  local withApp = ns.hasApp()
  local rows = withApp and ns.momentRows()
  local top = buildIncognito(p)
  if rows then
    local presets = buildPresets(p, top)
    local last = buildMomentTable(p, presets, rows)
    local always = ui.hint(p, "Legendary gear is always posted. Stream alerts and test posts are in the app.", last)
    always:SetPoint("TOPLEFT", last, "BOTTOMLEFT", 0, -14)
    syncNote(p, buildAskSeconds(p, buildFilters(p, always)), -4)
    return
  end

  if withApp then -- an older app: the preset, the filters, the chat places and the ask box
    top = buildFilters(p, buildPresets(p, top))
  end

  local chatTitle = ui.heading(p, "Tell in chat", top)
  local chatHint = ui.hint(p, "A line in chat as you when something happens, once you're out of combat.", chatTitle)
  if not withApp then -- a column per chat, each its only switch (setChat)
    local columns = { { "party", "Group chat" } }
    if ns.GUILD_CHAT_ON then table.insert(columns, 1, { "guild", "Guild chat" }) end
    ui.checkTable(p, ANNOUNCE_KINDS, columns, chatHint, chatOn, setChat)
    return
  end

  local askTitle = ui.heading(p, "Ask before skipping", buildChatPlaces(p, chatHint))
  -- Boss kills and gear only: the other moments picked in the app's Sharing table stay as they are.
  local ask = ui.checkbox(p, "Offer to post what Discord skips", "A small Post or Skip box for boss kills and gear the app doesn't post, out of combat.",
    function()
      local kinds = ns.setting("ask") or {}
      for _, k in ipairs(ASK_KINDS) do if kinds[k] then return true end end
      return false
    end,
    function(on)
      ns.editSettings(function(s)
        for _, k in ipairs(ASK_KINDS) do s.ask[k] = on or nil end
      end)
    end)
  ask:SetPoint("TOPLEFT", askTitle, "BOTTOMLEFT", -2, -6)
  syncNote(p, buildAskSeconds(p, ask, 34), -4)
end

-- The guild's shared Discord setup (GuildSetup.lua): who offers one, and Ask to join. Opening it is what
-- asks the guild; nothing about it shows anywhere else.
local GUILD_ROWS = 4

-- The Guild view is new: says so, with where to tell how it went. Goes under anchor; returns its last part.
local function testingNote(p, anchor)
  local note = ui.text(p, "GameFontHighlightSmall", "This is still being tested and might not work fully as intended. Feedback is much appreciated:")
  note:SetPoint("TOPLEFT", anchor, "BOTTOMLEFT", 0, -10)
  ui.wrap(note)
  ui.tint(note, ui.COLOR.accent)
  local link = ui.copyBox(p, ns.APP_URL .. "/discussions", 380)
  link:SetPoint("TOPLEFT", note, "BOTTOMLEFT", 0, -6)
  return link
end

-- Without the app: a guild member's app posts your moments (GuildPosts.lua). All of the Guild view then,
-- since a setup from the guild needs the app.
local function buildGuildPostsAsk(p, page)
  local posts = ns.guildPosts
  local title = ui.heading(p, "Your moments in your guild's Discord")
  local hint = ui.hint(p, "You don't have the app, but a guild member who does can post for you. No screenshot, and your guild's list decides which moments. A post shows up after their next /reload or logout.", title)
  local box = ui.checkbox(p, "Let my guild post my highlights", "Your new moments go to one guild member who offers to post them: what happened, your character and who was in the group.",
    function() return posts.on() end, function(on) posts.set(on) end)
  box:SetPoint("TOPLEFT", testingNote(p, hint), "BOTTOMLEFT", -2, -8)
  local status = ui.text(p, "GameFontHighlightSmall")
  status:SetPoint("TOPLEFT", box.tip, "BOTTOMLEFT", 0, -12)
  ui.wrap(status, 40)
  ui.onRefresh(p, function()
    local n, last = posts.waiting(), posts.lastHelper()
    status:SetText(not posts.on() and ""
      or n > 0 and string.format("%d waiting for a guild member who can post %s.", n, n == 1 and "it" or "them")
      or last and "All sent. The last one went to " .. last .. "."
      or "Nothing waiting. Your next moment goes out by itself.")
  end)
  ns.guildSetup.onChange = function()
    if not p:IsShown() then return end
    ui.refresh(p)
    ui.fitHeight(page)
  end
end

-- With the app: who you post for, and a way to stop one. Only while the app has it on.
local PEOPLE_ROWS = 5
local function buildGuildPeople(p, anchor)
  local posts = ns.guildPosts
  local title = ui.heading(p, "Members you post for", anchor, -ui.SECTION_GAP)
  local hint = ui.hint(p, "", title)
  local rows = {}
  for i = 1, PEOPLE_ROWS do
    local row = CreateFrame("Frame", nil, p)
    row:SetHeight(24)
    row:SetPoint("TOPLEFT", rows[i - 1] or hint, "BOTTOMLEFT", 0, i == 1 and -10 or -4)
    row:SetPoint("RIGHT", p, "RIGHT", -16, 0)
    row.button = ui.button(row, "Block", 100, function()
      if row.who then posts.block(row.who.name, not row.who.blocked) end
    end)
    row.button:SetPoint("LEFT", row, "LEFT")
    row.text = ui.text(row, "GameFontHighlight")
    row.text:SetPoint("LEFT", row.button, "RIGHT", 10, 0)
    rows[i] = row
  end
  local first = 0 -- how many are before the first one shown
  local more = ui.button(p, "Show more", 100, function() first = first + PEOPLE_ROWS ui.refresh(p) end)
  more:SetPoint("TOPLEFT", rows[PEOPLE_ROWS], "BOTTOMLEFT", 0, -8)
  return function()
    local helping, people = posts.helping(), posts.people()
    if first >= #people then first = 0 end -- past the end: from the start again
    more:SetShown(helping and #people > PEOPLE_ROWS)
    title:SetShown(helping)
    hint:SetShown(helping)
    hint:SetText(#people == 0 and "Nobody yet. Members without the app tick Let my guild post my highlights in this view."
      or "Your app posts these after your next /reload or logout.")
    for i, row in ipairs(rows) do
      local who = helping and people[first + i] or nil
      row.who = who
      row:SetShown(who ~= nil)
      if who then
        row.button:SetText(who.blocked and "Unblock" or "Block")
        row.text:SetText(who.blocked and who.name .. ". Blocked, nothing is taken from them."
          or string.format("%s, %d moment%s in the last two weeks", who.name, who.count, who.count == 1 and "" or "s"))
      end
    end
  end
end

local function buildGuildView(p, page)
  local setup = ns.guildSetup
  local title = ui.heading(p, "Your guild's Discord setup")
  local hint = ui.hint(p, "Someone in your guild can share theirs, so everyone posts to the same channel. You see what it does in the app before you join.", title)
  hint = testingNote(p, hint)
  local rows, last = {}, hint
  for i = 1, GUILD_ROWS do
    local row = CreateFrame("Frame", nil, p)
    row:SetHeight(24)
    row:SetPoint("TOPLEFT", last, "BOTTOMLEFT", 0, i == 1 and -10 or -4)
    row:SetPoint("RIGHT", p, "RIGHT", -16, 0)
    row.button = ui.button(row, "Ask to join", 100, function() if row.offer then setup.ask(row.offer) end end)
    row.button:SetPoint("LEFT", row, "LEFT")
    row.text = ui.text(row, "GameFontHighlight")
    row.text:SetPoint("LEFT", row.button, "RIGHT", 10, 0)
    rows[i], last = row, row
  end
  local status = ui.text(p, "GameFontHighlightSmall")
  local again = ui.button(p, "Look again", 100, function() setup.look() ui.refresh(p) end)
  again:SetPoint("TOPLEFT", status, "BOTTOMLEFT", 0, -10)
  local reload = ui.button(p, "Reload now", 100, function() ReloadUI() end, "primary")
  reload:SetPoint("TOPLEFT", status, "BOTTOMLEFT", 0, -10)
  local mineTitle = ui.heading(p, "What you offer")
  mineTitle:SetPoint("TOPLEFT", again, "BOTTOMLEFT", 0, -ui.SECTION_GAP)
  local mineText = ui.hint(p, "", mineTitle)
  local drawPeople = ns.guildPosts and buildGuildPeople(p, mineText)

  local function draw()
    local offers, asking, got = setup.offers(), setup.asking(), setup.waiting()
    local shown
    for i, row in ipairs(rows) do
      local o = offers[i]
      row.offer = o
      row:SetShown(o ~= nil)
      if o then
        shown = row
        local joined = setup.joined(o.id)
        row.button:SetText(joined and "Get again" or "Ask to join") -- again: what they changed since
        row.button:SetEnabled(asking == nil)
        row.text:SetText(string.format("%s, from %s%s", o.name, (o.from:gsub("%-.*$", "")), joined and ". You're in it." or ""))
      end
    end
    status:ClearAllPoints()
    status:SetPoint("TOPLEFT", shown or hint, "BOTTOMLEFT", 0, -10)
    ui.wrap(status)
    local state = setup.state()
    status:SetText(asking and ("Asking " .. (asking.from:gsub("%-.*$", "")) .. "...")
      or got and string.format("%s sent you \"%s\". Reload, then look at it in the app: you choose there.", got.from or "?", got.name or "?")
      or setup.problem()
      or state == "looking" and "Asking your guild..."
      or state == "none" and "Nobody online offers one right now."
      or "")
    reload:SetShown(got ~= nil and asking == nil)
    again:SetShown(not reload:IsShown())
    local mine, names = setup.mine(), {}
    for i, o in ipairs(mine) do names[i] = o.name end
    local gave = setup.gaveTo()
    mineText:SetText(#mine == 0 and "Nothing. To offer yours: in the app, open a webhook's options on Sharing and click Share as a group."
      or table.concat(names, ", ") .. ". Guild members who ask get it while you're online. "
        .. (gave == "" and "Nobody asked since you logged in." or "Sent since you logged in: " .. gave .. "."))
    if drawPeople then drawPeople() end
  end
  ui.onRefresh(p, draw)
  setup.onChange = function() -- an answer, a code or a timeout while it's open
    if not p:IsShown() then return end
    ui.refresh(p)
    ui.fitHeight(page)
  end
end

-- The Sharing tab in a few views, a switch on top picking one (kept while the game runs): what gets
-- posted and said in chat, what friends get, and in a guild its shared setup or, without the app, its posts. Each a short
-- page instead of one long one.
local SHARING_VIEWS = { { "posts", "Discord and chat" }, { "friends", "Friend sharing" } }
local GUILD_VIEW = { "guild", "Guild" }
local function buildSharingTab(p)
  local panes = {}
  local views = { SHARING_VIEWS[1], SHARING_VIEWS[2] }
  if ns.guildSetup and (ns.hasApp() or ns.guildPosts) and IsInGuild and IsInGuild() then views[3] = GUILD_VIEW end
  local function show(key)
    p.view = key
    for k, pane in pairs(panes) do
      pane:SetShown(k == key)
      ui.refresh(pane) -- both: a setting changed elsewhere shows when the other view is picked
    end
  end
  -- A view picked: shown from its top, the page sized to it.
  local function pick(key)
    if key == "guild" and ns.hasApp() then ns.guildSetup.look() end
    show(key)
    local holder = tabs.sharing and tabs.sharing.holder
    if holder and holder ~= p and holder.SetVerticalScroll then holder:SetVerticalScroll(0) end
    if C_Timer then C_Timer.After(0, function() ui.fitHeight(p) end) end
  end
  local switch = ui.choice(p, views, function() return p.view end, pick, 130)
  switch:SetPoint("TOPLEFT", p, "TOPLEFT", 16, -14)
  for _, view in ipairs(views) do
    local pane = CreateFrame("Frame", nil, p)
    pane:SetPoint("TOPLEFT", switch, "BOTTOMLEFT", -16, -4)
    pane:SetPoint("RIGHT", p, "RIGHT")
    pane:SetHeight(1)
    panes[view[1]] = pane
  end
  p.fitParts = { panes.posts, panes.friends, panes.guild } -- ui.fitHeight sizes the one shown first
  p.showView = function(key) -- ns.showShareDefaults
    pick(key)
    switch.draw()
  end
  buildPostsView(panes.posts)
  local friendsLast = buildShareDefaults(panes.friends)
  if ns.hasApp() then syncNote(panes.friends, friendsLast, -28) end
  if panes.guild then (ns.hasApp() and buildGuildView or buildGuildPostsAsk)(panes.guild, p) end
  show("posts")
  ui.onRefresh(p, function() show(p.view) end)
end

local function buildNote(p, anchor, gap)
  local title = ui.heading(p, "Note box", anchor, gap)
  local hint = ui.hint(p, ns.hasApp() and "The character's note on screen. Edit it in the box, or on the character's Notes tab in the app."
    or "The character's note on screen. Edit it right in the box.", title)

  local showNote = ui.checkbox(p, "Show the note box", nil,
    function() return ns.noteBoxShown() end,
    function(on) ns.toggleNoteBox(on) end)
  showNote:SetPoint("TOPLEFT", hint, "BOTTOMLEFT", -2, -6)

  local lockNote = ui.checkbox(p, "Lock it in place", "Clicks go through it to the game.",
    function() return ns.noteBoxLocked() end,
    function(on) ns.lockNoteBox(on, true) end)
  lockNote:SetPoint("TOPLEFT", showNote, "BOTTOMLEFT", 0, -2)

  local hoverNote = ui.checkbox(p, "Buttons only on mouseover", nil,
    function() return ns.noteButtonsOnHover() end,
    function(on) ns.setNoteButtonsOnHover(on) end)
  hoverNote:SetPoint("TOPLEFT", lockNote, "BOTTOMLEFT", 0, -18)

  local opacity = ui.slider(p, "Background opacity",
    function() return math.floor(ns.noteAlpha() * 100 + 0.5) end,
    function(v) ns.setNoteAlpha(v / 100) end)
  opacity:SetPoint("TOPLEFT", hoverNote, "BOTTOMLEFT", 6, -30)

  local reset = ui.button(p, "Reset position", 120, function() ns.resetNoteBox() end)
  reset:SetPoint("LEFT", opacity, "RIGHT", 60, 0)
  return opacity
end

-- Friends ---------------------------------------------------------------------------------------
-- What's listed comes from Friends.lua (ns.onlineFriends and the rest), each guarded so the tab
-- opens without them. Cards are pooled: a redraw reuses the frames and hides the spare ones.
-- A click on a friend's card opens that character's details beside the window.
local C = ui.COLOR
local DAY = 86400
local CARD = 52     -- a friend's character row
local REQUEST = 34  -- a request banner
local drawFriends
local openSharing -- opens what you share with one contact beside the window (set further down)
local searched = false -- Find online friends was clicked this session
local friendsSaid = "" -- what the last button said, shown under the hint
local openFriendTag    -- the friend whose characters are unfolded (one at a time, this session)
local revealKey        -- a character Home asked to show: its friend unfolds on the next draw

local function rowsOf(fn) return fn and fn() or {} end

local function place(w, page, x, y)
  w:ClearAllPoints()
  w:SetPoint("TOPLEFT", page, "TOPLEFT", x, -y)
  w:Show()
end

local function pooled(pool, i, make)
  pool[i] = pool[i] or make()
  return pool[i]
end

local function hideFrom(pool, first)
  for i = first, #pool do pool[i]:Hide() end
end

local classRgb, gold = ui.classRgb, ui.gold

local function classColor(fs, classFile) fs:SetTextColor(classRgb(classFile)) end

local ago = ns.ago

-- Friends.lua's label ("Zebbe (Zeb#2222)" with a nickname), else the BattleTag.
local function who(label, tag) return label or tag end

-- A card's button runs whatever the last redraw gave it (self.act).
local function cardButton(card, width)
  return ui.button(card, "", width, function(self) if self.act then self.act() end end)
end

-- style: "primary" or nil. act nil: shown disabled.
local function setButton(b, label, act, style)
  b:SetText(label)
  b.act = act
  ui.styleButton(b, style)
  if act then b:Enable() else b:Disable() end
  b:Show()
end

-- The shown buttons from the right edge in, the first of them leftmost.
local function alignButtons(card, buttons)
  local right = -10
  for i = #buttons, 1, -1 do
    local b = buttons[i]
    if b:IsShown() then
      b:ClearAllPoints()
      b:SetPoint("RIGHT", card, "RIGHT", right, 0)
      right = right - (b:GetWidth() or 0) - 6
    end
  end
end

-- Ask opens the ask box; what asking said shows on the Friends tab.
local function askAction(tag)
  if ns.openAskBox then
    ns.openAskBox(tag, function(s)
      friendsSaid = s or ""
      if drawFriends then drawFriends() end
    end)
  end
  return nil
end

-- A friend's state text, its look (good, bad or nil) and up to two buttons ({ label, fn(tag),
-- style }, fn nil: shown disabled). p: a row of the Friends list (friendRows), online or not.
local function friendState(p)
  if p.blocked then return "Blocked", "bad", { "Unblock", ns.unblockFriend } end
  if p.contact then
    local yours, theirs = p.contact.share, p.sharesWithYou
    local state = (yours and theirs and "Sharing both ways") or (yours and "You share") or (theirs and "They share") or "Not sharing"
    local again = p.online and { theirs and "Ask for more" or "Ask again", askAction } or nil
    return state, (yours or theirs) and "good" or nil, { "Settings", openSharing }, again
  end
  if p.hasAddon == nil then return "Checking..." end
  -- Ask is the way in: they get a popup, and it sends yours along unless you untick that. Share mine
  -- only reaches someone who already keeps what you send (they asked you, or shared with you).
  if p.hasAddon then return "Has the addon", nil, { "Ask to swap", askAction, "primary" }, { "Share mine", ns.shareWithFriend } end
  if p.invitedAt and time() - p.invitedAt < DAY then return "No addon", nil, { "Invited" } end
  return "No addon", nil, { "Invite", ns.inviteFriend, "primary" }
end

-- "Zeb Stonehand" with a Forever surname, else the name.
local fullName = ns.fullName

-- "Zeb Stonehand (Firemaw)": tells characters apart when there's no guid.
local function charTitle(c)
  local realm = ns.realmOf(c.guid, c.realm)
  return realm and string.format("%s (%s)", fullName(c), realm) or fullName(c)
end

-- The item's name ("item 12345" until the game has it cached) and its quality color, white without one.
local function itemName(id)
  local name, _, quality = ns.itemInfo(id)
  local color = quality and ITEM_QUALITY_COLORS and ITEM_QUALITY_COLORS[quality]
  if color then return name or ("item " .. id), color.r, color.g, color.b end
  return name or ("item " .. id), 1, 1, 1
end

local hideTip = ns.hideTip

local function closeButton(parent, onClick)
  local close = CreateFrame("Button", nil, parent)
  close:SetSize(28, 28)
  close:SetPoint("TOPRIGHT", -4, -4)
  close:SetNormalTexture("Interface\\Buttons\\UI-Panel-MinimizeButton-Up")
  close:SetPushedTexture("Interface\\Buttons\\UI-Panel-MinimizeButton-Down")
  close:SetHighlightTexture("Interface\\Buttons\\UI-Panel-MinimizeButton-Highlight", "ADD")
  close:SetScript("OnClick", onClick)
  return close
end

-- The gear panel: one character's gear beside the window, with the game's own item tooltips (built
-- from the ids). Its Gear button under the unfolded row opens it; built on the first open.
local DETAILS_PANEL = "WoWCharacterTrackerDetailsPanel"
local DETAILS_WIDTH = 320
local GEAR_ROW = 30
local SLOT_NAMES = { "Head", "Neck", "Shoulder", "Shirt", "Chest", "Waist", "Legs", "Feet", "Wrist", "Hands",
  "Finger", "Finger", "Trinket", "Trinket", "Back", "Main Hand", "Off Hand", "Ranged", "Tabard" }
local details, detailsTitle, detailsSub, detailsLine, gearTitle
local gearRows = {}
local detailsKey -- which character the panel shows

local function charKey(c) return c.guid or charTitle(c) end

local itemIcon = ns.itemIcon

local function showItemTip(self) ui.itemTip(self, self.itemId, self.enchantId) end

-- A label and its value, the value wrapping in what's left of width.
local function newGearRow()
  local r = CreateFrame("Frame", nil, details)
  r:SetSize(DETAILS_WIDTH - 24, GEAR_ROW)
  r:EnableMouse(true)
  r.icon = r:CreateTexture(nil, "ARTWORK")
  r.icon:SetSize(24, 24)
  r.icon:SetPoint("LEFT", r, "LEFT", 0, 0)
  r.slotText = ui.text(r, "GameFontDisableSmall")
  r.slotText:SetPoint("LEFT", r, "LEFT", 30, 0)
  r.slotText:SetWidth(62)
  r.nameText = ui.text(r, "GameFontHighlightSmall")
  r.nameText:SetPoint("LEFT", r, "LEFT", 96, 0)
  r.nameText:SetWidth(DETAILS_WIDTH - 24 - 96)
  r.nameText:SetWordWrap(false)
  r.enchantText = ui.text(r, "GameFontHighlightSmall")
  r.enchantText:SetPoint("TOPLEFT", r.nameText, "BOTTOMLEFT", 0, -2)
  r.enchantText:SetWidth(DETAILS_WIDTH - 24 - 96)
  r.enchantText:SetWordWrap(false)
  r.enchantText:SetTextColor(0.1, 1, 0.1)
  r:SetScript("OnEnter", showItemTip)
  r:SetScript("OnLeave", hideTip)
  return r
end

local sharing -- the sharing panel, built further down
local highlights -- the highlights panel, built on its first open

-- The side panels (details, sharing) go beside the window on the side with room: clamped to the
-- screen on the full side, they would slide over the window.
local function placeBeside(panel)
  if not panel then return end
  panel:ClearAllPoints()
  local right, screen = window:GetRight(), UIParent:GetRight()
  if right and screen and right + 4 + DETAILS_WIDTH > ui.inUnitsOf(window, screen) then
    panel:SetPoint("TOPRIGHT", window, "TOPLEFT", -4, 0)
  else
    panel:SetPoint("TOPLEFT", window, "TOPRIGHT", 4, 0)
  end
end

local function placePanels()
  placeBeside(details)
  placeBeside(sharing)
  placeBeside(highlights)
end

-- A side panel: the window's look, a close button, Esc closes it.
local function sidePanel(name)
  local p = CreateFrame("Frame", name, window)
  p:SetFrameStrata(ui.WINDOW_STRATA)
  p:SetClampedToScreen(true)
  p:EnableMouse(true)
  p:SetWidth(DETAILS_WIDTH)
  if UISpecialFrames then table.insert(UISpecialFrames, name) end
  ui.box(p, C.window, C.border)
  closeButton(p, function() p:Hide() end)
  return p
end

local function buildDetails()
  details = sidePanel(DETAILS_PANEL)
  detailsTitle = ui.text(details, "GameFontHighlightLarge")
  detailsTitle:SetPoint("TOPLEFT", 14, -14)
  detailsTitle:SetWidth(DETAILS_WIDTH - 50)
  detailsSub = ui.text(details, "GameFontHighlight")
  detailsSub:SetWidth(DETAILS_WIDTH - 28)
  detailsLine = details:CreateTexture(nil, "ARTWORK")
  ui.fill(detailsLine, C.border)
  detailsLine:SetHeight(1)
  gearTitle = ui.heading(details, "Gear", nil)
end

local function textHeight(fs, fallback)
  local h = fs.GetStringHeight and fs:GetStringHeight()
  return (h and h > 0) and h or fallback
end

-- "Level 60 Frost Mage", from what's known.
local function headline(c)
  local parts = {}
  if c.level then parts[#parts + 1] = "Level " .. c.level end
  if c.spec then parts[#parts + 1] = c.spec end
  if c.class then parts[#parts + 1] = c.class end
  return table.concat(parts, " ")
end

-- The label and value lines a character's info lists, each only when known.
-- The facts the row above doesn't already say (name, faction, race, zone, level, item level and when it
-- was seen are on the row; the friend is the section's title). Professions have their own rows.
local function facts(c)
  local out = {}
  local function add(label, value, tex) if value and value ~= "" then out[#out + 1] = { label, value, tex } end end
  -- Forever has no realm to speak of, only a ruleset: the realm name's type ("CAMWOW EU5 Realm 6 PvP"
  -- -> "PvP"), plus the game's rules (Hardcore, Self-found) when they aren't the usual ones.
  local realm = ns.realmOf(c.guid, c.realm)
  local realmType = not ns.IS_RETAIL and ns.realmType(realm)
  local rules = c.ruleset ~= "Normal" and c.ruleset or nil
  if realmType then
    add("Ruleset", rules and string.format("%s, %s", realmType, rules) or realmType)
  else
    add("Realm", realm)
    add("Ruleset", rules)
  end
  add("Gold", (c.money or 0) >= 10000 and ns.formatGold(c.money) or (c.money and c.money > 0 and gold(c.money)))
  local talents = ui.talentText(c.talents)
  if talents then out[#out + 1] = { "Talents", talents, nil, true } end -- a whole row: it's long
  return out
end

-- A character's level times: its own (c.levelList) or what a friend shared.
local function levelsOf(c) return c.levelList or ns.friendLevels(c) end

local drawDetails
local detailsChar, detailsFriend -- what the panel shows, for a redraw once item names arrive
local redrawSoon = false

-- An item the game hasn't cached yet shows as "item 12345": ask for it, and redraw the panel (once
-- for a batch) when it arrives.
local function whenLoaded(id)
  if not (Item and Item.CreateFromItemID) then return end
  local ok, item = pcall(Item.CreateFromItemID, Item, id)
  if not (ok and item and item.ContinueOnItemLoad) then return end
  item:ContinueOnItemLoad(function()
    if redrawSoon then return end
    redrawSoon = true
    C_Timer.After(0.2, function()
      redrawSoon = false
      if details and details:IsShown() and detailsChar then drawDetails(detailsChar, detailsFriend) end
      ns.refreshWindow() -- the opened character's icons
    end)
  end)
end

-- c: a character with gear (its gear icons open it).
drawDetails = function(c, friend)
  detailsChar, detailsFriend = c, friend
  detailsKey = charKey(c)
  detailsTitle:SetText(fullName(c))
  classColor(detailsTitle, c.classFile)
  ui.tint(gearTitle, ui.classPanel(details, c.classFile, C.window).accent)
  local y = 14 + textHeight(detailsTitle, 16) + 4
  local sub = headline(c)
  detailsSub:SetText(sub)
  detailsSub:SetShown(sub ~= "")
  if sub ~= "" then
    place(detailsSub, details, 14, y)
    y = y + textHeight(detailsSub, 14)
  end
  y = y + 10
  detailsLine:ClearAllPoints()
  detailsLine:SetPoint("TOPLEFT", details, "TOPLEFT", 14, -y)
  detailsLine:SetPoint("TOPRIGHT", details, "TOPRIGHT", -14, -y)
  y = y + 2

  local items = ns.friendGear(c)
  if #items == 0 then -- no longer shared since it opened: nothing to show
    details:Hide()
    return
  end
  place(gearTitle, details, 14, y + 10)
  y = y + 32
  for i, item in ipairs(items) do
    local r = pooled(gearRows, i, newGearRow)
    r.itemId, r.enchantId = item.id, item.enchantId
    r.icon:SetTexture(itemIcon(item.id))
    r.slotText:SetText(SLOT_NAMES[item.slot] or "")
    local name, red, green, blue = itemName(item.id)
    if not ns.itemInfo(item.id) then whenLoaded(item.id) end
    r.nameText:SetText(name)
    r.nameText:SetTextColor(red, green, blue)
    r.enchantText:SetText(item.enchant or "")
    r.enchantText:SetShown(item.enchant ~= nil)
    -- One line sits level with the slot name; with an enchant the two lines center on it together.
    r.nameText:ClearAllPoints()
    if item.enchant then r.nameText:SetPoint("BOTTOMLEFT", r, "LEFT", 96, 1)
    else r.nameText:SetPoint("LEFT", r, "LEFT", 96, 0) end
    place(r, details, 14, y)
    y = y + GEAR_ROW
  end
  hideFrom(gearRows, #items + 1)
  details:SetHeight(y + 14)
  placeBeside(details)
  if sharing then sharing:Hide() end -- one side panel at a time
  if highlights then highlights:Hide() end
  details:Show()
end

-- The highlights panel: one character's highlights beside the window, newest first, scrolling.
-- Yours come from the saved events, a friend's from what they share (their newest few). Its parts
-- live in HL (the file is near Lua 5.1's 200 locals).
local HL = { WIDTH = 380, MAX = 480, ROW = 22, LATEST = 3, OWN = 200, rows = {},
  LOSSES = { duel = "Lost a duel to %s.", makgora = "Lost a Mak'gora to %s." } }

-- The chat line for a highlight (Announce.lua's), and the losses it leaves out; nil: nothing to show.
local function highlightLine(e)
  local line = ns.momentLine and ns.momentLine(e)
  if line or not e.lost then return line end
  if e.kind == "bg" then return string.format("Lost %s.", e.instance or "a battleground") end
  return HL.LOSSES[e.kind] and string.format(HL.LOSSES[e.kind], e.opponent or "someone")
end

-- c's highlights that have a line, newest first: { e, line }. friend nil: one of yours.
local function highlightsOf(c, friend)
  local out = {}
  local function add(e)
    local line = highlightLine(e)
    if line then out[#out + 1] = { e = e, line = line } end
  end
  if friend == nil and c.guid then
    local events = (WoWCharacterTrackerDB or {}).events or {}
    for i = #events, 1, -1 do
      local e = events[i]
      if #out >= HL.OWN then break end
      if type(e) == "table" and e.guid == c.guid and ns.isFriendHighlight(e) then add(e) end
    end
  else
    for _, e in ipairs(ns.friendHighlights(c)) do add(e) end
  end
  return out
end

-- A row: the item's icon, the line and when. Hover: the item's game tooltip for loot and mounts,
-- else the whole line (a long one is cut short).
local function newHighlightRow(parent)
  local r = CreateFrame("Frame", nil, parent)
  r:EnableMouse(true)
  r.icon = r:CreateTexture(nil, "ARTWORK")
  r.icon:SetSize(18, 18)
  r.icon:SetPoint("LEFT", r, "LEFT", 0, 0)
  r.lineText = ui.text(r, "GameFontHighlightSmall")
  r.lineText:SetPoint("LEFT", r, "LEFT", 24, 0)
  r.lineText:SetWordWrap(false)
  r.when = ui.text(r, "GameFontDisableSmall")
  r.when:SetPoint("RIGHT", r, "RIGHT", 0, 0)
  r:SetScript("OnEnter", function(self)
    if not GameTooltip then return end
    if self.itemId then return showItemTip(self) end
    GameTooltip:SetOwner(self, "ANCHOR_RIGHT")
    GameTooltip:SetText(self.full or "", 1, 1, 1, 1, true)
    GameTooltip:Show()
  end)
  r:SetScript("OnLeave", hideTip)
  return r
end

-- Fills row r, width wide, with h (highlightsOf's).
function HL.setRow(r, h, width)
  local e = h.e
  r:SetSize(width, HL.ROW)
  r.lineText:SetWidth(width - 24 - 62)
  r.itemId = (e.kind == "loot" or e.kind == "mount") and type(e.itemId) == "number" and e.itemId or nil
  r.icon:SetTexture(r.itemId and itemIcon(r.itemId) or ui.highlightIcon(e.kind))
  r.lineText:SetText(h.line)
  r.when:SetText(e.at and ago(e.at) or "")
  r.full = h.line
end

local function drawHighlights(c, friend)
  HL.key = charKey(c)
  HL.title:SetText(fullName(c))
  classColor(HL.title, c.classFile)
  ui.classPanel(highlights, c.classFile, C.window)
  local list = highlightsOf(c, friend)
  HL.sub:SetText(#list == 1 and "1 highlight, newest first" or string.format("%d highlights, newest first", #list))
  HL.none:SetText(friend and "No highlights shared yet." or "None yet. Boss kills, loot, mounts, duels and the like show up here.")
  HL.none:SetShown(#list == 0)
  for i, h in ipairs(list) do
    local r = pooled(HL.rows, i, function() return newHighlightRow(HL.list) end)
    HL.setRow(r, h, HL.WIDTH - 52)
    place(r, HL.list, 0, (i - 1) * HL.ROW)
  end
  hideFrom(HL.rows, #list + 1)
  HL.list:SetHeight(math.max(1, #list * HL.ROW))
  ui.scrollTo(HL.scroll, 0)
  highlights:SetHeight(math.min(HL.MAX, 60 + math.max(1, #list) * HL.ROW + 16))
  placeBeside(highlights)
  if details then details:Hide() end -- one side panel at a time
  if sharing then sharing:Hide() end
  highlights:Show()
end

-- Opens c's highlights beside the window (built on the first open), or closes them when they're
-- the ones shown.
local function toggleHighlights(c, friend)
  if not highlights then
    highlights = sidePanel("WoWCharacterTrackerHighlightsPanel")
    highlights:SetWidth(HL.WIDTH)
    HL.title = ui.text(highlights, "GameFontHighlightLarge")
    HL.title:SetPoint("TOPLEFT", 14, -14)
    HL.title:SetWidth(HL.WIDTH - 50)
    HL.sub = ui.text(highlights, "GameFontDisableSmall")
    HL.sub:SetPoint("TOPLEFT", HL.title, "BOTTOMLEFT", 0, -4)
    HL.sub:SetWidth(HL.WIDTH - 28)
    HL.scroll = ui.scrollFrame(highlights)
    HL.scroll:SetPoint("TOPLEFT", 14, -60)
    HL.scroll:SetPoint("BOTTOMRIGHT", -30, 12)
    HL.list = CreateFrame("Frame", nil, HL.scroll)
    HL.list:SetSize(HL.WIDTH - 52, 1)
    HL.scroll:SetScrollChild(HL.list)
    HL.none = ui.text(highlights, "GameFontDisableSmall")
    HL.none:SetPoint("TOPLEFT", 14, -62)
    HL.none:SetWidth(HL.WIDTH - 28)
  end
  if highlights:IsShown() and HL.key == charKey(c) then
    highlights:Hide()
  else
    drawHighlights(c, friend)
  end
end

-- The character whose info is unfolded under its row (one at a time, on the Friends and
-- Characters tabs); its gear is in the side panel, which also closes on its own.
local expandedKey

local function redrawTab() if current and tabs[current] and tabs[current].page then ui.refresh(tabs[current].page) end end
ns.refreshWindow = redrawTab -- Shell.lua's Incognito chip

-- The side panel (gear, highlights or sharing) closes when it shows another character than key.
local function closeOthers(key)
  if details and details:IsShown() and detailsKey ~= key then details:Hide() end
  if highlights and highlights:IsShown() and HL.key ~= key then highlights:Hide() end
end

-- A click on a card: unfolds its info under the row (one place for it; gear and highlights open
-- beside the window from its buttons), or folds it away, with its panel, when it's the one open.
local function toggleDetails(self)
  local c = self.char
  if not c then return end
  if expandedKey == charKey(c) then
    expandedKey = nil
    closeOthers(nil)
  else
    expandedKey = charKey(c)
    closeOthers(expandedKey)
  end
  redrawTab()
end

-- Home's friend rows: the Friends tab with that character unfolded.
local selectTab -- the window's, further down
function ns.toggleFriendDetails(c)
  expandedKey = charKey(c)
  revealKey = expandedKey
  closeOthers(expandedKey)
  selectTab("friends")
end

-- A click that opens an online friend: the character they're playing unfolds. Only one they share:
-- what Battle.net alone tells would unfold nearly empty.
function ns.unfoldFriendPlaying(c)
  if not c or c.notShared then return end
  expandedKey = charKey(c)
  closeOthers(expandedKey)
end

-- The unfolded info of the open row: the facts on the left, the level times and their chart on the
-- right. One per tab page. It starts at the row's top, behind it, so both are in one frame.
local EXPAND_CHART = 40
local function newExpansion(p, width)
  local ex = CreateFrame("Frame", nil, p)
  ex.left, ex.right, ex.profs, ex.gear, ex.latest = {}, {}, {}, {}, {}
  ex.chart = ui.levelChart(ex, 30, EXPAND_CHART, 10)
  -- The window can be resized: each draw passes the width the rows have now, and both columns,
  -- the chart and the buttons (Hide on the right) follow it.
  function ex.resize(w)
    ex:SetWidth(w)
    ex.width = w
    ex.half = math.floor((w - 44) / 2)
    ex.chart.fit(ex.half, 24)
  end
  ex.resize(width)
  return ex
end

-- Hidden characters (yours or friends'), by charKey, kept with the window's choices. Shown again,
-- dimmed, while "show them" is on (this session).
local showHidden = false
local function isHidden(c) return (saved().hiddenChars or {})[charKey(c)] == true end
local function setHidden(c, on)
  local s = saved()
  s.hiddenChars = s.hiddenChars or {}
  s.hiddenChars[charKey(c)] = on or nil
end

-- "2 hidden characters, show them" under a list (nil without any hidden): a button that flips it.
local function hiddenLink(p, count)
  p.hiddenLink = p.hiddenLink or ui.button(p, "", 260, function()
    showHidden = not showHidden
    redrawTab()
  end)
  p.hiddenLink:SetText(string.format("%d hidden character%s, %s", count, count == 1 and "" or "s", showHidden and "hide them" or "show them"))
  p.hiddenLink:SetShown(count > 0)
  return count > 0 and p.hiddenLink or nil
end

-- The facts without the ones the row says itself (a roomy row's gold and played time, ui.sizeCharRow).
local function unsaid(list, row)
  local out = {}
  for _, fact in ipairs(list) do
    if not (row.says and row.says[fact[1]]) then out[#out + 1] = fact end
  end
  return out
end

-- Fills the info for c, whose row is `head` high, and returns its height (the row's part with it).
local function drawExpansion(ex, c, friend, row, head)
  -- Both columns start at the same line and step in the same rhythm (Ui.lua FACT_TILE, FACT_GAP).
  local top = head + 6
  local colors = ui.colorsOf(c.classFile)
  ex.chart.colors = colors
  -- What Battle.net alone tells about the character a friend plays: say why there's so little.
  ex.notShared = ex.notShared or ui.text(ex, "GameFontDisableSmall", "Not shared with you. Ask them to see their gear and more.")
  ex.notShared:SetShown(c.notShared == true)
  if c.notShared then
    ex.notShared:SetWidth(ex.width - 32)
    place(ex.notShared, ex, 16, top)
    top = top + 22
  end
  -- The row's picture hangs down into the info (ui.sizeFace): what's worn goes beside it, a click on it
  -- opening the gear beside the window (one panel at a time), and the facts under both.
  local face = not c.notShared and ui.openFace(c) or nil
  local lx = 16
  local gx = face and (lx + face + 12) or lx
  local gear = c.notShared and {} or ns.friendGear(c)
  for _, item in ipairs(gear) do
    if not ns.itemInfo(item.id) then whenLoaded(item.id) end -- its quality's color
  end
  local leftTop = ui.gearIcons(ex, ex.gear, gear, gx, top, ex.width - gx - lx, function()
    if not details then buildDetails() end
    if details:IsShown() and detailsKey == charKey(c) then details:Hide() else drawDetails(c, friend) end
  end, function(id) return select(2, itemName(id)) end)
  if leftTop > top then leftTop = leftTop + ui.FACT_GAP + 4 end
  if face then leftTop = math.max(leftTop, row.faceTop + face + ui.FACT_GAP + 4) end
  top = leftTop
  local left = ui.factTiles(ex, ex.left, unsaid(facts(c), row), lx, leftTop, ex.half, 2)
  -- A profession meter with known recipes opens them (RecipeWindow.lua); the rest get a button below.
  local profs = ui.parseProfessions(c.professions)
  local recipeProfs = ns.recipeProfessions and ns.recipeProfessions(c) or {}
  local recipeCounts, metered = {}, {}
  for _, prof in ipairs(recipeProfs) do recipeCounts[prof.name] = prof.count end
  for _, prof in ipairs(profs) do metered[prof.name] = true end
  local openRecipes = function(name) ns.openRecipes(c, name, friend) end
  if #profs > 0 then left = ui.professionRows(ex, ex.profs, profs, lx, left > leftTop and (left + ui.FACT_GAP) or leftTop, ex.half, colors, recipeCounts, openRecipes) - ui.FACT_GAP
  else ui.professionRows(ex, ex.profs, profs, lx, left, ex.half, colors) end
  local x = lx + ex.half + 12
  local levels = levelsOf(c)
  local right = ui.factTiles(ex, ex.right, unsaid(ns.levelingFacts(levels, c), row), x, top, ex.half, 2)
  ex.chart:SetShown(#levels > 0)
  if #levels > 0 then
    place(ex.chart, ex, x, right + ui.FACT_GAP)
    local playing = (c.levelTime or 0) > 0 and c.level and not (c.maxLevel and c.level >= c.maxLevel)
    ex.chart.draw(levels, playing and { level = c.level + 1, seconds = c.levelTime } or nil)
    right = right + ui.FACT_GAP + EXPAND_CHART
  end
  -- Its newest highlights under them, the rest behind the Highlights button.
  local lines = highlightsOf(c, friend)
  local latest = math.min(#lines, HL.LATEST)
  if latest > 0 then right = right + (right > top and ui.FACT_GAP or 0) end
  for i = 1, latest do
    local r = pooled(ex.latest, i, function() return newHighlightRow(ex) end)
    HL.setRow(r, lines[i], ex.half)
    place(r, ex, x, right)
    right = right + HL.ROW
  end
  hideFrom(ex.latest, latest + 1)
  -- Hide (or show again): out of the list, and the info folds away.
  ex.hide = ex.hide or cardButton(ex, 90)
  ex.hide:SetHeight(20)
  local hidden = isHidden(c)
  setButton(ex.hide, hidden and "Show again" or "Hide", function()
    setHidden(c, not hidden)
    expandedKey = nil
    if details then details:Hide() end
    if highlights then highlights:Hide() end
    redrawTab()
  end)
  local h = math.max(left, right) + 14
  local hideX = ex.width - 16 - ui.fitButton(ex.hide)
  place(ex.hide, ex, hideX, h)
  -- Highlights (the panel beside the window; the gear opens from its icons), your own character's reputations
  -- (ReputationWindow.lua), then a button per profession with known recipes but no meter above (First
  -- Aid, Cooking), which opens them in the recipe window (RecipeWindow.lua). Each only when there's something in it.
  local actions = {}
  if #lines > 0 then
    actions[#actions + 1] = { string.format("Highlights (%d)", #lines), function() toggleHighlights(c, friend) end, "Highlights" }
  end
  -- Your own: your main (friends you share with see it first) and pinned to the top (ns.ownPicks).
  if friend == nil and c.guid and ns.setOwnMain then
    local isMain, pinned = ns.ownMain() == c.guid, ns.isPinned(c.guid)
    actions[#actions + 1] = { isMain and "Unset as main" or "Set as my main", function()
      ns.setOwnMain(not isMain and c.guid or false)
      redrawTab()
    end }
    actions[#actions + 1] = { pinned and "Unpin" or "Pin to top", function()
      ns.setPinned(c.guid, not pinned)
      redrawTab()
    end }
  end
  local reputations = friend == nil and ns.reputationCount and ns.reputationCount(c) or 0 -- your own only
  if reputations > 0 then
    actions[#actions + 1] = { string.format("Reputations (%d)", reputations), function() ns.openReputations(c) end, "Reputations" }
  end
  for _, prof in ipairs(recipeProfs) do
    if not metered[prof.name] then
      actions[#actions + 1] = { string.format("%s (%d)", prof.name, prof.count), function() openRecipes(prof.name) end, prof.name }
    end
  end
  -- Small buttons, each as wide as its label, clear of Hide on the right; on more lines when they must.
  ex.recipes = ex.recipes or {}
  local bx, room = lx, hideX - 6
  for i, action in ipairs(actions) do
    local b = pooled(ex.recipes, i, function() return cardButton(ex, 140) end)
    b:SetHeight(20)
    setButton(b, action[1], action[2])
    ui.buttonIcon(b, ui.PROFESSION_ICONS[action[3] or ""])
    local bw = ui.fitButton(b)
    if bx > lx and bx + bw > room then bx, h = lx, h + 26 end
    place(b, ex, bx, h)
    bx = bx + bw + 6
  end
  hideFrom(ex.recipes, #actions + 1)
  h = h + 30
  ex:SetHeight(h)
  -- Behind its row, in front of the page (or the friend's section).
  local level = row:GetFrameLevel() or 1
  ex:SetFrameLevel(math.max(0, level - 1))
  ui.rowLook(row, c, h, ex, head)
  ex:Show()
  return h
end

-- The sharing panel: what one contact gets from you, beside the window, with the same choices as
-- the app's Friends page. Changes apply right away (Friends.lua's ns.setContact*). Their nickname and
-- asking them for more are in their section on the Friends tab (and its Ask box), not here again.
local SHARING_PANEL = "WoWCharacterTrackerSharingPanel"
local SHARING_HEIGHT = 580
local CATEGORY_NAMES = { gear = "Gear", talents = "Talents", location = "Location", professions = "Professions", reputations = "Reputations", highlights = "Highlights",
  leveling = "Level times", gold = "Gold", map = "Map position", otherFaction = "Map: other faction too" }
-- Said the same way everywhere friends' sharing is set (the app's Friends page too).
local ALWAYS_SHARED = "Always shared: name, level, class, spec and item level."
local sharingTag, sharingTitle, sharingSummary, theirsText, resetButton
local categoryButtons = {}

-- "Gear: like all friends (on)", "Gear: on, just for them" or "Gear: off, just for them".
local function categoryText(cat)
  local name = CATEGORY_NAMES[cat.key] or cat.key
  if cat.own == nil then return string.format("%s: like all friends (%s)", name, cat.general and "on" or "off") end
  return string.format("%s: %s, just for them", name, cat.own and "on" or "off")
end

local function sharingNow() return sharingTag and ns.contactSharing and ns.contactSharing(sharingTag) end

-- "They share with you: gear, talents, level times." from what their characters came with.
local function theirsLine(o)
  if not o.receive then return "You don't keep what they share, so it doesn't show here." end
  if o.theirCount == 0 then return "Nothing from them yet." end
  return "They share with you: " .. ns.shareSummary(o.theirs) .. "."
end

local function drawSharing()
  local o = sharingNow()
  if not o then
    sharing:Hide()
    return
  end
  sharingTitle:SetText(o.label)
  local anyOwn = false
  for i, cat in ipairs(o.categories) do
    local b = categoryButtons[i]
    if b then
      b.key = cat.key
      b:SetText(categoryText(cat))
      ui.styleButton(b, cat.own ~= nil and "selected" or nil) -- their own choice stands out
      if o.share then b:Enable() else b:Disable() end -- nothing to fine-tune while they get nothing
      anyOwn = anyOwn or cat.own ~= nil
    end
  end
  resetButton:SetShown(anyOwn)
  local off = ns.shareSettings and ns.shareSettings().enabled ~= true
  sharingSummary:SetText((off and "They see nothing: sharing with friends is off.")
    or (o.share and ("They see your shared characters: name, level, class, spec and item level"
      .. (o.summary == "only the basics" and "" or (", plus " .. o.summary)) .. "."))
    or "They see nothing. Tick Share with them to start.")
  theirsText:SetText(theirsLine(o))
  ui.refresh(sharing) -- the checkboxes
end

local function buildSharing()
  sharing = sidePanel(SHARING_PANEL)
  sharing:SetHeight(SHARING_HEIGHT)
  sharingTitle = ui.text(sharing, "GameFontHighlightLarge")
  sharingTitle:SetPoint("TOPLEFT", 14, -14)
  sharingTitle:SetWidth(DETAILS_WIDTH - 50)
  -- What they see, first: the answer to "what does this friend get?" before the switches.
  sharingSummary = ui.text(sharing, "GameFontHighlightSmall")
  sharingSummary:SetPoint("TOPLEFT", sharingTitle, "BOTTOMLEFT", 0, -8)
  sharingSummary:SetWidth(DETAILS_WIDTH - 28)
  local shareBox = ui.checkbox(sharing, "Share with them", nil,
    function() local o = sharingNow(); return o ~= nil and o.share end,
    function(on)
      if sharingTag then ns.setContactShare(sharingTag, on) end
      drawSharing()
    end)
  shareBox:SetPoint("TOPLEFT", sharingSummary, "BOTTOMLEFT", -4, -10)
  local receiveBox = ui.checkbox(sharing, "Show what they share", nil,
    function() local o = sharingNow(); return o ~= nil and o.receive end,
    function(on)
      if sharingTag then ns.setContactReceive(sharingTag, on) end
      drawSharing()
    end)
  receiveBox:SetPoint("TOPLEFT", shareBox, "BOTTOMLEFT", 0, -2)
  local justTitle = ui.heading(sharing, "Just for them")
  justTitle:SetPoint("TOPLEFT", receiveBox, "BOTTOMLEFT", 4, -14)
  local always = ui.text(sharing, "GameFontDisableSmall", "Click one to change it: like all friends, on, off. " .. ALWAYS_SHARED)
  always:SetPoint("TOPLEFT", justTitle, "BOTTOMLEFT", 0, -4)
  always:SetWidth(DETAILS_WIDTH - 28)
  local last = always
  for i = 1, #(ns.SHARE_CATEGORIES or {}) + #(ns.SHARE_RULES or {}) do
    local b = ui.button(sharing, "", DETAILS_WIDTH - 28, function(self)
      if sharingTag and self.key then ns.cycleContactCategory(sharingTag, self.key) end
      drawSharing()
    end)
    b:SetPoint("TOPLEFT", last, "BOTTOMLEFT", 0, i == 1 and -8 or -4)
    categoryButtons[i] = b
    last = b
  end
  -- Back to what all friends get, shown while one of them is set just for this friend.
  resetButton = ui.button(sharing, "Reset to all friends", 150, function()
    if sharingTag then
      for _, key in ipairs(ns.SHARE_CHOICES or {}) do ns.setContactCategory(sharingTag, key, nil) end
    end
    drawSharing()
  end)
  resetButton:SetPoint("TOPLEFT", last, "BOTTOMLEFT", 0, -8)

  -- What they share with you (asking for more is their section's Ask button on the Friends tab).
  theirsText = ui.text(sharing, "GameFontHighlightSmall")
  theirsText:SetPoint("TOPLEFT", last, "BOTTOMLEFT", 0, -42)
  theirsText:SetWidth(DETAILS_WIDTH - 28)
end

-- Opens what you share with tag (a contact), or closes it when it already shows them. Returns nil
-- (the Friends tab shows a button's answer; this one has none).
openSharing = function(tag)
  if not (ns.contactSharing and ns.contactSharing(tag)) then return nil end
  if not sharing then buildSharing() end
  if sharing:IsShown() and sharingTag == tag then
    sharing:Hide()
    return nil
  end
  sharingTag = tag
  if details then details:Hide() end -- one side panel at a time
  if highlights then highlights:Hide() end
  placeBeside(sharing)
  drawSharing()
  sharing:Show()
  return nil
end

-- The request box: a friend asks for your characters. It says what Allow gives them, and "Choose
-- what they get" unfolds the categories with three shortcuts, to set them up before allowing.
-- Friends.lua queues the requests and shows one at a time, never in combat. Closing it is Not now.
local REQUEST_BOX = "WoWCharacterTrackerRequestBox"
local REQUEST_WIDTH = 440
local REQUEST_SHORT, REQUEST_TALL = 150, 314
local PRESETS = {
  { "Same as all friends" },
  { "Everything", { gear = true, talents = true, location = true, professions = true, reputations = true, highlights = true, leveling = true, gold = true, map = true,
    otherFaction = true } },
  { "Basics only", { gear = false, talents = false, location = false, professions = false, reputations = false, highlights = false, leveling = false, gold = false, map = false,
    otherFaction = false } },
}
local requestBox

-- "Allow gives them 3 of your characters: name, level, class and item level, plus gear and talents."
-- and, when they sent theirs along, "They sent 2 of theirs, kept when you allow."
local function requestText(box)
  local gifts = (box.gifts or 0) > 0
    and string.format(" They sent %d of theirs, kept when you allow.", box.gifts) or ""
  if box.chars == 0 then return "You don't share any characters right now, so Allow gives them nothing until you do (Sharing tab, Friend sharing)." .. gifts end
  local what = ns.shareSummary and ns.shareSummary(box.choices) or ""
  return string.format("Allow gives them %s: name, level, class, spec and item level%s.",
    box.chars == 1 and "1 of your characters" or (box.chars .. " of your characters"),
    what == "only the basics" and "" or (", plus " .. what)) .. gifts
end

local function drawRequest(box)
  box.info:SetText(requestText(box))
  ui.setToggle(box.toggle, "Change what they'll see", box.open)
  box.choicesFrame:SetShown(box.open)
  box:SetHeight(box.open and REQUEST_TALL or REQUEST_SHORT)
  ui.refresh(box.choicesFrame) -- the checkboxes
end

local function answerRequest(box, choice)
  local f = box.request
  box.answered, box.request = true, nil
  box:Hide()
  if f then ns.answerFriendRequest(f, choice, choice == "allow" and box.choices or nil) end
end

local function buildRequestBox()
  local box = CreateFrame("Frame", REQUEST_BOX, UIParent)
  box:SetFrameStrata("DIALOG")
  box:SetClampedToScreen(true)
  box:EnableMouse(true)
  box:SetWidth(REQUEST_WIDTH)
  box:SetPoint("TOP", UIParent, "TOP", 0, -135)
  if UISpecialFrames then table.insert(UISpecialFrames, REQUEST_BOX) end
  ui.box(box, C.window, C.accent)
  local title = ui.heading(box, "Friend request")
  box.line = ui.text(box, "GameFontHighlight")
  box.line:SetPoint("TOPLEFT", title, "BOTTOMLEFT", 0, -8)
  box.line:SetWidth(REQUEST_WIDTH - 32)
  box.info = ui.text(box, "GameFontDisableSmall")
  box.info:SetPoint("TOPLEFT", box.line, "BOTTOMLEFT", 0, -6)
  box.info:SetWidth(REQUEST_WIDTH - 32)
  box.toggle = ui.button(box, "", 170, function()
    box.open = not box.open
    drawRequest(box)
  end)
  box.toggle:SetPoint("TOPLEFT", box.info, "BOTTOMLEFT", 0, -10)

  -- The unfolded part: the shortcuts, then a checkbox per category in two columns.
  local choices = CreateFrame("Frame", nil, box)
  choices:SetPoint("TOPLEFT", box.toggle, "BOTTOMLEFT", 0, -8)
  choices:SetSize(REQUEST_WIDTH - 32, 162)
  box.choicesFrame = choices
  local last
  for i, preset in ipairs(PRESETS) do
    local b = ui.button(choices, preset[1], 120, function()
      box.choices = ns.copy(preset[2] or box.general)
      drawRequest(box)
    end)
    if last then b:SetPoint("LEFT", last, "RIGHT", 6, 0) else b:SetPoint("TOPLEFT", choices, "TOPLEFT", 0, 0) end
    last = b
    if i == 1 then box.firstPreset = b end
  end
  for i, key in ipairs(ns.SHARE_CHOICES or {}) do
    local cb = ui.checkbox(choices, CATEGORY_NAMES[key] or key, nil,
      function() return box.choices and box.choices[key] == true end,
      function(on)
        box.choices[key] = on
        drawRequest(box)
      end)
    local row, column = math.floor((i - 1) / 2), (i - 1) % 2
    cb:SetPoint("TOPLEFT", box.firstPreset, "BOTTOMLEFT", column * 200 - 2, -8 - row * 26)
  end

  local allow = ui.button(box, "Allow", 90, function() answerRequest(box, "allow") end, "primary")
  local notNow = ui.button(box, "Not now", 90, function() answerRequest(box, "notnow") end)
  local never = ui.button(box, "Block", 90, function() answerRequest(box, "never") end)
  never:SetPoint("BOTTOMRIGHT", box, "BOTTOMRIGHT", -14, 14)
  notNow:SetPoint("RIGHT", never, "LEFT", -6, 0)
  allow:SetPoint("RIGHT", notNow, "LEFT", -6, 0)
  box.never = never

  -- Closed with Esc: Not now, a moment later so the next request doesn't open while this one closes.
  box:SetScript("OnHide", function(self)
    local f = self.request
    if self.answered or not f then return end
    -- The whole interface hidden (Alt+Z, or for a character picture): it comes back with it.
    if UIParent and UIParent.IsShown and not UIParent:IsShown() then return end
    self.request = nil
    C_Timer.After(0, function() ns.answerFriendRequest(f, "notnow") end)
  end)
  requestBox = box
end

-- Friends.lua's: shows f's request. Returns the box (a popup that couldn't show returns nil).
function ns.showRequestBox(f)
  if not ns.requestInfo then return nil end
  if not requestBox then buildRequestBox() end
  local info = ns.requestInfo(f)
  local box = requestBox
  box.request, box.answered, box.open = f, false, false
  box.chars, box.general, box.choices, box.gifts = info.chars, info.general, ns.copy(info.choices), info.gifts
  box.line:SetText(info.line or (info.label .. " wants to see your characters."))
  box.never:SetShown(not info.more) -- asking for more of what you share doesn't need a block
  drawRequest(box)
  box:Show()
  return box
end

-- The request was answered somewhere else (the Friends tab's list).
function ns.hideRequestBox()
  if not (requestBox and requestBox:IsShown()) then return end
  requestBox.answered, requestBox.request = true, nil
  requestBox:Hide()
end

-- More of the asker's characters came along while their request shows.
function ns.refreshRequestBox(f)
  local box = requestBox
  if not (box and box:IsShown() and box.request and box.request.tag == f.tag and ns.requestInfo) then return end
  box.gifts = ns.requestInfo(box.request).gifts
  drawRequest(box)
end

-- The ask box: asking a friend to share, with what you send them right along (You share) and what
-- you ask them for (You ask for). Their request box says you share and ticks what you asked for.
local ASK_BOX = "WoWCharacterTrackerAskBox"
local ASK_WIDTH = 420
local askBox

local function buildAskBox()
  local box = CreateFrame("Frame", ASK_BOX, UIParent)
  box:SetFrameStrata("DIALOG")
  box:SetClampedToScreen(true)
  box:EnableMouse(true)
  box:SetWidth(ASK_WIDTH)
  box:SetPoint("TOP", UIParent, "TOP", 0, -135)
  if UISpecialFrames then table.insert(UISpecialFrames, ASK_BOX) end
  ui.box(box, C.window, C.accent)
  local title = ui.heading(box, "Ask to swap characters")
  box.line = ui.text(box, "GameFontHighlight")
  box.line:SetPoint("TOPLEFT", title, "BOTTOMLEFT", 0, -8)
  box.line:SetWidth(ASK_WIDTH - 32)
  local send = ui.checkbox(box, "Send mine along (a swap)", nil,
    function() return box.sendMine == true end,
    function(on) box.sendMine = on end)
  send:SetPoint("TOPLEFT", box.line, "BOTTOMLEFT", -4, -8)
  local items = {}
  for _, key in ipairs(ns.SHARE_CHOICES or {}) do items[#items + 1] = { key, CATEGORY_NAMES[key] or key } end
  local last = ui.checkTable(box, items, { { "ask", "You ask for" }, { "give", "They'll see" } }, send,
    function(column, key) return box[column] and box[column][key] == true end,
    function(column, key, on) box[column][key] = on end)
  local note = ui.text(box, "GameFontDisableSmall",
    "Name, level, class, spec and item level always go. They'll see only counts while Send mine along is ticked.")
  note:SetPoint("TOPLEFT", last, "BOTTOMLEFT", 0, -16)
  note:SetWidth(ASK_WIDTH - 32)
  local cancel = ui.button(box, "Cancel", 90, function() box:Hide() end)
  cancel:SetPoint("BOTTOMRIGHT", box, "BOTTOMRIGHT", -14, 14)
  local go = ui.button(box, "Ask", 90, function()
    local wants = {}
    for _, key in ipairs(ns.SHARE_CHOICES or {}) do
      if box.ask[key] then wants[#wants + 1] = key end
    end
    local said = ns.askFriend(box.tag, wants, box.sendMine and box.give or nil)
    box:Hide()
    if box.onSaid then box.onSaid(said) end
  end, "primary")
  go:SetPoint("RIGHT", cancel, "LEFT", -6, 0)
  box:SetHeight(524)
  askBox = box
end

-- Opens the ask box for tag. onSaid(message) gets what asking said.
function ns.openAskBox(tag, onSaid)
  if not (ns.askInfo and ns.askFriend) then return nil end
  if not askBox then buildAskBox() end
  local info = ns.askInfo(tag)
  askBox.tag, askBox.onSaid, askBox.sendMine = tag, onSaid, true
  askBox.give, askBox.ask = ns.copy(info.give), ns.copy(info.give) -- a swap of the same things to start with
  askBox.line:SetText("Ask " .. info.label .. " to share their characters with you. They get a popup, and once they allow it you see each other's characters on the Friends tab.")
  ui.refresh(askBox)
  askBox:Show()
  return nil
end

-- "Night Elf · Darkshore" under a shared character's name.
local function charInfo(c)
  local parts = {}
  if c.race then parts[#parts + 1] = c.race end
  if c.zone then parts[#parts + 1] = c.zone end
  return table.concat(parts, "  ·  ")
end

-- The character an online friend plays: what they share of it, else what Battle.net tells.
local function onlineChar(f, chars)
  for _, c in ipairs(chars) do
    if f.guid and c.guid == f.guid then return c end
  end
  return { guid = f.guid, char = f.character, classFile = f.classFile, level = f.level, zone = f.zone, notShared = true }
end

local function lastSeenAt(p)
  local c = p.chars[1]
  return c and (c.received or c.at) or 0
end

-- One row per friend: contacts, whoever shares with you, and (after Find online friends) everyone
-- online here. { tag, label, online (their first game account's row of ns.onlineFriends, or nil),
-- contact, blocked, hasAddon, invitedAt, sharesWithYou, chars (shared, newest first), current (the
-- one being played, else the one seen last, else nil) }. In the order you dragged them into, the
-- others after it: online first by label, then by when they were last seen.
local function friendRows(online, shared)
  local s = ns.shareSettings and ns.shareSettings() or { contacts = {}, blocked = {} }
  local byTag, list = {}, {}
  local function row(tag, label)
    local p = byTag[tag]
    if not p then
      p = { tag = tag, label = label, chars = {}, contact = s.contacts[tag], blocked = s.blocked[tag] == true }
      byTag[tag], list[#list + 1] = p, p
    end
    return p
  end
  for _, f in ipairs(online) do
    if searched or f.contact or s.contacts[f.tag] or f.sharesWithYou then
      local p = row(f.tag, f.label)
      if not p.online then
        p.online, p.hasAddon, p.invitedAt = f, f.hasAddon, f.invitedAt
        p.contact, p.blocked = f.contact or p.contact, f.blocked or p.blocked
        p.sharesWithYou = f.sharesWithYou
      end
    end
  end
  for _, friend in ipairs(shared) do
    local p = row(friend.tag, friend.label)
    p.chars, p.main = friend.chars or {}, friend.main
    p.sharesWithYou = p.sharesWithYou or #p.chars > 0
  end
  for tag in pairs(s.contacts) do
    if not s.blocked[tag] then row(tag, ns.friendLabel and ns.friendLabel(tag) or tag) end
  end
  for _, p in ipairs(list) do
    if p.online then p.current = onlineChar(p.online, p.chars) else p.current = p.chars[1] end
  end
  -- The order you dragged them into (ns.friendOrder) first, then the rest as before.
  local rank = {}
  for i, tag in ipairs(ns.friendOrder and ns.friendOrder() or {}) do rank[tag] = rank[tag] or i end
  table.sort(list, function(x, y)
    local rx, ry = rank[x.tag], rank[y.tag]
    if rx or ry then
      if rx and ry then return rx < ry end
      return rx ~= nil
    end
    if (x.online ~= nil) ~= (y.online ~= nil) then return x.online ~= nil end
    if not x.online and lastSeenAt(x) ~= lastSeenAt(y) then return lastSeenAt(x) > lastSeenAt(y) end
    return (x.label or x.tag):lower() < (y.label or y.tag):lower()
  end)
  return list
end

-- "54 Warrior · Felwood" under a friend's character while they're online (the dot says so), offline
-- "54 Warrior · last seen 2h ago". Short, so it fits the card; who it is sits above.
local function friendInfo(p)
  local parts, c = {}, p.current
  if c and (c.level or c.class) then parts[1] = c.level and c.class and (c.level .. " " .. c.class) or tostring(c.class or ("Level " .. c.level)) end
  if p.online then
    parts[#parts + 1] = c and c.zone and c.zone ~= "" and c.zone or "online"
  elseif lastSeenAt(p) > 0 then
    parts[#parts + 1] = "last seen " .. ago(lastSeenAt(p))
  else
    parts[#parts + 1] = "offline"
  end
  return table.concat(parts, "  ·  ")
end

local function showHover(self) self.hover:Show() end
local function hideHover(self) self.hover:Hide() end

-- A card: a dark box with a class-colored stripe, a name line and an info line. Clicking it opens
-- the details.
local function newCard(p, width)
  local card = CreateFrame("Frame", nil, p)
  card:SetSize(width, CARD)
  card:EnableMouse(true)
  ui.box(card, C.card, C.border)
  card.hover = card:CreateTexture(nil, "ARTWORK")
  ui.fill(card.hover, C.hover)
  card.hover:SetAllPoints()
  card.hover:Hide()
  card.stripe = card:CreateTexture(nil, "ARTWORK")
  card.stripe:SetSize(3, CARD - 14)
  card.stripe:SetPoint("LEFT", card, "LEFT", 7, 0)
  card.nameText = ui.text(card, "GameFontHighlight")
  card.nameText:SetPoint("TOPLEFT", card, "TOPLEFT", 18, -6)
  card.infoText = ui.text(card, "GameFontDisableSmall")
  card.infoText:SetPoint("TOPLEFT", card, "TOPLEFT", 18, -23)
  card.infoText:SetWidth(width - 200)
  card:SetScript("OnEnter", showHover)
  card:SetScript("OnLeave", hideHover)
  card:SetScript("OnMouseUp", toggleDetails)
  return card
end

local function setCard(card, name, classFile, info)
  card.nameText:SetText(name)
  classColor(card.nameText, classFile)
  card.stripe:SetColorTexture(classRgb(classFile))
  card.infoText:SetText(info)
end

-- A small box with a number in it (level, item level), like the app's row pills.
local function newPill(parent, width)
  local pill = CreateFrame("Frame", nil, parent)
  pill:SetSize(width, 20)
  ui.box(pill, C.bar, C.border)
  pill.text = ui.text(pill, "GameFontHighlightSmall")
  pill.text:SetPoint("CENTER", pill, "CENTER", 0, 0)
  return pill
end

-- A shared character's row, like the app's: its portrait, name and race/zone, then class and spec,
-- level and item level in pills, and when it was last seen. Clicking it opens the details.
local function newCharRow(p, width)
  local row = newCard(p, width)
  row.portrait = ui.portrait(row, 44)
  row.classText = ui.text(row, "GameFontHighlightSmall")
  row.classText:SetPoint("LEFT", row, "RIGHT", -360, 0)
  row.classText:SetWidth(150)
  row.classText:SetWordWrap(false)
  row.level = newPill(row, 36)
  row.level:SetPoint("LEFT", row, "RIGHT", -200, 0)
  row.ilvl = newPill(row, 36)
  row.ilvl:SetPoint("LEFT", row, "RIGHT", -158, 0)
  -- A pin right of the item level on your pinned characters (Pin.tga, white, tinted).
  row.pin = row:CreateTexture(nil, "OVERLAY")
  row.pin:SetSize(14, 14)
  row.pin:SetPoint("LEFT", row, "RIGHT", -114, 0)
  row.pin:SetTexture("Interface\\AddOns\\WoWCharacterTracker\\Media\\Pin")
  row.pin:SetVertexColor(0.8, 0.84, 0.9)
  row.pin:Hide()
  row.when = ui.text(row, "GameFontDisableSmall")
  row.when:SetPoint("RIGHT", row, "RIGHT", -12, 0)
  row.when:SetJustifyH("RIGHT")
  return row
end

-- main: c is the main (yours, or the friend's own pick); pinned: one of yours pinned to the top.
local function setCharRow(row, c, main, pinned)
  setCard(row, fullName(c), c.classFile, charInfo(c))
  row.pin:SetShown(pinned == true)
  ui.setPortrait(row.portrait, c)
  ui.setMainCrown(row, main == true)
  ui.setFactionBadge(row, c.faction)
  local class = c.class or ""
  row.classText:SetText(c.spec and (c.spec .. " " .. class) or class)
  classColor(row.classText, c.classFile)
  row.level.text:SetText(c.level and tostring(c.level) or "-")
  row.ilvl.text:SetText(ui.itemLevelText(c.ilvl) or "-")
  row.when:SetText(ago(c.received or c.at))
end

-- The Friends tab: a grid of friends (as many columns as the window's width fits) in the order you drag them into (shared with
-- the app through ns.setFriendOrder), each showing the character they play or played last. A click
-- opens the friend's section under their row: nickname, state and buttons, and their characters.
local GRID_MIN_CARD, GRID_GAP, GRID_CARD = 220, 8, 72
local SECTION_TOP = 106 -- the friend section's header, above their characters

local function buildFriends(p)
  -- The room the window gives now (it can be resized): the grid's columns and card width follow it.
  local width, columns, cardWidth
  local function measure()
    width = pageWidth() - 30
    columns = math.max(1, math.floor((width + GRID_GAP) / (GRID_MIN_CARD + GRID_GAP)))
    cardWidth = math.floor((width - (columns - 1) * GRID_GAP) / columns)
  end
  measure()
  local friendsTitle = ui.heading(p, "Friends")
  local find = ui.button(p, "Find online friends", 150, function()
    searched = true
    if ns.findOnlineFriends then ns.findOnlineFriends() end
    friendsSaid = ""
    drawFriends()
  end, "primary")
  -- What all friends get is on the Sharing tab; this opens it there.
  local yours = ui.button(p, "Friend sharing", 120, function() ns.showShareDefaults() end)
  -- Everyone's professions in one list (RecipeWindow.lua), not one friend at a time.
  local professions = ui.button(p, "Professions", 110, function() ns.openProfessions() end)
  ui.buttonIcon(professions, "Trade_BlackSmithing")
  local hint = ui.text(p, "GameFontDisableSmall", "Click a friend for their characters and nickname, drag one to reorder.")
  hint:SetWidth(width - 420)
  local status = ui.text(p, "GameFontHighlightSmall")
  status:SetWidth(ui.WRAP)

  local function note(s)
    local fs = ui.text(p, "GameFontDisableSmall", s)
    fs:SetWidth(ui.WRAP)
    return fs
  end
  local requestsTitle = ui.heading(p, "Requests")
  local none = note("No friends here yet. To start: click Find online friends, then Ask to swap on a friend who has the addon. They get a popup, and once they allow it you see each other's characters here.")
  local nothingShared = note("Nothing shared with you yet.")
  -- Online or Offline friends in the grid. Opening the tab clears a pick (selectTab); until one is
  -- clicked again it's Online whenever anyone is online, else Offline (autoView, set by drawView).
  local autoView = "online"
  local function friendsView()
    local picked = (WoWCharacterTrackerDB.window or {}).friendsView
    if picked == "online" or picked == "offline" then return picked end
    return autoView
  end
  local function setFriendsView(key)
    WoWCharacterTrackerDB.window = WoWCharacterTrackerDB.window or {}
    WoWCharacterTrackerDB.window.friendsView = key
    openFriendTag = nil
    drawFriends()
  end
  local view = ui.choice(p, { { "online", "Online" }, { "offline", "Offline" } }, friendsView, setFriendsView, 110)
  -- All friends' gold and played added up, beside Online / Offline (ns.friendTotals).
  local totalsText = ui.text(p, "GameFontHighlightSmall")
  totalsText:SetWordWrap(false)
  totalsText:SetJustifyH("LEFT")
  local emptyView = note("")
  local requestRows, friendCards, charCards = {}, {}, {}

  -- Runs fn(tag) and shows what it said (ask/share return a line, invite ok and a line).
  local function act(fn, tag)
    return function()
      local a, b = fn(tag)
      friendsSaid = type(a) == "string" and a or (type(b) == "string" and b or friendsSaid)
      drawFriends()
    end
  end

  local function newRequestRow()
    local r = CreateFrame("Frame", nil, p)
    r:SetSize(width, REQUEST)
    ui.box(r, C.request, C.requestBorder)
    r.line = ui.text(r, "GameFontHighlight")
    r.line:SetPoint("LEFT", r, "LEFT", 12, 0)
    r.line:SetWidth(width - 250)
    r.buttons = { cardButton(r, 64), cardButton(r, 70), cardButton(r, 60) }
    return r
  end

  -- Grid placement: the top of the grid and the friend section's height after the open card's row.
  local gridTop, sectionRow, sectionHeight = 0, nil, 0
  local function slot(i)
    local row, col = math.floor((i - 1) / columns), (i - 1) % columns
    local y = gridTop + row * (GRID_CARD + GRID_GAP)
    if sectionRow and row > sectionRow then y = y + sectionHeight end
    return 16 + col * (cardWidth + GRID_GAP), y
  end

  -- Dragging: the card follows the cursor and the others move aside live; letting go keeps the order.
  local dragging -- { card, order = { tags } }
  local cardByTag = {}

  local function placeDragged()
    for i, tag in ipairs(dragging.order) do
      local card = cardByTag[tag]
      if card and card ~= dragging.card then place(card, p, slot(i)) end
    end
  end

  -- The slot under the cursor, 1 to n.
  local function slotUnderCursor(n)
    local scale = (p.GetEffectiveScale and p:GetEffectiveScale()) or 1
    local cx, cy = GetCursorPosition()
    local x = (cx or 0) / scale - (p:GetLeft() or 0) - 16
    local y = (p:GetTop() or 0) - (cy or 0) / scale - gridTop
    local col = math.max(0, math.min(columns - 1, math.floor(x / (cardWidth + GRID_GAP))))
    local row = math.max(0, math.floor(y / (GRID_CARD + GRID_GAP)))
    return math.max(1, math.min(n, row * columns + col + 1))
  end

  local function dragUpdate(card)
    if not dragging then return end
    local order = dragging.order
    local to = slotUnderCursor(#order)
    for i, tag in ipairs(order) do
      if tag == card.tag and i ~= to then
        table.remove(order, i)
        table.insert(order, to, tag)
        placeDragged()
        return
      end
    end
  end

  -- Ends a drag: the card back in the grid, and the order it got kept when keep is true.
  local function endDrag(card, keep)
    card:StopMovingOrSizing()
    if card.SetUserPlaced then card:SetUserPlaced(false) end
    card:SetScript("OnUpdate", nil)
    card:SetFrameLevel((p:GetFrameLevel() or 1) + 1)
    if keep and dragging and ns.setFriendOrder then ns.setFriendOrder(dragging.order) end
    card.dragged = keep or nil -- a drag cut short isn't followed by the click that ends one
    dragging = nil
    drawFriends()
  end

  local function newFriendCard()
    local card = CreateFrame("Frame", nil, p)
    card:SetSize(cardWidth, GRID_CARD)
    card:EnableMouse(true)
    card:SetMovable(true)
    card:RegisterForDrag("LeftButton")
    ui.box(card, C.card, C.border)
    card.hover = card:CreateTexture(nil, "ARTWORK")
    ui.fill(card.hover, C.hover)
    card.hover:SetAllPoints()
    card.hover:Hide()
    card.stripe = card:CreateTexture(nil, "ARTWORK")
    card.stripe:SetSize(3, GRID_CARD - 14)
    card.stripe:SetPoint("LEFT", card, "LEFT", 7, 0)
    card.dot = card:CreateTexture(nil, "ARTWORK")
    card.dot:SetSize(7, 7)
    card.dot:SetPoint("TOPRIGHT", card, "TOPRIGHT", -9, -10)
    -- The portrait of the character they play, then who (nickname and BattleTag, beside the online
    -- dot) and that character.
    card.portrait = ui.portrait(card, 50)
    card.portrait:SetPoint("LEFT", card, "LEFT", 16, 0)
    card.whoText = ui.text(card, "GameFontNormalSmall")
    card.whoText:SetPoint("TOPLEFT", card, "TOPLEFT", 16 + ui.CARD_PORTRAIT, -13)
    card.whoText:SetWidth(cardWidth - 40 - ui.CARD_PORTRAIT)
    card.whoText:SetWordWrap(false)
    card.nameText = ui.text(card, "GameFontHighlight")
    card.nameText:SetPoint("TOPLEFT", card, "TOPLEFT", 16 + ui.CARD_PORTRAIT, -28)
    card.nameText:SetWidth(cardWidth - 24 - ui.CARD_PORTRAIT)
    card.nameText:SetWordWrap(false)
    card.infoText = ui.text(card, "GameFontDisableSmall")
    card.infoText:SetPoint("TOPLEFT", card, "TOPLEFT", 16 + ui.CARD_PORTRAIT, -47)
    card.infoText:SetWidth(cardWidth - 24 - ui.CARD_PORTRAIT)
    card.infoText:SetWordWrap(false)
    card:SetScript("OnEnter", showHover)
    card:SetScript("OnLeave", hideHover)
    card:SetScript("OnMouseUp", function(self)
      if self.dragged then
        self.dragged = nil
        return
      end
      if not self.tag then return end
      openFriendTag = openFriendTag ~= self.tag and self.tag or nil
      if openFriendTag and self.playing then ns.unfoldFriendPlaying(self.playing, self.label) end
      drawFriends()
    end)
    card:SetScript("OnDragStart", function(self)
      if not self.tag then return end
      openFriendTag = nil
      drawFriends()
      dragging = { card = self, order = ns.copy(self.order or {}) }
      self.dragged = true
      self:SetFrameLevel((p:GetFrameLevel() or 1) + 20)
      self:StartMoving()
      self:SetScript("OnUpdate", dragUpdate)
    end)
    card:SetScript("OnDragStop", function(self) endDrag(self, true) end)
    -- Hidden mid-drag (Esc, another tab): no OnDragStop comes, so the drag ends here, unsaved.
    card:SetScript("OnHide", function(self)
      if dragging and dragging.card == self then endDrag(self, false) end
    end)
    return card
  end

  -- The open friend's section: who, their state and buttons, the nickname box, then their characters.
  local section = CreateFrame("Frame", nil, p)
  section:SetWidth(width)
  ui.box(section, C.bar, C.accent)
  section.title = ui.text(section, "GameFontNormal")
  section.title:SetPoint("TOPLEFT", section, "TOPLEFT", 12, -10)
  section.pill = CreateFrame("Frame", nil, section)
  section.pill:SetHeight(16)
  section.pill:SetPoint("LEFT", section.title, "RIGHT", 8, 0)
  section.stateText = ui.text(section.pill, "GameFontHighlightSmall")
  section.stateText:SetPoint("CENTER", section.pill, "CENTER", 0, 0)
  -- Their gold and played added up (ns.friendTotalsLine).
  section.totals = ui.text(section, "GameFontHighlightSmall")
  section.totals:SetPoint("LEFT", section.pill, "RIGHT", 10, 0)
  section.totals:SetWordWrap(false)
  section.totals:SetJustifyH("LEFT")
  section.b1, section.b2 = cardButton(section, 90), cardButton(section, 90)
  section.b1:SetPoint("TOPRIGHT", section, "TOPRIGHT", -106, -8)
  section.b2:SetPoint("TOPRIGHT", section, "TOPRIGHT", -10, -8)
  local nickLabel = ui.text(section, "GameFontNormalSmall", "Nickname")
  nickLabel:SetPoint("TOPLEFT", section, "TOPLEFT", 12, -42)
  section.nickname = ui.inputBox(section, 220, 32, function(text, tag)
    if tag and ns.setFriendNickname then ns.setFriendNickname(tag, text) end -- redraws the tab
  end)
  section.nickname:SetPoint("LEFT", nickLabel, "LEFT", 66, 0)
  section.theirs = ui.text(section, "GameFontHighlightSmall")
  section.theirs:SetPoint("TOPLEFT", section, "TOPLEFT", 12, -66)
  section.columns = ui.charColumns(section)

  local function newCharCard() return newCharRow(p, width - 24) end
  local expansion -- the open row's info (newExpansion), built on the first click

  local CHOICES = { { "Allow", "allow", "primary" }, { "Not now", "notnow" }, { "Block", "never" } }

  -- The draw is split in parts that each use few outside locals: WoW's Lua allows a function at
  -- most 60 (upvalues), and drawFriends in one piece needed more. One draw's state goes in `st`.
  local st = {} -- open, openFriend (the details panel's character and friend), unfolded, cards, hiddenCount

  -- Requests at the top; returns the y under them.
  local function drawRequests(y)
    local requests = rowsOf(ns.pendingRequests)
    if #requests > 0 then
      place(requestsTitle, p, 16, y)
      y = y + 22
    else
      requestsTitle:Hide()
    end
    for i, req in ipairs(requests) do
      local r = pooled(requestRows, i, newRequestRow)
      r:SetWidth(width)
      r.line:SetText(who(req.label, req.tag) .. " " .. (req.asks or "wants to see your characters"))
      for j, choice in ipairs(CHOICES) do
        if req.more and choice[2] == "never" then
          r.buttons[j]:Hide()
        else
          setButton(r.buttons[j], choice[1], ns.answerFriendRequest and function()
            ns.answerFriendRequest(req, choice[2])
            drawFriends()
          end, choice[3])
        end
      end
      alignButtons(r, r.buttons)
      place(r, p, 16, y)
      y = y + REQUEST + 6
    end
    hideFrom(requestRows, #requests + 1)
    if #requests > 0 then y = y + 10 end
    return y
  end

  -- The title, Find online friends, the hint and what the last button said; returns the y under them.
  local function drawHeader(y, empty)
    place(friendsTitle, p, 16, y)
    place(find, p, 16 + width - 150, y - 4)
    place(yours, p, 16 + width - 150 - 6 - 120, y - 4)
    place(professions, p, 16 + width - 150 - 6 - 120 - 6 - 110, y - 4)
    hint:SetWidth(width - 420)
    y = y + 20
    place(hint, p, 16, y)
    y = y + textHeight(hint, 24) + 6
    if friendsSaid ~= "" then
      status:SetText(friendsSaid)
      place(status, p, 16, y)
      y = y + textHeight(status, 14) + 4
    else
      status:Hide()
    end
    none:Hide()
    nothingShared:Hide()
    if empty then
      place(none, p, 16, y)
      y = y + 20
    end
    return y
  end

  -- Online / Offline with their counts at y, over the grid; returns the friends in the picked one
  -- and the y under it. Revealing a friend's character switches to the view that friend is in.
  local function drawView(y, all, revealTag)
    local online, offline = {}, {}
    local w = saved()
    for _, person in ipairs(all) do
      if person.online then online[#online + 1] = person else offline[#offline + 1] = person end
      if person.tag == revealTag then w.friendsView = person.online and "online" or "offline" end
    end
    autoView = (#online > 0 or #offline == 0) and "online" or "offline"
    emptyView:Hide()
    -- Gold and played over everyone in the grid, online or not, hidden characters left out.
    st.totals = ns.friendTotals and ns.friendTotals(all, isHidden) or nil
    local totals = ns.allFriendsTotalsLine and ns.allFriendsTotalsLine(st.totals) or ""
    if #all == 0 or totals == "" then totalsText:Hide() end
    if #all == 0 then
      view:Hide()
      return all, y
    end
    if totals ~= "" then
      totalsText:SetText(totals)
      totalsText:SetWidth(math.max(100, width - 244))
      place(totalsText, p, 16 + 244, y + 6)
    end
    view.buttons[1]:SetText(string.format("Online (%d)", #online))
    view.buttons[2]:SetText(string.format("Offline (%d)", #offline))
    view.draw() -- a reveal may have switched it
    place(view, p, 16, y)
    y = y + 34
    local list = friendsView() == "offline" and offline or online
    if #list == 0 then
      emptyView:SetText(friendsView() == "offline" and "Everyone's online." or "None of them are online in this game right now.")
      place(emptyView, p, 16, y)
      y = y + 20
    end
    return list, y
  end

  -- c's row at y, with its info when it's the open one (once). Returns the height.
  local function unfold(row, c, friend, y)
    local isOpen = not st.unfolded and expandedKey == charKey(c)
    row.faceGap, row.infoY = 12, 29
    ui.sizeFace(row, c, CARD, 44, isOpen and not c.notShared)
    if not isOpen then
      ui.rowLook(row, c, CARD)
      return CARD
    end
    st.unfolded = true
    expansion = expansion or newExpansion(p, width - 24)
    expansion.resize(width - 24)
    place(expansion, p, 28, y)
    return drawExpansion(expansion, c, friend, row, CARD)
  end

  -- A friend's characters from y: the one being played first when it isn't shared, then what
  -- they share, newest first. Returns the y under them.
  local function drawCharRows(person, label, y)
    local c, chars = person.current, {}
    if c and c.notShared then chars[1] = c end
    for _, shared in ipairs(person.chars) do chars[#chars + 1] = shared end
    if #chars == 0 then
      place(nothingShared, p, 28, y)
      y = y + 22
    end
    for _, ch in ipairs(chars) do
      local hidden = isHidden(ch)
      if hidden then st.hiddenCount = st.hiddenCount + 1 end
      if not hidden or showHidden then
        st.cards = st.cards + 1
        local row = pooled(charCards, st.cards, newCharCard)
        row.char, row.friend = ch, label
        if charKey(ch) == detailsKey then st.open, st.openFriend = ch, label end
        row:SetWidth(width - 24)
        setCharRow(row, ch, person.main ~= nil and ch.guid == person.main)
        if ch.notShared then row.when:SetText("not shared") end
        row:SetAlpha(hidden and 0.5 or 1)
        row:SetFrameLevel((section:GetFrameLevel() or 1) + 3)
        place(row, p, 28, y)
        y = y + unfold(row, ch, label, y) + 4
      end
    end
    return y
  end

  -- The open friend's section at y: who, state and buttons, nickname, characters. Returns its height.
  local function drawSection(person, y)
    local label = who(person.label, person.tag)
    section.tag = person.tag
    section.title:SetText(label)
    local state, look, first, second = friendState(person)
    section.stateText:SetText(state)
    section.pill:SetWidth((section.stateText:GetStringWidth() or 60) + 14)
    section.totals:SetText(ns.friendTotalsLine and ns.friendTotalsLine(st.totals, person.tag) or "")
    -- Up to the buttons on the right; the nickname and pill come first.
    section.totals:SetWidth(math.max(60, width - 230 - (section.title:GetStringWidth() or 100) - (section.pill:GetWidth() or 60)))
    ui.box(section.pill, C.bar, look == "good" and C.good or (look == "bad" and C.bad or C.border))
    for _, pair in ipairs({ { section.b1, first }, { section.b2, second } }) do
      local b, what = pair[1], pair[2]
      if what then setButton(b, what[1], what[2] and act(what[2], person.tag), what[3]) else b:Hide() end
    end
    ui.showInput(section.nickname, person.tag, ns.friendNickname and ns.friendNickname(person.tag) or "")
    local theirs = ns.theirShareSummary and ns.theirShareSummary(person.chars)
    section.theirs:SetText(theirs and ("They share with you: " .. theirs .. ".") or "They don't share with you yet.")
    place(section, p, 16, y)
    local cards = st.cards
    local h = drawCharRows(person, label, y + SECTION_TOP) - y + 6
    section.columns.show(st.cards > cards)
    section.columns.place(width - 24, 12, SECTION_TOP - 16)
    section:SetHeight(h)
    return h
  end

  -- The grid's cards, in list order (order: their tags, for dragging).
  local function drawCards(list, order)
    for k in pairs(cardByTag) do cardByTag[k] = nil end
    for i, person in ipairs(list) do
      local card = pooled(friendCards, i, newFriendCard)
      local c, label = person.current, who(person.label, person.tag)
      card.tag, card.order = person.tag, order
      card.playing, card.label = person.online and c or nil, label -- unfolds when the card opens
      card:SetWidth(cardWidth)
      for _, fs in ipairs({ card.nameText, card.infoText }) do fs:SetWidth(cardWidth - 24 - ui.CARD_PORTRAIT) end
      card.whoText:SetWidth(cardWidth - 40 - ui.CARD_PORTRAIT)
      ui.setPortrait(card.portrait, c)
      cardByTag[person.tag] = card
      card.whoText:SetText(label)
      card.nameText:SetText(c and fullName(c) or "")
      classColor(card.nameText, c and c.classFile)
      card.stripe:SetColorTexture(classRgb(c and c.classFile))
      card.infoText:SetText(friendInfo(person))
      if person.online then card.dot:SetColorTexture(0.3, 0.85, 0.4) else card.dot:SetColorTexture(0.45, 0.45, 0.45) end
      ui.classLook(card, c, GRID_CARD, cardWidth - 172, person.tag == openFriendTag and C.accent or nil)
      card:SetAlpha(person.online and 1 or 0.8)
      place(card, p, slot(i))
    end
    hideFrom(friendCards, #list + 1)
  end

  -- Online friends who aren't your friends here yet, found with Find online friends: in their own
  -- lists under the grid, by whether they have the addon. A row: the character, who, their state
  -- and buttons (friendState: Ask and Share, Invite).
  local FOUND = 30
  local FOUND_GROUPS = {
    { key = true, title = "Have the addon" },
    { key = nil, title = "Still checking" },
    { key = false, title = "No addon" },
  }
  local foundRows, foundTitles = {}, {}
  for i, group in ipairs(FOUND_GROUPS) do foundTitles[i] = ui.heading(p, group.title) end

  local function newFoundRow()
    local r = CreateFrame("Frame", nil, p)
    r:SetHeight(FOUND)
    ui.box(r, C.card, C.border)
    r.stripe = r:CreateTexture(nil, "ARTWORK")
    r.stripe:SetSize(3, FOUND - 12)
    r.stripe:SetPoint("LEFT", r, "LEFT", 7, 0)
    r.nameText = ui.text(r, "GameFontHighlight")
    r.nameText:SetPoint("LEFT", r, "LEFT", 16, 0)
    r.nameText:SetWidth(170)
    r.nameText:SetWordWrap(false)
    r.infoText = ui.text(r, "GameFontDisableSmall")
    r.infoText:SetPoint("LEFT", r, "LEFT", 192, 0)
    r.infoText:SetWordWrap(false)
    r.b1, r.b2 = cardButton(r, 90), cardButton(r, 84)
    return r
  end

  -- Returns the y under the lists.
  local function drawFound(y, found)
    local n = 0
    for g, group in ipairs(FOUND_GROUPS) do
      local members = {}
      for _, person in ipairs(found) do
        if person.hasAddon == group.key then members[#members + 1] = person end
      end
      foundTitles[g]:SetText(string.format("%s (%d)", group.title, #members))
      foundTitles[g]:SetShown(#members > 0)
      if #members > 0 then
        place(foundTitles[g], p, 16, y + 6)
        y = y + 28
      end
      for _, person in ipairs(members) do
        n = n + 1
        local r = pooled(foundRows, n, newFoundRow)
        local f = person.online
        r:SetWidth(width)
        r.infoText:SetWidth(width - 192 - 160)
        r.nameText:SetText(f.character or "?")
        classColor(r.nameText, f.classFile)
        r.stripe:SetColorTexture(classRgb(f.classFile))
        local state, look, first, second = friendState(person)
        local bits = { who(person.label, person.tag) }
        if f.level then bits[#bits + 1] = "Level " .. f.level end
        if f.zone and f.zone ~= "" then bits[#bits + 1] = f.zone end
        if not first or look == "bad" then bits[#bits + 1] = state end -- Blocked, Checking...
        r.infoText:SetText(table.concat(bits, "  ·  "))
        for _, pair in ipairs({ { r.b1, first }, { r.b2, second } }) do
          local b, what = pair[1], pair[2]
          if what then setButton(b, what[1], what[2] and act(what[2], person.tag), what[3]) else b:Hide() end
        end
        alignButtons(r, { r.b1, r.b2 })
        place(r, p, 16, y)
        y = y + FOUND + 4
      end
    end
    hideFrom(foundRows, n + 1)
    return y
  end

  -- What's under the grid from y: the hidden link. Also tidies what this draw didn't use.
  local function drawBelow(y)
    hideFrom(charCards, st.cards + 1)
    if not st.unfolded and expansion then expansion:Hide() end
    if details and details:IsShown() then
      if st.open then drawDetails(st.open, st.openFriend) else details:Hide() end
    end
    if sharing and sharing:IsShown() then drawSharing() end
    local link = hiddenLink(p, st.hiddenCount)
    if link then
      place(link, p, 16, y)
      y = y + 30
    end
    p:SetHeight(y + 10)
  end

  -- A draw can set off another (a nickname box saving as it moves to another friend): that one runs
  -- after this one, not inside it.
  local drawing, again = false, false
  local drawNow
  drawFriends = function()
    if dragging then return end -- the drag places the cards; letting go redraws
    if drawing then
      again = true
      return
    end
    drawing = true
    local ok, err
    repeat
      again = false
      ok, err = pcall(drawNow)
    until not (ok and again)
    drawing = false -- also after an error, or the tab would never draw again
    if not ok then error(err, 0) end
  end

  drawNow = function()
    measure()
    section:SetWidth(width)
    -- The grid: your friends here (contacts, whoever shares with you). Everyone else online goes in
    -- the found lists, and while any of them is still being checked the button says so.
    local list, found, checking = {}, {}, 0
    for _, person in ipairs(friendRows(rowsOf(ns.onlineFriends), rowsOf(ns.sharedWithYou))) do
      if person.contact or person.sharesWithYou then
        list[#list + 1] = person
      else
        found[#found + 1] = person
        if person.hasAddon == nil then checking = checking + 1 end
      end
    end
    find:SetText(checking > 0 and string.format("Checking... (%d left)", checking) or "Find online friends")
    local revealTag
    if revealKey then
      for _, person in ipairs(list) do
        for _, c in ipairs(person.chars) do
          if charKey(c) == revealKey then openFriendTag, revealTag = person.tag, person.tag end
        end
      end
      revealKey = nil
    end
    st.open, st.openFriend, st.unfolded, st.cards, st.hiddenCount = nil, nil, false, 0, 0
    local y = drawHeader(drawRequests(14), #list == 0)
    list, y = drawView(y, list, revealTag)

    -- The friend section goes under the open card's row: drawn first, so the rows below move down.
    local order, openIndex, openPerson = {}, nil, nil
    for i, person in ipairs(list) do
      order[i] = person.tag
      if person.tag == openFriendTag then openIndex, openPerson = i, person end
    end
    if openFriendTag and not openPerson then openFriendTag = nil end
    gridTop, sectionRow, sectionHeight = y, nil, 0
    if openPerson then
      sectionRow = math.floor((openIndex - 1) / columns)
      sectionHeight = drawSection(openPerson, gridTop + (sectionRow + 1) * (GRID_CARD + GRID_GAP)) + GRID_GAP
    else
      section:Hide()
    end
    drawCards(list, order)
    drawBelow(drawFound(gridTop + math.ceil(#list / columns) * (GRID_CARD + GRID_GAP) + sectionHeight, found))
  end
  ui.onRefresh(p, drawFriends)
end

-- Characters ------------------------------------------------------------------------------------
-- Your own characters on this WoW account (the saved file's snapshots, gear and level times), in the
-- same rows as friends' and opening the same details panel. The app shows every account's.
local function ownChars()
  local db = WoWCharacterTrackerDB or {}
  local out = {}
  for guid, snap in pairs(db.chars or {}) do
    if not ns.isIgnored(guid) then
      local c = ns.copy(snap)
      local items = db.items and db.items[guid]
      c.guid, c.at = guid, snap.lastSeen
      c.gear, c.enchants = items and items.gear, items and items.enchants
      c.levelList = ns.levelTimes(db.events, guid)
      out[#out + 1] = c
    end
  end
  -- Your main first, then the pinned ones (ns.ownPicks, set here or in the app), then newest first.
  local picks, pinned = ns.ownPicks(), {} -- read once, not per character
  for _, g in ipairs(picks.pinned) do pinned[g] = true end
  for _, c in ipairs(out) do c.isMain, c.isPinned = c.guid == picks.main, pinned[c.guid] == true end
  table.sort(out, function(a, b)
    if a.isMain ~= b.isMain then return a.isMain end
    if a.isPinned ~= b.isPinned then return a.isPinned end
    return (a.at or 0) > (b.at or 0)
  end)
  return out
end

local function buildCharacters(p)
  local width = pageWidth() - 30
  ui.heading(p, "Your characters")
  local columns = ui.charColumns(p)
  local none = ui.text(p, "GameFontDisableSmall", "None saved yet. Characters show up here once you've played them with the addon.")
  local rows = {}
  local expansion -- the open row's info, built on the first click
  local function draw()
    local list = ownChars()
    width = pageWidth() - 30 -- the window can be resized: the rows follow its width
    local y = 38
    none:SetShown(#list == 0)
    if #list == 0 then place(none, p, 16, y) end
    local open, unfolded
    local shownCount, hiddenCount = 0, 0
    -- Roomy rows (bigger portraits and pills, a line more) while they all fit on the page.
    local fits = 0
    for _, c in ipairs(list) do if showHidden or not isHidden(c) then fits = fits + 1 end end
    local roomy = fits > 0 and y + fits * (ui.CHAR_ROW_ROOMY + 4) + 40 <= ns.pageHeight()
    columns.show(fits > 0)
    columns.place(width, 16, 18, roomy)
    for _, c in ipairs(list) do
      local hidden = isHidden(c)
      if hidden then hiddenCount = hiddenCount + 1 end
      if not hidden or showHidden then
        shownCount = shownCount + 1
        local row = pooled(rows, shownCount, function() return newCharRow(p, width) end)
        row:SetWidth(width)
        row.char, row.friend = c, nil
        if charKey(c) == detailsKey then open = c end
        setCharRow(row, c, c.isMain, c.isPinned)
        row:SetAlpha(hidden and 0.5 or 1)
        place(row, p, 16, y)
        row:SetFrameLevel((p:GetFrameLevel() or 1) + 2)
        local isOpen = expandedKey == charKey(c)
        local h = ui.sizeCharRow(row, roomy, c, isOpen)
        if isOpen then
          unfolded = true
          expansion = expansion or newExpansion(p, width)
          expansion.resize(width)
          place(expansion, p, 16, y)
          h = drawExpansion(expansion, c, nil, row, h)
        end
        y = y + h + 4
      end
    end
    if expansion and not unfolded then expansion:Hide() end
    hideFrom(rows, shownCount + 1)
    local link = hiddenLink(p, hiddenCount)
    if link then
      place(link, p, 16, y + 4)
      y = y + 34
    end
    if open and details and details:IsShown() then drawDetails(open) end
    p:SetHeight(y + 10)
  end
  ui.onRefresh(p, draw)
end

-- Friends.lua calls this when a friend answers, asks, or sends something: redraws the tab if it's up.
function ns.friendsChanged()
  local t = tabs.friends
  if drawFriends and ns.windowShown() and t and t.holder and t.holder:IsShown() then drawFriends() end
end

-- Friend sharing (the Sharing tab's second view) --------------------------------------------------
buildShareDefaults = function(p, anchor, x)
  -- 1. Who can see you: the switch for all of it, then which of your characters.
  local whoTitle = ui.heading(p, "Who can see you", anchor)
  if x then whoTitle:SetPoint("TOPLEFT", anchor, "BOTTOMLEFT", x, -ui.SECTION_GAP) end
  local whoHint = ui.hint(p, "", whoTitle)
  local shareOn = ui.checkbox(p, "Share with friends", "Off: nothing goes out to friends, and nothing they send is kept.",
    function() return ns.shareSettings().enabled == true end,
    function(on) ns.editShare(function(s) s.enabled = on end) ui.refresh(p) end)
  shareOn:SetPoint("TOPLEFT", whoHint, "BOTTOMLEFT", -2, -8)
  local shareThis = ui.checkbox(p, "Share this character", "Your other characters: tick this when you play them, or pick them in the app.",
    function() return ns.isCharShared(ns.shareSettings(), UnitGUID("player")) end,
    function(on)
      local me = UnitGUID("player")
      if me then ns.editShare(function(s) s.chars[me] = on end) end
      ui.refresh(p)
    end)
  shareThis:SetPoint("TOPLEFT", shareOn, "BOTTOMLEFT", 0, -18)
  local shareNew = ui.checkbox(p, "Share new characters", "Ones you haven't picked yet, like characters you make later.",
    function() return ns.shareSettings().newChars ~= false end,
    function(on) ns.editShare(function(s) s.newChars = on end) ui.refresh(p) end)
  shareNew:SetPoint("TOPLEFT", shareThis, "BOTTOMLEFT", 0, -18)

  -- 2. What all friends see: the categories, then the map in a group of its own.
  local whatTitle = ui.heading(p, "What all friends see", shareNew, ui.gapAfter(shareNew))
  local always = ui.hint(p, ALWAYS_SHARED .. " And:", whatTitle)
  local gridLast = ui.checkGrid(p, { { "gear", "Gear" }, { "talents", "Talents" }, { "location", "Location" }, { "professions", "Professions" },
    { "reputations", "Reputations" }, { "highlights", "Highlights" }, { "leveling", "Level times" }, { "gold", "Gold" } }, always,
    function(key) return ns.shareSettings().defaults[key] == true end,
    function(key, on) ns.editShare(function(s) s.defaults[key] = on end) ui.refresh(p) end)
  local map = ui.checkbox(p, "Show me on their world map", "Only while they have it open, and never from a dungeon, raid or battleground.",
    function() return ns.shareSettings().defaults.map == true end,
    function(on) ns.editShare(function(s) s.defaults.map = on end) ui.refresh(p) end)
  map:SetPoint("TOPLEFT", gridLast, "BOTTOMLEFT", 0, -14)
  local otherFaction = ui.checkbox(p, "Also to friends on the other faction", nil,
    function() return ns.shareSettings().defaults.otherFaction == true end,
    function(on) ns.editShare(function(s) s.defaults.otherFaction = on end) ui.refresh(p) end)
  otherFaction:SetPoint("TOPLEFT", map, "BOTTOMLEFT", 20, -18)
  -- One rate for all friends.
  local rateLabel = ui.text(p, "GameFontHighlight", "Updates")
  rateLabel:SetPoint("TOPLEFT", otherFaction, "BOTTOMLEFT", 4, -12)
  local rate = ui.choice(p, { { 5, "Live" }, { 60, "Every minute" }, { 300, "Every 5 min" } }, function() return ns.shareSettings().mapRate or 5 end,
    function(n) ns.editShare(function(s) s.mapRate = n end) end, 100)
  rate:SetPoint("LEFT", rateLabel, "LEFT", 80, 0)

  -- What that adds up to, in one line.
  local summary = ui.text(p, "GameFontHighlightSmall")
  summary:SetPoint("TOPLEFT", rateLabel, "BOTTOMLEFT", -6, -20)
  ui.wrap(summary)

  -- 3. Just for one friend: set on their card, not here.
  local oneTitle = ui.heading(p, "Just for one friend")
  oneTitle:SetPoint("TOPLEFT", summary, "BOTTOMLEFT", 0, -ui.SECTION_GAP)
  local oneHint = ui.hint(p, "Each friend sees what all friends see. To show one of them more or less, click Settings on their card on the Friends tab.", oneTitle)

  -- 4. What you get from friends, apart from what you share (Friends.lua, ns.fromFriends).
  local fromTitle = ui.heading(p, "What you get from friends")
  fromTitle:SetPoint("TOPLEFT", oneHint, "BOTTOMLEFT", 0, -ui.SECTION_GAP)
  local from = ui.choice(p, { { "all", "Everything" }, { "quiet", "No notifications" }, { "none", "Nothing" } },
    ns.fromFriends, function(key) ns.setFromFriends(key) ui.refresh(p) end, 130)
  from:SetPoint("TOPLEFT", fromTitle, "BOTTOMLEFT", 0, -10)
  local fromHint = ui.text(p, "GameFontDisableSmall")
  fromHint:SetPoint("TOPLEFT", from, "BOTTOMLEFT", 0, -6)
  ui.wrap(fromHint)
  local FROM_HINTS = {
    all = "Their level-ups, boss kills and loot show in your chat, and their requests pop up.",
    quiet = "Their characters still come in, without chat lines or pop-ups. Requests wait on the Friends tab.",
    none = "Nothing they send is kept or shown on your map, and their requests are dropped. They still get what you share.",
  }
  -- The same switch as the button on the map (MapPins.lua).
  local onMap = ui.checkbox(p, "Show friends on my world map", "The round WCT button on the map does the same. Friends you share your position with still see you.",
    function() return ns.mapShows("friends") end,
    function(on) ns.setMapShows("friends", on) end)
  onMap:SetPoint("TOPLEFT", fromHint, "BOTTOMLEFT", -2, -12)
  ns.mapShowsChanged = function() ui.refresh(p) end

  ui.onRefresh(p, function()
    local s = ns.shareSettings()
    local on = s.enabled == true
    -- How many of this account's characters friends can see.
    local shared, all = 0, 0
    for guid in pairs(WoWCharacterTrackerDB.chars or {}) do
      if not ns.isIgnored(guid) then all = all + 1 end
      if ns.isCharShared(s, guid) then shared = shared + 1 end
    end
    whoHint:SetText(on and string.format("On. Friends you share with see %d of your %d characters here. Nobody gets anything until you allow their request or share with them.", shared, all)
      or "Off. Friends can't see your characters, and you don't get theirs.")
    -- The map's own options only mean something with the map on.
    local mapOn = s.defaults.map == true
    otherFaction:SetAlpha(mapOn and 1 or 0.4)
    rate:SetAlpha(mapOn and 1 or 0.4)
    rateLabel:SetAlpha(mapOn and 1 or 0.4)
    local what = ns.shareSummary and ns.shareSummary(s.defaults) or ""
    summary:SetText(on and ("Friends you share with see: name, level, class, spec and item level"
      .. ((what == "" or what == "only the basics") and "" or (", plus " .. what)) .. ".")
      or "Friends see nothing while sharing with friends is off.")
    local w = ns.incognitoActive and ns.incognitoActive()
    local hint = FROM_HINTS[ns.fromFriends()]
    if w and w.friends and ns.fromFriends() == "all" then
      hint = hint .. " Incognito mutes them until " .. date("%H:%M", w["until"]) .. "."
    end
    fromHint:SetText(hint)
    -- Dimmed while no friend can be on the map anyway.
    onMap:SetAlpha((on and ns.fromFriends() ~= "none") and 1 or 0.4)
  end)
  return onMap.tip
end

-- App -------------------------------------------------------------------------------------------
-- One line on the app: what it adds without it, where its settings live with it. What it posts is
-- the Sharing tab's table, so it isn't listed again here.
local function appSummary()
  if not ns.hasApp() then
    return "Discord posts, screenshots, the stream overlay and characters from your other WoW accounts need the free Character Tracker app. Get it from the link below (click it, then Ctrl+C)."
  end
  return "Connected. What gets posted to Discord is on the Sharing tab. Changes reach the app on your next /reload or logout, and the newest change wins. The guide and updates are at the link below (click it, then Ctrl+C)."
end

-- The Settings tab, in sections: General, Look, Note box, This character, Advanced and the app.
-- Instant posting and the pattern only do something with the app.
-- The Settings tab in views, a switch on top picking one (kept while the game runs), like Sharing:
-- General (the window, its look, the note box, this character, the app) and Advanced. The
-- character picture has its own tab (buildPicture).
local function buildSettings(page)
  local withApp = ns.hasApp()
  local views = { { "general", "General" }, { "advanced", "Advanced" } }
  local panes, parts = {}, {}
  local function show(key)
    page.view = key
    for k, pane in pairs(panes) do
      pane:SetShown(k == key)
      ui.refresh(pane)
    end
  end
  local function pick(key)
    show(key)
    local holder = tabs.settings and tabs.settings.holder
    if holder and holder ~= page and holder.SetVerticalScroll then holder:SetVerticalScroll(0) end
    if C_Timer then C_Timer.After(0, function() ui.fitHeight(page) end) end
  end
  local switch = ui.choice(page, views, function() return page.view end, pick, 96)
  switch:SetPoint("TOPLEFT", page, "TOPLEFT", 16, -14)
  for _, view in ipairs(views) do
    local pane = CreateFrame("Frame", nil, page)
    pane:SetPoint("TOPLEFT", switch, "BOTTOMLEFT", -16, -4)
    pane:SetPoint("RIGHT", page, "RIGHT")
    pane:SetHeight(1)
    panes[view[1]] = pane
    parts[#parts + 1] = pane
  end
  page.fitParts = parts
  page.showView = function(key)
    if not panes[key] then return end
    pick(key)
    switch.draw()
  end
  ns.showSettingsView = page.showView

  -- General
  local p = panes.general
  local generalTitle = ui.heading(p, "General")
  -- Minimap.lua's, loaded after this file.
  local minimap = ui.checkbox(p, "Show the minimap button", "Hidden, /wct still opens this window.",
    function() return not ns.minimapButtonShown or ns.minimapButtonShown() end,
    function(on) if ns.setMinimapButtonShown then ns.setMinimapButtonShown(on) end end)
  minimap:SetPoint("TOPLEFT", generalTitle, "BOTTOMLEFT", -2, -6)
  local last, lastGap = minimap, ui.gapAfter(minimap)
  if withApp then
    local live = ui.checkbox(p, "Instant posting", "Tell the app about events right away. Off: they arrive on /reload or logout.",
      function() return WoWCharacterTrackerDB.live ~= false end,
      function(on) WoWCharacterTrackerDB.live = on end)
    live:SetPoint("TOPLEFT", minimap, "BOTTOMLEFT", 0, -18)
    last, lastGap = live, ui.gapAfter(live)
  end

  -- The window's colors (the app's Forever looks, right away) and how far away friends on the map
  -- are (MapPins.lua, an In game setting).
  local lookTitle = ui.heading(p, "Look", last, lastGap)
  local function redraw() ui.refresh(tabs[current].page) end -- what each page colors as it draws (charts, tabs)
  local function pickLook(key)
    ui.applyTheme(key)
    redraw()
  end
  local look = ui.choice(p, ui.THEMES, ui.theme, pickLook, 120)
  look:SetPoint("TOPLEFT", lookTitle, "BOTTOMLEFT", 0, -10)
  local otherLook = ui.choice(p, ui.OTHER_THEMES, ui.theme, pickLook, 120)
  otherLook:SetPoint("TOPLEFT", look, "BOTTOMLEFT", 0, -6)
  local classColors = ui.checkbox(p, "Class colors", "On top of the look: your class's color, and each character in its own with its race's crest.",
    ui.classColors, function(on)
      ui.setClassColors(on)
      redraw()
    end)
  classColors:SetPoint("TOPLEFT", otherLook, "BOTTOMLEFT", -2, -8)
  local distanceLabel = ui.labeledChoice(p, classColors, 2, ui.gapAfter(classColors), "Map distances", DISTANCE_CHOICES,
    function()
      local unit = ns.setting("distanceUnit")
      return (unit == "meters" or unit == "yards") and unit or "auto"
    end,
    function(key) ns.editSettings(function(s) s.distanceUnit = key end) end)
  -- The addon's windows (this one, recipes, reputations) bigger or smaller, and closed when a fight starts.
  local sizeLabel = ui.labeledChoice(p, distanceLabel, 0, -16, "Window size", ui.SCALES, ui.windowScale, ui.setWindowScale, 56)
  local combat = ui.checkbox(p, "Close in combat", "The addon's windows close when a fight starts.",
    function() return saved().closeInCombat == true end,
    function(on) saved().closeInCombat = on or nil end)
  combat:SetPoint("TOPLEFT", sizeLabel, "BOTTOMLEFT", -6, -12)

  local note = buildNote(p, combat, ui.gapAfter(combat))

  local thisTitle = ui.heading(p, "This character", note, -(ui.SECTION_GAP + 4))
  local ignore = ui.checkbox(p, "Ignore this character",
    withApp and "Nothing is recorded, posted, said in chat or shared with friends for it. The app lists it under Ignored."
      or "Nothing is recorded, said in chat or shared with friends for it.",
    function() return ns.isIgnored(UnitGUID("player")) end,
    function(on)
      local me = UnitGUID("player")
      if not me then return end
      ns.editSettings(function(s)
        s.ignored = s.ignored or {}
        s.ignored[me] = on or nil
      end)
    end)
  ignore:SetPoint("TOPLEFT", thisTitle, "BOTTOMLEFT", -2, -6)

  local appTitle = ui.heading(p, "Character Tracker app", ignore, ui.gapAfter(ignore))
  local appText = ui.text(p, "GameFontHighlightSmall")
  appText:SetPoint("TOPLEFT", appTitle, "BOTTOMLEFT", 0, -6)
  ui.wrap(appText)
  appText:SetJustifyV("TOP")
  -- The app's page: where to get it, or its guide and updates.
  local appLink = ui.copyBox(p, ns.APP_URL, 380)
  appLink:SetPoint("TOPLEFT", appText, "BOTTOMLEFT", 0, -8)
  ui.onRefresh(p, function() appText:SetText(appSummary()) end)
  -- Tips, never needed: the same Ko-fi link as the app's corner.
  local tipText = ui.text(p, "GameFontDisableSmall", "Like it? Tips are welcome on Ko-fi. Never needed, always appreciated.")
  tipText:SetPoint("TOPLEFT", appLink, "BOTTOMLEFT", 0, -16)
  ui.wrap(tipText)
  local tipLink = ui.copyBox(p, ns.TIP_URL, 380)
  tipLink:SetPoint("TOPLEFT", tipText, "BOTTOMLEFT", 0, -6)

  -- Advanced
  p = panes.advanced
  local advancedTitle = ui.heading(p, "Advanced")
  local keepAll = ui.checkbox(p, "Keep all history", "Every loot, duel and battleground stays in the saved file, which keeps growing. Applies on your next /reload.",
    function() return ns.setting("keepAllHistory") == true end,
    function(on) ns.editSettings(function(s) s.keepAllHistory = on end) end)
  keepAll:SetPoint("TOPLEFT", advancedTitle, "BOTTOMLEFT", -2, -6)
  if withApp then
    local corners = {}
    for i, c in ipairs(CORNERS) do corners[i] = { c, CORNER_NAMES[c] } end
    local cornerLabel = ui.labeledChoice(p, keepAll, 4, -30, "Pattern corner", corners, currentCorner,
      function(key) ns.editSettings(function(s) s.gridCorner = key end) end, 96)
    local gridLabel = ui.checkbox(p, "Show a small label next to the pattern", nil,
      function() return isOn("gridLabel") end,
      function(on) ns.editSettings(function(s) s.gridLabel = on end) end)
    gridLabel:SetPoint("TOPLEFT", cornerLabel, "BOTTOMLEFT", -6, -10)
    -- Screenshots (event shots and the character picture): the chat, or the whole interface, out
    -- of the way for the moment of the shot. In game settings, like the app's Sharing page.
    local hideChatBox = ui.checkbox(p, "Hide chat in screenshots", "The chat windows are see-through for the moment a screenshot is taken.",
      function() return ns.setting("hideChat") == true end,
      function(on) ns.editSettings(function(s) s.hideChat = on end) end)
    hideChatBox:SetPoint("TOPLEFT", gridLabel, "BOTTOMLEFT", 0, -4)
    local hideUiBox = ui.checkbox(p, "Hide the whole interface in screenshots", "Like Alt+Z, for a split second: action bars, minimap, chat and frames. Nameplates stay.",
      function() return ns.setting("hideUI") == true end,
      function(on) ns.editSettings(function(s) s.hideUI = on end) end)
    hideUiBox:SetPoint("TOPLEFT", hideChatBox, "BOTTOMLEFT", 0, -4)
  end

  show("general")
  ui.onRefresh(page, function() show(page.view) end)
end

-- Picture -----------------------------------------------------------------------------------------
-- What the app does, for the Picture tab without it: the picture is the app's, so the tab says
-- what the app adds and where to get it instead of options that would do nothing.
local APP_DOES = {
  { "Your character's picture", "Taken in game and framed here: move, zoom, turn and pose your character. It shows in the app and on your Discord posts." },
  { "Discord posts", "Level-ups, boss kills, epic loot, new mounts and more, the moment they happen, with an in-game screenshot if you like." },
  { "Every character in one place", "Every character on every WoW account, with gear, bags and bank to search, and every profession side by side." },
  { "Stream overlay", "Your character, records and big DING! alerts in OBS or Streamlabs." },
  { "Keeps this addon up to date", "It updates the addon for you, and sets up everything with one click." },
}

local function buildAppPitch(p, needsUpdate)
  local title = ui.heading(p, "Character picture")
  local hint = ui.hint(p, needsUpdate
    and "Your version of the Character Tracker app doesn't take character pictures yet. Update it (it checks for updates itself), then /reload, and frame your picture here."
    or "Your character's picture is taken by the free Character Tracker app for Windows. Once it's running, you frame the picture here.", title)
  if needsUpdate then return end
  local listTitle = ui.heading(p, "What the app adds", hint, -(ui.SECTION_GAP - 4))
  local last, gap = listTitle, -10
  for _, item in ipairs(APP_DOES) do
    local name = ui.text(p, "GameFontHighlight", item[1])
    name:SetPoint("TOPLEFT", last, "BOTTOMLEFT", 0, gap)
    last, gap = ui.hint(p, item[2], name), -12
  end
  local getText = ui.text(p, "GameFontHighlightSmall", "Get it here (click the link, then Ctrl+C), then /reload once it's running:")
  getText:SetPoint("TOPLEFT", last, "BOTTOMLEFT", 0, -22)
  ui.wrap(getText)
  local link = ui.copyBox(p, ns.APP_URL, 380)
  link:SetPoint("TOPLEFT", getText, "BOTTOMLEFT", 0, -8)
end

-- The Picture tab: the style, framing, pose and how often for the app's picture of your character
-- (PortraitChoice.lua), above Settings in the bar. Without the app, what the app does instead; with
-- an app from before the picture choice, a word to update it.
local function buildPicture(page)
  if not ns.hasApp() then return buildAppPitch(page, false) end
  if ns.setting("portraitStyle") == nil or not ns.buildPictureSettings then return buildAppPitch(page, true) end
  ns.buildPictureSettings(page)
end

-- The window ------------------------------------------------------------------------------------
-- height: how tall the tab's content is; taller than the window gets a scroll frame. fit: the page
-- then takes the height of what's on it once it's laid out (no scrolling into empty space).
local TABS = {
  { key = "home", label = "Home", height = 780, build = function(p) ns.buildHomeTab(p) end }, -- Home.lua
  { key = "characters", label = "Characters", height = 1000, build = buildCharacters }, -- grows with the list
  { key = "friends", label = "Friends", height = 1000, build = buildFriends }, -- grows with its lists
  { key = "sharing", label = "Sharing", height = 1600, build = buildSharingTab, fit = true }, -- a row per moment, then friends
  { key = "picture", label = "Picture", height = 900, build = buildPicture, fit = true }, -- above Settings in the bar
  { key = "settings", label = "Settings", height = 1200, build = buildSettings, fit = true },
}
local BY_KEY = {}
for _, t in ipairs(TABS) do BY_KEY[t.key] = t end
-- Tabs from before 0.39 (a saved last tab, a /wct command) open where their options went.
-- The Note tab's options are a section of Settings since 0.42.4.
local OLD_TABS = { general = "settings", app = "settings", chat = "sharing", highlights = "sharing", note = "settings" }

local function buildTab(tab)
  local holder, page
  if tab.height > AREA_HEIGHT then
    holder = ui.scrollFrame(area)
    holder:SetPoint("TOPLEFT", 0, 0)
    holder:SetPoint("BOTTOMRIGHT", -26, 0)
    page = CreateFrame("Frame", nil, holder)
    page:SetSize(pageWidth(), tab.height)
    holder:SetScrollChild(page)
  else
    page = CreateFrame("Frame", nil, area)
    page:SetAllPoints()
    holder = page
  end
  tab.build(page)
  tabs[tab.key].holder, tabs[tab.key].page = holder, page
end

selectTab = function(key)
  key = OLD_TABS[key] or key
  if not BY_KEY[key] then key = "home" end
  current = key
  saved().tab = key
  if key == "friends" then saved().friendsView = nil end -- Online or Offline is picked again (drawView)
  for _, t in ipairs(TABS) do
    local state = tabs[t.key]
    if t.key == key then
      if not state.page then buildTab(t) end
      state.holder:Show()
    elseif state.holder then
      state.holder:Hide()
    end
  end
  ns.railSelect(key) -- Shell.lua
  ui.refresh(tabs[key].page)
  local page = tabs[key].page
  if BY_KEY[key].fit and page ~= tabs[key].holder and C_Timer then
    C_Timer.After(0, function() ui.fitHeight(page) end) -- the next frame, once the anchors are resolved
  end
end

-- The Picture tab, where the No background picture is framed (/wct frame, the framing tip). Without
-- the app it says what the app does.
function ns.openPictureTab()
  ns.openWindow("picture")
end

-- The Friends tab's What you share: the Sharing tab's Friends view.
function ns.showShareDefaults()
  ns.openWindow("sharing")
  local page = tabs.sharing.page
  if page and page.showView then page.showView("friends") end
end

-- While the window is dragged, the side panels switch sides as they run out of room.
local function startDrag(self)
  self:StartMoving()
  self:SetScript("OnUpdate", placePanels)
end

local function savePosition(self)
  self:StopMovingOrSizing()
  self:SetScript("OnUpdate", nil)
  placePanels()
  local point, _, relative, x, y = self:GetPoint()
  local s = saved()
  s.point, s.relative, s.x, s.y = point, relative, x, y
end

-- Resizing: the grip at the bottom right, from the first size up to MAX_*. Scrolled pages take the
-- new width (the Friends grid fits more columns), and the size is kept with the position.
local MAX_WIDTH, MAX_HEIGHT = 1600, 1200

local function fitPages()
  for _, state in pairs(tabs) do
    if state.page and state.holder ~= state.page then state.page:SetWidth(pageWidth()) end
  end
  ui.rewrap()
end

local function setSizeBounds(maxWidth, maxHeight)
  if window.SetResizeBounds then window:SetResizeBounds(WIDTH, HEIGHT, maxWidth, maxHeight)
  elseif window.SetMinResize then -- older clients
    window:SetMinResize(WIDTH, HEIGHT)
    window:SetMaxResize(maxWidth, maxHeight)
  end
end

-- Sizing by hand rather than StartSizing: the game's sizing could jump the window to its largest
-- size on a plain click of the grip. Now the window follows the cursor only once it has moved a few
-- pixels, so a click changes nothing. Clamped to the screen, a window sized past the screen's edge
-- is pushed back instead, title bar and all off the top, so it grows from its top left and only as
-- far as the screen has room.
local function resizeGrip()
  local grip = CreateFrame("Button", nil, window)
  grip:SetSize(16, 16)
  grip:SetPoint("BOTTOMRIGHT", -3, 3)
  grip:SetNormalTexture("Interface\\ChatFrame\\UI-ChatIM-SizeGrabber-Up")
  grip:SetHighlightTexture("Interface\\ChatFrame\\UI-ChatIM-SizeGrabber-Highlight")
  grip:SetPushedTexture("Interface\\ChatFrame\\UI-ChatIM-SizeGrabber-Down")
  local function finish()
    window:SetScript("OnUpdate", nil)
    savePosition(window) -- the sizing anchored it at its top left
    local s = saved()
    s.width, s.height = math.floor(window:GetWidth() + 0.5), math.floor(window:GetHeight() + 0.5)
    fitPages()
    if current and tabs[current] and tabs[current].page then ui.refresh(tabs[current].page) end
  end
  grip:SetScript("OnMouseDown", function()
    local left, top, screen = window:GetLeft(), window:GetTop(), UIParent:GetRight()
    if not (left and top and screen) then return end
    window:ClearAllPoints()
    window:SetPoint("TOPLEFT", UIParent, "BOTTOMLEFT", left, top)
    local maxW = math.max(WIDTH, math.min(MAX_WIDTH, ui.inUnitsOf(window, screen) - left)) -- both in the window's units
    local maxH = math.max(HEIGHT, math.min(MAX_HEIGHT, top))
    setSizeBounds(maxW, maxH)
    local scale = window:GetEffectiveScale() or 1
    local x0, y0 = 0, 0
    if GetCursorPosition then x0, y0 = GetCursorPosition() end
    local w0, h0 = window:GetWidth(), window:GetHeight()
    local sizing = { moved = false }
    window:SetScript("OnUpdate", function(self)
      if IsMouseButtonDown and not IsMouseButtonDown("LeftButton") then return finish() end -- let go off the grip
      if not GetCursorPosition then return end
      local x, y = GetCursorPosition()
      local dx, dy = (x - x0) / scale, (y0 - y) / scale
      if not sizing.moved and math.abs(dx) < 4 and math.abs(dy) < 4 then return end
      sizing.moved = true
      self:SetSize(math.max(WIDTH, math.min(maxW, w0 + dx)), math.max(HEIGHT, math.min(maxH, h0 + dy)))
    end)
  end)
  grip:SetScript("OnMouseUp", finish)
  return grip
end

-- The version beside the title: ours, and what's newer when something is (the app's update from
-- Settings.lua, a newer addon a friend's addon has). Its Check button asks online friends' addons for
-- theirs (invisible, Friends.lua's PING), its tooltip says what's known.
local function versionLine()
  local text = ui.version()
  local app, addon = ns.appUpdateVersion and ns.appUpdateVersion(), ns.newerAddonSeen and ns.newerAddonSeen()
  if app then text = text .. "  ·  |cffffd100app v" .. app .. " is out|r" end
  if addon then text = text .. "  ·  |cffffd100addon v" .. addon .. " seen|r" end
  return text
end

local function versionTip(self)
  if not GameTooltip then return end
  GameTooltip:SetOwner(self, "ANCHOR_BOTTOM")
  GameTooltip:SetText("Check for new version", 1, 1, 1)
  GameTooltip:AddLine("Asks your friends online whose addon is newer (they see nothing).", 0.8, 0.8, 0.8, true)
  local app, addon = ns.appUpdateVersion and ns.appUpdateVersion(), ns.newerAddonSeen and ns.newerAddonSeen()
  if app then GameTooltip:AddLine("App " .. app .. " is out: open the app and click Update, it brings the addon too.", 1, 0.82, 0, true) end
  if addon then GameTooltip:AddLine("A friend has addon " .. addon .. ".", 1, 0.82, 0, true) end
  if not (app or addon) then
    GameTooltip:AddLine(ns.hasApp() and "The app checks for updates itself and tells the addon." or "Without the app, newer versions are seen through your friends' addons.", 0.6, 0.6, 0.6, true)
  end
  GameTooltip:Show()
end

local function buildVersion()
  local CHECK_WIDTH = 52
  local b = CreateFrame("Frame", nil, window)
  b:SetHeight(22)
  local fs = ui.text(b, "GameFontDisableSmall")
  fs:SetPoint("LEFT", b, "LEFT", 2, 0)
  b.line = fs
  -- The text explains itself on hover too (motion only, so the title bar still drags the window).
  if b.SetMouseMotionEnabled then b:SetMouseMotionEnabled(true) end
  b:SetScript("OnEnter", versionTip)
  b:SetScript("OnLeave", hideTip)
  local check = ui.button(b, "Check", CHECK_WIDTH, function()
    if ns.findOnlineFriends then ns.findOnlineFriends() end
    fs:SetText(versionLine() .. "  ·  checking...")
    C_Timer.After(6, function() if ns.versionChanged then ns.versionChanged() end end)
  end)
  check:SetPoint("LEFT", fs, "RIGHT", 8, 0)
  check:SetScript("OnEnter", versionTip)
  check:SetScript("OnLeave", hideTip)
  b.check = check
  function b:Refresh()
    fs:SetText(versionLine())
    self:SetWidth((fs:GetStringWidth() or 60) + 8 + CHECK_WIDTH + 4)
  end
  return b
end

-- Friends.lua or Shared.lua found something newer: the version line says so.
function ns.versionChanged()
  if version and version.Refresh then version:Refresh() end
end

local function build()
  window = CreateFrame("Frame", NAME, UIParent)
  local size = saved()
  window:SetSize(math.max(WIDTH, math.min(MAX_WIDTH, tonumber(size.width) or WIDTH)),
    math.max(HEIGHT, math.min(MAX_HEIGHT, tonumber(size.height) or HEIGHT)))
  window:SetResizable(true)
  setSizeBounds(MAX_WIDTH, MAX_HEIGHT)
  window:SetScript("OnSizeChanged", fitPages)
  window:SetFrameStrata(ui.WINDOW_STRATA)
  window:SetToplevel(true)
  window:SetClampedToScreen(true)
  ui.addWindow(window) -- the size picked on the Settings tab
  window.onScaled = savePosition -- kept where it is on screen, at the new size
  window:EnableMouse(true)
  window:SetMovable(true)
  window:RegisterForDrag("LeftButton")
  window:SetScript("OnDragStart", startDrag)
  window:SetScript("OnDragStop", savePosition)
  local s = saved()
  if s.point then window:SetPoint(s.point, UIParent, s.relative or s.point, s.x or 0, s.y or 0)
  else window:SetPoint("CENTER", UIParent, "CENTER", 0, 40) end
  if UISpecialFrames then table.insert(UISpecialFrames, NAME) end -- Esc closes it

  ui.box(window, ui.COLOR.window, ui.COLOR.border)

  -- The tabs down the left and the page's name over it (Shell.lua), the version beside the name.
  for _, t in ipairs(TABS) do tabs[t.key] = {} end
  local title = ns.buildRail(window, TABS, function(key) selectTab(key) end, TITLE_BAR)
  version = buildVersion()
  version:SetPoint("LEFT", title, "RIGHT", 8, -1)

  local close = closeButton(window, function() window:Hide() end)
  local author = ui.text(window, "GameFontDisableSmall", ui.author())
  author:SetPoint("RIGHT", close, "LEFT", -4, 0)
  ns.headerEndsAt(author) -- Shell.lua: the calendar and the Incognito chip stay left of it

  area = CreateFrame("Frame", nil, window)
  area:SetPoint("TOPLEFT", ns.RAIL_WIDTH + 8, -(TITLE_BAR + TAB_BAR + 4))
  area:SetPoint("BOTTOMRIGHT", -8, 8)
  resizeGrip():SetFrameLevel((area:GetFrameLevel() or 1) + 10)
end

-- Opens the window on a tab (a key of TABS), or the last one open.
function ns.openWindow(tab)
  if not window then build() end
  version:Refresh()
  selectTab(tab or current or saved().tab)
  window:Show()
  window:Raise() -- in front of other HIGH frames (the game's settings panel) until something else is clicked
end

function ns.windowShown() return window ~= nil and window:IsShown() end

function ns.toggleWindow()
  if ns.windowShown() then window:Hide() else ns.openWindow() end
end
