using Reader.Core.Playback;

namespace Reader.Core.Tests.Playback;

public class ReadingSessionTests
{
    private readonly FakeSynthesizer _synthesizer = new();
    private readonly FakePlayer _player = new();
    private readonly ReadingSession _session;

    public ReadingSessionTests()
    {
        _session = new ReadingSession(_synthesizer, _player, new WordTimingEstimator());
    }

    private static ReaderDocument EnglishDocument()
        => ReaderDocument.FromPages([["The first sentence is here. The second one follows. The third is short. The fourth sentence. The fifth one. The sixth and last one."]]);

    private async Task LoadAsync(ReaderDocument? document = null) => await _session.LoadDocumentAsync(document ?? EnglishDocument());

    private string SentenceText(int index) => _session.Document.Sentences[index].Text;

    private string UrlOf(int index) => _synthesizer.Clip(SentenceText(index)).Url;

    /// <summary>Clip disposal runs in a continuation that xUnit's synchronization context may schedule later.</summary>
    private static async Task Eventually(Func<bool> condition)
    {
        for (var i = 0; i < 100 && !condition(); i++)
        {
            await Task.Delay(1);
        }

        Assert.True(condition());
    }

    [Fact]
    public async Task Play_downloads_the_voice_then_plays_the_first_sentence()
    {
        await LoadAsync();
        var progress = new List<VoiceDownloadProgress?>();
        _session.Changed += () => progress.Add(_session.DownloadProgress);

        await _session.PlayAsync();

        Assert.Equal([ReaderLanguage.English], _synthesizer.VoiceRequests);
        Assert.Contains(new VoiceDownloadProgress(50, 100), progress);
        Assert.Equal(PlaybackState.Playing, _session.State);
        Assert.Equal(0, _session.SentenceIndex);
        Assert.Equal(0, _session.HighlightedSentenceIndex);
        Assert.Equal(UrlOf(0), _player.LoadedUrl);
        Assert.Equal("play", _player.Calls[^1]);
        Assert.Null(_session.DownloadProgress);
    }

    [Fact]
    public async Task Voice_is_downloaded_only_once_per_language()
    {
        await LoadAsync();

        await _session.PlayAsync();
        _player.RaiseEnded();
        await _session.StopAsync();
        await _session.PlayAsync();

        Assert.Single(_synthesizer.VoiceRequests);
    }

    [Fact]
    public async Task Next_two_sentences_are_prepared_ahead()
    {
        await LoadAsync();

        await _session.PlayAsync();

        Assert.Equal([SentenceText(0), SentenceText(1), SentenceText(2)], _synthesizer.Requests);
    }

    [Fact]
    public async Task Play_advances_sentence_by_sentence_using_prepared_clips()
    {
        await LoadAsync();
        await _session.PlayAsync();

        _player.RaiseEnded();

        Assert.Equal(PlaybackState.Playing, _session.State);
        Assert.Equal(1, _session.SentenceIndex);
        Assert.Equal(UrlOf(1), _player.LoadedUrl);
        Assert.Single(_synthesizer.Requests, SentenceText(1));
        Assert.Contains(SentenceText(3), _synthesizer.Requests);
    }

    [Fact]
    public async Task Clips_behind_the_current_sentence_are_disposed()
    {
        await LoadAsync();
        await _session.PlayAsync();

        _player.RaiseEnded();

        await Eventually(() => _synthesizer.Clip(SentenceText(0)).Disposed);
        Assert.False(_synthesizer.Clip(SentenceText(1)).Disposed);
    }

    [Fact]
    public async Task End_of_document_stops_at_the_first_sentence()
    {
        await LoadAsync();
        await _session.PlayAsync();

        for (var i = 0; i < _session.Document.Sentences.Count; i++)
        {
            _player.RaiseEnded();
        }

        Assert.Equal(PlaybackState.Idle, _session.State);
        Assert.Equal(0, _session.SentenceIndex);
        Assert.Equal(-1, _session.HighlightedSentenceIndex);
        Assert.Equal("stop", _player.Calls[^1]);
        Assert.All(_synthesizer.Clips, c => Assert.True(c.Disposed));
    }

