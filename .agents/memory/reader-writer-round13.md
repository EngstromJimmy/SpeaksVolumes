---
name: reader-writer-round13
description: Reader (C:\Work\Reader) Writer round 13, 2026-11-28 — README updated for Word/.txt/paste; where facts live and code-vs-brief differences found
type: project
project: Reader
updated: 2026-11-28T18:46:06.023Z
---
README now covers PDF, .docx, .txt and paste (Read text button, no autoplay). Facts come from: Home.razor (AcceptedFiles, UnsupportedFileMessage, MaxFileSize 200 MB applies to all files, the two no-text messages, PasteFields), DocxTextReader.cs summary (body and tables; skips headers, footers, footnotes, comments, deleted tracked changes), PlainTextReader.cs (BOM, then strict UTF-8, then Latin-1; blank line ends a paragraph; JoinLines), ReaderDocument.FromParagraphs (no page rules).
Traps: tests/assets/english.txt and swedish.txt are the PDFs' expected text, not text-file inputs. generate-docx.mjs needs Node 22+. The browser-test README bullet now has no voice names or MB, so it can't go stale.
See [[reader-writer-round12]], [[reader-files-paste-plan]].
