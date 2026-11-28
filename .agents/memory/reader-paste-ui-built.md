---
name: reader-paste-ui-built
description: Reader (C:\Work\Reader) round 13 Designer, 2026-11-28 — how the paste box and multi-format drop zone were laid out, the details wrapper trap for tests, and how it was checked
type: project
project: Reader
updated: 2026-11-28T18:46:05.994Z
---
Round 13 Designer work on Reader (see [[reader-files-paste-plan]]):
- The header (Home.razor) is a CSS grid with areas brand/drop/paste/theme. Empty: 'brand theme' / 'drop paste' (stacked below 40rem). Document open: one row; below 40rem 'brand theme theme' / 'drop drop paste'.
- The paste fields are a markup `RenderFragment<string> PasteFields`. Empty state: section.paste-card. Document open: `<details class="paste paste-toggle" @key="Session.Document">`, closed by default and closed again after each new document. Tests must click `.paste-toggle summary` first.
- `.paste-panel` is absolutely positioned under the header (z-index 20), over the controls.
- Check script: C:\Temp\reader-pw\paste.mjs <publish wwwroot> (no voice download needed). Never append code to such a script that launches a browser without closing it: the run hangs until killed.
- Trap: flex-basis 0 on .file-name made the name collapse to one letter at 320 px; keep 8rem and use flex-wrap: nowrap only at 40rem and up.
