---
name: reader-writer-round12
description: Reader (C:\Work\Reader) Writer round 12, 2026-11-28 — README rewritten for all Piper languages/voices, 3x, theme; facts checked and gaps found
type: project
project: Reader
updated: 2026-11-28T18:46:06.020Z
---
Round 12 Writer updated README.md for the all-voices build: Language list (57 languages, only en/sv detected), Voice list (188 voices, names like "Ryan – US, medium (63 MB)"), download on voice choice, theme select saved in localStorage "reader-theme", speed 0.5–3x, snapshot src/Reader.Core/Voices/piper-voices.json refreshed by `node tools/update-voices.mjs`, tools/ row in layout table, new Known limits. Model sizes in the snapshot range 21–137 MB (medium 63–79 MB), so README no longer says "about 60 MB". Swedish now has alma, lisa, nst; only lisa was heard (plus pt_PT-tugão).
Not built as of this round: Jimmy's request for Word (.docx) and plain-text files plus pasting text (file input accepts only .pdf, Home.razor:35); "GitHub statur" request arrived cut off. See [[reader-all-voices-round2]], [[reader-all-voices-built]].
