using Reader.Core.Playback;

namespace Reader.Core.Tests.Playback;

internal sealed class FakeClip(string text, ReaderVoice voice) : ISpeechClip
{
    public string Text { get; } = text;

    public ReaderVoice Voice { get; } = voice;

    public ReaderLanguage Language => Voice.Language;

    public string Url { get; } = $"blob:{voice.Id}:{text}";

    public bool Disposed { get; private set; }

    public ValueTask DisposeAsync()
    {
        Disposed = true;
        return ValueTask.CompletedTask;
    }
}

/// <summary>
/// A synthesizer whose results complete immediately, or stay pending when <see cref="Manual"/> is set
/// until the test calls <see cref="Complete"/>. With <see cref="GateVoices"/> a voice download stays
/// pending until <see cref="CompleteVoice"/> (a cancelled caller stops waiting; the download goes on).
/// </summary>
internal sealed class FakeSynthesizer : ISpeechSynthesizer
{
    private readonly List<(FakeClip Clip, TaskCompletionSource<ISpeechClip> Source)> _pending = [];
    private readonly Dictionary<ReaderVoice, TaskCompletionSource> _downloads = [];
    private readonly Dictionary<ReaderVoice, IProgress<VoiceDownloadProgress>> _progress = [];

    public bool Manual { get; set; }

    public bool GateVoices { get; set; }

    /// <summary>When set, a gated download keeps the caller waiting after cancellation (a synthesizer that ignores the token).</summary>
    public bool IgnoreCancellation { get; set; }

    public Exception? VoiceFailure { get; set; }

    public List<ReaderVoice> VoiceRequests { get; } = [];

    public List<FakeClip> Clips { get; } = [];

    public List<string> Requests { get; } = [];

    public int PendingSynthesisCount => _pending.Count;

    public Task EnsureVoiceAsync(ReaderVoice voice, IProgress<VoiceDownloadProgress>? progress, CancellationToken cancellationToken)
    {
        VoiceRequests.Add(voice);
        if (VoiceFailure is not null)
        {
            return Task.FromException(VoiceFailure);
        }

        progress?.Report(new VoiceDownloadProgress(50, 100));
        if (!GateVoices)
        {
            progress?.Report(new VoiceDownloadProgress(100, 100));
            return Task.CompletedTask;
        }

        if (progress is not null)
        {
            _progress[voice] = progress;
        }

        if (!_downloads.TryGetValue(voice, out var download))
        {
            download = new TaskCompletionSource();
            _downloads[voice] = download;
        }

        return IgnoreCancellation ? download.Task : download.Task.WaitAsync(cancellationToken);
    }

    /// <summary>Downloads of a voice that are still running (not completed or failed).</summary>
    public int RunningDownloads(ReaderVoice voice)
        => _downloads.TryGetValue(voice, out var download) && !download.Task.IsCompleted ? 1 : 0;

    /// <summary>Finishes the pending download of a voice.</summary>
    public void CompleteVoice(ReaderVoice voice) => _downloads[voice].TrySetResult();

    /// <summary>Fails the pending download of a voice; the next request for it starts a new download.</summary>
    public void FailVoice(ReaderVoice voice, Exception failure)
    {
        var download = _downloads[voice];
        _downloads.Remove(voice);
        download.TrySetException(failure);
    }

    /// <summary>Reports progress to the listener of the last request for a voice, as a late download would.</summary>
    public void ReportVoice(ReaderVoice voice, long loaded, long total) => _progress[voice].Report(new VoiceDownloadProgress(loaded, total));

    public Task<ISpeechClip> SynthesizeAsync(string text, ReaderVoice voice, CancellationToken cancellationToken)
    {
        Requests.Add(text);
        var clip = new FakeClip(text, voice);
        Clips.Add(clip);
        if (!Manual)
        {
            return Task.FromResult<ISpeechClip>(clip);
        }

        var source = new TaskCompletionSource<ISpeechClip>();
        _pending.Add((clip, source));
        return source.Task;
    }

