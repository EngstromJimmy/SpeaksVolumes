---
name: reader-all-voices-built
description: Reader (C:\Work\Reader) round 11, 2026-11-28 — how all Piper voices/languages and 3x speed were built and verified, traps found, open items
type: project
project: Reader
updated: 2026-11-28T18:46:05.969Z
---
Built in round 11 (not committed), following [[reader-all-voices-plan]]:
- Snapshot src/Reader.Core/Voices/piper-voices.json (188 voices, 57 languages) from tools/update-voices.mjs, embedded resource read with a source-generated JsonSerializerContext (trim-safe in WASM).
- ReaderLanguage is `sealed record (Code, EnglishName)`; records can't be InlineData values, so tests pass "en"/"sv" and compare .Code.
- VoiceCatalog: Languages, For, Default (ryan/nst, else first medium), Find, FindLanguage. Within a language the default is NOT first in the list (English starts with en_GB).
- Trap: piper-tts-web HF_BASE is huggingface.co/diffusionstudio/piper-voices, which 404s for newer voices (sv_SE-lisa-medium). piperModule.js downloads from rhasspy and adds the path to PATH_MAP (a plain mutable object); piper finds the cached OPFS files by file name only. Voice id pt_PT-tugão-medium has a non-ASCII name; the id regex uses [^-/]+.
- Verified in Edge with C:\Temp\reader-pw\allvoices.mjs: lisa and tugão play, 3x reaches playbackRate. Other scripts (zh, ar, ja) not heard.
- Open for Tester: ReaderBrowserTests.cs still clicks language-en/sv and expects slider max "2".
