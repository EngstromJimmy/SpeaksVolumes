---
name: reader-progress-router-and-throttle
description: Reader (C:\Work\Reader) round 8, 2026-11-28 — how overlapping voice-download progress is routed, how to browser-check it with throttling, and the dispose fix
type: project
project: Reader
updated: 2026-11-28T18:46:05.997Z
---
Blazm.Piper polls one global `__blazmPiperProgress` shared by all engines; it carries `{url, loaded, total}` and the Url does reach C# (PiperDownloadProgress.Url). Reader routes it with `VoiceDownloadProgressRouter` (Reader.Core/Playback): a report is accepted only for the voice whose `.onnx` file name is in the Url; joining a running download replays the last progress.
Browser check: C:\Temp\reader-pw\progress.mjs throttles with CDP Network.emulateNetworkConditions at 4 MB/s and hooks the global with Object.defineProperty in an init script; 7 of 7 passed, and a build without the router failed 3 of 7. Playwright route.fulfill cannot stream, so it cannot show in-between progress.
PiperSpeechSynthesizer.DisposeAsync now waits for the synthesis gate before disposing; it has no automated test because src/Reader is not reachable from a test project. See [[reader-voice-picker-built]], [[edge-loopback-blocked-host]].
