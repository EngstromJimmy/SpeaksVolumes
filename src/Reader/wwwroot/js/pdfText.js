// Extracts the text of a PDF in the browser with the vendored PDF.js build (lib/pdfjs, pdfjs-dist 6.5.438).
// The PDF bytes never leave the browser. Returns, per page, the text lines top to bottom;
// an empty string marks a vertical gap that is larger than normal line spacing (a paragraph break).

const pdfjsUrl = new URL('../lib/pdfjs/pdf.min.mjs', import.meta.url).href;
const workerUrl = new URL('../lib/pdfjs/pdf.worker.min.mjs', import.meta.url).href;

let pdfjsPromise;

function loadPdfJs() {
    pdfjsPromise ??= import(pdfjsUrl).then(pdfjs => {
        pdfjs.GlobalWorkerOptions.workerSrc = workerUrl;
        return pdfjs;
    });
    return pdfjsPromise;
}

/**
 * Extracts per-page text lines from a PDF.
 * @param {{ arrayBuffer(): Promise<ArrayBuffer> } | Uint8Array | ArrayBuffer} source
 *   A .NET DotNetStreamReference, or the raw bytes.
 * @returns {Promise<string[][]>} One array of lines per page; pages without text give an empty array.
 */
export async function extractLines(source) {
    const pdfjs = await loadPdfJs();
    const data = source instanceof Uint8Array ? source
        : source instanceof ArrayBuffer ? new Uint8Array(source)
        : new Uint8Array(await source.arrayBuffer());

    const loadingTask = pdfjs.getDocument({ data, isEvalSupported: false, enableXfa: false });
    const pdf = await loadingTask.promise;
    try {
        const pages = [];
        for (let pageNumber = 1; pageNumber <= pdf.numPages; pageNumber++) {
            const page = await pdf.getPage(pageNumber);
            const content = await page.getTextContent();
            pages.push(linesFromTextItems(content.items));
            page.cleanup();
        }
        return pages;
    } finally {
        await loadingTask.destroy();
    }
}

/**
 * Groups PDF.js text items into lines: items whose baselines are within half a font size
 * share a line; lines are ordered top to bottom, items left to right, and a space is inserted
 * where the horizontal gap between two items is wider than a fraction of the font size.
 * Exported separately so the grouping can be checked outside the browser.
 * @param {Array<{ str?: string, transform?: number[], width?: number, height?: number }>} items
 * @returns {string[]}
 */
export function linesFromTextItems(items) {
    const glyphs = items
        .filter(item => typeof item.str === 'string' && item.transform && item.str.trim().length > 0)
        .map(item => {
            const [, , c, d, x, y] = item.transform;
            const size = Math.hypot(c, d) || item.height || 10;
            return { text: item.str.normalize('NFC'), x, y, width: item.width ?? 0, size };
        })
        .sort((a, b) => b.y - a.y || a.x - b.x);

    const lines = [];
    for (const glyph of glyphs) {
        const line = lines.at(-1);
        if (line && Math.abs(line.y - glyph.y) <= Math.min(line.size, glyph.size) / 2) {
            line.items.push(glyph);
        } else {
            lines.push({ y: glyph.y, size: glyph.size, items: [glyph] });
        }
    }

    const texts = lines.map(line => lineText(line.items));
    return insertParagraphGaps(lines, texts);
}

function lineText(items) {
    items.sort((a, b) => a.x - b.x);
    let text = '';
    let previous;
    for (const item of items) {
        if (previous) {
            const gap = item.x - (previous.x + previous.width);
            const needsSpace = gap > Math.min(previous.size, item.size) * 0.15;
            if (needsSpace && !/\s$/.test(text) && !/^\s/.test(item.text)) {
                text += ' ';
            }
        }
        text += item.text;
        previous = item;
    }
    return text.replace(/\s+/g, ' ').trim();
}

function insertParagraphGaps(lines, texts) {
    const deltas = [];
    for (let i = 1; i < lines.length; i++) {
        deltas.push(lines[i - 1].y - lines[i].y);
    }
    // The lower quartile is the normal line spacing even when many deltas are paragraph gaps.
    const typical = lowerQuartile(deltas.filter(d => d > 0));

    const result = [];
    texts.forEach((text, i) => {
        if (i > 0) {
            const delta = deltas[i - 1];
            const size = Math.max(lines[i - 1].size, lines[i].size);
            if ((typical > 0 && delta > typical * 1.3) || delta > size * 2.1) {
                result.push('');
            }
        }
        result.push(text);
    });
    return result;
}

function lowerQuartile(values) {
    if (values.length === 0) {
        return 0;
    }
    const sorted = [...values].sort((a, b) => a - b);
    return sorted[Math.floor(sorted.length / 4)];
}
