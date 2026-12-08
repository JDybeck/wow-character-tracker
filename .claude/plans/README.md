# Companion app improvement plan (December 2026)

`app-review-2026-12.md` is the full review of `companion/WoWCharacterTracker` by the `senior-app-designer` agent
(v0.46.1, main d47f6b3): hot paths, findings by id (R, M, U, C, T), convention rules, the plan and the issue #170 verdicts.

Each step of the plan has its own agent in `.claude/agents/`. Run one with, for example,
"use the app-step-01-quick-wins agent to build step 1". Each agent works on its own branch, writes its tests first,
pushes, and reports back with a Windows checklist for the author; the session that ran it opens the PR.

| Step | Agent | Findings | Size | Risk | Needs first |
| --- | --- | --- | --- | --- | --- |
| 1 | `app-step-01-quick-wins` | R2, R5, C5, U5, U6, M4 | S | Low | – |
| 2 | `app-step-02-idle-polling` | M3, M1, T1 | S–M | Low–medium | – |
| 3 | `app-step-03-config-store` | R4, R7, T5 | M | Medium | – |
| 4 | `app-step-04-ui-io` | R6 | S–M | Low | – |
| 5 | `app-step-05-startup` | R3 | M | Medium | – |
| 6 | `app-step-06-offthread-build` | R1 stage A, C1, C3 part, T3, T4 | M | Medium | ideally 1 and 3 |
| 7 | `app-step-07-row-reuse` | R1 stage B, U1 | M | Medium–high | 6 |
| 8 | `app-step-08-keyboard-a11y` | U2 | M | Low–medium | – |
| 9 | `app-step-09-design-tokens` | U3, U4 | M | Low | – |
| 10 | `app-step-10-layering` | C2, C3, C4, C6, T2, T6 | M | Low | 3 and 6 |
| 11 | `app-step-11-screenshot-decode` | M2 | M | Medium | 2 |

Steps without a dependency can run in parallel, but only one build should run on the author's PC at a time.
Remove this folder once every step has shipped.
