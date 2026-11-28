# Blazm.Piper: verified API and proposed upstream changes

Reader uses Blazm.Piper from source as a git submodule at `external/Blazm.Piper`
(commit `069519c`, package version 0.1.0). Reader does not change it. This file records
what the source actually does and what Reader would like changed upstream.

Read on 2026-11-28 from the submodule source and from the piper-tts-web module it loads
(`@mintplex-labs/piper-tts-web` 1.0.5, the version jsDelivr served that day).

## API as verified in source

### Registration

```csharp
public static IServiceCollection AddBlazmPiper(this IServiceCollection services, Action<PiperOptions>? configure = null)
```

Registers `PiperOptions` as a singleton and `PiperEngine` as **scoped** (one per app in WebAssembly).

```csharp
public sealed class PiperOptions
{
    public string ModuleUrl { get; set; } = "https://cdn.jsdelivr.net/npm/@mintplex-labs/piper-tts-web/+esm";
    public string? DefaultVoiceId { get; set; }
}
```

### PiperEngine

`public PiperEngine(IJSRuntime jsRuntime, PiperOptions options)` — the constructor is public, so an
app can create its own engines.

| Member | Notes |
|---|---|
| `Task InitializeAsync(CancellationToken ct = default)` | Imports the JS module (`import(ModuleUrl)`), cached in a field. |
| `Task<bool> IsSupportedAsync()` | True if the module import succeeds. |
| `Task<PiperAudio> SynthesizeAsync(string text, string voiceId, CancellationToken ct = default)` | Calls the module's `predict({ text, voiceId })`, gets a Blob, creates a blob URL with `URL.createObjectURL`. |
| `Task<PiperAudio> SynthesizeAsync(string text, CancellationToken ct = default)` | Uses `DefaultVoiceId`; throws `InvalidOperationException` when it is null. |
| `Task DownloadVoiceAsync(string voiceId, IProgress<PiperDownloadProgress>? progress = null, CancellationToken ct = default)` | Calls the module's `download(voiceId, callback)`. Progress is polled every 200 ms from a global set by a `new Function(...)` trampoline; under a CSP without `unsafe-eval` progress silently stops, the download still works. |
| `Task<IReadOnlyList<string>> GetStoredVoicesAsync(...)`, `RemoveVoiceAsync(voiceId, ...)`, `FlushVoicesAsync(...)` | Manage the cached voices. |
| `Task<JsonElement> GetAvailableVoicesAsync(...)` | Remote voice catalog as raw JSON. |
| `ValueTask DisposeAsync()` | Disposes the module reference. |

```csharp
public sealed record PiperDownloadProgress(string Url, long Loaded, long Total)
{
    public double Fraction => Total > 0 ? (double)Loaded / Total : 0;
}
```

`Url` is the file being downloaded. The model download reports `.onnx` progress only (the small
`.onnx.json` config is fetched without progress).

### PiperAudio (the synthesized clip)

| Member | Notes |
|---|---|
| `string Url` | `blob:` URL of a WAV (`audio/x-wav`), valid until the clip is disposed. |
| `Task<PiperPlayback> PlayAsync(double volume = 1.0, double rate = 1.0, CancellationToken ct = default)` | Creates `new Audio(Url)`, sets `volume` (clamped 0–1) and `playbackRate` (clamped 0.5–2.0), calls `play()`. |
| `Task<byte[]> GetBytesAsync(CancellationToken ct = default)` | The WAV bytes (Blob → ArrayBuffer → Uint8Array → `byte[]`). |
| `ValueTask DisposeAsync()` | Calls `URL.revokeObjectURL(Url)` and disposes the Blob reference. Idempotent. |

`PiperAudio` has no duration property. The WAV header gives it (mono float32 PCM written by
piper-tts-web; sample rate from the voice config, normally 22050 Hz for medium voices), or an
`HTMLAudioElement` reports `duration` after `loadedmetadata`.

