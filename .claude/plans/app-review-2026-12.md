# Companion app review and plan (v0.46.1, main @ 27467c5)

Scope: `companion/WoWCharacterTracker` (WPF, .NET 10) and its tests. Read-only review from code. Nothing was run on Windows. On Linux, the test project builds with no warnings (`-p:EnableWindowsTargeting=true`). `dotnet vstest` gives 1,168 passed and 57 failed. All 57 are WPF or imaging tests that fail on Linux on main too: LiveGrid 19, ItemKind 11, FriendsViewModel 10 and so on. A build with `AnalysisLevel=latest-recommended` raised nothing serious. Its only useful hints were CA1001 (App, FlavorViewModel and StreamViewModel own disposables) and CA1806 (`DwmSetWindowAttribute` result ignored).

Confidence labels: **verified**: read in the code, the behaviour follows directly. **likely**: follows from the code, but its size or exact effect depends on runtime. **to measure**: needs a Windows run, and the method is given.

---

## 1. Summary

The app is in good shape for a hand-written WPF app. One `HttpClient` serves every request, and each call brings its own timeout. Reading and posting run under separate gates. Live reads are coalesced to one UI rebuild at a time. The Items page only builds while it's on screen, pages are lazy, Wowhead lookups run off the UI thread with a cap of 6 at a time, frozen brushes are cached, and day history is written in the background. Most of the earlier speed work (#167, #169) held.

The biggest remaining cost is still **R1: every live event rebuilds every view model on the UI thread**. That covers own and friends' rows, the level board, stats, the Home feed and the stream card, plus some disk probes. It also has a user-visible side effect the #170 note didn't name (**U1**). A live event wipes what the player is touching: focus in the Notes box, an open Share popup, and a built Gear tab. The bank part of the Gear tab was measured by the author at over a second to build.

The cheapest big wins:
- **R2**: "Sync now" and "Add webhook" parse the saved file with MoonSharp on the UI thread. Size S.
- **M1** and **M3**: the per-second double listing of the Screenshots folder, and a full process snapshot (including every thread on the system) every 3 s forever. Both S, and they matter most for "near zero when idle".
- **R4**: every settings click writes `config.json`, often `Settings.lua` too, with `fsync`, on the UI thread.

On structure, the rules mostly hold, with a few clear breaks:
- Services reach up into ViewModels and Ui (`DiscordPoster`, `ArmoryExport`, `AddonPortraits`, `AppCaches`).
- `Config` does its own I/O.
- About 16 static classes hold mutable state with no naming rule.

The main risk in the plan is the R1/U1 work. It is staged so that each step is small and checked on a real PC, and characterization tests come before the first step.

---

## 2. Hot paths traced (what runs on which thread)

**App start** (`App.xaml.cs:20-90`, `MainViewModel.cs:222-265`)
1. UI thread, before the window exists: mutex, `Updater.CleanUp` (file deletes), `StartMenu.Apply` (COM `ShellLink` load/save, `App.xaml.cs:43`), `MainViewModel` ctor, `MainWindow` `InitializeComponent`. That builds Header, Rail, ConsolePanel, SetupHelper, and also SharingPage (with Discord and Stream panels), SettingsPage, UninstallPage and DataPage, which are not lazy (`MainWindow.xaml:169-172`). Then the tray icon and `window.Show()` (queued).
2. UI thread, still inside `OnStartup`, because `StartAsync` runs synchronously until its first `await`:
   - `Config.Load` (JSON) and `Autostart.Apply` (registry).
   - One `FlavorViewModel` per game, then `SelectedFlavor` (theme, search, Discord refresh) and `Stream.Apply` (may start `HttpListener` and write the stream text files).
   - `tab.Start()` for each game that's on (`FlavorViewModel.cs:780-890`): folder detection, `.build.info` read three times (`ClientVersion` at :855, `Product` at :856, `InterfaceVersion` at :902), and `AddonInstaller.MatchesBundled`. That reads all 40 addon files (~670 KB) and compares them with the embedded copies (`AddonInstaller.cs:78-104`). Then `WriteAddonSettings` (reads and maybe writes `Settings.lua`), the `Tracker` ctor, and `FileSystemWatcher` on `WTF` with subdirectories.
   - All of this happens before the first frame.
3. Thread pool: `Tracker.Start` runs `Task.Run(SyncAsync)` (`Tracker.cs:122`). That's a MoonSharp parse of each account's saved file, then `ScreenshotChannel.Start` (lists the Screenshots folder).
4. UI thread: the first `DataChanged` leads to `ShowData` (R1). This is "the short stall while the character list is built" that the window fade hides (`MainWindow.xaml.cs:25-26`).
5. UI continuations: `CheckDiscordAsync` (network awaits), then `Updates.StartAsync`.

**Live event from the addon** (`ScreenshotChannel.cs:82-131`, then `Tracker.cs:125-220`, then `FlavorViewModel.cs:869-873` and `1091-1179`)
1. Timer or watcher thread: `Poll` lists the folder twice (`*.jp*g`, `*.png`), reads the new file, decodes the whole frame (`GridDecoder.Load`, OnLoad), crops up to 4 corners, parses the payload, and deletes the file. For a check-in it also crops a portrait and writes it to disk (`CharacterArt.SavePortrait`).
2. Same thread: `Tracker.OnLiveEntry`, then `SyncAsync`, then `ReadAll`. That's a merge of all cached per-account data plus live entries (one pass over every event). `DataChanged` fires, and a coalesced `OnUi(ShowQueued)` follows.
3. UI thread: `ShowData`:
   - Domain merges (notes, nicknames, friend order, in-game settings, own picks, share), which may `Config.Save` and write `Settings.lua`.
   - `CharacterRow.Build` (own), `Characters.Clear()` plus N `Add`, `LoadPictureAsync` per row.
   - `Friends.Show`: `CharacterRow.Build` per friend contact, `AddRaces`, cards, contact rows, `Professions.Show`, and a second `Professions.Show` through `RowsShown`.
   - `AddLevelBoard` (`LevelStats.Timed` per row again), `Stats.Show` with `DayHistory.Add` (the first call reads `days-<game>.json` synchronously, `DayHistory.cs:23`), and `Leaderboards.Build`.
   - `RefreshHome`: `Wow.IsRunning`, `StreamSnapshot.Build`, `TodayStats` twice over all events, two feeds of 30 rows each with a full sort of all events, and an `EventShots.Find` disk probe per feed row through `HasShot` (R5).
   - `Stream.Update` (with the overlay on: `StreamFiles.Write` sync I/O) and `QueueAddonPortraits`.
   - `CheckReloaded` (`NewestSavedFile`: a disk stat per account).