    [Fact]
    public async Task Pause_and_resume_keep_the_position_in_the_same_clip()
    {
        await LoadAsync();
        await _session.PlayAsync();
        _player.RaiseEnded();
        _player.RaiseTime(1.0);

        await _session.PauseAsync();
        Assert.Equal(PlaybackState.Paused, _session.State);
        var loadsBefore = _player.Calls.Count(c => c.StartsWith("load"));

        await _session.ResumeAsync();

        Assert.Equal(PlaybackState.Playing, _session.State);
        Assert.Equal(1, _session.SentenceIndex);
        Assert.Equal(["pause", "resume"], _player.Calls[^2..]);
        Assert.Equal(loadsBefore, _player.Calls.Count(c => c.StartsWith("load")));
        Assert.Equal(1.0, _session.CurrentTime);
    }

    [Fact]
    public async Task Play_while_paused_resumes()
    {
        await LoadAsync();
        await _session.PlayAsync();
        await _session.TogglePauseAsync();

        await _session.PlayAsync();

        Assert.Equal(PlaybackState.Playing, _session.State);
        Assert.Equal("resume", _player.Calls[^1]);
    }

    [Fact]
    public async Task Stop_resets_to_the_first_sentence_and_clears_the_highlight()
    {
        await LoadAsync();
        await _session.PlayAsync();
        _player.RaiseEnded();
        _player.RaiseTime(0.5);

        await _session.StopAsync();

        Assert.Equal(PlaybackState.Idle, _session.State);
        Assert.Equal(0, _session.SentenceIndex);
        Assert.Equal(-1, _session.HighlightedSentenceIndex);
        Assert.Equal(-1, _session.HighlightedWordIndex);
        Assert.Equal(0, _session.CurrentTime);
        Assert.Equal("stop", _player.Calls[^1]);
    }

    [Fact]
    public async Task Next_and_previous_while_playing_keep_playing()
    {
        await LoadAsync();
        await _session.PlayAsync();

        await _session.NextAsync();
        Assert.Equal((PlaybackState.Playing, 1, UrlOf(1)), (_session.State, _session.SentenceIndex, _player.LoadedUrl));

        await _session.NextAsync();
        await _session.PreviousAsync();
        Assert.Equal((PlaybackState.Playing, 1, UrlOf(1)), (_session.State, _session.SentenceIndex, _player.LoadedUrl));
    }

    [Fact]
    public async Task Previous_at_the_start_and_next_at_the_end_stay_in_range()
    {
        await LoadAsync();
        await _session.PlayAsync();

        await _session.PreviousAsync();
        Assert.Equal(0, _session.SentenceIndex);

        await _session.StartFromAsync(5);
        await _session.NextAsync();
        Assert.Equal(5, _session.SentenceIndex);
    }

    [Fact]
    public async Task Next_while_paused_moves_and_stays_paused_then_resume_plays_that_sentence()
    {
        await LoadAsync();
        await _session.PlayAsync();
        await _session.PauseAsync();

        await _session.NextAsync();

        Assert.Equal(PlaybackState.Paused, _session.State);
        Assert.Equal(1, _session.SentenceIndex);
        Assert.Equal(1, _session.HighlightedSentenceIndex);
        Assert.Equal(-1, _session.HighlightedWordIndex);

        await _session.ResumeAsync();

        Assert.Equal(PlaybackState.Playing, _session.State);
        Assert.Equal(UrlOf(1), _player.LoadedUrl);
    }

