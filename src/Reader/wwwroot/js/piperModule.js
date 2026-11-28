// Reader's stand-in for the piper-tts-web module, used as Blazm.Piper's PiperOptions.ModuleUrl.
//
// Workarounds, all without changing Blazm.Piper (see docs/blazm-piper-proposals.md):
// 1. piper-tts-web 1.0.5 as bundled by jsDelivr imports onnxruntime-web 1.27.0 but hard-codes ONNX
//    WASM paths for 1.18.0 on cdnjs, where 1.27's ort-wasm-simd-threaded.mjs does not exist, so the
//    first synthesis fails with "no available backend found". Here wasmPaths is pinned to the
//    matching 1.27.0 files on jsDelivr before piper is loaded.
// 2. piper-tts-web keeps one session per module instance, loaded with the first voice it gets.
//    This module is imported with "?voice=<id>" and loads piper with the same query, so every voice
//    gets its own piper module instance and session.

const piperUrl = 'https://cdn.jsdelivr.net/npm/@mintplex-labs/piper-tts-web@1.0.5/+esm';
// Must match the onnxruntime-web URL inside the piper bundle so both share one module instance.
const ortUrl = 'https://cdn.jsdelivr.net/npm/onnxruntime-web@1.27.0/wasm/+esm';
const ortWasmBase = 'https://cdn.jsdelivr.net/npm/onnxruntime-web@1.27.0/dist/';

const voice = new URL(import.meta.url).searchParams.get('voice') ?? 'default';

let piperPromise;

function piper() {
    piperPromise ??= pinOrtWasmPaths().then(() => import(`${piperUrl}?voice=${encodeURIComponent(voice)}`));
    return piperPromise;
}

async function pinOrtWasmPaths() {
    const module = await import(ortUrl);
    const ort = module.default ?? module;
    // piper's init() assigns its 1.18.0 cdnjs path on every new session; ignore that assignment.
    Object.defineProperty(ort.env.wasm, 'wasmPaths', {
        configurable: true,
        enumerable: true,
        get: () => ortWasmBase,
        set: () => { },
    });
    // Run ONNX inference in onnxruntime's proxy worker instead of on the UI thread.
    ort.env.wasm.proxy = true;
}

// 3. piper-tts-web's download() does not await writing the files to the origin-private file system,
//    so it resolves while the model file is still empty and the first predict() reads 0 bytes
//    ("No graph was found in the protobuf"). An interrupted write also leaves an empty file that
//    piper treats as cached for ever. Reader downloads and writes the files itself (to the same
//    place piper reads from), and removes empty cached files before predicting.

const storageDirectory = async () => (await navigator.storage.getDirectory()).getDirectoryHandle('piper', { create: true });

// 4. piper-tts-web 1.0.5 only knows the voices in its PATH_MAP (no sv_SE-lisa-medium, for one), and
//    its session looks the model up there. Reader offers every voice in rhasspy/piper-voices, so the
//    path is built from the voice id the way that repo lays files out, and added to this module
//    instance's PATH_MAP before piper uses it. Files come from rhasspy/piper-voices, the source of
//    Reader's voice list: piper's HF_BASE mirror lacks newer voices. piper finds them anyway, because
//    it reads cached files by file name only.
const voicesBase = 'https://huggingface.co/rhasspy/piper-voices/resolve/main';
const voiceIdPattern = /^(([a-z]{2,3})_[A-Za-z]{2})-([^-/]+)-(x_low|low|medium|high)$/;

async function voicePath(voiceId) {
    const match = voiceIdPattern.exec(voiceId);
    if (!match) {
        throw new Error(`Unknown Piper voice: ${voiceId}`);
    }

    const [, code, family, name, quality] = match;
    const { PATH_MAP } = await piper();
    PATH_MAP[voiceId] ??= `${family}/${code}/${name}/${quality}/${voiceId}.onnx`;
    return PATH_MAP[voiceId];
}

async function voiceFileUrls(voiceId) {
    const path = await voicePath(voiceId);
    return [`${voicesBase}/${path}`, `${voicesBase}/${path}.json`];
}

async function fileSize(directory, name) {
    try {
        return (await (await directory.getFileHandle(name)).getFile()).size;
    } catch {
        return -1;
    }
}

async function removeEmptyFiles(voiceId) {
    const directory = await storageDirectory();
    for (const url of await voiceFileUrls(voiceId)) {
        const name = url.split('/').at(-1);
        if (await fileSize(directory, name) === 0) {
            await directory.removeEntry(name);
        }
    }
}

export async function download(voiceId, progress) {
    const directory = await storageDirectory();
    for (const url of await voiceFileUrls(voiceId)) {
        const name = url.split('/').at(-1);
        if (await fileSize(directory, name) > 0) {
            continue;
        }

        const response = await fetch(url);
        if (!response.ok || !response.body) {
            throw new Error(`Downloading ${name} failed (HTTP ${response.status}).`);
        }

        const total = Number(response.headers.get('Content-Length') ?? 0);
        const reader = response.body.getReader();
        const chunks = [];
        let loaded = 0;
        for (;;) {
            const { done, value } = await reader.read();
            if (done) break;
            chunks.push(value);
            loaded += value.length;
            if (name.endsWith('.onnx')) {
                progress?.({ url, total, loaded });
            }
        }

        const writable = await (await directory.getFileHandle(name, { create: true })).createWritable();
        await writable.write(new Blob(chunks));
        await writable.close();
    }
}

export async function predict(options, ...rest) {
    await removeEmptyFiles(options.voiceId);
    return (await piper()).predict(options, ...rest);
}

// piper's own stored() lists only voices in its PATH_MAP, so the cached files are listed here.
export async function stored() {
    const directory = await storageDirectory();
    const complete = [];
    for await (const name of directory.keys()) {
        if (name.endsWith('.onnx') && await fileSize(directory, name) > 0 && await fileSize(directory, `${name}.json`) > 0) {
            complete.push(name.slice(0, -'.onnx'.length));
        }
    }
    return complete;
}

export async function remove(voiceId) {
    await voicePath(voiceId);
    return (await piper()).remove(voiceId);
}
export async function flush(...args) { return (await piper()).flush(...args); }
export async function voices(...args) { return (await piper()).voices(...args); }
