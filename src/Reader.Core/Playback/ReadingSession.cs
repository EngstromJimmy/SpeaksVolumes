namespace Reader.Core.Playback;

/// <summary>
/// Reads a <see cref="ReaderDocument"/> aloud sentence by sentence: downloads the voice on first use,
/// synthesizes the current sentence and prepares the next ones ahead, plays them through an
/// <see cref="IAudioPlayer"/> and tracks the current sentence and estimated word.
/// </summary>
/// <remarks>
/// Every command that moves playback starts a new generation; work that finishes for an older
/// generation is dropped, so a late synthesis result can never start playing. Clips outside the
/// window [current sentence, current + <see cref="PrepareAhead"/>] are disposed.
/// Not thread-safe: call it from one synchronization context (the Blazor renderer).
/// </remarks>
public sealed class ReadingSession : IAsyncDisposable
{
    /// <summary>The slowest playback rate.</summary>
    public const double MinRate = 0.5;

    /// <summary>The fastest playback rate.</summary>
    public const double MaxRate = 3.0;

    /// <summary>Rates are rounded to steps of this size.</summary>
    public const double RateStep = 0.25;

    /// <summary>How many sentences after the current one are synthesized ahead.</summary>
    public const int PrepareAhead = 2;

    /// <summary>Shown when the voice model cannot be downloaded.</summary>
    public const string VoiceDownloadFailedMessage = "The voice could not be downloaded. Check your internet connection and try again.";

    private readonly ISpeechSynthesizer _synthesizer;
    private readonly IAudioPlayer _player;
    private readonly WordTimingEstimator _estimator;
    private readonly Dictionary<int, ClipEntry> _clips = [];
    private readonly HashSet<ReaderVoice> _readyVoices = [];
    private readonly Dictionary<ReaderLanguage, ReaderVoice> _chosenVoices = [];

    private int _generation;
    private CancellationTokenSource _cts = new();
    private WordTimeline? _timeline;
    private int _loadedSentence = -1;
    private int _startingGeneration = -1;
    private int _switchGeneration = -1;
    private bool _playWhenReady;
    private bool _pausedClipEnded;
    private bool _hasPosition;
    private bool _disposed;

    /// <summary>Creates a session over a synthesizer and a player.</summary>
    public ReadingSession(ISpeechSynthesizer synthesizer, IAudioPlayer player, WordTimingEstimator estimator)
    {
        _synthesizer = synthesizer ?? throw new ArgumentNullException(nameof(synthesizer));
        _player = player ?? throw new ArgumentNullException(nameof(player));
        _estimator = estimator ?? throw new ArgumentNullException(nameof(estimator));
        _player.TimeUpdated += OnTimeUpdated;
        _player.Ended += OnEnded;
    }

    /// <summary>Raised after any observable property changed.</summary>
    public event Action? Changed;

    /// <summary>The document being read; <see cref="ReaderDocument.Empty"/> until one is loaded.</summary>
    public ReaderDocument Document { get; private set; } = ReaderDocument.Empty;

    /// <summary>The reading language: the detected one, or the user's override.</summary>
    public ReaderLanguage Language { get; private set; } = ReaderLanguage.English;

    /// <summary>The voice that reads <see cref="Language"/>: the one last chosen for it, or its default.</summary>
    public ReaderVoice Voice { get; private set; } = VoiceCatalog.Default(ReaderLanguage.English);

    /// <summary>The playback state.</summary>
    public PlaybackState State { get; private set; }

    /// <summary>The current sentence (where play starts or continues).</summary>
    public int SentenceIndex { get; private set; }

    /// <summary>The estimated current word within the current sentence, or -1.</summary>
    public int WordIndex { get; private set; } = -1;

    /// <summary>The playback rate, <see cref="MinRate"/>..<see cref="MaxRate"/>.</summary>
    public double Rate { get; private set; } = 1.0;

    /// <summary>Position in the current clip, in seconds.</summary>
    public double CurrentTime { get; private set; }

    /// <summary>Duration of the current clip, in seconds; 0 when none is loaded.</summary>
    public double Duration { get; private set; }

    /// <summary>Progress of the running voice download, or null.</summary>
    public VoiceDownloadProgress? DownloadProgress { get; private set; }

    /// <summary>A message for the user when the last command failed, or null.</summary>
    public string? ErrorMessage { get; private set; }

    /// <summary>The sentence to highlight, or -1 when nothing should be highlighted (after stop, a new document, or during a download-only voice switch).</summary>
    public int HighlightedSentenceIndex => HasReadingPosition ? SentenceIndex : -1;