    [Fact]
    public async Task Click_to_start_works_while_idle_playing_and_paused()
    {
        await LoadAsync();

        await _session.StartFromAsync(3);
        Assert.Equal((PlaybackState.Playing, 3, UrlOf(3)), (_session.State, _session.SentenceIndex, _player.LoadedUrl));

        await _session.StartFromAsync(1);
        Assert.Equal((PlaybackState.Playing, 1, UrlOf(1)), (_session.State, _session.SentenceIndex, _player.LoadedUrl));

        await _session.PauseAsync();
        await _session.StartFromAsync(4);
        Assert.Equal((PlaybackState.Playing, 4, UrlOf(4)), (_session.State, _session.SentenceIndex, _player.LoadedUrl));
    }

    [Fact]
    public async Task Next_while_stopped_moves_the_start_position()
    {
        await LoadAsync();

        await _session.NextAsync();
        await _session.NextAsync();

        Assert.Equal(PlaybackState.Idle, _session.State);
        Assert.Equal(2, _session.HighlightedSentenceIndex);

        await _session.PlayAsync();
        Assert.Equal(UrlOf(2), _player.LoadedUrl);
    }

    [Fact]
    public async Task Speed_change_is_rounded_forwarded_and_kept_for_next_sentences()
    {
        await LoadAsync();
        await _session.PlayAsync();

        await _session.SetRateAsync(1.3);

        Assert.Equal(1.25, _session.Rate);
        Assert.Equal("rate 1.25", _player.Calls[^1]);

        _player.RaiseEnded();
        Assert.Contains($"load {UrlOf(1)} @1.25", _player.Calls);
    }

    [Theory]
    [InlineData(0.1, 0.5)]
    [InlineData(5, 2.0)]
    [InlineData(0.75, 0.75)]
    public async Task Speed_is_clamped(double requested, double expected)
    {
        await LoadAsync();

        await _session.SetRateAsync(requested);

        Assert.Equal(expected, _session.Rate);
    }

    [Fact]
    public async Task Stale_synthesis_result_is_ignored_after_a_jump()
    {
        _synthesizer.Manual = true;
        await LoadAsync();

        var play = _session.PlayAsync();
        Assert.Equal(PlaybackState.Preparing, _session.State);
        var jump = _session.StartFromAsync(4);

        _synthesizer.Complete(SentenceText(0));
        await play;

        Assert.Null(_player.LoadedUrl);
        await Eventually(() => _synthesizer.Clip(SentenceText(0)).Disposed);

        _synthesizer.Complete(SentenceText(4));
        await jump;

        Assert.Equal(PlaybackState.Playing, _session.State);
        Assert.Equal(4, _session.SentenceIndex);
        Assert.Equal(UrlOf(4), _player.LoadedUrl);
        Assert.DoesNotContain(_player.Calls, c => c.Contains(UrlOf(0)));
    }

    [Fact]
    public async Task Stop_while_preparing_ignores_the_late_clip()
    {
        _synthesizer.Manual = true;
        await LoadAsync();

        var play = _session.PlayAsync();
        await _session.StopAsync();
        _synthesizer.Complete(SentenceText(0));
        await play;

        Assert.Equal(PlaybackState.Idle, _session.State);
        Assert.Null(_player.LoadedUrl);
        await Eventually(() => _synthesizer.Clip(SentenceText(0)).Disposed);
    }

    [Fact]
    public async Task Word_index_follows_the_current_time()
    {
        await LoadAsync();
        await _session.PlayAsync();
        Assert.Equal(0, _session.HighlightedWordIndex);

        _player.RaiseTime(_player.Duration * 0.99);

        Assert.Equal(_session.Document.Sentences[0].Words.Count - 1, _session.HighlightedWordIndex);
        Assert.Equal(_player.Duration * 0.99, _session.CurrentTime);
    }

