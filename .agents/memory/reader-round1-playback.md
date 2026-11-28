---
name: reader-round1-playback
description: State of Reader (C:\Work\Reader) after round 1 playback/UI task on 2026-11-28 — what works, piper-tts-web bugs and Reader's workarounds, how it was verified
type: project
project: Reader
updated: 2026-11-28T18:46:06.004Z
---
Done 2026-11-28, not committed. ReadingSession (Reader.Core/Playback) has 117 unit tests passing. The UI in Home.razor, ReadingView and ParagraphView follows the data-testid contract. audioPlayer.js is wrapped by BrowserAudioPlayer; piperModule.js is the Blazm.Piper ModuleUrl.
piper-tts-web 1.0.5 bugs found in Edge: onnxruntime JS 1.27 vs 1.18 file paths ("no available backend found"); download() does not await its storage write ("No graph was found in the protobuf"); one session per module instance; inference on the main thread (about 1 s freezes). All are worked around in piperModule.js; see docs/blazm-piper-proposals.md.
Verified with Playwright scripts in C:\Temp\reader-pw (e2e.mjs, perf.mjs, offline.mjs) against the published app routed on https://reader.test. See [[edge-loopback-blocked-host]], [[reader-round1-foundation]].