    /// <summary>The word to highlight in <see cref="HighlightedSentenceIndex"/>, or -1.</summary>
    public int HighlightedWordIndex
        => State is PlaybackState.Playing or PlaybackState.Paused && _loadedSentence == SentenceIndex ? WordIndex : -1;

    /// <summary>
    /// Stops playback and replaces the document; the language becomes the detected one, read with
    /// the voice last chosen for it.
    /// </summary>
    public async Task LoadDocumentAsync(ReaderDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        ResetState();
        Document = document;
        Language = document.DetectedLanguage;
        Voice = VoiceFor(Language);
        SentenceIndex = 0;
        _hasPosition = false;
        ErrorMessage = null;
        Notify();
        await StopPlayerAsync();
    }

    /// <summary>
    /// Overrides the language. Playback stops and prepared clips are discarded; the position is kept
    /// and play continues from the current sentence in the voice last chosen for the new language.
    /// </summary>
    public async Task SetLanguageAsync(ReaderLanguage language)
    {
        ArgumentNullException.ThrowIfNull(language);
        if (language == Language)
        {
            return;
        }

        var keepPosition = HasReadingPosition;
        ResetState();
        Language = language;
        Voice = VoiceFor(language);
        _hasPosition = keepPosition;
        ErrorMessage = null;
        Notify();
        await StopPlayerAsync();
    }

    /// <summary>
    /// Changes the voice of the current language and remembers it for that language. Playback stops
    /// and prepared clips are discarded; the position is kept. A voice that is not ready yet is
    /// downloaded at once (<see cref="PlaybackState.LoadingVoice"/>, then Idle); it does not start
    /// playing unless Play is pressed during the download.
    /// </summary>
    /// <exception cref="ArgumentException">The voice speaks another language than <see cref="Language"/>.</exception>
    public async Task SetVoiceAsync(ReaderVoice voice)
    {
        ArgumentNullException.ThrowIfNull(voice);
        if (voice.Language != Language)
        {
            throw new ArgumentException($"The voice {voice.Id} does not speak {Language}.", nameof(voice));
        }

        if (voice == Voice)
        {
            return;
        }

        var keepPosition = HasReadingPosition;
        ResetState();
        Voice = voice;
        _chosenVoices[voice.Language] = voice;
        _hasPosition = keepPosition;
        ErrorMessage = null;
        if (_readyVoices.Contains(voice))
        {
            Notify();
            await StopPlayerAsync();
            return;
        }

        var generation = _generation;
        var token = _cts.Token;
        _switchGeneration = generation;
        _playWhenReady = false;
        State = PlaybackState.LoadingVoice;
        Notify();
        await StopPlayerAsync();
        if (generation != _generation)
        {
            return;
        }

        // A failed switch download keeps the position as it was (FailAsync would add a highlight).
        var ready = await EnsureVoiceReadyAsync(generation, token, message =>
        {
            ResetState();
            ErrorMessage = message;
            Notify();
            return Task.CompletedTask;
        });
        if (!ready)
        {
            return;
        }

        if (_playWhenReady)
        {
            await StartAtAsync(SentenceIndex);
            return;
        }

        State = PlaybackState.Idle;
        Notify();
    }

    /// <summary>
    /// True when the user has a reading position to keep: reading has started, or they moved. A
    /// download-only voice switch is not reading, so it keeps the position flag as it was.
    /// </summary>
    private bool HasReadingPosition => _hasPosition || (State != PlaybackState.Idle && !IsSwitchDownloading);

    /// <summary>True while the voice chosen last is downloading and playback has not been asked for.</summary>
    private bool IsSwitchDownloading => _switchGeneration == _generation && State == PlaybackState.LoadingVoice;

    /// <summary>
    /// True when <see cref="PlayAsync"/> would start or resume reading: stopped, paused, or while a
    /// chosen voice downloads (playback then starts once it is ready).
    /// </summary>
    public bool CanPlay => !Document.IsEmpty
        && (State is PlaybackState.Idle or PlaybackState.Paused || (IsSwitchDownloading && !_playWhenReady));

    private ReaderVoice VoiceFor(ReaderLanguage language)
        => _chosenVoices.TryGetValue(language, out var voice) ? voice : VoiceCatalog.Default(language);

    /// <summary>Starts reading at the current sentence, or resumes when paused.</summary>
    public Task PlayAsync() => State switch
    {
        _ when Document.IsEmpty => Task.CompletedTask,
        PlaybackState.Idle => StartAtAsync(SentenceIndex),
        PlaybackState.Paused => ResumeAsync(),
        PlaybackState.LoadingVoice when IsSwitchDownloading => PlayWhenReady(),
        _ => Task.CompletedTask,
    };