    [Fact]
    public async Task Language_change_stops_discards_clips_and_continues_in_the_new_voice_on_play()
    {
        await LoadAsync();
        await _session.PlayAsync();
        _player.RaiseEnded();

        await _session.SetLanguageAsync(ReaderLanguage.Swedish);

        Assert.Equal(PlaybackState.Idle, _session.State);
        Assert.Equal(1, _session.SentenceIndex);
        Assert.Equal(1, _session.HighlightedSentenceIndex);
        Assert.All(_synthesizer.Clips, c => Assert.True(c.Disposed));

        await _session.PlayAsync();

        Assert.Equal([ReaderLanguage.English, ReaderLanguage.Swedish], _synthesizer.VoiceRequests);
        Assert.Equal(ReaderLanguage.Swedish, _synthesizer.Clips.Last(c => c.Text == SentenceText(1)).Language);
        Assert.Equal(1, _session.SentenceIndex);
    }

    [Fact]
    public async Task New_document_stops_playback_and_uses_its_detected_language()
    {
        await LoadAsync();
        await _session.SetLanguageAsync(ReaderLanguage.Swedish);
        await _session.PlayAsync();

        await _session.LoadDocumentAsync(ReaderDocument.FromPages([["Det här är en svensk text. Den har två meningar."]]));

        Assert.Equal(PlaybackState.Idle, _session.State);
        Assert.Equal(ReaderLanguage.Swedish, _session.Language);
        Assert.Equal(-1, _session.HighlightedSentenceIndex);
        Assert.Equal("stop", _player.Calls[^1]);

        await _session.LoadDocumentAsync(EnglishDocument());
        Assert.Equal(ReaderLanguage.English, _session.Language);
    }

    [Fact]
    public async Task Voice_download_failure_shows_a_message_and_retry_works()
    {
        await LoadAsync();
        _synthesizer.VoiceFailure = new InvalidOperationException("offline");

        await _session.PlayAsync();

        Assert.Equal(PlaybackState.Idle, _session.State);
        Assert.Equal(ReadingSession.VoiceDownloadFailedMessage, _session.ErrorMessage);

        _synthesizer.VoiceFailure = null;
        await _session.PlayAsync();

        Assert.Equal(PlaybackState.Playing, _session.State);
        Assert.Null(_session.ErrorMessage);
    }

    [Fact]
    public async Task Empty_document_does_not_play()
    {
        await _session.LoadDocumentAsync(ReaderDocument.Empty);

        await _session.PlayAsync();
        await _session.NextAsync();

        Assert.Equal(PlaybackState.Idle, _session.State);
        Assert.Empty(_synthesizer.Requests);
    }

    // Interleaving regressions: the gated player keeps each call pending, so a second command
    // arrives while the first one is awaiting the player.

    private static async Task WaitFor(Func<bool> condition)
    {
        for (var i = 0; i < 200 && !condition(); i++)
        {
            await Task.Delay(1);
        }

        Assert.True(condition());
    }

    [Fact]
    public async Task Play_during_Stop_starts_at_the_first_sentence()
    {
        await LoadAsync();
        await _session.StartFromAsync(3);
        var document = _session.Document;
        _player.Gated = true;

        var stop = _session.StopAsync();
        var play = _session.PlayAsync();
        await _player.ReleaseAllAsync();
        await Task.WhenAll(stop, play);

        Assert.Equal(PlaybackState.Playing, _session.State);
        Assert.Equal(0, _session.SentenceIndex);
        Assert.Equal(0, _session.HighlightedSentenceIndex);
        Assert.Same(document, _session.Document);
        Assert.Equal(UrlOf(0), _player.LoadedUrl);
        Assert.True(_player.IsPlaying);
    }

    [Fact]
    public async Task Sentence_click_during_LoadDocument_plays_the_new_document()
    {
        await LoadAsync();
        await _session.PlayAsync();
        var swedish = ReaderDocument.FromPages([["Första meningen är här. Andra meningen är där. Tredje meningen kommer nu."]]);
        _player.Gated = true;

        var load = _session.LoadDocumentAsync(swedish);
        var click = _session.StartFromAsync(2);
        await _player.ReleaseAllAsync();
        await Task.WhenAll(load, click);

        Assert.Same(swedish, _session.Document);
        Assert.Equal(ReaderLanguage.Swedish, _session.Language);
        Assert.Equal(PlaybackState.Playing, _session.State);
        Assert.Equal(2, _session.SentenceIndex);
        Assert.Equal(_synthesizer.Clips.Last(c => c.Text == swedish.Sentences[2].Text).Url, _player.LoadedUrl);
        Assert.True(_player.IsPlaying);
    }

