---
name: reader-voice-picker-built
description: State of the Reader (C:\Work\Reader) voice picker after round 7 on 2026-11-28 — catalog, verification, memory cost, open items
type: project
project: Reader
updated: 2026-11-28T18:46:06.015Z
---
Built 2026-11-28 (round 7, not committed). VoiceCatalog in src/Reader.Core/ReaderVoice.cs: English ryan (default), lessac, hfc_female, amy, en_GB alba; Swedish only sv_SE-nst-medium (no other Swedish voice in piper-tts-web 1.0.5 PATH_MAP). UI: select[data-testid=voice], data-voice on the status element.
Verified: 162 unit tests pass; C:\Temp\reader-pw\voices.mjs 65/65 in Edge (every voice downloads, plays audio that is not silent, switching while playing works). Each loaded voice costs roughly 100–190 MB of browser memory that cannot be freed (the piper module is never unloaded), and each model is about 63 MB to download.
Open: README still says one fixed voice per language (Writer); Jimmy to listen to the new voices. Replaces the voice plan in [[reader-voice-switching-plan]].
