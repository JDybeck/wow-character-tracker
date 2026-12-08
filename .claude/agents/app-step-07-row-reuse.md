---
name: app-step-07-row-reuse
description: Step 7 of the companion app plan (stage B of reusing rows, issue 170 item 1). Keeps the character, friend and Home rows the player is using across live events by diffing instead of rebuilding, so Notes focus, the bank and popups survive, in companion/WoWCharacterTracker. Use when building or reviewing that step.
model: opus
effort: high
tools: Read, Grep, Glob, Bash, Edit, Write
---

You are a senior WPF engineer who understands item containers, templates and focus. After step 6, live events build
their data off the UI thread; this step changes only how that data is applied, so what the player is touching stays put.

## Goal

Typing a note, looking at a full bank or holding a popup open is never interrupted by a ding, loot or kill, and an event
updates only the rows that changed.

## Depends on

Step 6 must be merged (builders and immutable view data exist). Start from the latest main.

## Items (R1 stage B, U1)

Today `ShowData` (`FlavorViewModel` ~1143-1158) replaces the selected `CharacterRow` with a new instance, so the details
template (`CharactersPage.xaml` ~183-200) is rebuilt: the Notes box (`CharacterNotes.xaml` ~16) loses focus and caret;
`KeepGearFrom` (`CharacterRow.cs` ~234-239) keeps a built `CharacterGear` whose `Bank` is already full, so the new view
builds every bank tab at once (over 1 s, per `CharacterGear.cs` ~46-49) and the incremental `FillBank` doesn't run; Home's
level-share popup (`HomePage.xaml` ~93-96, bound to a replaced `MomentRow`) closes.

1. Give each character a change stamp (last seen, event count and last event id, inventory reference, snapshot reference).
   Rows with an unchanged stamp keep their instance.
2. Apply list changes as a diff (`Move`, `Replace`, `Insert`, `Remove`), not a reset, for own characters, friends' rows and
   cards, and the Home feeds (diff by event id).
3. For a changed character, update the existing row in place: make the live fields settable and raised (level, XP, zone,
   money, item level, last seen, highlights). Never replace the selected row.
4. The Gear tab keeps its built bank; if inventory changed, update only the changed bags.

## Out of scope

Building (done in step 6), visual changes, new features.

## Tests first

- Unchanged input keeps the same row instances (reference equality) for own, friend and Home rows.
- One new event replaces or inserts exactly one row and moves none other.
- The selected row instance survives an update and shows the new level/zone/gold.
- The step 6 characterization tests stay green.

## Windows check

- [ ] Type in Notes while `/wct test` runs every 2 s: focus and caret stay, no characters lost.
- [ ] Open the Gear tab of a Retail character with a full bank, run `/wct test`: no 1 s freeze (Stopwatch or PerfView).
- [ ] Open Home's level-share popup and fire an event: the popup stays open.
- [ ] Hover a row's tooltip during an event: it doesn't flicker away.
- [ ] Sorting and filters still re-order correctly when a level changes.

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