    [Fact]
    public async Task Stop_during_Pause_stays_stopped()
    {
        await LoadAsync();
        await _session.StartFromAsync(2);
        var document = _session.Document;
        _player.Gated = true;

        var pause = _session.PauseAsync();
        var stop = _session.StopAsync();
        await _player.ReleaseAllAsync();
        await Task.WhenAll(pause, stop);

        Assert.Equal(PlaybackState.Idle, _session.State);
        Assert.Equal(0, _session.SentenceIndex);
        Assert.Equal(-1, _session.HighlightedSentenceIndex);
        Assert.Same(document, _session.Document);
        Assert.False(_player.IsPlaying);
    }

    [Fact]
    public async Task Ended_during_Pause_stays_paused_and_resume_moves_on()
    {
        await LoadAsync();
        await _session.PlayAsync();
        var document = _session.Document;
        _player.Gated = true;

        var pause = _session.PauseAsync();
        _player.RaiseEnded();
        await _player.ReleaseAllAsync();
        await pause;

        Assert.Equal(PlaybackState.Paused, _session.State);
        Assert.Equal(0, _session.SentenceIndex);
        Assert.Same(document, _session.Document);
        Assert.False(_player.IsPlaying);

        _player.Gated = false;
        await _session.ResumeAsync();

        Assert.Equal(PlaybackState.Playing, _session.State);
        Assert.Equal(1, _session.SentenceIndex);
        Assert.Equal(UrlOf(1), _player.LoadedUrl);
        Assert.True(_player.IsPlaying);
    }

    [Fact]
    public async Task Pause_during_the_play_call_leaves_the_audio_paused()
    {
        await LoadAsync();
        var document = _session.Document;
        _player.Gated = true;

        var play = _session.PlayAsync();
        await WaitFor(() => _player.Calls.Count > 0 && _player.Calls[^1].StartsWith("load", StringComparison.Ordinal));
        _player.ReleaseNext();
        await WaitFor(() => _player.Calls[^1] == "play");
        Assert.Equal(PlaybackState.Preparing, _session.State);

        await _session.PauseAsync();
        await _player.ReleaseAllAsync();
        await play;

        Assert.Equal(PlaybackState.Paused, _session.State);
        Assert.Equal(0, _session.SentenceIndex);
        Assert.Same(document, _session.Document);
        Assert.Equal("pause", _player.Calls[^1]);
        Assert.False(_player.IsPlaying);

        _player.Gated = false;
        await _session.ResumeAsync();

        Assert.Equal(PlaybackState.Playing, _session.State);
        Assert.Equal("resume", _player.Calls[^1]);
        Assert.True(_player.IsPlaying);
    }

    [Fact]
    public async Task Stop_during_Resume_stays_stopped()
    {
        await LoadAsync();
        await _session.StartFromAsync(2);
        await _session.PauseAsync();
        var document = _session.Document;
        _player.Gated = true;

        var resume = _session.ResumeAsync();
        var stop = _session.StopAsync();
        await _player.ReleaseAllAsync();
        await Task.WhenAll(resume, stop);

        Assert.Equal(PlaybackState.Idle, _session.State);
        Assert.Equal(0, _session.SentenceIndex);
        Assert.Equal(-1, _session.HighlightedSentenceIndex);
        Assert.Same(document, _session.Document);
        Assert.False(_player.IsPlaying);
    }