    /// <summary>Completes the oldest pending request for the text (and voice, when given) with its own clip.</summary>
    public FakeClip Complete(string text, ReaderVoice? voice = null)
    {
        var index = _pending.FindIndex(p => p.Clip.Text == text && (voice is null || p.Clip.Voice == voice));
        var (clip, source) = _pending[index];
        _pending.RemoveAt(index);
        source.SetResult(clip);
        return clip;
    }

    public FakeClip Clip(string text) => Clips.Last(c => c.Text == text);
}

internal sealed class FakePlayer : IAudioPlayer
{
    public event Action<double>? TimeUpdated;

    public event Action? Ended;

    public double Duration { get; set; } = 2.0;

    public List<string> Calls { get; } = [];

    public string? LoadedUrl { get; private set; }

    public double Rate { get; private set; } = 1;

    /// <summary>
    /// True while audio would be audible. Like the browser module, a call takes effect when it is
    /// made; with <see cref="Gated"/> only its completion is delayed.
    /// </summary>
    public bool IsPlaying { get; private set; }

    /// <summary>When set, every call stays pending until <see cref="ReleaseNext"/> or <see cref="ReleaseAllAsync"/>.</summary>
    public bool Gated { get; set; }

    /// <summary>Name of the next call ("play", "pause", "resume", "stop", "load", "rate") that should fail; it fails without taking effect.</summary>
    public string? FailNext { get; set; }

    private readonly Queue<(string Call, Action Complete)> _pending = new();

    public int PendingCount => _pending.Count;

    public Task<double> LoadAsync(string url, double rate, CancellationToken cancellationToken)
    {
        return Record(FormattableString.Invariant($"load {url} @{rate}"), "load", Duration, () =>
        {
            LoadedUrl = url;
            Rate = rate;
            IsPlaying = false;
        });
    }

    public Task PlayAsync()
    {
        return Record("play", "play", 0.0, () => IsPlaying = LoadedUrl is not null);
    }

    public Task PauseAsync()
    {
        return Record("pause", "pause", 0.0, () => IsPlaying = false);
    }

    public Task ResumeAsync()
    {
        return Record("resume", "resume", 0.0, () => IsPlaying = LoadedUrl is not null);
    }

    public Task StopAsync()
    {
        return Record("stop", "stop", 0.0, () =>
        {
            LoadedUrl = null;
            IsPlaying = false;
        });
    }

    public Task SetRateAsync(double rate)
    {
        return Record(FormattableString.Invariant($"rate {rate}"), "rate", 0.0, () => Rate = rate);
    }

    public void RaiseTime(double seconds) => TimeUpdated?.Invoke(seconds);

    /// <summary>The clip played to its end.</summary>
    public void RaiseEnded()
    {
        IsPlaying = false;
        Ended?.Invoke();
    }

    /// <summary>Completes the oldest pending call.</summary>
    public void ReleaseNext() => _pending.Dequeue().Complete();

    /// <summary>Completes pending calls, including ones made by continuations, until none are left.</summary>
    public async Task ReleaseAllAsync()
    {
        for (var idle = 0; idle < 20;)
        {
            if (_pending.Count > 0)
            {
                ReleaseNext();
                idle = 0;
            }
            else
            {
                idle++;
            }

            // Let continuations (scheduled on xUnit's synchronization context) run and make new calls.
            await Task.Delay(1);
        }
    }

    /// <summary>
    /// Records a call. A succeeding call applies its effect at once (only its completion waits when
    /// <see cref="Gated"/>); the call named by <see cref="FailNext"/> fails without applying its effect,
    /// like a browser call that is rejected before it takes effect.
    /// </summary>
    private Task<double> Record(string entry, string call, double result, Action apply)
    {
        Calls.Add(entry);
        Exception? failure = null;
        if (FailNext == call)
        {
            FailNext = null;
            failure = new InvalidOperationException($"Audio playback failed: {call} was rejected");
        }
        else
        {
            apply();
        }

        if (!Gated)
        {
            return failure is null ? Task.FromResult(result) : Task.FromException<double>(failure);
        }

        var source = new TaskCompletionSource<double>();
        _pending.Enqueue((call, () =>
        {
            if (failure is null)
            {
                source.SetResult(result);
            }
            else
            {
                source.SetException(failure);
            }
        }));
        return source.Task;
    }
}
