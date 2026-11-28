---
name: reader-all-voices-plan
description: Reader (C:\Work\Reader) third run started 2026-11-28 — Jimmy asked for all Piper voices and languages, 3x speed and a theme switch; design and contract the Lead assigned in round 1
type: project
project: Reader
updated: 2026-11-28T18:46:05.973Z
---
After [[reader-voice-final-state]] Jimmy asked for: every Piper voice and every Piper language in dropdowns (download on switch), speed up to 3x, and a light/dark switch that overrides the system setting.

Found in the code before assigning: VoiceCatalog was a hand-written list (5 English, 1 Swedish); `piperModule.js` `voiceFileUrls` threw for ids missing from piper-tts-web 1.0.5 PATH_MAP; ReaderLanguage was a two-value enum; `ReadingSession.MaxRate = 2.0`; app.css already had light and dark values following the system.

Assigned in round 1 (not yet confirmed as built):
- Snapshot `src/Reader.Core/Voices/piper-voices.json` from rhasspy/piper-voices voices.json, refreshed by `tools/update-voices.mjs`; VoiceCatalog reads it.
- ReaderLanguage becomes a sealed record keyed by language family code with static English/Swedish; auto-detect stays English/Swedish.
- UI: `select[data-testid="language"]` replaces language-en / language-sv; new `select[data-testid="theme"]` (system/light/dark), `data-theme` on html, localStorage "reader-theme".
- piperModule.js builds the download path from the voice id. Unsettled risk: whether piper-tts-web predict() accepts a voice outside PATH_MAP (test voice sv_SE-lisa-medium).
- MaxRate 3.0.

Order: Developer → Designer → Tester → Reviewer; Writer in round 2. Open for Jimmy: save the voice choice between visits (still left out). Plan mode was active again in the Lead chat; the assignments block was written without ExitPlanMode.
