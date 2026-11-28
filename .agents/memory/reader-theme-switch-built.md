---
name: reader-theme-switch-built
description: Reader (C:\Work\Reader) round 11 Designer, 2026-11-28 — how the light/dark theme override and the controls-bar layout were built and browser-checked
type: project
project: Reader
updated: 2026-11-28T18:46:06.009Z
---
Theme override in Reader: app.css colours are `light-dark(light, dark)` on :root; `:root[data-theme=light|dark]` sets color-scheme. `window.readerTheme` (saved/apply/set) lives in an inline script in index.html before the stylesheet; localStorage key "reader-theme" (removed for system); theme-color metas keep their system colour in `data-system`. Header select `data-testid="theme"` (system/light/dark), DOM after the drop zone; on narrow screens and before a file is open, the drop zone gets `order: 1; flex-basis: 100%` so brand and theme share the top row.
Controls bar: voice select max 20rem, language 12rem, min-width 0 down the flex chain; speed output fixed at 3.2em (51 px).
Check script: C:\Temp\reader-pw\theme.mjs <publish wwwroot> (widths 320/360/768/1280, light/dark, contrast, tab order, first-paint background after reload). Words exist only in the current sentence, so click Next before looking for [data-testid=word].
Open for Jimmy: the dark sentence highlight is faint against the reading view; native dropdown lists were not checked by eye. See [[reader-all-voices-plan]].