    [Fact]
    public async Task Player_failure_on_Resume_shows_an_error_and_goes_idle()
    {
        await LoadAsync();
        await _session.StartFromAsync(2);
        await _session.PauseAsync();
        var document = _session.Document;
        _player.FailNext = "resume";

        await _session.ResumeAsync();

        Assert.Equal(PlaybackState.Idle, _session.State);
        Assert.Equal(2, _session.SentenceIndex);
        Assert.Equal(2, _session.HighlightedSentenceIndex);
        Assert.Same(document, _session.Document);
        Assert.StartsWith("Reading aloud failed:", _session.ErrorMessage);
        Assert.False(_player.IsPlaying);

        await _session.PlayAsync();

        Assert.Equal(PlaybackState.Playing, _session.State);
        Assert.Null(_session.ErrorMessage);
    }

    [Fact]
    public async Task Player_failure_on_Next_while_paused_shows_an_error_and_goes_idle()
    {
        await LoadAsync();
        await _session.PlayAsync();
        await _session.PauseAsync();
        _player.FailNext = "stop";

        await _session.NextAsync();

        Assert.Equal(PlaybackState.Idle, _session.State);
        Assert.Equal(1, _session.SentenceIndex);
        Assert.StartsWith("Reading aloud failed:", _session.ErrorMessage);
        Assert.False(_player.IsPlaying);
    }

    [Fact]
    public async Task Play_during_a_language_change_uses_the_new_voice_and_keeps_playing()
    {
        await LoadAsync();
        await _session.StartFromAsync(2);
        _player.Gated = true;

        var language = _session.SetLanguageAsync(ReaderLanguage.Swedish);
        var play = _session.PlayAsync();
        await _player.ReleaseAllAsync();
        await Task.WhenAll(language, play).WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(PlaybackState.Playing, _session.State);
        Assert.Equal(ReaderLanguage.Swedish, _session.Language);
        Assert.Equal(2, _session.SentenceIndex);
        Assert.Equal(ReaderLanguage.Swedish, _synthesizer.Clip(SentenceText(2)).Language);
        Assert.True(_player.IsPlaying);
        Assert.Equal(0, _player.PendingCount);
    }

    [Theory]
    [InlineData("pause")]
    [InlineData("resume")]
    public async Task Late_player_failure_after_Stop_does_not_restore_an_old_error_or_position(string operation)
    {
        await LoadAsync();
        await _session.StartFromAsync(2);
        if (operation == "resume") await _session.PauseAsync();
        _player.Gated = true;
        _player.FailNext = operation;

        var pending = operation == "pause" ? _session.PauseAsync() : _session.ResumeAsync();
        Assert.Equal(1, _player.PendingCount);
        var stop = _session.StopAsync();
        await _player.ReleaseAllAsync();
        await Task.WhenAll(pending, stop).WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(PlaybackState.Idle, _session.State);
        Assert.Equal(0, _session.SentenceIndex);
        Assert.Equal(-1, _session.HighlightedSentenceIndex);
        Assert.Null(_session.ErrorMessage);
        Assert.False(_player.IsPlaying);
        Assert.Equal(0, _player.PendingCount);
    }

    // Round 4: player calls that fail before taking effect (FailNext with Gated leaves the fake unchanged).

    [Fact]
    public async Task Speed_change_failure_is_reported_and_playback_continues()
    {
        await LoadAsync();
        await _session.StartFromAsync(1);
        _player.Gated = true;
        _player.FailNext = "rate";

        var change = _session.SetRateAsync(1.5);
        await _player.ReleaseAllAsync();
        await change.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(1.5, _session.Rate);
        Assert.StartsWith("The speed could not be changed:", _session.ErrorMessage);
        Assert.Equal(PlaybackState.Playing, _session.State);
        Assert.Equal(1, _session.SentenceIndex);
        Assert.True(_player.IsPlaying);
        Assert.Equal(1.0, _player.Rate);
    }