    /// <summary>Play during a voice-switch download: SetVoiceAsync starts reading once the voice is ready.</summary>
    private Task PlayWhenReady()
    {
        _playWhenReady = true;
        _hasPosition = true;
        Notify();
        return Task.CompletedTask;
    }

    /// <summary>Pauses the playing sentence (or a sentence that is still being prepared).</summary>
    public async Task PauseAsync()
    {
        if (State is PlaybackState.Preparing || (State is PlaybackState.Playing && IsStarting))
        {
            // A sentence is still being started: cancel the start. If its play call is already
            // running, StartAtAsync pauses the player when that call returns.
            Invalidate();
            State = PlaybackState.Paused;
            Notify();
            return;
        }

        if (State != PlaybackState.Playing)
        {
            return;
        }

        var generation = _generation;
        State = PlaybackState.Paused;
        Notify();
        try
        {
            await _player.PauseAsync();
        }
        catch (Exception ex)
        {
            if (generation == _generation && State == PlaybackState.Paused)
            {
                await FailAsync(PlaybackFailedMessage(ex));
            }
        }
    }

    /// <summary>Continues from the paused position.</summary>
    public async Task ResumeAsync()
    {
        if (State != PlaybackState.Paused)
        {
            return;
        }

        if (_pausedClipEnded)
        {
            // The clip finished while the pause call was in flight: continue with the next sentence.
            var next = SentenceIndex + 1;
            await (next >= Document.Sentences.Count ? StopAsync() : StartAtAsync(next));
            return;
        }

        if (_loadedSentence != SentenceIndex)
        {
            await StartAtAsync(SentenceIndex);
            return;
        }

        var generation = _generation;
        State = PlaybackState.Playing;
        Notify();
        try
        {
            await _player.ResumeAsync();
        }
        catch (Exception ex)
        {
            // A Pause right after Resume makes the browser reject the pending play() ("interrupted by a
            // call to pause()"); Pause does not bump the generation, so also require State Playing.
            if (generation == _generation && State == PlaybackState.Playing)
            {
                await FailAsync(PlaybackFailedMessage(ex));
            }
        }
    }

    /// <summary>Pauses when playing, resumes when paused.</summary>
    public Task TogglePauseAsync() => State == PlaybackState.Paused ? ResumeAsync() : PauseAsync();

    /// <summary>Stops playback and returns to the first sentence without a highlight.</summary>
    public async Task StopAsync()
    {
        ResetState();
        SentenceIndex = 0;
        _hasPosition = false;
        Notify();
        await StopPlayerAsync();
    }

    /// <summary>Moves to the next sentence; keeps playing or stays paused or stopped.</summary>
    public Task NextAsync() => MoveToAsync(SentenceIndex + 1, startPlaying: false);

    /// <summary>Moves to the previous sentence; keeps playing or stays paused or stopped.</summary>
    public Task PreviousAsync() => MoveToAsync(SentenceIndex - 1, startPlaying: false);

    /// <summary>Starts reading from the given sentence (a click on a sentence).</summary>
    public Task StartFromAsync(int sentenceIndex) => MoveToAsync(sentenceIndex, startPlaying: true);

    /// <summary>Sets the rate, rounded to <see cref="RateStep"/>; applies to the playing sentence and the next ones.</summary>
    public async Task SetRateAsync(double rate)
    {
        var rounded = Math.Clamp(Math.Round(rate / RateStep) * RateStep, MinRate, MaxRate);
        if (rounded == Rate)
        {
            return;
        }

        Rate = rounded;
        Notify();
        if (_loadedSentence >= 0)
        {
            await ForwardRateAsync(rounded, _generation);
        }
    }

    /// <summary>Sends the rate to the player; a failure is reported in <see cref="ErrorMessage"/> and playback goes on.</summary>
    private async Task ForwardRateAsync(double rate, int generation)
    {
        try
        {
            await _player.SetRateAsync(rate);
        }
        catch (Exception ex)
        {
            if (generation == _generation)
            {
                ErrorMessage = $"The speed could not be changed: {ex.Message}";
                Notify();
            }
        }
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return ValueTask.CompletedTask;
        }

