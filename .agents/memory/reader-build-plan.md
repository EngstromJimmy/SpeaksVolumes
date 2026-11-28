---
name: reader-build-plan
description: How the Lead structured the Reader build (C:\Work\Reader) on 2026-11-28 — solution layout, playback design, UI test contract, and what round 1 assigned
type: project
project: Reader
updated: 2026-11-28T18:46:05.982Z
---
Round 1 of 4 for Reader was assigned on 2026-11-28 with nothing built yet. See [[reader-decisions]] for the product scope.

Layout fixed for the team:
- `Reader.slnx`; `src/Reader` (standalone Blazor WebAssembly, net11.0); `src/Reader.Core` (pure logic: TextCleaner, SentenceSplitter, LanguageDetector, WordTimingEstimator, document model, playback state machine behind `ISpeechSynthesizer`/`IAudioPlayer`); `tests/Reader.Core.Tests` (xUnit); `tests/Reader.BrowserTests` (Playwright .NET, Edge).
- `external/Blazm.Piper` submodule, project reference, never edited; gaps go in `docs/blazm-piper-proposals.md`. PDF spike outcome goes in `docs/pdf-extraction-spike.md` (PDF.js vendored under `wwwroot/lib/pdfjs` wins a tie against PdfPig).
- Blazm.Piper only downloads voices and synthesizes; playback is Reader's own `wwwroot/js/audioPlayer.js` (HTMLAudioElement on `clip.Url`).
- Test PDFs in `tests/assets/`: english.pdf, swedish.pdf, image-only.pdf, plus expected .txt and generator sources.
- Browser tests are skipped unless `READER_BROWSER_TESTS=1` (they download about 100 MB of voice models).
- UI test contract: `data-testid` file-input, drop-zone, reading-view, sentence, word, play, pause, stop, prev, next, speed, speed-value, language-en, language-sv, detected-language, download-progress, status, no-text-message, error-message; classes current-sentence / current-word; status element carries data-state, data-sentence-index, data-word-index, data-current-time, data-rate.
- Message text is exactly "No readable text in this PDF".

Round 1 order: Developer (scaffold, core, PDF) → Developer (playback, UI) → Designer → Tester → Reviewer. README by the Writer was left for a later round, after fixes.