4. Thread pool, 3 s later: `WriteAddonPortraitsAsync` reads all 128 slot files to compare (M4).
5. Thread pool: `PostLatestAsync`. See "Discord post with screenshot" below.

**SavedVariables reload** (`/reload` or logout)
- The watcher thread gets `Changed`, then `Schedule` (`Tracker.cs:153-166`). After a 1 s debounce on the pool: `SyncAsync`, then `ReadAll`, then `Read` (MoonSharp `DoString` of the whole file for the changed account only, `SavedVariables.cs:17-18`).
- From there it's the same UI path as a live event: one `ShowData`. Posting runs on the pool.
- Safety net: a `Timer` every minute per game (`Tracker.cs:112-118`) does the same read when the game runs. If nothing changed, it raises no `DataChanged`.

**Page or tab switch** (`MainViewModel.cs:31-42`, `164-190`, `LazyPage.cs`)
- UI thread only. The first show of a page builds it (`LazyPage.Build`). After that only `Visibility` flips, plus the slide (`Motion.Slide`, 220 ms).
- A game tab switch also runs `Appearance.Apply` (theme dictionaries), `Discord.Refresh`, `Search.Refresh` and a debounced save.
- Items is built only when shown (`ItemsViewModel.cs:133-150`). This path is fine.

**Discord post with screenshot** (`Tracker.cs:315-385`, `DiscordPoster.cs:19-88`, `DiscordWebhook.cs:85-146`)
1. Pool thread (from the tracker): `FindScreenshotAsync`. For an event under 30 s old it waits up to 15 × 1 s. Each try uses `ScreenshotFileFor` on a folder listing cached for 1 s, with a binary search (`Tracker.cs:458-495`).
2. Pool thread: `post(w, e, shot)` calls `DiscordPoster.PostAsync`.
   - `CharacterPicture.StandardAsync` (network or cache).
   - `ItemTooltipImage.RenderAsync`: Wowhead lookup on the pool, then **layout, render and PNG encode on the UI thread** at Background priority (`ItemTooltipImage.cs:41`).
   - `ScreenshotBytesAsync` (async read, kept for the next webhook) and a multipart upload with a 60 s timeout.
   - On HTTP 413: `ImageShrinker` in `Task.Run` (full decode plus up to 5 encodes).
   - Retries happen only on 429, with `Retry-After`, at most 3 times. No retry storm.
3. Pool thread: `posted-<game>.json` is rewritten whole with fsync when it grew. `Posted` raises `OnUi(Home.MarkPosted)`.
4. Exception: "Sync now", "Add webhook" and the in-app Post buttons start on the UI thread. For Sync now and Add webhook, the read and the posting run is UI-bound until the first real await (R2). The Post buttons only post, but `CardImage` renders on the UI thread by design.

**Stream overlay serving a frame** (`OverlayServer.cs:78-118`, `StreamViewModel.cs:341-372`)
- Pool thread: `HttpListener` loop. The page asks for `/state` every 2 s (`overlay.html:305-306`). Each request serializes the current immutable snapshot. That's cheap and fine.
- UI thread: the snapshot is rebuilt in `Stream.Update` on every `ShowData`, then `StreamFiles.Write`: 13 `File.Exists`, plus atomic writes with fsync for the files whose text changed (R6).

**Idle (window in tray, WoW closed)**
- `GameWatcher` runs `Process.GetProcesses()` every 3 s (M3).
- Each game's `ScreenshotChannel` timer wakes every 1 s. With no game running it does `Watch()` and a cached running check, but no poll.
- Each `Tracker` safety net ticks every minute. Recap timer every 5 min, update check every 6 h.

---

## 3. Findings by area

### 3.1 Responsiveness

**R1. Every live event rebuilds all view state on the UI thread.**
`FlavorViewModel.cs:1091-1179` (`ShowData`), called through `:869-873`. Also `FriendsViewModel.cs:67-149` and `HomeViewModel.cs:56-138`.
- Evidence (one `ShowData`, all on the dispatcher):
  - `CharacterRow.Build` over all own events (`CharacterRow.cs:476-581`): about 6 GroupBy/ToDictionary passes, then per row sorts, highlight rows and leveling.
  - `CharacterRow.Build` again per friend contact (`FriendsViewModel.cs:76-77`) and `AddRaces` (`:101-119`).
  - `LevelStats.Timed` again per row for the level board (`FlavorViewModel.cs:1073-1078`), `Stats.Show` and `Leaderboards.Build` (`StatsViewModel.cs:93-124`).
  - `TodayStats.Build` plus `ByCharacter`, `StreamSnapshot.Build`, and a full sort of all events twice for the two feeds (`HomeViewModel.cs:70-82`, `117-121`).
  - `Stream.Update`, plus file I/O: `NewestSavedFile` (`:95-107`), `Wow.IsRunning` (`:1084`), the `HasShot` probes (R5) and `StreamFiles.Write` (R6).
  - All collections use `Clear()` plus `Add` loops: `Characters` (`:1143-1156`), friends' `Characters`, `Cards`, `ContactRows`, Home `Feed`, `FriendFeed`, `Friends` and `OtherToday`. That's one `CollectionChanged` per item, and a new container for every visible row.
- Roughly 15 passes over the event list, and every row and highlight object rebuilt, per live event.
- User impact: a hitch in the app window on every ding, loot or kill. It grows with history size and number of friends. It is also the cause of U1.
- #170 item 1 covers "reuse rows". The plan stages it (section 6).
- Confidence: verified (path). Cost: to measure. Put a `Stopwatch` around `ShowData`, log anything over 16 ms, and run `/wct test` ten times on a big account. Then use PerfView "Thread Time" on the UI thread.
- Size: L in total (M + M + M in steps).

**R2. "Sync now" and "Add webhook" parse the saved file and run posting on the UI thread.**
`MainViewModel.cs:370` (`await tracker.SyncAsync(report: true)`), `DiscordViewModel.cs:161`, `Tracker.cs:171-178`.
- `gate.WaitAsync()` finishes synchronously when free. So `ReadAll`, then `Read`, then `SavedVariables.Read` (`SavedVariables.cs:17-18`, a MoonSharp `DoString` of the whole file) all run on the caller's thread.
- After that, `PostLatestAsync` also starts there: `ReadPosted`, `Files.WriteAtomic` with fsync, `KeepShots`, a Screenshots folder listing, and the hourly `EventShots.Purge` folder walk. Its continuations resume on the UI context.
- User impact: the window freezes right after Sync now when the game has just written the file. The spinner meant to show progress (`SettingsPage.xaml:207-233`) freezes with it. The same happens after adding a webhook.
- Confidence: verified. Size: S (`await Task.Run(() => tracker.SyncAsync(true))`, or `await Task.Yield()` plus `ConfigureAwait(false)` inside `Tracker`).

