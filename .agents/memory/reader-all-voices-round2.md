---
name: reader-all-voices-round2
description: Reader (C:\Work\Reader) all-voices run, round 2 on 2026-11-28 — confirmed Reviewer findings, the download-on-voice-switch decision, and the lesson that long tasks arrive cut off
type: project
project: Reader
updated: 2026-11-28T18:46:05.978Z
---
Round 1 of the all-voices run built the snapshot catalog, language select, theme select and 3x speed ([[reader-all-voices-built]], [[reader-theme-switch-built]]); Tester reported 195 unit + 21 browser tests passing twice (logs `tests/Reader.BrowserTests/TestResults/voices3-*.log`, about 294 MB of voices on a fresh profile).

Confirmed in the code before round 2:
- `ReadingSession.SetVoiceAsync` only stopped playback; the download waited for Play.
- `SentenceSplitter.cs:31` Terminators were still ".!?…" (the 。！？؟ step was lost).
- README still described two languages, five English voices, 2x.

Decided: choosing a voice downloads it at once (loading-voice, then idle, no autoplay); choosing a language downloads nothing until Play or a voice choice (keyboard stepping through 57 languages).

Round 2 assigned: Developer (download on switch with five interleaving tests, splitter for other scripts) → Tester + Writer in parallel → Reviewer.

Lesson for a Lead: the Developer's round 1 task arrived cut off at roughly 3,300 characters (mid step 2), so later steps were never seen. Keep each task under about 2,500 characters, most important step first, and split big work across rounds. See [[reader-all-voices-plan]].
