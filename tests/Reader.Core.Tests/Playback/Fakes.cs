using Reader.Core.Playback;

namespace Reader.Core.Tests.Playback;

internal sealed class FakeClip(string text, ReaderLanguage language) : ISpeechClip
{
    public string Text { get; } = text;

    public ReaderLanguage Language { get; } = language;

    public string Url { get; } = $"blob:{language}:{text}";

    public bool Disposed { get; private set; }

    public ValueTask DisposeAsync()
    {
        Disposed = true;
        return ValueTask.CompletedTask;
    }
}

/// <summary>
/// A synthesizer whose results complete immediately, or stay pending when <see cref="Manual"/> is set
/// until the test calls <see cref="Complete"/>.
/// </summary>
internal sealed class FakeSynthesizer : ISpeechSynthesizer
{
    private readonly List<(string Text, TaskCompletionSource<ISpeechClip> Source)> _pending = [];

    public bool Manual { get; set; }

    public Exception? VoiceFailure { get; set; }

    public List<ReaderLanguage> VoiceRequests { get; } = [];

    public List<FakeClip> Clips { get; } = [];

    public List<string> Requests { get; } = [];

    public Task EnsureVoiceAsync(ReaderLanguage language, IProgress<VoiceDownloadProgress>? progress, CancellationToken cancellationToken)
    {
        VoiceRequests.Add(language);
        if (VoiceFailure is not null)
        {
            return Task.FromException(VoiceFailure);
        }

        progress?.Report(new VoiceDownloadProgress(50, 100));
        progress?.Report(new VoiceDownloadProgress(100, 100));
        return Task.CompletedTask;
    }

    public Task<ISpeechClip> SynthesizeAsync(string text, ReaderLanguage language, CancellationToken cancellationToken)
    {
        Requests.Add(text);
        var clip = new FakeClip(text, language);
        Clips.Add(clip);
        if (!Manual)
        {
            return Task.FromResult<ISpeechClip>(clip);
        }

        var source = new TaskCompletionSource<ISpeechClip>();
        _pending.Add((text, source));
        return source.Task;
    }

    public void Complete(string text)
    {
        var index = _pending.FindIndex(p => p.Text == text);
        var (_, source) = _pending[index];
        _pending.RemoveAt(index);
        source.SetResult(Clips.Last(c => c.Text == text));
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
