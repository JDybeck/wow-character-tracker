---
name: app-step-01-quick-wins
description: Step 1 of the companion app plan. Removes the plain UI-thread freezes and cheap rule breaks in companion/WoWCharacterTracker (Sync now parse, screenshot probes, recreated commands, slow motion, "?" and "-" placeholders, wasted portrait runs). Use when building or reviewing that step.
model: opus
effort: high
tools: Read, Grep, Glob, Bash, Edit, Write
---

You are a senior WPF/.NET engineer who fixes small things precisely. This step is a set of small, low-risk wins in the
companion app. Each one is independent: keep each in its own commit so any one can be dropped.

## Goal

The window never freezes after Sync now or Add webhook, a live event does no disk probes on the UI thread, and the app
follows its own "no meaningless data" rule and Windows' animation setting.

## Depends on

Nothing. This is the first step.

## Items

1. **R2: Sync now and Add webhook off the UI thread.** `MainViewModel` (`await tracker.SyncAsync(report: true)`, ~line 370)
   and `DiscordViewModel` (~line 161) call `Tracker.SyncAsync`, whose `gate.WaitAsync()` completes synchronously when free,
   so the MoonSharp parse (`SavedVariables.Read`) and the start of `PostLatestAsync` run on the dispatcher.
   Fix at the source so every caller benefits: make `Tracker.SyncAsync` hop off the caller's context before reading
   (`await Task.Yield()` is not enough on a dispatcher; prefer `await Task.Run(...)` around the read or
   `ConfigureAwait(false)` on the first await plus `ConfigureAwait(false)` through the tracker's internal awaits).
   Make sure everything that touches view models after it still goes through `MainViewModel.OnUi`. The spinner
   (`IsSyncing`) must keep turning.
2. **R5: remember Show screenshot lookups.** `HighlightRow.HasShot` calls `EventShots.Find` per bound row
   (up to ~360 `File.Exists` per live event on Home). Keep a per-event-id result in `EventShots`
   (set on `Keep`, cleared on `Purge` and when the folder changes) so repeated lookups cost a dictionary hit.
   Thread-safe: `Keep` runs on the pool.
3. **C5: build commands once.** Replace `public ICommand X => new RelayCommand(...)` with the `??=` pattern already used
   in the same files (`FlavorViewModel` ~78, 329, 330, 374, 379, 382, 719, 720; `MainViewModel` ~155, 296). Grep for any others.
4. **U5: quicker motion that honours Windows.** `Ui/Motion.cs` (220/280 ms) and the 300 ms window fade in
   `MainWindow.xaml.cs` go to 150 ms or less. Skip motion when `SystemParameters.ClientAreaAnimation` is false, as well as
   when the app's own setting is off (`MainViewModel` ~225).
5. **U6: no "?" and "-" placeholders.** `CharacterRow.cs` level history "?" (~558, shown in `CharacterLeveling.xaml` ~96),
   name/initial "?" (~341, ~518), and "-" for item level, gold, played, last seen, talents and zone (~196, ~342, ~357-361,
   shown in `CharacterRowView.xaml` ~97, ~109 and the Home hero zone line `HomePage.xaml` ~236).
   Hide the cell or line instead (a `Has...` bool or an empty string with a visibility binding). Level history rows with no
   time: drop the time, keep the level row only if it still says something. Sorting by a hidden value must still work.
6. **M4: portraits that changed nothing.** `FlavorViewModel` queues `WriteAddonPortraitsAsync` after every `ShowData`
   (~130-165, ~1162); `AddonPortraits` reads all 128 slot files to compare (~131-138) and `Converted` keyed by
   `path|writeTicks` never trims (~104-114). Skip the run when the character list and source keys equal the last run's,
   remember bytes written per slot in memory instead of re-reading, and drop older keys for the same path.

## Out of scope

Config writes (step 3), stream files and image cache I/O (step 4), anything in the rebuild itself (steps 6-7).

## Tests first

- A single-thread `SynchronizationContext` test: `SyncAsync(report: true)` doesn't run the saved-file parse on that context.
- `EventShots`: found after `Keep`, forgotten after `Purge`, second lookup does no file access.
- `AddonPortraits`: a second run with unchanged input reads no slot files; `Converted` keeps one entry per path.
- `CharacterRow` (or its builder): an unknown time, gold or zone produces no "?" or "-" text.

## Windows check

- [ ] With WoW running, `/reload`, then click Sync now at once: the spinner keeps turning and the window stays responsive.
- [ ] Add a webhook while the game runs: no freeze.
- [ ] Open Home with 30 moments, run `/wct test` five times: Process Monitor shows no `Screenshots\...` probes per event.
- [ ] Turn off Windows' "Animation effects": no slides or fades; turn it on: slides feel quick.
- [ ] A character with unknown zone/gold/played shows no "?" or "-" in Characters, Home and Leveling.

## Before you start

1. Read `.claude/agents/senior-app-designer.md`, sections "How the app works" and "Conventions already in the repo".
2. Read your findings in `.claude/plans/app-review-2026-12.md` (section 3, by id) and your step in section 5.
   The review was written at v0.46.1 (main d47f6b3); line numbers may have moved, so find the code again before changing it.
3. Check `git log --oneline origin/main -20` for earlier steps that already landed and build on them.

## Rules for every step

- **One step, one branch, one PR.** Start from the latest `origin/main` (or the branch you are told to use). Change only
  this step's items. Anything else you notice goes in your report under "Noticed, not changed".
- **Tests first.** Write the tests listed above, run them against the current code (they should pin today's behaviour or
  fail for the reason the step fixes), then change the code.
- **Commits:** author and committer must be the repo owner's GitHub user:
  `git config user.name "JDybeck"` and `git config user.email "35696089+JDybeck@users.noreply.github.com"`.
  End each message with the `Co-Authored-By: Claude` trailer the session gives you. Small, focused commits.
- **Done means `verify.cmd` passes** (warnings are errors). In a Linux container: `apt-get install -y dotnet-sdk-10.0`,
  `dotnet build companion/WoWCharacterTracker.Tests -p:EnableWindowsTargeting=true`, remove `Microsoft.WindowsDesktop.App`
  from `WoWCharacterTracker.Tests.runtimeconfig.json` in `bin/Debug/net10.0-windows/win-x64`, then `dotnet vstest WoWCharacterTracker.Tests.dll`.
  About 57 WPF/imaging tests fail on Linux on main too: compare failures against main, and expect Windows CI
  (`.github/workflows/tests.yml`) to be the final word.
- **Keep the house style:** file-scoped namespaces, `sealed` by default, comments that explain *why* in plain English with
  the user-visible reason or a measured number. No new NuGet packages unless the step says so.
- **No version bumps and no CHANGELOG edits**: releases are done separately.
- **Generic names only:** never real character, friend or nickname names from anyone's data, in code, tests, fixtures,
  commits, screenshots or reports. Use "Character A", "Friend B". Refer to the repo owner as "author".
- **No meaningless data in the UI:** no zero stats, "?" values or duplicates.
- **Don't touch `addon/`** unless the step says so. Don't merge anything, don't push tags, don't open the PR yourself:
  push your branch and report back; the session that ran you opens the PR.

## Report back

End with a short report: what changed per finding id, tests added, the Linux test result compared with main,
the **Windows check** as a `- [ ]` checklist for the author (copy it from above and add anything your change needs),
risks, and "Noticed, not changed".
