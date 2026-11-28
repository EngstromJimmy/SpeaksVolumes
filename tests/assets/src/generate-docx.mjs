// Writes the Word test files tests/assets/english.docx and swedish.docx from documents.mjs.
//
//   node tests/assets/src/generate-docx.mjs
//
// Needs Node 22 or later (zlib.crc32) and no packages. Each document's paragraphs become w:p
// elements ("|" hyphen marks removed); a header part holds the page header (which Reader must not
// read), and the Swedish file adds a one-row table with "Tabellcell" text and a deleted run.
// The zip entries are stored without compression, which every .docx reader accepts.

import { writeFileSync } from 'node:fs';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { crc32 } from 'node:zlib';
import { documents } from './documents.mjs';

const assetsDir = resolve(dirname(fileURLToPath(import.meta.url)), '..');
const ns = 'xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"';

const escapeXml = s => s.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;');
const paragraph = text => `<w:p><w:r><w:t xml:space="preserve">${escapeXml(text)}</w:t></w:r></w:p>`;

function documentXml(doc, extraBody) {
  const body = doc.pages.flat().map(p => paragraph(p.replace(/\|/g, ''))).join('') + extraBody;
  return `<?xml version="1.0" encoding="UTF-8" standalone="yes"?><w:document ${ns}><w:body>${body}` +
    '<w:sectPr><w:headerReference w:type="default" r:id="rIdHeader1"/></w:sectPr></w:body></w:document>';
}

const swedishExtra =
  '<w:tbl><w:tr><w:tc>' + paragraph('Tabellcell ett: blåbär och lingon.') + '</w:tc><w:tc>' +
  paragraph('Tabellcell två: äpplen och päron.') + '</w:tc></w:tr></w:tbl>' +
  '<w:p><w:r><w:t xml:space="preserve">Det här stycket har </w:t></w:r>' +
  '<w:del w:id="1" w:author="Reader"><w:r><w:delText>borttagen text och </w:delText></w:r></w:del>' +
  '<w:r><w:t>en ändring.</w:t></w:r></w:p>';

const files = doc => ({
  '[Content_Types].xml': '<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">' +
    '<Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/>' +
    '<Override PartName="/word/document.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"/>' +
    '<Override PartName="/word/header1.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.header+xml"/></Types>',
  '_rels/.rels': '<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">' +
    '<Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="word/document.xml"/></Relationships>',
  'word/_rels/document.xml.rels': '<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">' +
    '<Relationship Id="rIdHeader1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/header" Target="header1.xml"/></Relationships>',
  'word/header1.xml': `<?xml version="1.0" encoding="UTF-8" standalone="yes"?><w:hdr ${ns}>${paragraph(doc.header)}</w:hdr>`,
});

// A zip with stored (uncompressed) entries.
function zip(entries) {
  const locals = [];
  const centrals = [];
  let offset = 0;
  for (const [name, text] of Object.entries(entries)) {
    const nameBytes = Buffer.from(name, 'utf8');
    const data = Buffer.from(text, 'utf8');
    const crc = crc32(data);
    const local = Buffer.alloc(30);
    local.writeUInt32LE(0x04034b50, 0);
    local.writeUInt16LE(20, 4);
    local.writeUInt16LE(0x0800, 6); // UTF-8 names
    local.writeUInt16LE(0, 8); // stored
    local.writeUInt32LE(crc, 14);
    local.writeUInt32LE(data.length, 18);
    local.writeUInt32LE(data.length, 22);
    local.writeUInt16LE(nameBytes.length, 26);
    locals.push(local, nameBytes, data);

    const central = Buffer.alloc(46);
    central.writeUInt32LE(0x02014b50, 0);
    central.writeUInt16LE(20, 4);
    central.writeUInt16LE(20, 6);
    central.writeUInt16LE(0x0800, 8);
    central.writeUInt32LE(crc, 16);
    central.writeUInt32LE(data.length, 20);
    central.writeUInt32LE(data.length, 24);
    central.writeUInt16LE(nameBytes.length, 28);
    central.writeUInt32LE(offset, 42);
    centrals.push(central, nameBytes);
    offset += local.length + nameBytes.length + data.length;
  }

  const centralSize = centrals.reduce((n, b) => n + b.length, 0);
  const end = Buffer.alloc(22);
  end.writeUInt32LE(0x06054b50, 0);
  end.writeUInt16LE(centrals.length / 2, 8);
  end.writeUInt16LE(centrals.length / 2, 10);
  end.writeUInt32LE(centralSize, 12);
  end.writeUInt32LE(offset, 16);
  return Buffer.concat([...locals, ...centrals, end]);
}

for (const [name, doc] of Object.entries(documents).filter(([name]) => name === 'english' || name === 'swedish')) {
  const entries = { ...files(doc), 'word/document.xml': documentXml(doc, name === 'swedish' ? swedishExtra : '') };
  const target = join(assetsDir, `${name}.docx`);
  writeFileSync(target, zip(entries));
  console.log(`Wrote ${target}`);
}