**R3. Startup does per-game disk work and builds hidden pages before the first frame.**
`App.xaml.cs:42-44`, `66-72`, `MainViewModel.cs:241-256`, `FlavorViewModel.cs:780-899`, `AddonInstaller.cs:78-104`, `MainWindow.xaml:169-172`.
- Evidence: see the start trace in section 2.
- `MatchesBundled` reads and decodes about 670 KB per game that's on, and the embedded copy too.
- About 1,500 lines of Sharing, Discord, Stream, Settings, Data and Uninstall XAML are instantiated while collapsed, though the per-game pages are lazy (LazyPage, "cut ~0.7 s").
- `StartMenu.Apply` makes a COM call before the window is created.
- User impact: time to first paint, and to a responsive window, when WoW starts the app.
- Confidence: likely. To measure: log `DateTime.Now - Process.GetCurrentProcess().StartTime` at `ContentRendered` and at the first `ShowData`, over 5 cold starts with 1 and with 2 games on.
- Size: M.

**R4. Settings clicks write `config.json`, often `Settings.lua` too, with fsync, on the UI thread.**
`Config.cs:362`, `Files.cs:30-47` (`Flush(flushToDisk: true)`), `FlavorViewModel.cs:64-69` (`AddonSettingsChanged` is `Config.Save` + `WriteAddonSettings` + `HintReload`), `:246-284` (every posting toggle), `MainViewModel.cs:126`, `147`, `308`, `322`, `334`, `549`, `571`.
- 42 `Save()` call sites, all synchronous: an indented JSON serialize, then a write, then `FlushFileBuffers`.
- `WriteAddonSettings` reads `Settings.lua` back and rewrites it if changed (`AddonInstaller.cs:190`). `HintReload` calls `Wow.IsRunning`, which can take a fresh process snapshot (M3).
- Typed fields are already debounced (`SaveSoon`). Clicks are not.
- User impact: each toggle on the Sharing table waits on the disk, typically a few ms. On an HDD, or while WoW is writing, it can reach tens to hundreds of ms.
- Confidence: likely. To measure: a `Stopwatch` around the setter body on an HDD PC, and with WoW loading.
- Size: M (a `ConfigStore` that serializes on the UI thread and writes on a background queue, flushed on every quit path).

