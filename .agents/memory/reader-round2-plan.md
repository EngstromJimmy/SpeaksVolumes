---
name: reader-round2-plan
description: Reader (C:\Work\Reader) round 2 plan from the Lead on 2026-11-28 — defects found by reading the code, decisions on Stop status, page numbers and keyboard access, task order
type: project
project: Reader
updated: 2026-11-28T18:46:06.008Z
---
Round 2 of 4, planned 2026-11-28; tasks were not yet confirmed as started when this was written. The Reviewer's round 1 report arrived cut off, so the Lead read the code and found the defects itself.

Defects to fix (Developer):
- ReadingSession: state changed after `await ResetAsync()` in LoadDocument/Stop/SetLanguage/Fail; Pause/Resume set State after the player await with no generation check; Pause during the `PlayAsync` await in StartAtAsync leaves audio playing while Paused; Resume and paused MoveTo do not catch player errors.
- Home.razor OpenAsync: no guard against overlapping opens; only InvalidDataException/IOException caught.
- TextCleaner.cs:69 drops any bare number at a page edge (a year on a one-page document).
- readerPage.js ignores prefers-reduced-motion.

Decisions: after Stop the status stays `idle` / `-1` / "Stopped" (test changes, not product); a bare number is a page number only if it equals the page position or repeats on 3+ pages, labelled ones are always dropped; sentences stay mouse-only, keyboard uses Previous/Next then Play.

Order: Developer → Tester (unskip the two known-failure tests, add overlap tests) → Writer (README) → Reviewer (asked to restate open round 1 findings first). See [[reader-round1-playback]], [[reader-build-plan]].
