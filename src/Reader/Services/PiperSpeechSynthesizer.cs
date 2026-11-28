using Blazm.Piper;
using Microsoft.JSInterop;
using Reader.Core;
using Reader.Core.Playback;

namespace Reader.Services;

/// <summary>
/// <see cref="ISpeechSynthesizer"/> on Blazm.Piper for the voices of <see cref="VoiceCatalog"/>.
/// </summary>
/// <remarks>
/// piper-tts-web keeps one session per module instance, loaded with the first voice it is given,
/// so each voice gets its own <see cref="PiperEngine"/>. Its module URL is Reader's
/// <c>wwwroot/js/piperModule.js</c> with the voice as query string: that module loads a separate
/// piper-tts-web instance per voice and fixes the ONNX runtime WASM paths of the jsDelivr bundle.
/// Synthesis calls share one ONNX runtime and are run one at a time.
/// An engine is kept for the page session once used: its voice model stays loaded in the browser
/// (in the piper module, which cannot be unloaded), so disposing the engine early would free nothing.
/// </remarks>
public sealed class PiperSpeechSynthesizer(IJSRuntime jsRuntime) : ISpeechSynthesizer, IAsyncDisposable
{
    /// <summary>Reader's wrapper around the pinned piper-tts-web 1.0.5 build (Blazm.Piper's default URL is unversioned).</summary>
    public const string ModuleUrl = "./js/piperModule.js";

    private readonly Dictionary<string, PiperEngine> _engines = [];
    private readonly Dictionary<string, Task> _voiceDownloads = [];
    private readonly SemaphoreSlim _synthesisGate = new(1, 1);
    private readonly CancellationTokenSource _disposing = new();
    private readonly VoiceDownloadProgressRouter _progress = new();
    private bool _disposed;

    /// <inheritdoc />
    /// <remarks>
    /// Downloads of different voices may overlap. A call for a voice that is still downloading joins
    /// that download: its listener replaces the earlier one and gets the last progress at once.
    /// </remarks>
    public Task EnsureVoiceAsync(ReaderVoice voice, IProgress<VoiceDownloadProgress>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(voice);
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!_voiceDownloads.TryGetValue(voice.Id, out var download) || download.IsFaulted || download.IsCanceled)
        {
            // Not cancellable on purpose: a download that was started keeps going and is reused.
            _progress.Begin(voice.Id, progress);
            download = DownloadVoiceAsync(voice.Id);
            _voiceDownloads[voice.Id] = download;
        }
        else if (!download.IsCompleted)
        {
            _progress.Attach(voice.Id, progress);
        }

        return download.WaitAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task<ISpeechClip> SynthesizeAsync(string text, ReaderVoice voice, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(voice);
        ObjectDisposedException.ThrowIf(_disposed, this);
        using (var wait = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _disposing.Token))
        {
            try
            {
                await _synthesisGate.WaitAsync(wait.Token);
            }
            catch (OperationCanceledException) when (_disposed)
            {
                throw new ObjectDisposedException(nameof(PiperSpeechSynthesizer));
            }
        }

        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            cancellationToken.ThrowIfCancellationRequested();

            // No token passed on: abandoning the JS call would release the gate while piper still runs.
            var audio = await Engine(voice.Id).SynthesizeAsync(text, voice.Id, CancellationToken.None);
            if (cancellationToken.IsCancellationRequested)
            {
                await audio.DisposeAsync();
                cancellationToken.ThrowIfCancellationRequested();
            }

            return new PiperSpeechClip(audio);
        }
        finally
        {
            _synthesisGate.Release();
        }
    }

    /// <inheritdoc />
    /// <remarks>Waiting synthesis calls end with <see cref="ObjectDisposedException"/>; a running one is awaited first.</remarks>
    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _disposing.Cancel();
        await _synthesisGate.WaitAsync();
        foreach (var engine in _engines.Values)
        {
            await engine.DisposeAsync();
        }

        _engines.Clear();
        _synthesisGate.Dispose();
        _disposing.Dispose();
    }

    private async Task DownloadVoiceAsync(string voiceId)
    {
        var engine = Engine(voiceId);
        var stored = await engine.GetStoredVoicesAsync();
        if (stored.Contains(voiceId))
        {
            return;
        }

        // Blazm.Piper polls one progress value shared by all engines; the router drops other voices' files.
        await engine.DownloadVoiceAsync(voiceId, new ProgressRelay(_progress, voiceId));
    }

    private PiperEngine Engine(string voiceId)
    {
        if (!_engines.TryGetValue(voiceId, out var engine))
        {
            var options = new PiperOptions { ModuleUrl = $"{ModuleUrl}?voice={Uri.EscapeDataString(voiceId)}", DefaultVoiceId = voiceId };
            engine = new PiperEngine(jsRuntime, options);
            _engines[voiceId] = engine;
        }

        return engine;
    }

    private sealed class ProgressRelay(VoiceDownloadProgressRouter router, string voiceId) : IProgress<PiperDownloadProgress>
    {
        public void Report(PiperDownloadProgress value) => router.Report(voiceId, value.Url, value.Loaded, value.Total);
    }

    private sealed class PiperSpeechClip(PiperAudio audio) : ISpeechClip
    {
        public string Url => audio.Url;

        public ValueTask DisposeAsync() => audio.DisposeAsync();
    }
}
