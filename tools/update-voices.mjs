// Refreshes src/Reader.Core/Voices/piper-voices.json, Reader's snapshot of the Piper voice list.
// Usage: node tools/update-voices.mjs
// Needs Node 18 or later (global fetch) and no packages.

import { writeFile } from 'node:fs/promises';
import { fileURLToPath } from 'node:url';

const sourceUrl = 'https://huggingface.co/rhasspy/piper-voices/resolve/main/voices.json';
const target = fileURLToPath(new URL('../src/Reader.Core/Voices/piper-voices.json', import.meta.url));

const response = await fetch(sourceUrl);
if (!response.ok) {
    throw new Error(`Fetching ${sourceUrl} failed (HTTP ${response.status}).`);
}

const source = await response.json();
const voices = Object.values(source).map(voice => {
    const onnx = Object.entries(voice.files).find(([path]) => path.endsWith('.onnx'));
    if (!onnx) {
        throw new Error(`Voice ${voice.key} has no .onnx file.`);
    }

    return {
        key: voice.key,
        languageFamily: voice.language.family,
        languageCode: voice.language.code,
        languageName: voice.language.name_english,
        countryName: voice.language.country_english,
        name: voice.name,
        quality: voice.quality,
        speakers: voice.num_speakers,
        onnxBytes: onnx[1].size_bytes,
    };
});

const ordinal = (a, b) => (a < b ? -1 : a > b ? 1 : 0);
voices.sort((a, b) => ordinal(a.key, b.key));

await writeFile(target, JSON.stringify(voices, null, 2) + '\n', 'utf8');

const languages = new Set(voices.map(v => v.languageFamily));
console.log(`Wrote ${voices.length} voices in ${languages.size} languages to ${target}`);