**R5. "Show screenshot" probes the disk on the UI thread for every rebuilt highlight row.**
`HighlightRow.cs:24-33`, `EventShots.cs:28-36`, `HomePage.xaml:122`, `Templates.xaml:73`.
- `HasShot` calls `EventShots.Find` lazily for each row that's bound. That's up to 2 games × 3 extensions `File.Exists`, plus `Tracker.Describe` string building per probe.
- Home rebuilds 2 × 30 feed rows on every live event (R1), so it can be up to about 360 stats per event, on the dispatcher.
- New with 6e9adee (moments' Show screenshot).
- User impact: a small hitch per event, larger on an HDD or a synced folder.
- Confidence: verified (path). Cost: to measure.
- Size: S (remember the result per event id in `EventShots`: set it on `Keep` and clear it on `Purge`, or look it up in the background while building rows).

**R6. Other I/O and encoding on the UI thread.**
- `Ui/ImageCache.cs:26-62`: the `WebImage` converter calls `File.Exists` + `GetLastWriteTimeUtc` per portrait binding (rebuilt every event). The first use of a portrait or disk-kept icon is `File.ReadAllBytes` plus a decode on the UI thread (`:42`, `:49`). `Keep` (`:121-128`) PNG-encodes and fsyncs on `DownloadCompleted`, also on the UI thread.
- `StreamViewModel.cs:350-357` and `StreamFiles.cs:35-53`: 13 `File.Exists` plus fsync'd writes per refresh while the overlay is on.
- `ItemTooltipImage.cs:41`: render and PNG encode of a 2× tooltip on the UI thread for every loot or mount post. Rendering must be there, but encoding a frozen `RenderTargetBitmap` can move to the pool.
- User impact: small hitches during play, mostly when streaming. Confidence: verified (location). Cost: to measure. Size: S each.

**R7. The tracker thread reads config lists that the UI changes in place.**
`FlavorViewModel.cs:865-866` (`webhooks`/`webhooksFor` lambdas run on the tracker thread), `Config.cs:164-182` (`ActiveWebhooks`/`WebhooksFor` enumerate `Webhooks` and read `ActiveWebhookIds`), `Config.cs:41-42` (`TagsOf`). They're changed in place on the UI thread by `Config.SetActive` (`:186-191`), `MainViewModel.SetTag` (`:543-550`) and `DiscordViewModel.cs:146`.
- `Ignored` and the followed set are already replaced instead of mutated, which shows the author knows the pattern. These lists were missed.
- User impact: rare. Adding a webhook or tag while a posting run is choosing webhooks can throw "Collection was modified". That's caught as "Sync failed", and the post is retried at the next sync. No double post.
- Confidence: likely (a race, rare). Size: S–M (copy-on-write for these lists, or hand the tracker an immutable `PostingSnapshot` rebuilt on change).

### 3.2 Resource use

**M1. The Screenshots folder is listed twice a second per running game, hashing every path.**
`ScreenshotChannel.cs:32` (1 s timer), `:89-91` (two `EnumerateFiles` plus `seen.ContainsKey` per file).
- The watcher already reacts within 40 ms (`:56-58`). The 1 s poll is the safety net.
- With 3,000 screenshots that's about 6,000 path strings and case-insensitive hashes per second: roughly 20 million allocations over a 4-hour session, plus a timer wake every second per game even with the game closed.
- Not the #170 "faster `ScreenshotFileFor`" item, which is already done (see section 6).
- Confidence: verified (path). Cost: to measure with `dotnet-counters monitor -n WoWCharacterTracker --counters System.Runtime` (alloc-rate, gen-0 count, cpu-usage) in game, standing still, for 10 min, with a big Screenshots folder.
- Size: S. List once (`DirectoryInfo.EnumerateFiles`, filter by extension and by `LastWriteTimeUtc` newer than the last poll, which costs no extra syscalls). Poll fast only for a few seconds after a watcher event or while a file is "waiting", otherwise every 10–15 s. Stop the timer while no game runs and let `GameWatcher` restart it.

**M2. Every new screenshot is decoded whole, at native size.**
`GridDecoder.cs:193-203` (`BitmapCacheOption.OnLoad`, full frame), `:229-235` (a new 1000×400×4 = 1.6 MB buffer per corner tried), `ScreenshotChannel.cs:94-97` (also reads the whole file into a new `byte[]`).
- That applies to data shots, the moment screenshots the addon takes, and the player's own screenshots.
- A 2560×1440 frame is about 14.7 MB, and 4K about 33 MB. Both land on the large object heap, which drives gen-2 GCs.
- User impact: memory spikes and gen-2 pauses on the pool during play (not on the UI thread).
- Confidence: likely. To measure: `dotnet-counters` (`loh-size`, `gen-2-gc-count`) while taking 20 screenshots in game. PerfView GC stats.
- Size: M (decode with `BitmapCacheOption.None` and crop before `CopyPixels`, so WIC only decodes the needed rows for top corners; rent the corner buffer from `ArrayPool`; keep `LiveGridTests` green on Windows).

**M3. A full process snapshot runs every 3 s forever, including every thread on the system.**
`GameWatcher.cs:12-18`, `GameProcesses.cs:41-58`.
- `Process.GetProcesses()` builds `Process` and `ProcessInfo` objects, including a `ThreadInfo` per thread system-wide (thousands), even with the app in the tray and WoW closed.
- The comment there says six lookups per tick cost about 2% CPU. One lookup is still not "near zero".
- User impact: idle CPU and allocation all day, since the app starts at login.
- Confidence: likely. To measure: Task Manager CPU and `dotnet-counters` (cpu-usage, alloc-rate) for 30 min hidden, WoW closed.
- Size: S–M (`CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS)` with `Process32FirstW/NextW` compares exe names only, with no thread data or `Process` objects. Resolve the folder only for matches, as today).

**M4. Addon portraits: all 128 slot files are re-read after every sync, and a cache keyed by write time grows.**
`FlavorViewModel.cs:130-165` (queued from every `ShowData`, `:1162`), `AddonPortraits.cs:131-138` (`File.ReadAllBytes` of each of 128 slots, 16 KB each, to compare), `:104-114` (`Converted` keyed by `path|writeTicks`, never trimmed).
- Each live event costs about 2 MB of reads plus about 130 stats, 3 s later, on the pool.
- Every check-in rewrites the portrait, which adds a new 16 KB entry to `Converted`.
- User impact: disk activity during play, plus slow, small memory growth.
- Confidence: verified. Size: S (skip the run when the `who` list and source keys equal the last run's; remember the bytes written per slot in memory; drop older keys for the same path).

### 3.3 UI and UX

**U1. A live event resets what the player is working with.**
`ShowData` (`FlavorViewModel.cs:1143-1158`) replaces the selected `CharacterRow` with a new instance, so the details template (`CharactersPage.xaml:183-200`) is rebuilt:
- The **Notes** text box (`CharacterNotes.xaml:16`) is recreated mid-typing, so keyboard focus and caret are lost. The text itself survives because it's saved per keystroke.
- The **Gear** tab: `KeepGearFrom` (`CharacterRow.cs:234-239`) keeps the built `CharacterGear`, whose `Bank` is already full. The new view then builds every bank tab at once. The author measured this at "over a second" (`CharacterGear.cs:46-49`), and the incremental `FillBank` doesn't run again.
- **Home**'s level-share popup (`HomePage.xaml:93-96`, bound to a `MomentRow` that's replaced) closes. Hover and tooltips on rebuilt rows drop.

User impact: typing a note or looking at the bank while playing breaks on every ding or loot. On a big Retail bank it's likely a visible freeze of about 1 s per event.

Confidence: verified (code path). The freeze length is to measure: open a Retail character's Gear tab with a full bank, run `/wct test`, and time it with a `Stopwatch` in `ShowData` or with a PerfView UI-thread trace. Size: part of the R1 steps.

**U2. Keyboard focus is invisible or unreachable, and screen-reader semantics are thin.**
- `ButtonBase` (`Controls.xaml:227-253`), `PageTab` (`Templates.xaml:459-487`), `SegmentButton` (`:496-518`) and the chips (`Controls.xaml:52-125`) have no `IsKeyboardFocused` or `IsPressed` state. The default focus rectangle is black dots on `#020617`, effectively invisible.
- `SortHeader` is `Focusable=False` (`Controls.xaml:197`), and there are 65 `Focusable="False"` across the XAML.
- Only 22 `AutomationProperties.Name` exist for 25 TextBoxes and many icon-only buttons.
- Page tabs and segments are Buttons with `Tag="active"`, so UIA can't tell which page is open.
- These are exactly the top items of the 2026-11-28 accessibility review, which the project memory records as "nothing implemented". They are still open on main.
- User impact: keyboard-only and screen-reader users can't follow the app.
- Confidence: verified (code). The visual check is to verify: Tab through each page on Windows, and check with Narrator or Accessibility Insights.
- Size: M.

**U3. Hard-coded colours bypass the tokens and the per-game theme.**
- 40 hex values in `Templates.xaml` and 26 in `Controls.xaml`. Examples: `ButtonBase` uses `#1E293B` and `#334155` (`Controls.xaml:231-245`), and the chips use `#94A3B8`, `#CBD5E1` and `#64748B` (`:57-61`, `:84-88`, `:113-119`). These are the values of `Muted`, `TextSoft` and two untokenized slates, so `Theme.cs` can't recolor them per game.
- The credit line hard-codes `#9146FF` and `#F87171` (the latter is the `Red` value, `MainWindow.xaml:186,199`).
- Separately, the review's Rare and Shaman blue `#0070DD` is still used as text (`GameColors.cs:9,23`, `HighlightRow.cs:84`). It's about 3.9:1 on `Card` `#0A1121`, below 4.5:1.
- User impact: inconsistent hover and borders across game themes, and one colour below AA.
- Confidence: verified. Size: S–M.

**U4. There is no type scale or radius tokens.**
- 20 distinct font sizes are in use (189× 12, 117× 13, 91× 11, plus 12.5, 11.5, 13.5, 15, 17…), and at least 12 corner radii, with no `x:Key` resources for either.
- The 11 px floor from PR #153 held for text. Below 11 there are only glyphs, plus the 8 px sort arrow (`Controls.xaml:204`) and a 9 px chevron.
- User impact: slight visual noise, and every new screen picks its own numbers.
- Confidence: verified. Size: M (5 sizes and 4 radii as tokens in `Palette.xaml`, then replace mechanically).

**U5. Motion runs 220–300 ms and ignores Windows' "Show animations" setting.**
`Motion.cs:29-30` (220 and 280 ms), `MainWindow.xaml.cs:33` (300 ms window fade), `MainViewModel.cs:225` (only the app setting turns motion off; `SystemParameters.ClientAreaAnimation` is never read).
- User impact: slides feel slow against the ≤150 ms target, and people who turned animations off in Windows still get them.
- Confidence: verified. Size: S.

**U6. "?" and "-" placeholders break the no-meaningless-data rule.**
- `CharacterRow.cs:558`: level history shows "?" when the time is unknown (`CharacterLeveling.xaml:96`).
- `:518` falls back to a name of "?", and `:341` to an initial of "?".
- "-" shows for item level, gold, played, last seen, talents and zone (`:196`, `:342`, `:357-361`), as seen in `CharacterRowView.xaml:97,109` and the Home hero zone line (`HomePage.xaml:236`).
- Confidence: verified. Size: S (hide the cell or line instead; drop history rows with no time, or show only the date).

### 3.4 Code structure and conventions

**C1. `ShowData` mixes domain sync with view building.**
`FlavorViewModel.cs:1094-1095`, `1117-1126`, `1183-1191`, `1271-1279`.
- The UI rebuild also takes newer notes, nicknames, friend order, in-game settings, own picks, share settings, cleanups and the stress-test cleanup. These write config and `Settings.lua`.
- That's game-data merging, which belongs with the tracker read. While it sits here, the rebuild can't be moved off the UI thread or deferred.
- Confidence: verified. Size: M (a `GameSync` service run once per read, before `DataChanged`, returning what changed for the log and save).

**C2. Some dependencies point upward or across layers.**
- Services use ViewModels: `DiscordPoster.cs:109,130,159-206` (`CharacterRow`, `SpecBuildRow`) and `ArmoryExport.cs:23,39`.
- Services use Ui: `DiscordPoster.cs:32` (`ItemTooltipImage`), `AddonPortraits.cs:112` and `AppCaches.cs:8,16` (`ImageCache`).
- A Service uses WPF application types: `OverlayServer.cs:30` (`System.Windows.Application.GetResourceStream` for the logo).
- Infrastructure uses Models: `JsonFileCache.cs:37` (`Config.Dir`).
- Models do I/O: `Config.cs:195-362` (`Dir`, `Load` with `File.Move`, `Save`).
- Infrastructure holds a WPF helper: `ClipboardText.cs`.
- Confidence: verified. Size: M in total; each move is S.

**C3. The oversized files mix roles.**
- `FlavorViewModel.cs` (1,320 lines) holds the Sharing page's bindable settings (`:244-700`), the recap, folder and addon install (`:780-954`), Discord checks, the data pipeline (`:984-1179`) and character actions.
- `MainViewModel.cs` (659) holds window state, about 30 commands, tags, posting from the app, notes and friend order.
- `CharacterRow.cs` (609) holds the row data, `Build` (`:476-581`), picture choice and the recipe book.
- `Tracker.cs` (604) holds reading and merging, posting and the posted store, plus screenshot finding and keeping.
- Splitting into partials would hide this, not fix it. Split by role instead (section 4).
- Confidence: verified. Size: M per file.

**C4. Hidden singletons: static classes hold mutable state with no naming rule.**
- Of 81 static classes, about 16 hold mutable state: `Wowhead` (`Lookups`, `Searches`), `RaiderIo`, `Ui/ImageCache` (`Shown`, `Loads`), `GameProcesses`, `EventShots` (`games`, `keptById`), `StreamFiles.Written` (a plain `Dictionary`, UI-only by luck), `Realms.known`, `CharacterArt.UrlExists`, `AddonPortraits.Converted`, `Enchants.Maps`, `ItemTooltipImage.Drawn`, `DayHistory.Writes`, `Wow.Exes`, `Motion`, `Theme`, `Log`.
- `DiscordPoster` (an instance class) also keeps static state: `TooLargeFrom` and `lastShot`.
- The names don't say "cache" or "store", so callers can't tell what holds memory or needs clearing.
- Confidence: verified. Size: S (rules plus small renames; see section 4).

**C5. Commands are recreated on every property get.**
`FlavorViewModel.cs:78,329,330,374,379,382,719,720`, `MainViewModel.cs:155,296` (`public ICommand X => new RelayCommand(...)`).
- `PostingReplaced` calls `Raise(string.Empty)` (`FlavorViewModel.cs:703`), so every binding re-reads them and gets a fresh command plus a `RequerySuggested` subscription.
- Elsewhere in the same files, the `??=` pattern is used.
- Confidence: verified. Size: S.

**C6. Crash diagnostics are thin.**
`App.xaml.cs:124-128` logs only `e.Exception.Message`, and sends it only to the in-memory console, capped at 300 lines (`MainViewModel.cs:23-28`). `TaskScheduler.UnobservedTaskException` isn't hooked.
- User impact: when someone reports "it froze" or "it stopped posting", there's no stack or history to look at.
- Confidence: verified. Size: S (errors with stack to a capped rolling `log.txt`, e.g. 256 KB, written in the background).

### 3.5 Tests

**T1. The live path is untested end to end.**
Nothing drives "a grid PNG appears in a temp Screenshots folder, then `ScreenshotChannel`, then `Tracker`, then `DataChanged`". `LiveGridTests` cover only the decoder, and only on Windows. This is needed before M1 or M2.

**T2. There is one posting test** (`TrackerPostingTests.cs`, ordering under a slow webhook). Missing:
- No repost after a restart (`posted-*.json` read back).
- Partial webhook failure retried only to the failed webhook.
- A broken `posted` file becomes `.broken` and the run is treated as a first run.
- The first-run flood skip, incognito windows, and dispose mid-batch.

These guard against double posting, the worst failure for the author's users. They are needed before R2, R7 or any Tracker split.

**T3. No characterization tests cover `ShowData`'s output** (rows, order, friends, Home feed, stats for a fixture `TrackerData`). These are the safety net for every R1/U1 step and for splitting `FlavorViewModel`.

**T4. Nothing tests that the UI thread is kept free.** A test with a single-thread `SynchronizationContext` can assert that `SyncAsync(report: true)` doesn't parse on that context (R2), and that the view-state builder runs without a dispatcher.

**T5. Store and write tests** (once `ConfigStore` exists): saves coalesce and the last state wins, everything is flushed on `Shutdown` and on each quit path, and nothing is written after Uninstall removed the data folder.

**T6. An architecture test enforces section 4**: a source-text scan in the style of the existing addon-source tests.

---

## 4. Proposed convention rules (ready to paste into a contributing note)

**Folders and dependency direction**
- `Views/`, `Themes/`: XAML. Code-behind only for view-only behaviour (focus, scrolling, drag visuals).
- `Ui/`: WPF-only helpers (converters, attached behaviours, rendering controls to images, theme). Used by Views and ViewModels, never by Services or Models.
- `ViewModels/`: view state and commands. They call Services, and never `File`, `Directory`, `Web` or `Process` directly. WPF types are allowed only as bindable values (`ICommand`, frozen `Brush`, `ImageSource`). Touch the dispatcher only through `MainViewModel.OnUi`, once per batch.
- `Services/`: talks to the outside world (game folders, web, Discord, processes, OS), or owns long-lived domain state. Never references ViewModels or Ui.
  - **Imaging exception:** `System.Windows.Media` and `System.Windows.Media.Imaging` (decode, crop, encode, frozen bitmaps) are allowed.
  - Never allowed: `Dispatcher`, `Application`, controls, or anything that needs the UI thread.
- `Models/`: plain data, settings and parse results. No I/O, no `System.Windows`, no static mutable state.
- `Infrastructure/`: app-agnostic plumbing (files, web, log, JSON cache, `Observable`/`RelayCommand`). It references no other app folder. Paths are passed in, not read from `Config`.
- Direction: Views → ViewModels → Services → Models. Ui is beside the Views and ViewModels. Infrastructure is below everything. Nothing points back up.

**Names**
- **Service**: has a job and a lifetime (`Tracker`, `DiscordWebhook`, `OverlayServer`). Named for the job, without the "Service" suffix.
- **Store**: owns state that must persist (`ConfigStore`, `PostedStore`, `DayHistory`). Loads lazily, writes through `Files.WriteAtomic` off the UI thread, debounced, and flushes on every quit path.
- **Cache**: holds things that can be thrown away and fetched again (`Wowhead`'s cache, `ImageCache`, `JsonFileCache`). Must be thread-safe, have `Clear()`, and state its bound in a comment ("unbounded: small icons, cleared on the Data page" is fine; silence isn't).
- **No "Helper", "Utils" or "Manager".** A pure static class is named for what it knows (`Format`, `Realms`, `LevelStats`).

**Static classes**
- Pure static classes are fine: no I/O, no mutable static fields, time passed in.
- Static mutable state is allowed only in a `*Cache`, a `*Store`, or one of the listed process-wide singletons (`Log`, `Web`, `GameProcesses`, `Motion`, `Theme`). Each states its thread-safety.
- No static mutable state on instance classes. Move `DiscordPoster.TooLargeFrom` and `lastShot` into a small `UploadLimits` cache.

**Threading**
- Services raise events on any thread. ViewModels hop to the UI thread once per event (coalesce, as `ShowQueued` does). Long LINQ, parsing, decoding and disk I/O never run on the dispatcher.
- Data shared with a tracker thread is immutable or replaced as a whole, never changed in place.

**Enforcement**
- Add one xUnit test (T6) that reads the source files and fails when:
  - `Services/**` or `Models/**` contains `System.Windows.Controls`, `Application.Current`, `Dispatcher`, or a ViewModels or Ui type name.
  - `Models/**` contains `File.`, `Directory.`, or `Web.`.
  - `ViewModels/**` contains `File.`, `Directory.`, or `Web.` (with an allow-list while the moves land).
  - A `static` field that isn't `readonly`, or that holds a mutable collection, sits in a class not named `*Cache`/`*Store` and not in the singleton list.

**Files that would move or be renamed**

| From | To | Why |
|---|---|---|
| `Models/Config.cs` (Load/Save/Dir/migrations, `:195-362`) | `Services/ConfigStore.cs` (Config stays as data) | Models do no I/O; enables R4 |
| `Ui/ImageCache.cs` (download, disk, decode) | `Services/ImageCache.cs` (imaging exception); `WebImage` converter → `Ui/WebImage.cs` | `AddonPortraits`, `AppCaches`, `ItemTooltipImage` stop reaching into Ui |
| `Infrastructure/ClipboardText.cs` | `Ui/ClipboardText.cs` | WPF-only helper |
| `Infrastructure/JsonFileCache.cs` | same file, takes the folder in its ctor | Infrastructure stops reading `Config.Dir` |
| `Services/Streaming/OverlayServer.cs` logo | `EmbeddedResource Assets\app.ico` (LogicalName `Stream/logo.ico`) | Drops `System.Windows.Application` from Services |
| `Services/Discord/DiscordPoster.cs` `PostCharacterAsync`/`PostTalentsAsync`/`CardFields` | Take a `Models/CharacterCard` record (built by `CharacterRow.ToCard()`); item picture through an injected `Func<…, Task<byte[]?>>` | Services stop using ViewModels or Ui |
| `Services/ArmoryExport.cs` | Takes `CharacterCard` (or moves to `ViewModels/`) | Same |
| `ViewModels/CharacterRow.cs` `Build` (`:476-581`) | `ViewModels/CharacterRowBuilder.cs` | Pure builder, runs off-thread (R1) |
| `ViewModels/FlavorViewModel.cs` `:244-700` | `ViewModels/PostingSettingsViewModel.cs` (bound as `SelectedFlavor.Posting`) | Role split (C3) |
| `ViewModels/FlavorViewModel.cs` `:780-954` | `Services/AddonSetup.cs` (folder, addon check, install; returns a status record) | Off-thread startup (R3) |
| `ViewModels/FlavorViewModel.cs` `:1094-1126`, `1183-1191`, `1271-1279` | `Services/GameSync.cs` | C1 |
| `Services/Tracker.cs` `ReadPosted`/posted writes | `Services/PostedStore.cs` | Store rule; testable (T2) |
| `Services/Tracker.cs` `:397-495` (keep and find pictures) | `Services/EventShots.cs` | One owner for screenshot files |
| `DiscordPoster.TooLargeFrom`/`lastShot` | `Services/Discord/UploadLimits.cs` (cache) | Static-state rule |

Not proposed: moving the ~30 pure rule files in `Services/` (`Format`, `LevelStats`, `Leaderboards`, …) into a new `Domain/` folder. The rules above cover them, and the churn buys little (see section 7).

---

## 5. The plan (PR-sized, in order)

Each step must keep `verify.cmd` green. "Windows check" means the author on a real PC.

**PR 1: Quick UI-thread and correctness wins (S)**
- Goal: remove the plain freezes and the cheap rule breaks.
- Items:
  - R2: run `SyncAsync` off the UI thread from Sync now and Add webhook.
  - R5: cache `EventShots.Find` by event id.
  - C5: cache commands with `??=`.
  - U5: 150 ms durations, and honor `SystemParameters.ClientAreaAnimation`.
  - U6: hide "?" and "-".
  - M4: skip portrait runs that change nothing, and trim `Converted`.
- Risk: low.
- Tests first: T4 (Sync now doesn't parse on a single-thread context), an `EventShots.Find` cache test (finds after `Keep`, forgets after `Purge`), an `AddonPortraits` "no input change means no file reads" test.
- Windows check: with WoW running, `/reload`, then click Sync now at once. The spinner keeps turning. Open Home with 30 moments, run `/wct test` five times, and Process Monitor shows no `Screenshots\…` probes per event. Turn Windows animations off and confirm no slides.

**PR 2: Idle and in-game polling (S–M)**
- Goal: near-zero idle CPU, and no per-second folder walks in game.
- Items:
  - M3: Toolhelp32 snapshot in `GameProcesses`.
  - M1: a single filtered listing, the fast poll only around watcher events, and the `ScreenshotChannel` timer stopped while no game runs.
- Risk: low–medium (missing a live shot). The watcher plus a 10–15 s safety poll covers that.
- Tests first: T1 (a temp Screenshots folder gets a generated grid PNG, and `EntryReceived` fires; once with the watcher off to prove the safety poll). `GameProcesses` finds the test host process by name (Windows).
- Windows check: `dotnet-counters monitor -n WoWCharacterTracker --counters System.Runtime` for 30 min in the tray with WoW closed (cpu-usage about 0, alloc-rate about 0), then 10 min in game standing still, compared with 0.46.1. Run `/wct test` and confirm instant posting still arrives within about 1 s.

**PR 3: Config writes off the UI thread (M)**
- Goal: clicks never wait for the disk.
- Items:
  - R4: `ConfigStore` serializes on the UI thread (cheap, so it's a consistent snapshot) and writes on a background queue, coalesced.
  - `Flush()` in `Shutdown`, `QuitForUpdate` and `QuitAfterUninstall`. Uninstall must not write again (mirror `ImageCache.Save`'s data-folder check).
  - `WriteAddonSettings` joins the same queue.
  - R7: copy-on-write `Webhooks`, `ActiveWebhookIds` and `CharacterTags`.
  - C2 part: the Config I/O moves out of Models.
- Risk: medium. A lost save on a crash is limited to the last second. Order of writes matters.
- Tests first: T5, plus a "posting reads a stable webhook list while the UI adds one" test.
- Windows check: toggle 20 Sharing boxes fast, quit from the tray at once, restart, and confirm all 20 kept. Update-install path: confirm settings survive. Uninstall: confirm the data folder stays gone.

**PR 4: Smaller UI-thread I/O (S–M)**
- Goal: streaming and posting cause no hitches.
- Items, all R6:
  - `StreamFiles.Write` on a background queue.
  - `ImageCache.Get` with a per-file key cache invalidated by `CharacterArt.SavePortrait`, instead of stats per binding.
  - `Keep` encode and write moved off the UI thread.
  - `ItemTooltipImage` encodes the frozen bitmap on the pool.
- Risk: low.
- Tests first: `StreamFiles` writes only changed files, and the last writer wins.
- Windows check: overlay on with OBS reading the text files, play 10 minutes. The files update and there are no warnings. Post a loot and confirm the item picture is still right.

**PR 5: Startup (M)**
- Goal: the window paints and answers sooner.
- Items:
  - R3: `AddonSetup` runs folder detection, `.build.info` (read once), `MatchesBundled` and `WriteAddonSettings` on the pool, and posts a status record to the tab.
  - Wrap SharingPage, SettingsPage, DataPage and UninstallPage in `LazyPage`.
  - `StartMenu.Apply` after `ContentRendered`.
- Risk: medium. The setup card states and the order of "Installed the addon" logs change, and the tour (`SetupHelper`) points at elements that are now built later, so check it.
- Tests first: `AddonSetup` returns the same status as today for the four cases (not installed, older, same with other files, newer). Add a hashing shortcut for `MatchesBundled` if wanted.
- Windows check: log time to `ContentRendered` and to the first `ShowData` over 5 cold starts with 1 and 2 games on, before and after. Run the first-run tour on a clean `CHARACTERTRACKER_DATA_DIR`. Screenshot mode renders every page.

**PR 6: Data pipeline off the UI thread, part 1 (M; #170 item 1, stage A)**
- Goal: a live event costs the UI thread only the swap, not the build.
- Items:
  - C1: `GameSync` runs on the tracker thread before `DataChanged`.
  - R1 stage A: `CharacterRowBuilder` and pure builders for friends, level board, stats sources and Home data run on the pool, each returning an immutable "view data" object. `ShowData` only swaps it in. Each `ObservableCollection` gets one `Reset` (a small `ReplaceAll` on a derived collection) instead of `Clear` plus N `Add`.
  - Make `GameLookup` thread-safe (a lock around `infos`) or resolve item infos on the UI thread at swap time.
  - C3 part: `PostingSettingsViewModel` split out.
- Risk: medium. Thread-affinity bugs: anything that creates an unfrozen WPF object while building. `ClassColors` and `HighlightRow` brushes are frozen and cached, so they're fine. `IconChip` and `ItemInfo` are fine if only resolved later.
- Tests first: T3 characterization tests. Golden output for 3 fixtures (Retail with a full bank, Forever with friends, an empty account) covering rows and order, friends' cards, Home feed text, today counts and stats boards. They must be identical before and after. Also T4: the builder runs on a thread with no dispatcher.
- Windows check: Stopwatch in `ShowData` (target under 5 ms swap for a big account). PerfView UI-thread trace during 10 `/wct test`. All pages look the same with screenshot mode.

**PR 7: Keep rows the player is using (M; #170 item 1, stage B)**
- Goal: fix U1, and rebuild only what changed.
- Items:
  - R1 stage B and U1: a per-character stamp (last seen, event count and last id, inventory reference, snapshot reference). Rows with an unchanged stamp keep their instance.
  - Collections are diffed (`Move`, `Replace`, `Insert`, `Remove`), not reset.
  - For the selected character, update the changed values in place. Make the few live fields settable and raised: level, XP, zone, money, item level, last seen, highlights. Don't replace the row.
  - Same for the Home feed (diff by event id) and friend rows.
- Risk: medium–high. This is the "large WPF change" #170 named, but after PR 6 it only touches the swap.
- Tests first: diff tests (unchanged input keeps the same instances; one new event replaces exactly one row; the selected row instance survives an update). The PR 6 characterization tests stay green.
- Windows check:
  - Type in Notes while running `/wct test` every 2 s. Focus and caret stay.
  - Open the Gear tab of a Retail character with a full bank and run `/wct test`. No 1 s freeze (Stopwatch or PerfView).
  - Open Home's level-share popup and fire an event. The popup stays.

**PR 8: Keyboard and screen reader (M)**
- Items: U2.
  - A `FocusRing` token and `IsKeyboardFocused` triggers on `ButtonBase`, `PageTab`, `SegmentButton`, the chips and `DetailTab`, plus a pressed state.
  - Remove `Focusable=False` where it hides a real action (`SortHeader`, profession lines).
  - Page tabs and segments expose selection: `RadioButton` styling, or `AutomationProperties.ItemStatus`/`IsSelected`.
  - Names on icon-only buttons and TextBoxes.
- Risk: low–medium (visual).
- Tests: extend `ThemeTests`, which already parse XAML, so every `Button`/`ToggleButton` style has a focus trigger and every icon-only button has `ToolTip` or `AutomationProperties.Name`.
- Windows check: Tab through Home, Characters, Sharing and Settings with no mouse. Narrator reads page tabs as selected or not.

**PR 9: Tokens (M)**
- Items: U3 and U4.
  - Type scale (11/12/13/15/20 plus display 24/34) and radii (4/8/10/12) as resources.
  - Replace hard-coded slates with tokens (add `Line2` `#334155` and `Ghost` `#64748B` if needed), so `Theme.cs` recolors them.
  - `#0070DD` text gets the review's `#3B8FF0` text variant.
- Risk: low (visual drift).
- Tests: a `ThemeTests` rule that no `Views/*.xaml` has `Foreground="#…"` or raw `FontSize` outside the scale (with an allow-list for game quality colours).
- Windows check: screenshot mode before and after on each game theme, compared side by side.

**PR 10: Layering moves (M)**
- Items: C2 and C4 (the remaining moves in the table in section 4), C3 (`Tracker` split into `PostedStore` and `EventShots`), the `UploadLimits` cache, C6 (log file plus `UnobservedTaskException`).
- Risk: low. Mechanical, and namespaces follow folders through `GlobalUsings`.
- Tests first: T6 (architecture test, with allow-list entries removed as files move), and T2 (posting and no-duplicate cases) before touching `Tracker`.
- Windows check: a normal play session. Posts go out once each, and the overlay works.

**PR 11: Decode less per screenshot (M; measure first)**
- Items: M2 (decode without OnLoad and crop before `CopyPixels`, pooled corner buffers, `TryRead` into a pooled buffer).
- Risk: medium (WIC behaviour differs by format; PNG has no partial decode).
- Tests first: `LiveGridTests` cover all corners, resolutions and JPEG qualities, and are green on Windows CI. Add a PNG 4K case.
- Windows check: `dotnet-counters` `loh-size` and `gen-2-gc-count` while taking 20 screenshots, before and after. Instant posting still arrives.

---

## 6. Issue #170 items

| Item | Decision | Why |
|---|---|---|
| Reuse character and friend rows on live events | **Do now, staged (PR 6 then PR 7)** | The reason it was skipped ("large WPF change, needs a real PC") still describes the risk. But the gain is now bigger than CPU: U1 shows that typing a note or viewing the bank breaks on every event, and the bank rebuild is the author's own measured ">1 s" case. Staging removes most of the risk. PR 6 moves the build off the UI thread with one `Reset` per list and changes no WPF behaviour, with characterization tests first. PR 7 then only changes how the swap applies, with focused diff tests and a short Windows checklist. |
| Faster screenshot lookup (`Tracker.ScreenshotFileFor`) | **Done already, close the box** | `Tracker.cs:458-495` lists the folder at most once a second and binary-searches it (6e9adee). The remaining per-second cost is a different path, `ScreenshotChannel.Poll` (M1, PR 2). |
| Prune `posted-<game>.json` | **Keep skipping** | It still grows about 40 bytes per event, is read once per session and is written on the pool. The double-post risk is real. If it's ever needed: only prune ids whose events are in no account's saved file and not in `live`, older than 30 days. Those can't come back to be posted. |
| Caps on Wowhead and image caches | **Keep skipping (with two small exceptions)** | Still mostly small icons, and the Data page clears them. The cheap exceptions go elsewhere: `AddonPortraits.Converted` keyed by write time (M4, PR 1), and `ImageCache.Get`'s per-binding file probes (R6, PR 4). Revisit if `dotnet-counters` shows the working set climbing over a 4-hour session. |
| Split `FlavorViewModel.cs` | **Do, by role, not as partials (PR 6, PR 10)** | It's no longer "structure only". Pulling `GameSync`, the row builder and `AddonSetup` out is what makes R1 and R3 possible. Partials would keep one class with one lock-free shared state and give no gain. Split as the steps need it, not as a standalone PR. |

---

## 7. Won't do, and why

- **An MVVM framework (CommunityToolkit.Mvvm and others), or a DI container.** `Observable` and `RelayCommand` are 50 lines and do the job. A framework adds dependencies and churn for no user-visible gain.
- **Trimming, UPX, InvariantGlobalization, composite R2R.** Measured and rejected before (brief).
- **A new `Domain/` folder for the ~30 pure rule files in `Services/`.** The naming and static-class rules in section 4 cover them, and a 30-file move costs review time for no behaviour change.
- **Replacing MoonSharp with a hand-written SavedVariables reader.** It would probably be faster, but parsing already runs off the UI thread (after R2) and only on file change. The risk of misreading the addon's data is high. Reconsider only if a Windows trace shows parse time over about 300 ms on a big account.
- **WMI process-start events instead of polling.** WMI adds its own service load and needs more rights. The Toolhelp snapshot (M3) gets to near zero more simply.
- **DataGrid or custom virtualizing panels for the lists.** The main lists already virtualize. The cost is the rebuilds (R1), not the panels.
- **Culture-aware formatting (CA1305, 148 hits).** The app is English-only on purpose, and dates are invariant.
- **Async file APIs everywhere.** The fix is "not on the UI thread" (background queues), not `async` on every small read.
