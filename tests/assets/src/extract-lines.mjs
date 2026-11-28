// Runs the app's own PDF.js build and line grouping (src/Reader/wwwroot/js/pdfText.js) in Node
// and writes <name>.lines.json next to each test PDF: per page, the extracted lines.
// Reader.Core.Tests feeds these fixtures to TextCleaner and compares with <name>.txt.
//
//   node tests/assets/src/extract-lines.mjs
//
// PDF.js prints "Please use the legacy build in Node.js"; that is expected and harmless here.

import { readFileSync, writeFileSync } from 'node:fs';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';

const assetsDir = resolve(dirname(fileURLToPath(import.meta.url)), '..');
const wwwroot = resolve(assetsDir, '../../src/Reader/wwwroot');

const pdfjs = await import(pathToFileURL(join(wwwroot, 'lib/pdfjs/pdf.min.mjs')).href);
pdfjs.GlobalWorkerOptions.workerSrc = pathToFileURL(join(wwwroot, 'lib/pdfjs/pdf.worker.min.mjs')).href;
const { linesFromTextItems } = await import(pathToFileURL(join(wwwroot, 'js/pdfText.js')).href);

for (const name of ['english', 'swedish', 'image-only']) {
  const data = new Uint8Array(readFileSync(join(assetsDir, `${name}.pdf`)));
  const loadingTask = pdfjs.getDocument({ data, isEvalSupported: false });
  const pdf = await loadingTask.promise;
  const pages = [];
  for (let n = 1; n <= pdf.numPages; n++) {
    const content = await (await pdf.getPage(n)).getTextContent();
    pages.push(linesFromTextItems(content.items));
  }
  await loadingTask.destroy();
  writeFileSync(join(assetsDir, `${name}.lines.json`), JSON.stringify(pages, null, 2) + '\n', 'utf8');
  console.log(`wrote ${name}.lines.json (${pages.length} pages)`);
}
