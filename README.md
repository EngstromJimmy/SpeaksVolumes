# Reader

Reader opens a PDF, shows its text as a clean reading view and reads it aloud in English or
Swedish. It highlights the current sentence exactly and the current word by estimate.

It is a standalone Blazor WebAssembly app on .NET 11. Text is extracted in the browser by a
vendored copy of PDF.js, and speech comes from Piper TTS through
[Blazm.Piper](https://github.com/EngstromJimmy/Blazm.Piper). The PDF never leaves the browser,
and the app can be hosted as static files.

## What it does

- **Open a PDF** with the file picker or by dropping it on the page. Files over 200 MB are refused.
- **Reading view:** the extracted text, with hyphenated line breaks joined and repeated page
  headers, footers and page numbers skipped on a best-effort basis.
- **Language:** detected per document (English or Swedish), with an English/Swedish switch that
  overrides it. Each language has one fixed voice: `en_US-ryan-medium` and `sv_SE-nst-medium`.
- **Controls:**
  - Play, Pause/Resume and Stop.
  - Speed from 0.5× to 2× in steps of 0.25. A change applies to the sentence that is playing.
  - Previous and Next sentence.
  - Click a sentence to start reading from there.
- **Highlighting:** the current sentence is highlighted, and the current word is estimated from
  the clip length. The view scrolls to keep it visible.

## Requirements

- .NET 11 SDK.
- A Chromium browser such as Microsoft Edge. Automated checks have been run in Edge only.
- Internet on first use (see [First use](#first-use)).

## Getting the source

Blazm.Piper is not on NuGet. It is a git submodule at `external/Blazm.Piper`, referenced as a
project, and used unchanged.

```sh
git clone --recurse-submodules <repo-url>
# or, in an existing clone:
git submodule update --init
```

## Running

```sh
dotnet run --project src/Reader --launch-profile http
```

Then open http://localhost:5247. The `https` profile serves https://localhost:7089 (see
`src/Reader/Properties/launchSettings.json`).

For static hosting, publish and serve the `wwwroot` folder of the output over https:

```sh
dotnet publish src/Reader -c Release
```

## First use

- The Piper JavaScript module and its ONNX runtime load from jsDelivr.
- The first Play in a language downloads that voice model, about 60 MB, from Hugging Face. A
  progress bar shows the download. The model is stored by the browser, so this happens once per
  language and browser profile.
- PDF.js is part of the app and loads when the first PDF is opened.

## Tests

```sh
dotnet test Reader.slnx
```

- `tests/Reader.Core.Tests` (xUnit): text clean-up, sentence splitting, language detection,
  word-timing estimates, extraction fixtures and the playback session.
- `tests/Reader.BrowserTests` (xUnit + Playwright): drives Edge through the published app. These
  tests are skipped unless the environment variable `READER_BROWSER_TESTS=1` is set. They need
  Edge and download both voice models (about 100 MB together).
- Test PDFs (`english.pdf`, `swedish.pdf`, `image-only.pdf`), their expected text and the
  generator scripts are in `tests/assets`. Regenerate them with
  `node tests/assets/src/generate.mjs` and `node tests/assets/src/extract-lines.mjs`.

## Solution layout

| Path | Contents |
|---|---|
| `src/Reader` | The Blazor WebAssembly app: page, components, JS interop (PDF.js, audio, Piper module) |
| `src/Reader.Core` | Pure logic: text clean-up, sentence splitter, language detector, word timing, document model, playback session |
| `tests/Reader.Core.Tests` | Unit tests for `Reader.Core` |
| `tests/Reader.BrowserTests` | Opt-in Edge tests with Playwright |
| `tests/assets` | Test PDFs, expected text and generators |
| `docs/` | Design notes (below) |
| `external/Blazm.Piper` | Git submodule, not edited |

## Design notes

- [PDF extraction spike](docs/pdf-extraction-spike.md): why PDF.js was chosen over PdfPig.
- [Blazm.Piper: verified API and proposed upstream changes](docs/blazm-piper-proposals.md): what
  the library does, the piper-tts-web problems Reader works around, and changes proposed upstream.

## Known limits

- No OCR. A scanned PDF with no text layer shows "No readable text in this PDF".
- Multi-column layouts are not handled; text on the same line is joined left to right.
- The word highlight is an estimate. Piper gives no word timings.
- Nothing is remembered between visits: not the document, not the reading position.
- Not usable offline on first use, because the voice and the Piper module are downloaded.
- Sentences are selected with the mouse. With the keyboard, use Previous/Next and then Play.

## Not yet checked by a person

These need a human ear and eye and have not been verified:

- Audio quality of both voices.
- How well the word highlight keeps up with the speech.
- Dark-mode colours.
- Drag and drop of a file from the operating system (the browser tests simulate the drop).
