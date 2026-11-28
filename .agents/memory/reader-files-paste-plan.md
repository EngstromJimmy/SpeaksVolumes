---
name: reader-files-paste-plan
description: Reader (C:\Work\Reader) round 3 of the all-voices run, 2026-11-28 — Jimmy added Word, text files and paste; design and UI contract assigned, and the unanswered "GitHub statur" request
type: project
project: Reader
updated: 2026-11-28T18:46:05.988Z
---
While the all-voices run ([[reader-all-voices-round2]]) was going, Jimmy asked for more file types ("start with Word and text") and for pasting text to be read aloud. He also wrote "GitHub statur", which arrived cut off; the repo has no Git remote. Not acted on: ask him in the Result what he meant (status badge, CI workflow, or pushing to GitHub).

Round 2 outcome: download on voice switch and other-script sentence ends were built; Tester reported 224 unit + 23 browser tests passing twice (logs `tests/Reader.BrowserTests/TestResults/voices4-*.log`, about 356 MB of voices on a fresh profile).

Assigned in round 3 (not yet confirmed as built):
- Reader.Core `DocxTextReader` (ZipArchive + XDocument, no packages), `PlainTextReader` (BOM, strict UTF-8, Latin-1 fallback), `ReaderDocument.FromParagraphs`; PDF page-number rules do not run for these.
- UI: file-input accepts .pdf/.docx/.txt; `textarea[data-testid="paste-text"]`, `button[data-testid="paste-read"]`; other types give "Reader opens PDF, Word (.docx) and text files."; no-text message is "No readable text in this file" for non-PDF sources.
- Fix: `SetVoiceAsync` set `_hasPosition` during a download-only B-then-C switch, leaving sentence 0 highlighted.
- README lines 90–95 named stale test voices and sizes; the Writer was told to remove figures.

Order: Developer → Designer → Tester + Writer in parallel → Reviewer. Round 4 is the Result, so round 3 findings are reported as open, not fixed.
