# PDF text extraction spike

> **Update, 2026-11-28:** the app now uses **PdfPig** (0.1.16), not PDF.js. The reason is to keep
> JavaScript to a minimum: PDF reading is now .NET code in `src/Reader.Core/PdfTextReader.cs`,
> and the vendored PDF.js files, `pdfText.js`, `IPdfTextExtractor` / `PdfJsTextExtractor` and the
> `*.lines.json` fixtures are gone.
>
> - It runs in WebAssembly: the Edge tests read both test PDFs word for word.
> - The line and paragraph grouping described below was ported to C# unchanged, on PdfPig's
>   `NearestNeighbourWordExtractor` words.
> - The costs named below are accepted: about 5.1 MB of assemblies in a Release publish (about 0.9 MB
>   Brotli-compressed) in the first download,
>   and parsing on the browser's only thread. The app pauses between pages so the page can redraw,
>   and a newer open ends an older one.
> - `Reader.Core.Tests/ExtractedPdfTests` now reads the test PDFs directly.
>
> The rest of this document is the original spike, kept as a record.

Date: 2026-11-28. Decision: **PDF.js** (pdfjs-dist 6.5.438), vendored under
`src/Reader/wwwroot/lib/pdfjs/`, wrapped by `src/Reader/wwwroot/js/pdfText.js` and the C# service
`IPdfTextExtractor` / `PdfJsTextExtractor`.

## Criteria (in order)

1. Correct reading order.
2. Correct å/ä/ö.
3. Works in WebAssembly.
4. Download size.

A tie goes to PDF.js.

## Test material

`tests/assets/english.pdf` and `swedish.pdf` (3 pages each, a repeated header, a "Page N of 3" /
"Sida N av 3" footer, forced hyphenated line breaks, abbreviations and numbers) and
`image-only.pdf` (one page holding only a picture of text). They are printed by headless Edge from
`tests/assets/src/documents.mjs` with `node tests/assets/src/generate.mjs`.

## What was tried and seen

### PDF.js 6.5.438

- Ran the vendored `pdf.min.mjs` + `pdf.worker.min.mjs` with Reader's own line grouping
  (`linesFromTextItems` in `pdfText.js`) in Node 26 (`tests/assets/src/extract-lines.mjs`).
  Every line came out in the right order, header first and footer last, with å/ä/ö intact
  (`Åsa, Örjan och Ärlige Älg-Åke gick över ån …`) and the hyphenated breaks as `exem-` / `pel`.
  The image-only PDF gave zero text items.
- First version used the median line spacing to detect paragraph gaps. On page 3 of the Swedish PDF
  most spacings were paragraph gaps, so the median was one and gaps were lost. Switched to the lower
  quartile, plus a fallback of 2.1 × font size; all paragraph gaps are now found.
- The extracted lines are stored as fixtures (`tests/assets/*.lines.json`).
  `Reader.Core.Tests/ExtractedPdfTests` runs `TextCleaner` on them and gets exactly the
  expected `english.txt` / `swedish.txt` paragraphs.
- In Edge 158 (Playwright, published Release build): both PDFs showed the expected 9 paragraphs
  word for word, detected English / Swedish correctly, and the image-only PDF showed
  "No readable text in this PDF". No request left the app origin, so the PDF was not uploaded and
  PDF.js came from the app itself.
- Size: `pdf.min.mjs` 474 KB + `pdf.worker.min.mjs` 1.27 MB (uncompressed). They load only when the
  first PDF is opened. Parsing runs in a Web Worker, off the UI thread.

### PdfPig 0.1.16 (NuGet, `UglyToad.PdfPig`)

- Console app on .NET 11 with `NearestNeighbourWordExtractor` and a simple baseline grouping:
  same reading order and correct å/ä/ö on `swedish.pdf`; no words on `image-only.pdf`.
- Not run inside WebAssembly in this spike. It is managed code, so it should run, but it would parse
  on the single WebAssembly UI thread (blocking the page on large files) and in the slower WASM runtime.
- Size: 5.7 MB of `UglyToad.PdfPig*.dll` before trimming (4.2 MB for `UglyToad.PdfPig.dll` alone),
  plus Reader's own line and paragraph logic.

## Why PDF.js

Criteria 1 and 2 are a tie on the test PDFs. PDF.js wins on 3 (proven in Edge, runs in a worker,
and the browser's own engine) and on 4 (about 1.75 MB loaded on demand against 5.7 MB of untrimmed
assemblies in the boot download). It is also the tie-break choice.

## Notes for maintenance

- To update PDF.js: replace the two `.mjs` files and `LICENSE` from the `build/` folder of the
  `pdfjs-dist` npm package, update the version in `pdfText.js`, then run
  `node tests/assets/src/extract-lines.mjs` and `dotnet test`.
- PDF.js 6 removed `PDFDocumentProxy.destroy()`; destroy the loading task instead.
- In Node, PDF.js warns "Please use the legacy build" and `Math.sumPrecise is not a function`; the
  text extraction still works, and neither warning appears in Edge.
- Multi-column layouts are not handled: items on the same baseline are joined left to right.
- `standard_fonts`, `cmaps` and `wasm` from pdfjs-dist are not vendored. They are needed for rendering
  and for some CJK fonts, not for Latin text extraction.
