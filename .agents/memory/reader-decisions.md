---
name: reader-decisions
description: Product and technical decisions for the Reader app (C:\Work\Reader) — Blazor PDF read-aloud with Blazm.Piper, agreed with Jimmy 2026-11-28 before any code existed
type: project
project: Reader
updated: 2026-11-28T18:46:05.984Z
---
Reader (C:\Work\Reader, branch master, empty repo on 2026-11-28): a Blazor app that opens a PDF and reads it aloud in English or Swedish.

Agreed with Jimmy 2026-11-28:
- Standalone Blazor WebAssembly on .NET 11; the PDF never leaves the browser.
- TTS is Blazm.Piper (https://github.com/EngstromJimmy/Blazm.Piper). It is NOT on NuGet: use the source (planned as a git submodule at external/Blazm.Piper with a project reference).
- Do not change Blazm.Piper; work around gaps in Reader and give Jimmy a list of proposed upstream changes.
- Clean extracted-text reading view, not the original PDF pages.
- Language: auto-detect per document plus a manual English/Swedish switch.
- One fixed voice per language: en_US-ryan-medium and sv_SE-nst-medium (the only Swedish Piper voice).
- Highlight: exact per sentence, estimated per word (Piper gives no word timings).
- Controls: play, pause/resume, stop, speed 0.5–2x, previous/next sentence, click a sentence to start there.
- Out of scope for v1: OCR (show "no readable text in this PDF"), remembering position, offline use, voice picker.
- Internet on first use is accepted (JS module from jsDelivr, voice model 20–75 MB cached in the browser).

Blazm.Piper facts (read from GitHub, v0.1.0, targets net10.0): synthesis runs in the browser via piper-tts-web; SynthesizeAsync returns a WAV clip (clip.Url blob, GetBytesAsync); PlayAsync(volume, rate 0.5–2.0); StopAsync only pauses, there is no resume, no position events, end of playback is polled.
