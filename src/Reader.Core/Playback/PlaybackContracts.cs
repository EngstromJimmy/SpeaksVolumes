namespace Reader.Core.Playback;

/// <summary>The states of a <see cref="ReadingSession"/>.</summary>
public enum PlaybackState
{
    /// <summary>Not reading. Play starts at <see cref="ReadingSession.SentenceIndex"/>.</summary>
    Idle,

    /// <summary>The voice model for the current language is being downloaded.</summary>
    LoadingVoice,

    /// <summary>The current sentence is being synthesized or loaded into the player.</summary>
    Preparing,

    /// <summary>The current sentence is playing.</summary>
    Playing,

    /// <summary>Playback is paused; resume continues from the same position.</summary>
    Paused,
}

/// <summary>Progress of a voice model download.</summary>
/// <param name="Loaded">Bytes downloaded so far.</param>
/// <param name="Total">Total bytes, or 0 when unknown.</param>
public sealed record VoiceDownloadProgress(long Loaded, long Total)
{
    /// <summary>The downloaded share, 0..1; 0 when the total is unknown.</summary>
    public double Fraction => Total > 0 ? Math.Clamp((double)Loaded / Total, 0, 1) : 0;
}

/// <summary>A synthesized clip of one sentence. Disposing it releases the audio (and its URL).</summary>
public interface ISpeechClip : IAsyncDisposable
{
    /// <summary>A URL the audio player can load, valid until the clip is disposed.</summary>
    string Url { get; }
}

/// <summary>Turns text into speech clips with the fixed voice of a language.</summary>
public interface ISpeechSynthesizer
{
    /// <summary>
    /// Makes sure the voice of <paramref name="language"/> is available, downloading it on first use.
    /// Cancelling stops waiting; it does not have to stop a download that is already running.
    /// </summary>
    Task EnsureVoiceAsync(ReaderLanguage language, IProgress<VoiceDownloadProgress>? progress, CancellationToken cancellationToken);

    /// <summary>Synthesizes <paramref name="text"/> with the voice of <paramref name="language"/>.</summary>
    Task<ISpeechClip> SynthesizeAsync(string text, ReaderLanguage language, CancellationToken cancellationToken);
}

/// <summary>Plays one clip at a time and reports its position.</summary>
public interface IAudioPlayer
{
    /// <summary>Raised about 15 times per second while playing, and once on pause, with the position in seconds.</summary>
    event Action<double>? TimeUpdated;

    /// <summary>Raised when the loaded clip has played to its end.</summary>
    event Action? Ended;

    /// <summary>Loads a clip (replacing any other) at the given rate and returns its duration in seconds.</summary>
    Task<double> LoadAsync(string url, double rate, CancellationToken cancellationToken);

    /// <summary>Starts the loaded clip from its current position.</summary>
    Task PlayAsync();

    /// <summary>Pauses, keeping the position.</summary>
    Task PauseAsync();

    /// <summary>Continues from the paused position.</summary>
    Task ResumeAsync();

    /// <summary>Stops and unloads the clip.</summary>
    Task StopAsync();

    /// <summary>Changes the playback rate of the loaded clip and of later loads, keeping the pitch.</summary>
    Task SetRateAsync(double rate);
}
