# SpeaksVolumes

SpeaksVolumes opens a document (PDF, Word or plain text) or pasted text, shows the text as a clean
reading view and reads it aloud with a Piper voice. It is built for English and Swedish, and any
other language Piper has a voice for can be chosen by hand. It highlights the current sentence
exactly and the current word by estimate.

It is a standalone Blazor WebAssembly app on .NET 11. Files are read in the browser: PDFs by
[PdfPig](https://github.com/UglyToad/PdfPig), Word, text and Markdown files by its own code,
all in .NET. Speech comes from Piper TTS
through [Blazm.Piper](https://github.com/EngstromJimmy/Blazm.Piper). Nothing is uploaded: the file
or pasted text never leaves the browser, and the app can be hosted as static files.

## What it does

- **Open a document** with the file picker or by dropping it on the page. Files over 200 MB are
  refused.
  - PDF (`.pdf`): the text layer.
  - Word (`.docx`): body paragraphs and the text in tables. Headers, footers, footnotes, comments
    and deleted tracked changes are skipped. Old binary `.doc` files are not supported.
  - Plain text (`.txt`): UTF-8 or UTF-16 with a byte-order mark, UTF-8 without one, and
    Latin-1 when the file is not valid UTF-8. A blank line ends a paragraph.
  - Markdown (`.md`, `.markdown`): decoded like plain text, then read without the markup.
    Headings, list items and table rows become paragraphs, and links and images keep their text.
    Code blocks, front matter and HTML comments are skipped.
  - Other file types show "SpeaksVolumes opens PDF, Word (.docx), text and Markdown (.md) files."
- **Paste text:** paste into the text box and press **Read text**. The text opens in the reading
  view; it does not start playing until Play is pressed. Once a document is open, the box is behind
  a **Paste text** button.
- **Reading view:** the text as paragraphs. In PDFs, text and Markdown files, hyphenated line breaks are
  joined. For PDFs only, repeated page headers, footers and page numbers are skipped on a
  best-effort basis.
- **Language:** a Language list offers every language Piper has a voice for. English or Swedish
  is detected per document; any other language is chosen by hand. Choosing a language downloads
  nothing until Play or a voice choice.
- **Voice:** a Voice list next to it offers every Piper voice of the current language, with its
  region, quality and model size, for example "Ryan – US, medium (63 MB)".
  - Defaults: Ryan (US) for English and NST for Swedish. Other languages start with their first
    medium-quality voice.
  - Choosing a voice stops playback and downloads that voice at once, with a progress bar, unless
    the browser already has it. Play continues from the current sentence in the new voice.
  - The choice is kept per language while the page is open, not between visits.
- **Theme:** follows the system's light or dark setting. A Theme list (System, Light, Dark)
  overrides it, and the browser remembers the choice.
- **Bionic text:** a Bionic checkbox next to the theme sets the start of each word in bold and the
  rest of the text in grey, which some readers find easier to follow. The browser remembers the choice. Numbers and words in
  scripts without separate letters (Arabic, Chinese and others) stay plain.
- **Controls:**
  - Play, Pause/Resume and Stop.
  - Speed from 0.5× to 3× in steps of 0.25. A change applies to the sentence that is playing.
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
- The first use of a voice downloads its model from Hugging Face (`rhasspy/piper-voices`). The
  Voice list shows each model's size: about 20 to 140 MB, and 63 to 79 MB for medium-quality
  voices. A progress bar shows the download. The model is stored by the browser, so this happens
  once per voice and browser profile.
- The voice list is a snapshot of Piper's list in `src/Reader.Core/Voices/piper-voices.json`.
  Refresh it with `node tools/update-voices.mjs` (Node 18 or later).
- Each voice used stays loaded in the browser's memory until the page is closed or reloaded,
  so trying many voices in one visit uses a lot of memory.
- Opening a file needs no further download: the PDF, Word, text and Markdown readers are part
  of the app.

## Tests

```sh
dotnet test Reader.slnx
```

- `tests/Reader.Core.Tests` (xUnit): text clean-up, sentence splitting, language detection,
  word-timing estimates, extraction fixtures, the Word, text-file and Markdown readers, Bionic text and the playback
  session.
- `tests/Reader.BrowserTests` (xUnit + Playwright): drives Edge through the published app. These
  tests are skipped unless the environment variable `READER_BROWSER_TESTS=1` is set. They need
  Edge, and the first run downloads several hundred MB of voice models into a browser profile.
  Later runs reuse that profile, but some tests start from an empty browser and download their
  voices again on every run.
- Test files are in `tests/assets`: PDFs (`english.pdf`, `swedish.pdf`, `image-only.pdf`) with
  their expected text (`english.txt`, `swedish.txt`), Word files (`english.docx`,
  `swedish.docx`) and the generator scripts in `tests/assets/src`. Regenerate them with
  `node tests/assets/src/generate.mjs` and
  `node tests/assets/src/generate-docx.mjs` (Node 22 or later for the last one).

## Deploy

`.github/workflows/deploy-pages.yml` publishes the app to GitHub Pages on every push to `main`
(or when run by hand). It runs the unit tests, publishes a Release build, sets the base path to
`/<repository name>/` and adds the `.nojekyll` and `404.html` files Pages needs.

One-time setup: in the repository on GitHub, **Settings > Pages > Source** must be
**GitHub Actions**.

## Solution layout

| Path | Contents |
|---|---|
| `src/Reader` | The Blazor WebAssembly app: page, components, JS interop (audio, Piper module, file drop) |
| `src/Reader.Core` | Pure logic: PDF (PdfPig), Word, text-file and Markdown readers, Bionic text, text clean-up, sentence splitter, language detector, word timing, document model, playback session |
| `tests/Reader.Core.Tests` | Unit tests for `Reader.Core` |
| `tests/Reader.BrowserTests` | Opt-in Edge tests with Playwright |
| `tests/assets` | Test PDFs and Word files, expected text and generators |
| `tools/` | `update-voices.mjs`, which refreshes the voice list snapshot |
| `docs/` | Design notes (below) |
| `external/Blazm.Piper` | Git submodule, not edited |

## Design notes

- [PDF extraction spike](docs/pdf-extraction-spike.md): PDF.js against PdfPig, and why the app moved to PdfPig.
- [Blazm.Piper: verified API and proposed upstream changes](docs/blazm-piper-proposals.md): what
  the library does, the piper-tts-web problems SpeaksVolumes works around, and changes proposed upstream.

## Known limits

- No OCR. A scanned PDF with no text layer shows "No readable text in this PDF". A Word or text
  file with no text shows "No readable text in this file".
- Only `.pdf`, `.docx`, `.txt` and `.md` files open. Old `.doc` files, RTF, ODT and others do not.
- Markdown is read by a small reader of its own, not a full parser. It covers the common
  syntax; unusual markup can be left in the text, and code blocks are never read.
- Word: only the main body and tables are read. Text in headers, footers, footnotes and comments
  is skipped, and images are ignored.
- Page-number and header/footer clean-up runs for PDFs only. Repeated lines in Word, text or
  pasted text are read as they are.
- Multi-column PDF layouts are not handled; text on the same line is joined left to right.
- PDFs are read on the browser's only thread, one page at a time. The page stays responsive
  between pages, but a very large PDF takes a while to open.
- PdfPig adds about 5.1 MB of assemblies (about 0.9 MB Brotli-compressed) to the app's first download.
- The word highlight is an estimate. Piper gives no word timings.
- Only the theme and the Bionic choice are remembered between visits: not the document, the
  reading position or the voice.
- Automatic language detection knows only English and Swedish. Sentence splitting and the word
  highlight are tuned for those two languages.
- Most voices have not been heard. Besides English and Swedish voices, only a Portuguese voice
  was tried. Languages in other scripts (Chinese, Japanese, Arabic and others) are untested and
  may read poorly.
- Not usable offline on first use, because the voice and the Piper module are downloaded.
- Sentences are selected with the mouse. With the keyboard, use Previous/Next and then Play.

## Not yet checked by a person

These need a human ear and eye and have not been verified:

- Audio quality of the voices.
- How well the word highlight keeps up with the speech.
- Dark-mode colours.
- Drag and drop of a file from the operating system (the browser tests simulate the drop).
