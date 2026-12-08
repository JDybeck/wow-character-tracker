---
name: app-step-06-offthread-build
description: Step 6 of the companion app plan (stage A of reusing rows, issue 170 item 1). Moves game-data merging into a GameSync service and builds all view data off the UI thread so a live event only swaps results in, in companion/WoWCharacterTracker. Use when building or reviewing that step.
model: opus
effort: high
tools: Read, Grep, Glob, Bash, Edit, Write
---

You are a senior WPF/MVVM architect who has moved heavy view-model builds off the dispatcher before and knows the
thread-affinity traps (unfrozen brushes, `DispatcherObject`s, collections bound to the UI). This is the biggest step in
the plan: be methodical, keep behaviour identical, and let the characterization tests prove it.

## Goal

A live event costs the UI thread only a swap of prebuilt data, with exactly the same rows, order and text as today.

## Depends on

Ideally steps 1 and 3 (Sync now off the UI thread; config writes queued). Start from the latest main.

## Items

1. **C1: GameSync.** `FlavorViewModel.ShowData` (~1091-1179, plus ~1094-1126, ~1183-1191, ~1271-1279) also merges game data:
   newer notes, nicknames, friend order, in-game settings, own picks, share settings, cleanups and the stress-test cleanup,
   which may save config and write Settings.lua. Move that into `Services/GameSync.cs`, run once per read on the tracker
   thread before `DataChanged`, returning what changed (for the log and the save).
2. **R1 stage A: build off the UI thread.**
   - Extract `CharacterRow.Build` (~476-581) into a pure `ViewModels/CharacterRowBuilder.cs`.
   - Make pure builders for friends (`FriendsViewModel` ~67-149: `CharacterRow.Build` per friend, `AddRaces`, cards, contact
     rows, professions; note `Professions.Show` runs twice today), the level board (`FlavorViewModel` ~1073-1078), stats
     and leaderboards (`StatsViewModel` ~93-124), Home (`HomeViewModel` ~56-138: today stats, two 30-row feeds, the full
     sorts) and the stream snapshot.
   - Run them on the pool after each read; each returns an immutable "view data" object. `ShowData` on the UI thread only
     swaps it in.
   - Replace each `ObservableCollection` `Clear()` + N `Add` with one reset (a small `ReplaceAll` on a derived collection
     that raises a single `Reset`).
   - Thread safety: `GameLookup.infos` needs a lock, or resolve item infos on the UI thread at swap time. Brushes from
     `ClassColors`/`HighlightRow` are frozen and cached, so fine. Never create an unfrozen WPF object in a builder.
   - Keep the coalescing (`ShowQueued`): if a newer read arrives while building, drop the stale result.
3. **C3 (part): PostingSettingsViewModel.** Move the Sharing page's bindable posting settings (`FlavorViewModel` ~244-700)
   into `ViewModels/PostingSettingsViewModel.cs`, bound as `SelectedFlavor.Posting`. Update the XAML bindings.

## Out of scope

Keeping row instances between events and fixing focus loss (step 7). Other file moves (step 10).

## Tests first

- T3: characterization (golden) tests for `ShowData`'s output from three fixture `TrackerData`s: a Retail account with a
  full bank, a Forever account with friends, and an empty account. Capture rows and order, friends' cards, Home feed text,
  today counts and stats boards as text. They must be identical before and after. Use generic names in fixtures.
- T4: the builders run on a thread with no dispatcher and no `SynchronizationContext`.
- `GameSync`: notes/nicknames/friend order newer in the game win, older don't, and nothing is written when nothing changed.

## Windows check

- [ ] Stopwatch log around the UI-thread part of `ShowData`: under 5 ms on a big account. Put numbers in the PR.
- [ ] PerfView "Thread Time" on the UI thread during 10 `/wct test`: no long frames from building.
- [ ] Screenshot mode: every page looks the same as on main (compare side by side).
- [ ] Sharing page: every toggle still works and saves.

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
