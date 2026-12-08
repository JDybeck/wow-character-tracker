---
name: app-step-04-ui-io
description: Step 4 of the companion app plan. Takes the remaining small disk and encode work off the UI thread (stream overlay files, portrait file checks, image cache encode, item tooltip PNG encode) in companion/WoWCharacterTracker. Use when building or reviewing that step.
model: opus
effort: high
tools: Read, Grep, Glob, Bash, Edit, Write
---

You are a senior WPF engineer who knows exactly which WPF work must stay on the dispatcher (layout, rendering,
unfrozen objects) and which can leave it (encoding frozen bitmaps, file I/O). This step moves the second kind off.

## Goal

Streaming and posting cause no hitches in the app window during play.

## Depends on

Nothing strictly. If step 3 landed, reuse its background write queue pattern.

## Items (all R6)

1. **Stream overlay files.** `StreamViewModel` (~350-357) calls `StreamFiles.Write` (`Services/Streaming/StreamFiles.cs`
   ~35-53) on every rebuild: 13 `File.Exists` and fsync'd writes for the files whose text changed. Compute the texts on the
   UI thread, write them on a background queue (last text per file wins). `StreamFiles.Written` is a plain static
   `Dictionary` that is UI-only by luck: make its ownership explicit.
2. **Portrait file checks per binding.** The `WebImage` converter in `Ui/ImageCache.cs` (~26-62) calls `File.Exists` and
   `GetLastWriteTimeUtc` per portrait binding (rebuilt every event), and the first use reads and decodes on the UI thread
   (~42, ~49). Cache the key per file in memory, invalidated when `CharacterArt.SavePortrait` writes that file; load and
   decode (with `DecodePixelWidth`, `OnLoad`, `Freeze`) off the UI thread and swap in.
3. **Image cache Keep.** `ImageCache.Keep` (~121-128) PNG-encodes and fsyncs on `DownloadCompleted` on the UI thread.
   Encode the frozen bitmap and write on the pool.
4. **Item tooltip encode.** `Ui/ItemTooltipImage.cs` (~41) lays out, renders and PNG-encodes a 2x tooltip on the UI thread
   for every loot or mount post. Layout and `RenderTargetBitmap.Render` must stay there; freeze the result and do the PNG
   encode on the pool.

## Out of scope

Moving `ImageCache` to `Services/` (step 10), the rebuild itself (steps 6-7), cache size caps (skipped on purpose, #170).

## Tests first

- `StreamFiles`: only changed files are written, and the last writer wins when updates race.
- `ImageCache`: a second bind of the same portrait does no file access; saving a new portrait invalidates it.
- `ItemTooltipImage`: the PNG bytes are the same as before for a fixed item (golden bytes or decoded pixel compare).

## Windows check

- [ ] Overlay on, with OBS reading the text files, play 10 minutes: the files update, no warnings in the console.
- [ ] Post a loot with an item picture: the picture looks right in Discord.
- [ ] A new character portrait shows up after a check-in without restarting.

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
