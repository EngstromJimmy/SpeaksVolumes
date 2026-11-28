# Agent instructions

<!-- agent-workbench:memory -->
## Project memory

Durable notes about this repository live in `.agents/memory/` (one Markdown file per note, with a short front matter block: name, description, type, project, updated). Read a note when its description matters to your task. When you learn something a future agent would otherwise have to rediscover (a convention, a command that works, a trap, where things live), add or update a note there with the same format; keep notes short, never store secrets, and never repeat what the code already says. Team memory: the decisions the whole team follows are in `.agents/memory/team/decisions.md`; read it before you change a convention, and when you settle a new one, append a line `- YYYY-MM-DD (your name or tool): what was decided and why.` to its end. Each team member has a folder `.agents/memory/members/<member>/` with its `charter.md` (who it is and what it does) and `history.md` (what it learned here). Everything here is plain Markdown that any agent can read and edit; `.agents/memory/README.md` explains the layout. Agent Workbench maintains this list; edit the note files, not this block.

- `.agents/memory/edge-loopback-blocked-host.md` — Trap on Jimmy's Windows host (2026-11-28) — Playwright/headless Edge gets ERR_CONNECTION_REFUSED on localhost/127.0.0.1 while curl/node reach the app; workaround with page.route on an https fake origin
- `.agents/memory/reader-all-voices-built.md` — Reader (C:\Work\Reader) round 11, 2026-11-28 — how all Piper voices/languages and 3x speed were built and verified, traps found, open items
- `.agents/memory/reader-all-voices-plan.md` — Reader (C:\Work\Reader) third run started 2026-11-28 — Jimmy asked for all Piper voices and languages, 3x speed and a theme switch; design and contract the Lead assigned in round 1
- `.agents/memory/reader-all-voices-round2.md` — Reader (C:\Work\Reader) all-voices run, round 2 on 2026-11-28 — confirmed Reviewer findings, the download-on-voice-switch decision, and the lesson that long tasks arrive cut off
- `.agents/memory/reader-build-plan.md` — How the Lead structured the Reader build (C:\Work\Reader) on 2026-11-28 — solution layout, playback design, UI test contract, and what round 1 assigned
- `.agents/memory/reader-decisions.md` — Product and technical decisions for the Reader app (C:\Work\Reader) — Blazor PDF read-aloud with Blazm.Piper, agreed with Jimmy 2026-11-28 before any code existed
- `.agents/memory/reader-files-paste-final-state.md` — Final state of Reader (C:\Work\Reader) after the Word/text/paste run ended 2026-11-28 — what was verified, what is open, questions waiting for Jimmy
- `.agents/memory/reader-files-paste-plan.md` — Reader (C:\Work\Reader) round 3 of the all-voices run, 2026-11-28 — Jimmy added Word, text files and paste; design and UI contract assigned, and the unanswered "GitHub statur" request
- `.agents/memory/reader-final-state.md` — Final state of Reader (C:\Work\Reader) after the 4-round team run on 2026-11-28 — what was verified, what is open, the unseen Reviewer findings
- `.agents/memory/reader-paste-ui-built.md` — Reader (C:\Work\Reader) round 13 Designer, 2026-11-28 — how the paste box and multi-format drop zone were laid out, the details wrapper trap for tests, and how it was checked
- `.agents/memory/reader-progress-router-and-throttle.md` — Reader (C:\Work\Reader) round 8, 2026-11-28 — how overlapping voice-download progress is routed, how to browser-check it with throttling, and the dispose fix
- `.agents/memory/reader-round1-foundation.md` — State of Reader (C:\Work\Reader) after round 1 task 1 (scaffold, core, PDF) on 2026-11-28 — what exists, verified facts, Piper voice-switching trap
- `.agents/memory/reader-round1-playback.md` — State of Reader (C:\Work\Reader) after round 1 playback/UI task on 2026-11-28 — what works, piper-tts-web bugs and Reader's workarounds, how it was verified
- `.agents/memory/reader-round11-tests.md` — Round 11 Tester results for all languages, Lisa, 3x speed and theme persistence
- `.agents/memory/reader-round2-plan.md` — Reader (C:\Work\Reader) round 2 plan from the Lead on 2026-11-28 — defects found by reading the code, decisions on Stop status, page numbers and keyboard access, task order
- `.agents/memory/reader-theme-switch-built.md` — Reader (C:\Work\Reader) round 11 Designer, 2026-11-28 — how the light/dark theme override and the controls-bar layout were built and browser-checked
- `.agents/memory/reader-voice-final-state.md` — Final state of Reader (C:\Work\Reader) after the voice-switching run ended 2026-11-28 — what was verified, what is open, the decision waiting for Jimmy
- `.agents/memory/reader-voice-picker-built.md` — State of the Reader (C:\Work\Reader) voice picker after round 7 on 2026-11-28 — catalog, verification, memory cost, open items
- `.agents/memory/reader-voice-switching-plan.md` — Reader (C:\Work\Reader) follow-up run started 2026-11-28 — Jimmy asked for voice switching; design, contract and task order the Lead assigned in round 1
- `.agents/memory/reader-writer-round12.md` — Reader (C:\Work\Reader) Writer round 12, 2026-11-28 — README rewritten for all Piper languages/voices, 3x, theme; facts checked and gaps found
- `.agents/memory/reader-writer-round13.md` — Reader (C:\Work\Reader) Writer round 13, 2026-11-28 — README updated for Word/.txt/paste; where facts live and code-vs-brief differences found
<!-- /agent-workbench:memory -->
