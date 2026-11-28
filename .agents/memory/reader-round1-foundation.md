---
name: reader-round1-foundation
description: State of Reader (C:\Work\Reader) after round 1 task 1 (scaffold, core, PDF) on 2026-11-28 — what exists, verified facts, Piper voice-switching trap
type: project
project: Reader
updated: 2026-11-28T18:46:06.001Z
---
Done 2026-11-28, not committed: Reader.slnx (src/Reader WASM net11.0, src/Reader.Core, tests/Reader.Core.Tests with 92 passing tests), Blazm.Piper submodule at 069519c, PDF.js 6.5.438 vendored, test PDFs plus generator in tests/assets. Build and test give 0 warnings.
Key trap: piper-tts-web 1.0.5 keeps one TtsSession per module instance, loaded with the first voice, so later voiceIds are ignored. Untested idea: one PiperEngine per language, each with a different ModuleUrl query string. Its onnxruntime JS is 1.27.0 but its WASM comes from cdnjs 1.18.0; not yet tried in a browser.
See [[reader-decisions]], [[reader-build-plan]], [[edge-loopback-blocked-host]].