        _disposed = true;
        _player.TimeUpdated -= OnTimeUpdated;
        _player.Ended -= OnEnded;
        Invalidate();
        ReleaseClips(_ => true);
        _cts.Dispose();
        return ValueTask.CompletedTask;
    }

    private async Task MoveToAsync(int index, bool startPlaying)
    {
        if (Document.IsEmpty)
        {
            return;
        }

        index = Math.Clamp(index, 0, Document.Sentences.Count - 1);
        if (IsSwitchDownloading)
        {
            // The download goes on; reading starts (or not) at the new sentence once the voice is ready.
            SentenceIndex = index;
            _hasPosition = true;
            _playWhenReady |= startPlaying;
            Notify();
            return;
        }

        if (startPlaying || State is PlaybackState.Playing or PlaybackState.Preparing or PlaybackState.LoadingVoice)
        {
            await StartAtAsync(index);
            return;
        }

        if (State == PlaybackState.Paused)
        {
            Invalidate();
            var generation = _generation;
            _loadedSentence = -1;
            _pausedClipEnded = false;
            Duration = 0;
            CurrentTime = 0;
            SentenceIndex = index;
            WordIndex = -1;
            ReleaseClips(i => i < index || i > index + PrepareAhead);
            if (_readyVoices.Contains(Voice))
            {
                _ = GetClip(index);
            }

            Notify();
            try
            {
                await _player.StopAsync();
            }
            catch (Exception ex)
            {
                if (generation == _generation)
                {
                    await FailAsync(PlaybackFailedMessage(ex));
                }
            }

            return;
        }

        SentenceIndex = index;
        _hasPosition = true;
        Notify();
    }

    private async Task StartAtAsync(int index)
    {
        Invalidate();
        var generation = _generation;
        var token = _cts.Token;

        _startingGeneration = generation;
        SentenceIndex = index;
        _hasPosition = true;
        WordIndex = -1;
        CurrentTime = 0;
        Duration = 0;
        _loadedSentence = -1;
        _pausedClipEnded = false;
        ErrorMessage = null;
        ReleaseClips(i => i < index || i > index + PrepareAhead);

        if (!_readyVoices.Contains(Voice))
        {
            State = PlaybackState.LoadingVoice;
            DownloadProgress = null;
            Notify();
            if (!await EnsureVoiceReadyAsync(generation, token, FailAsync))
            {
                return;
            }
        }

        try
        {
            var clipTask = GetClip(index);

            // Moving on from a playing sentence to a prepared clip stays Playing, so the status does not flicker.
            if (State != PlaybackState.Playing || !clipTask.IsCompletedSuccessfully)
            {
                State = PlaybackState.Preparing;
                Notify();
            }

            var clip = await clipTask;
            if (generation != _generation)
            {
                return;
            }

            var loadRate = Rate;
            var duration = await _player.LoadAsync(clip.Url, loadRate, token);
            if (generation != _generation)
            {
                return;
            }

            _timeline = _estimator.Estimate(Document.Sentences[index]);
            _loadedSentence = index;
            Duration = duration;

            // The speed changed while the clip was loading (SetRateAsync only forwards to a loaded clip).
            if (Rate != loadRate)
            {
                await ForwardRateAsync(Rate, generation);
                if (generation != _generation)
                {
                    return;
                }
            }

            await _player.PlayAsync();
            if (generation != _generation)
            {
                // Paused on this sentence while the play call ran: the audio started anyway, so pause it.
                if (State == PlaybackState.Paused && SentenceIndex == index && _loadedSentence == index)
                {
                    await PausePlayerAfterStartAsync();
                }

                return;
            }

            _startingGeneration = -1;
            State = PlaybackState.Playing;
            WordIndex = 0;
            Notify();

            for (var ahead = index + 1; ahead <= Math.Min(index + PrepareAhead, Document.Sentences.Count - 1); ahead++)
            {
                _ = GetClip(ahead);
            }
        }
        catch (Exception ex)
        {
            if (generation == _generation)
            {
                await FailAsync(ex is OperationCanceledException ? null : PlaybackFailedMessage(ex));
            }
        }
    }

    /// <summary>
    /// Downloads <see cref="Voice"/> with progress for <paramref name="generation"/>. Returns true when
    /// the voice is ready and the generation is still current; on failure in the current generation
    /// calls <paramref name="fail"/> (with null after a cancellation).
    /// </summary>
    private async Task<bool> EnsureVoiceReadyAsync(int generation, CancellationToken token, Func<string?, Task> fail)
    {
        var voice = Voice;
        try
        {
            await _synthesizer.EnsureVoiceAsync(voice, new ProgressSink(this, generation), token);
        }
        catch (Exception ex)
        {
            if (generation == _generation)
            {
                await fail(ex is OperationCanceledException ? null : VoiceDownloadFailedMessage);
            }

            return false;
        }

        if (generation != _generation)
        {
            return false;
        }

        _readyVoices.Add(voice);
        DownloadProgress = null;
        return true;
    }

    private async Task PausePlayerAfterStartAsync()
    {
        var generation = _generation;
        try
        {
            await _player.PauseAsync();
        }
        catch (Exception ex)
        {
            if (generation == _generation && State == PlaybackState.Paused)
            {
                await FailAsync(PlaybackFailedMessage(ex));
            }
        }
    }

    /// <summary>Returns to Idle at the current sentence with a message (null for none), then stops the player.</summary>
    private async Task FailAsync(string? message)
    {
        var index = SentenceIndex;
        ResetState();
        SentenceIndex = index;
        _hasPosition = true;
        ErrorMessage = message;
        Notify();
        await StopPlayerAsync();
    }

    private static string PlaybackFailedMessage(Exception ex) => $"Reading aloud failed: {ex.Message}";

    private void OnTimeUpdated(double seconds)
    {
        if (State is not (PlaybackState.Playing or PlaybackState.Paused) || _loadedSentence != SentenceIndex)
        {
            return;
        }

        CurrentTime = seconds;
        if (_timeline is not null && Duration > 0)
        {
            WordIndex = _timeline.IndexAt(seconds / Duration);
        }

        Notify();
    }

    private async void OnEnded()
    {
        if (_disposed || _loadedSentence != SentenceIndex)
        {
            return;
        }

        if (State == PlaybackState.Paused)
        {
            // The clip ended while a pause was in flight; resume moves on to the next sentence.
            _pausedClipEnded = true;
            return;
        }

        if (State != PlaybackState.Playing || IsStarting)
        {
            return;
        }

        try
        {
            var next = SentenceIndex + 1;
            if (next >= Document.Sentences.Count)
            {
                await StopAsync();
            }
            else
            {
                await StartAtAsync(next);
            }
        }
        catch (Exception ex)
        {
            ErrorMessage = PlaybackFailedMessage(ex);
            Notify();
        }
    }

    /// <summary>
    /// Cancels all work, drops all clips and returns to Idle, synchronously; the caller sets the position
    /// and then awaits <see cref="StopPlayerAsync"/>, so a command arriving during that await sees the new state.
    /// </summary>
    private void ResetState()
    {
        Invalidate();
        ReleaseClips(_ => true);
        _loadedSentence = -1;
        _pausedClipEnded = false;
        _timeline = null;
        WordIndex = -1;
        CurrentTime = 0;
        Duration = 0;
        DownloadProgress = null;
        State = PlaybackState.Idle;
    }

    /// <summary>Stops the player. A failing stop is ignored: the session is already Idle and nothing else is playing.</summary>
    private async Task StopPlayerAsync()
    {
        try
        {
            await _player.StopAsync();
        }
        catch (Exception)
        {
            // Nothing to recover; the next load replaces the clip anyway.
        }
    }

    /// <summary>True while the latest StartAtAsync has not reached Playing yet.</summary>
    private bool IsStarting => _startingGeneration == _generation;

    private void Invalidate()
    {
        _generation++;
        _cts.Cancel();
        _cts.Dispose();
        _cts = new CancellationTokenSource();
    }

    /// <summary>The clip of a sentence: the prepared one, or a new synthesis.</summary>
    private Task<ISpeechClip> GetClip(int index)
    {
        if (_clips.TryGetValue(index, out var entry) && !entry.Task.IsFaulted && !entry.Task.IsCanceled)
        {
            return entry.Task;
        }

        var cts = new CancellationTokenSource();
        var task = _synthesizer.SynthesizeAsync(Document.Sentences[index].Text, Voice, cts.Token);
        _clips[index] = new ClipEntry(task, cts);
        return task;
    }

    private void ReleaseClips(Func<int, bool> release)
    {
        foreach (var index in _clips.Keys.Where(release).ToArray())
        {
            var entry = _clips[index];
            _clips.Remove(index);
            entry.Cts.Cancel();
            _ = DisposeWhenDoneAsync(entry);
        }
    }

    private static async Task DisposeWhenDoneAsync(ClipEntry entry)
    {
        try
        {
            var clip = await entry.Task;
            await clip.DisposeAsync();
        }
        catch
        {
            // A cancelled or failed synthesis has nothing to dispose.
        }
        finally
        {
            entry.Cts.Dispose();
        }
    }

    private void Notify() => Changed?.Invoke();

    private sealed record ClipEntry(Task<ISpeechClip> Task, CancellationTokenSource Cts);

    private sealed class ProgressSink(ReadingSession session, int generation) : IProgress<VoiceDownloadProgress>
    {
        public void Report(VoiceDownloadProgress value)
        {
            if (session._generation == generation)
            {
                session.DownloadProgress = value;
                session.Notify();
            }
        }
    }
}