### PiperPlayback (returned by `PlayAsync`)

| Member | Notes |
|---|---|
| `ValueTask<bool> IsEndedAsync()`, `IsPausedAsync()` | Read `ended` / `paused` of the audio element. |
| `Task StopAsync()` | Calls `pause()` only. No reset, no resume method. |
| `Task WaitForEndAsync(CancellationToken ct = default)` | Polls every 100 ms; returns when the clip has ended **or is paused**. |
| `ValueTask DisposeAsync()` | Pauses and disposes the element reference. |

No position, `currentTime`, `duration` or events are exposed.

### Where things load from

- JS module: `ModuleUrl`, default `https://cdn.jsdelivr.net/npm/@mintplex-labs/piper-tts-web/+esm` —
  **unversioned**, so it floats to the newest release.
- That module then imports, from jsDelivr: its own phonemizer chunk, `onnxruntime-web@1.27.0/wasm`
  (resolved by jsDelivr from the package's `^1.18.0` range) and `@diffusionstudio/piper-wasm@1.0.0`
  (espeak-ng phonemizer `.wasm` and `.data`).
- ONNX runtime WASM binaries: `https://cdnjs.cloudflare.com/ajax/libs/onnxruntime-web/1.18.0/`
  (hard-coded `wasmPaths`). The JS (1.27.0) and WASM (1.18.0) versions differ, and **this breaks
  synthesis** (seen in Edge on 2026-11-28): onnxruntime 1.27 asks for `ort-wasm-simd-threaded.mjs`,
  which does not exist on cdnjs 1.18.0 (HTTP 404), and `predict` fails with "no available backend
  found". Reader works around it (see "Reader's workarounds" below).
- Voice models: `https://huggingface.co/diffusionstudio/piper-voices/resolve/main/<path>.onnx` and
  `.onnx.json`, cached in the origin-private file system (`navigator.storage`).

### Voice ids

Reader's two default voices are in piper-tts-web's static voice map:
`en_US-ryan-medium` → `en/en_US/ryan/medium/en_US-ryan-medium.onnx` and
`sv_SE-nst-medium` → `sv/sv_SE/nst/medium/sv_SE-nst-medium.onnx`. Blazm.Piper also has them as
`PiperVoices.EnglishUsMaleRyan` and `PiperVoices.SwedishNst`. The Swedish model URL answered
HTTP 302 to the Hugging Face CDN on 2026-11-28. Both were downloaded and synthesized in Edge on
2026-11-28 (through Reader's workarounds).

The voice picker adds `en_US-lessac-medium`, `en_US-hfc_female-medium`, `en_US-amy-medium` and
`en_GB-alba-medium`, all in `PATH_MAP` (about 63 MB each). Each was downloaded and played audible
audio in Edge on 2026-11-28. `PATH_MAP` has no Swedish voice besides `sv_SE-nst-medium`.

Since round 11 Reader offers every voice in rhasspy/piper-voices (188 voices in 57 languages,
snapshot in `src/Reader.Core/Voices/piper-voices.json`, refreshed by `tools/update-voices.mjs`).
Voices outside `PATH_MAP` work through workaround 4 below; `sv_SE-lisa-medium` and
`pt_PT-tugão-medium` (non-ASCII id) were downloaded and played audible audio in Edge on 2026-11-28.
Other languages are not heard one by one.

### Concurrency and voice switching (important)

piper-tts-web keeps **one** `TtsSession` per module instance (`TtsSession._instance`). The model and
voice config are loaded once, in the first session's `init()`, for the first voice used. A later
`predict` with another `voiceId` only changes the `voiceId` field and keeps using the first model.

- **Switching voices does not work within one module instance**: after English is synthesized,
  "Swedish" text would still be spoken with the English model (and the reverse).
- **Concurrent `SynthesizeAsync` calls** share that one ONNX `InferenceSession`. Each call creates
  a new phonemizer instance, but `session.run` calls overlap. Treat it as not safe: Reader should
  run synthesis calls one at a time (a queue or semaphore), which also suits "prepare the next one
  or two sentences ahead".
- **Reader's workaround (verified):** one `PiperEngine` per voice, created with the public
  constructor, each with its own `ModuleUrl` (`./js/piperModule.js?voice=<id>`). That module loads
  piper-tts-web with the same query string, so each voice gets its own module instance and session.
  In Edge the same text gave different audio from the two engines (different size and SHA-256).

### Cross-origin isolation

Not required. piper-tts-web sets `ort.env.wasm.numThreads = navigator.hardwareConcurrency`;
without cross-origin isolation (no `SharedArrayBuffer`) onnxruntime-web falls back to a single
thread. Adding COOP/COEP headers to get threads would block the jsDelivr, cdnjs and Hugging Face
loads unless they send CORP headers, so Reader should not add them. Single-threaded inference runs
on the UI thread and blocked it for 0.7–1.5 s per sentence (Edge long tasks), so Reader sets
`ort.env.wasm.proxy = true`; inference then runs in onnxruntime's proxy worker and no long tasks
were seen. onnxruntime still logs two harmless warnings: "env.wasm.numThreads is set to 20 …" and
"WebAssembly multi-threading is not supported … Falling back to single-threading".

### Voice download does not wait for the file write

piper-tts-web's `download()` calls its OPFS write without `await` (`C(s, await j(s, …))` inside
`Promise.all`), so it resolves while the model file is still empty. The first `predict` then reads
0 bytes and fails with "Can't create a session … No graph was found in the protobuf" (seen in Edge).
A tab closed during the write leaves an empty `.onnx` that `stored()` lists and `predict` uses for
ever. `PiperEngine.DownloadVoiceAsync` returns too early as a result.

### Reader's workarounds

All in `src/Reader/wwwroot/js/piperModule.js`, Reader's own stand-in module that
`PiperOptions.ModuleUrl` points at, so Blazm.Piper is used unchanged:

1. Pins onnxruntime's `env.wasm.wasmPaths` to `https://cdn.jsdelivr.net/npm/onnxruntime-web@1.27.0/dist/`
   (a getter with an ignoring setter, because piper reassigns it in every `init()`) and turns on
   `env.wasm.proxy`. The ORT URL must match the one inside the jsDelivr piper bundle
   (`onnxruntime-web@1.27.0/wasm/+esm`); if jsDelivr ever rebuilds the bundle with another version,
   update both constants.
2. Loads piper-tts-web 1.0.5 (pinned) with `?voice=<id>`, so each voice has its own session.
3. Implements `download` itself (same URLs and OPFS file names as piper, progress for the `.onnx`
   file, awaiting the write), filters `stored` to non-empty files and removes empty cached files
   before `predict`. `stored` lists the cached files itself (piper's lists only `PATH_MAP` voices).
4. Builds each voice's path from its id (`<family>/<code>/<name>/<quality>/<id>.onnx`), adds it to
   that module instance's `PATH_MAP` before piper uses it, and downloads from
   `huggingface.co/rhasspy/piper-voices` instead of piper's `HF_BASE` mirror
   (`diffusionstudio/piper-voices`), which lacks newer voices such as `sv_SE-lisa-medium` (HTTP 404).
   piper still finds the files, because it reads cached files by file name only.

Reader also plays clips through its own `wwwroot/js/audioPlayer.js` (one HTMLAudioElement,
pause/resume, rate, duration, ended and time callbacks) instead of `PiperAudio.PlayAsync`, and runs
`SynthesizeAsync` calls one at a time without passing the cancellation token to the JS call (a
cancelled interop call would free the queue while piper still runs).

## Proposed upstream changes

1. **Word or phoneme timings.** Return alignment data with the clip. The standard Piper ONNX export
   outputs audio only, so this needs a model export that also outputs phoneme durations, or at least
   the phoneme ids per word so a caller can estimate better. Reader estimates word timing from letter
   counts today.
2. **Resume.** `StopAsync` only pauses and there is no `ResumeAsync`; add `PauseAsync`, `ResumeAsync`
   and a real `StopAsync` (pause and reset to 0).
3. **Position and end events.** Expose `CurrentTime`, `Duration` and an `Ended` event (or an
   `IAsyncEnumerable` of position updates) instead of polling every 100 ms.
4. **`WaitForEndAsync` returns on pause**, so a caller cannot tell "finished" from "paused".
   Return a result (Ended / Paused / Cancelled) or only finish on `ended`.
5. **Changeable rate during playback.** `PlayAsync` sets `playbackRate` once; add `SetRateAsync`.
6. **Clip duration.** Add `PiperAudio.Duration` (known from the sample count when synthesizing).
7. **Voice switching is broken** by piper-tts-web's singleton session (see above). Keep one session
   per voice, or recreate the session when `voiceId` changes, or document the limit.
8. **Serialize synthesis.** Guard `SynthesizeAsync` with a semaphore inside `PiperEngine`, or document
   that calls must not overlap.
9. **Pin versions.** Default `ModuleUrl` to a pinned version (`@mintplex-labs/piper-tts-web@1.0.5/+esm`)
   so a new release cannot change behaviour silently. Consider documenting the onnxruntime JS 1.27 /
   WASM 1.18 mismatch that jsDelivr's dependency resolution causes.
10. **Publish to NuGet.** The repo has a NuGet workflow, but Reader's brief says the package is not on
    NuGet, so it is consumed as a submodule.
11. **Target framework.** The project targets `net10.0` and references `Microsoft.JSInterop` 10.0.0;
    a `net11.0` target (or multi-targeting) would match .NET 11 apps.
12. **`PiperEngine` lifetime.** Registered as scoped; fine in WebAssembly, but on Blazor Server each
    circuit imports the module again. Document it, or allow a singleton.
13. **Download progress for the `.onnx.json` file and an overall fraction.** Today `Fraction` is per
    file, and the progress global is shared, so two parallel downloads mix their progress. Reader
    works around it in `VoiceDownloadProgressRouter`: a report counts for a voice only when its
    `Url` names that voice's `.onnx` file. A per-call progress slot would make that unnecessary.
14. **piper-tts-web: await the OPFS write in `download()`** and treat empty files as not stored (see
    "Voice download does not wait for the file write"). Until then Blazm.Piper could download and
    store the files itself.
15. **Fix the ONNX runtime WASM path mismatch**: set `wasmPaths` from the onnxruntime version that is
    actually loaded (or pin both), and expose `wasmPaths` / `proxy` through `PiperOptions`.
16. **Run inference off the UI thread** by default (`ort.env.wasm.proxy = true` or a worker);
    single-threaded inference blocked the page for about a second per sentence.
17. **The cancellation token of `SynthesizeAsync` goes to the JS interop call.** Cancelling abandons
    the wait but piper keeps running, so callers cannot rely on it to queue calls safely.
18. **Unload a voice.** Each voice keeps its ONNX session in its piper-tts-web module instance for
    the life of the page, and neither piper-tts-web nor `PiperEngine.DisposeAsync` releases it, so
    Reader's voice picker keeps every voice the user tried in memory. A `ReleaseVoiceAsync` (calling
    `InferenceSession.release()` and clearing `TtsSession._instance`) would let apps free it.
19. **More voices in `PiperVoices`.** Only `sv_SE-nst-medium` exists for Swedish, and piper-tts-web
    1.0.5's `PATH_MAP` has no other Swedish voice (`sv_SE-lisa-medium` is missing), so Reader's picker
    first offered one Swedish voice. Accepting a model URL for voices outside `PATH_MAP` would lift that.
    Reader now works around it (workaround 4); a voice list or model-URL option in Blazm.Piper would
    make the workaround unnecessary.
