---
name: reader-final-state
description: Final state of Reader (C:\Work\Reader) after the 4-round team run on 2026-11-28 — what was verified, what is open, the unseen Reviewer findings
type: project
project: Reader
updated: 2026-11-28T18:46:05.990Z
---
Run ended 2026-11-28, nothing committed (the workbench commits). The app meets the brief's automated checks: build 0 warnings; 151 unit tests; with `READER_BROWSER_TESTS=1` 167 passed (151 unit + 16 Edge browser tests). Logs: `tests/Reader.BrowserTests/TestResults/round4-*.log`.

Fixed in rounds 2–4: ReadingSession races (state set before awaits, generation checks, `_pausedClipEnded`, rate applied after load, player failures to ErrorMessage), `_openCount` guard in Home.razor, TextCleaner bare-number offset rule (dropped only when number − page position is shared by at least 2 pages and more than half), reduced-motion scroll. README.md exists.

Open:
- The Reviewer's final report listed seven findings that never reached the Lead (reports were cut off in every round; only the closing lines arrived). Hint: untested transitions and first-download recovery. Ask the Reviewer to list them again.
- Jimmy's checks: audio quality, word-highlight feel, dark-mode colours, real OS drag and drop.
- First-download progress bar verified only in round 1; a speed-change error banner stays until the next Play/Stop.

Lesson for a Lead: Codex Reviewer reports arrive truncated to their last lines; ask for findings at the very start of the final message, and still expect to read the code yourself.
See [[reader-decisions]], [[reader-build-plan]], [[reader-round2-plan]], [[edge-loopback-blocked-host]].
