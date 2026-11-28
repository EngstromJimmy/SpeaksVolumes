using Blazm.Piper;
using Microsoft.JSInterop;
using Reader.Core;
using Reader.Core.Playback;

namespace Reader.Services;

/// <summary>
/// <see cref="ISpeechSynthesizer"/> on Blazm.Piper with one fixed voice per language.
/// </summary>
/// <remarks>
/// piper-tts-web keeps one session per module instance, loaded with the first voice it is given,
/// so each language gets its own <see cref="PiperEngine"/>. Its module URL is Reader's
/// <c>wwwroot/js/piperModule.js</c> with the voice as query string: that module loads a separate
/// piper-tts-web instance per voice and fixes the ONNX runtime WASM paths of the jsDelivr bundle.
/// Synthesis calls share one ONNX runtime and are run one at a time.
/// </remarks>
public sealed class PiperSpeechSynthesizer(IJSRuntime jsRuntime) : ISpeechSynthesizer, IAsyncDisposable
{
    /// <summary>Reader's wrapper around the pinned piper-tts-web 1.0.5 build (Blazm.Piper's default URL is unversioned).</summary>
    public const string ModuleUrl = "./js/piperModule.js";

    private readonly Dictionary<ReaderLanguage, PiperEngine> _engines = [];
    private readonly Dictionary<ReaderLanguage, Task> _voiceDownloads = [];
    private readonly SemaphoreSlim _synthesisGate = new(1, 1);

    /// <summary>The fixed voice of a language.</summary>
    public static string VoiceId(ReaderLanguage language) => language switch
    {
        ReaderLanguage.Swedish => PiperVoices.SwedishNst,
        _ => PiperVoices.EnglishUsMaleRyan,
    };

    /// <inheritdoc />
    public Task EnsureVoiceAsync(ReaderLanguage language, IProgress<VoiceDownloadProgress>? progress, CancellationToken cancellationToken)
    {
        if (!_voiceDownloads.TryGetValue(language, out var download) || download.IsFaulted || download.IsCanceled)
        {
            // Not cancellable on purpose: a download that was started keeps going and is reused.
            download = DownloadVoiceAsync(language, progress);
            _voiceDownloads[language] = download;
        }

        return download.WaitAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task<ISpeechClip> SynthesizeAsync(string text, ReaderLanguage language, CancellationToken cancellationToken)
    {
        await _synthesisGate.WaitAsync(cancellationToken);
        try
        {
            cancellationToken.ThrowIfCancellationRequested();

            // No token passed on: abandoning the JS call would release the gate while piper still runs.
            var audio = await Engine(language).SynthesizeAsync(text, VoiceId(language), CancellationToken.None);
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
    public async ValueTask DisposeAsync()
    {
        foreach (var engine in _engines.Values)
        {
            await engine.DisposeAsync();
        }

        _engines.Clear();
        _synthesisGate.Dispose();
    }

    private async Task DownloadVoiceAsync(ReaderLanguage language, IProgress<VoiceDownloadProgress>? progress)
    {
        var engine = Engine(language);
        var voiceId = VoiceId(language);
        var stored = await engine.GetStoredVoicesAsync();
        if (stored.Contains(voiceId))
        {
            return;
        }

        var relay = progress is null ? null : new Progress<PiperDownloadProgress>(p => progress.Report(new VoiceDownloadProgress(p.Loaded, p.Total)));
        await engine.DownloadVoiceAsync(voiceId, relay);
    }

    private PiperEngine Engine(ReaderLanguage language)
    {
        if (!_engines.TryGetValue(language, out var engine))
        {
            var options = new PiperOptions { ModuleUrl = $"{ModuleUrl}?voice={VoiceId(language)}", DefaultVoiceId = VoiceId(language) };
            engine = new PiperEngine(jsRuntime, options);
            _engines[language] = engine;
        }

        return engine;
    }

    private sealed class PiperSpeechClip(PiperAudio audio) : ISpeechClip
    {
        public string Url => audio.Url;

        public ValueTask DisposeAsync() => audio.DisposeAsync();
    }
}
