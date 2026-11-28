// Regenerates the test PDFs in tests/assets from documents.mjs with headless Microsoft Edge.
//
//   node tests/assets/src/generate.mjs [path-to-msedge.exe]
//
// Writes english.pdf / english.txt, swedish.pdf / swedish.txt and image-only.pdf.
// The .txt files hold the expected cleaned paragraphs, one per line.

import { execFileSync } from 'node:child_process';
import { mkdtempSync, readFileSync, rmSync, writeFileSync, existsSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';
import { documents } from './documents.mjs';

const srcDir = dirname(fileURLToPath(import.meta.url));
const assetsDir = resolve(srcDir, '..');
const edge = process.argv[2]
  ?? ['C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe', 'C:/Program Files/Microsoft/Edge/Application/msedge.exe']
    .find(existsSync);
if (!edge) {
  throw new Error('msedge.exe not found; pass its path as the first argument.');
}

const escapeHtml = s => s.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;');

// "exem|pel" -> "exem-<br>pel" in the PDF and "exempel" in the expected text.
const toHtml = paragraph => escapeHtml(paragraph).replace(/\|/g, '-<br>');
const toExpected = paragraph => paragraph.replace(/\|/g, '');

const style = `
  @page { size: A4; margin: 0; }
  body { margin: 0; font-family: Georgia, 'Times New Roman', serif; font-size: 13pt; line-height: 1.45; color: #111; }
  .page { position: relative; width: 210mm; height: 297mm; box-sizing: border-box; padding: 22mm 25mm; page-break-after: always; overflow: hidden; }
  .page:last-child { page-break-after: auto; }
  header { font-size: 10pt; color: #555; border-bottom: 1px solid #aaa; padding-bottom: 2mm; margin-bottom: 10mm; }
  footer { position: absolute; bottom: 15mm; left: 25mm; right: 25mm; text-align: center; font-size: 10pt; color: #555; }
  p { margin: 0 0 6mm 0; text-align: left; }
`;

function documentHtml(doc) {
  const total = doc.pages.length;
  const pages = doc.pages.map((paragraphs, i) => `
  <section class="page">
    <header>${escapeHtml(doc.header)}</header>
    ${paragraphs.map(p => `<p>${toHtml(p)}</p>`).join('\n    ')}
    <footer>${escapeHtml(doc.footer(i + 1, total))}</footer>
  </section>`).join('');
  return `<!DOCTYPE html>
<html lang="${doc.lang}">
<head><meta charset="utf-8"><title>${escapeHtml(doc.title)}</title><style>${style}</style></head>
<body>${pages}
</body>
</html>
`;
}

function runEdge(args) {
  const profile = mkdtempSync(join(tmpdir(), 'reader-edge-'));
  try {
    execFileSync(edge, ['--headless', '--disable-gpu', '--no-first-run', '--no-pdf-header-footer', `--user-data-dir=${profile}`, ...args], { stdio: 'ignore' });
  } finally {
    rmSync(profile, { recursive: true, force: true });
  }
}

function printToPdf(htmlPath, pdfPath) {
  runEdge([`--print-to-pdf=${pdfPath}`, pathToFileURL(htmlPath).href]);
  console.log(`wrote ${pdfPath}`);
}

for (const [name, doc] of Object.entries(documents)) {
  const htmlPath = join(srcDir, `${name}.html`);
  writeFileSync(htmlPath, documentHtml(doc), 'utf8');
  printToPdf(htmlPath, join(assetsDir, `${name}.pdf`));
  const expected = doc.pages.flat().map(toExpected).join('\n') + '\n';
  writeFileSync(join(assetsDir, `${name}.txt`), expected, 'utf8');
}

// Image-only PDF: screenshot a page of text to PNG, then print a page holding only that picture.
const textHtml = join(srcDir, 'image-only-text.html');
const work = mkdtempSync(join(tmpdir(), 'reader-assets-'));
const pngPath = join(work, 'image-only-text.png');
runEdge(['--window-size=900,500', '--hide-scrollbars', `--screenshot=${pngPath}`, pathToFileURL(textHtml).href]);
const png = readFileSync(pngPath).toString('base64');
const imageHtml = join(work, 'image-only.html');
writeFileSync(imageHtml, `<!DOCTYPE html>
<html lang="en">
<head><meta charset="utf-8"><title>Image only</title>
<style>@page { size: A4; margin: 20mm; } body { margin: 0; } img { width: 100%; }</style></head>
<body><img src="data:image/png;base64,${png}" alt=""></body>
</html>
`, 'utf8');
printToPdf(imageHtml, join(assetsDir, 'image-only.pdf'));
rmSync(work, { recursive: true, force: true });
