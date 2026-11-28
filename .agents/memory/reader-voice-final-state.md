---
name: reader-voice-final-state
description: Final state of Reader (C:\Work\Reader) after the voice-switching run ended 2026-11-28 — what was verified, what is open, the decision waiting for Jimmy
type: project
project: Reader
updated: 2026-11-28T18:46:06.012Z
---
Voice-switching run ended 2026-11-28, nothing committed (the workbench commits). Details of the build are in [[reader-voice-picker-built]] and [[reader-progress-router-and-throttle]]; the plan was [[reader-voice-switching-plan]].

Verified: build 0 warnings; 182 unit tests; with `READER_BROWSER_TESTS=1` 18 Edge tests passed twice in a row (logs `tests/Reader.BrowserTests/TestResults/voice2-*.log`); Reviewer's second pass "No findings".

Open:
- Jimmy to decide: save the chosen voice between visits (left out, brief says no remembering).
- Jimmy to check: sound of the five English voices, picker in dark mode, plus the older items in [[reader-final-state]].
- Each used voice holds about 100–190 MB of browser memory until reload (cannot be unloaded).
- PiperSpeechSynthesizer.DisposeAsync has no automated test.
- README "First use" says about 60 MB per voice, measured about 63 MB.
- The fresh-context browser test downloads Ryan and Lessac (about 125 MB) every run.

Lesson for a Lead: the Reviewer's findings arrived intact when told to write at most 8 one-line findings as the very last lines of the final message. The workbench's assignments form is a YAML list (`- role:` / `task: |` / optional `parallel: yes`); a `Member: |` map is rejected.
