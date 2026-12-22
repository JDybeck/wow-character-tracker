-- luacheck settings for the addon (CI runs `luacheck addon/WoWCharacterTracker`, see tests.yml).
std = "lua51"
max_line_length = false
-- The WoW API is all globals, so reading an unknown global is fine (113).
-- `local ADDON, ns = ...` is the same first line in every file (211/ADDON), and handlers keep the
-- arguments the game passes even when they don't use them (212).
ignore = { "113", "211/ADDON", "212" }
-- What the addon itself defines or changes globally: its saved variables, the slash command, the
-- map pin mixin, and the files the app writes (Settings.lua, Portraits.lua).
globals = {
  "WoWCharacterTrackerDB", "WoWCharacterTrackerSettings", "WoWCharacterTrackerPortraits", "WoWCharacterTrackerPortraitsWhole", "WoWCharacterTrackerCrests",
  "WoWCharacterTrackerFriendPinMixin", "SLASH_CHARACTERTRACKER1", "SLASH_CHARACTERTRACKER2",
  "SlashCmdList", "StaticPopupDialogs",
}