    [Fact]
    public async Task Speed_change_during_the_load_call_is_applied_before_play()
    {
        await LoadAsync();
        _player.Gated = true;

        var play = _session.PlayAsync();
        await WaitFor(() => _player.Calls.Count > 0 && _player.Calls[^1].StartsWith("load", StringComparison.Ordinal));
        await _session.SetRateAsync(1.5);
        await _player.ReleaseAllAsync();
        await play.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(PlaybackState.Playing, _session.State);
        Assert.Equal(1.5, _session.Rate);
        Assert.Equal(1.5, _player.Rate);
        Assert.True(_player.Calls.IndexOf("rate 1.5") < _player.Calls.LastIndexOf("play"));
        Assert.True(_player.IsPlaying);
        Assert.Null(_session.ErrorMessage);
    }

    [Fact]
    public async Task Pause_right_after_Resume_whose_play_is_rejected_stays_paused_without_error()
    {
        await LoadAsync();
        await _session.StartFromAsync(2);
        await _session.PauseAsync();
        var document = _session.Document;
        _player.Gated = true;
        _player.FailNext = "resume";

        var resume = _session.ResumeAsync();
        var pause = _session.PauseAsync();
        await _player.ReleaseAllAsync();
        await Task.WhenAll(resume, pause).WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(PlaybackState.Paused, _session.State);
        Assert.Equal(2, _session.SentenceIndex);
        Assert.Same(document, _session.Document);
        Assert.Null(_session.ErrorMessage);
        Assert.False(_player.IsPlaying);

        _player.Gated = false;
        await _session.ResumeAsync();
        Assert.Equal(PlaybackState.Playing, _session.State);
        Assert.True(_player.IsPlaying);
    }

    [Fact]
    public async Task Pause_during_a_play_call_that_fails_stays_paused_without_error()
    {
        await LoadAsync();
        var document = _session.Document;
        _player.Gated = true;
        _player.FailNext = "play";

        var play = _session.PlayAsync();
        await WaitFor(() => _player.Calls.Count > 0 && _player.Calls[^1].StartsWith("load", StringComparison.Ordinal));
        _player.ReleaseNext();
        await WaitFor(() => _player.Calls[^1] == "play");

        await _session.PauseAsync();
        await _player.ReleaseAllAsync();
        await play.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(PlaybackState.Paused, _session.State);
        Assert.Equal(0, _session.SentenceIndex);
        Assert.Same(document, _session.Document);
        Assert.Null(_session.ErrorMessage);
        Assert.False(_player.IsPlaying);

        _player.Gated = false;
        await _session.ResumeAsync();
        Assert.Equal(PlaybackState.Playing, _session.State);
        Assert.True(_player.IsPlaying);
    }

    [Fact]
    public async Task Pause_whose_player_call_fails_goes_idle_with_an_error()
    {
        await LoadAsync();
        await _session.StartFromAsync(1);
        var document = _session.Document;
        _player.Gated = true;
        _player.FailNext = "pause";

        var pause = _session.PauseAsync();
        Assert.True(_player.IsPlaying);
        await _player.ReleaseAllAsync();
        await pause.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(PlaybackState.Idle, _session.State);
        Assert.Equal(1, _session.SentenceIndex);
        Assert.Same(document, _session.Document);
        Assert.StartsWith("Reading aloud failed:", _session.ErrorMessage);
        Assert.False(_player.IsPlaying);
    }

    [Fact]
    public async Task Resume_whose_player_call_fails_goes_idle_with_an_error()
    {
        await LoadAsync();
        await _session.StartFromAsync(1);
        await _session.PauseAsync();
        var document = _session.Document;
        _player.Gated = true;
        _player.FailNext = "resume";

        var resume = _session.ResumeAsync();
        await _player.ReleaseAllAsync();
        await resume.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(PlaybackState.Idle, _session.State);
        Assert.Equal(1, _session.SentenceIndex);
        Assert.Same(document, _session.Document);
        Assert.StartsWith("Reading aloud failed:", _session.ErrorMessage);
        Assert.False(_player.IsPlaying);
    }
}
