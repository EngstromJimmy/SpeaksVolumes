---
name: reader-voice-switching-plan
description: Reader (C:\Work\Reader) follow-up run started 2026-11-28 — Jimmy asked for voice switching; design, contract and task order the Lead assigned in round 1
type: project
project: Reader
updated: 2026-11-28T18:46:06.018Z
---
After the first run ([[reader-final-state]]) Jimmy said "Works great" and asked to switch between voices. This replaces "one fixed voice per language, no voice picker" in [[reader-decisions]].

Design assigned in round 1 (not yet confirmed as built):
- Reader.Core: `ReaderVoice(Id, Language, DisplayName)` and static `VoiceCatalog` (first voice per language is the default: en_US-ryan-medium, sv_SE-nst-medium).
- `ISpeechSynthesizer` and `ReadingSession` keyed by voice; `ReadingSession.SetVoiceAsync` follows the SetLanguageAsync pattern; choice remembered per language for the page session only.
- `PiperSpeechSynthesizer`: one PiperEngine per voice id (`piperModule.js?voice=<id>`).
- UI: `select[data-testid="voice"]`, `data-voice` on the status element.
- A voice is listed only if it is in piper-tts-web 1.0.5 PATH_MAP and was heard in Edge. Blazm.Piper's PiperVoices names only sv_SE-nst-medium for Swedish; sv_SE-lisa-medium was to be checked, so Swedish may stay at one voice.

Open question for Jimmy: save the voice choice between visits (currently out of scope).
Order: Developer → Tester → Writer → Reviewer. Plan mode was active in the Lead chat; ExitPlanMode was aborted, and the assignments block is what the workbench reads.
