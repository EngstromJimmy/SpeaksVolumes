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

        Assert.Equal([VoiceCatalog.Default(ReaderLanguage.English)], _synthesizer.VoiceRequests);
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
    [InlineData(5, 3.0)]
    [InlineData(2.6, 2.5)]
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

        Assert.Equal([ReaderLanguage.English, ReaderLanguage.Swedish], _synthesizer.VoiceRequests.Select(v => v.Language));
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

    private static ReaderVoice SecondEnglishVoice => VoiceCatalog.For(ReaderLanguage.English)[1];

    private static ReaderDocument SwedishDocument()
        => ReaderDocument.FromPages([["Det här är en svensk text. Den har två meningar."]]);

    [Fact]
    public void Catalog_defaults_are_ryan_and_nst_and_every_voice_is_findable()
    {
        Assert.Equal("en_US-ryan-medium", VoiceCatalog.Default(ReaderLanguage.English).Id);
        Assert.Equal("sv_SE-nst-medium", VoiceCatalog.Default(ReaderLanguage.Swedish).Id);
        foreach (var language in VoiceCatalog.Languages)
        {
            Assert.All(VoiceCatalog.For(language), v => Assert.Equal(language, v.Language));
            Assert.All(VoiceCatalog.For(language), v => Assert.Same(v, VoiceCatalog.Find(v.Id)));
        }

        Assert.Null(VoiceCatalog.Find("xx_XX-nobody-medium"));
        Assert.True(VoiceCatalog.For(ReaderLanguage.English).Count > 1);
    }

    [Fact]
    public void Catalog_holds_every_snapshot_voice_and_language()
    {
        var voices = VoiceCatalog.Languages.SelectMany(VoiceCatalog.For).ToArray();
        Assert.True(voices.Length >= 150, $"Only {voices.Length} voices.");
        Assert.True(VoiceCatalog.Languages.Count >= 40, $"Only {VoiceCatalog.Languages.Count} languages.");
        Assert.Equal(voices.Length, voices.Select(v => v.Id).Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(VoiceCatalog.Languages.Count, VoiceCatalog.Languages.Select(l => l.Code).Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(VoiceCatalog.Languages.OrderBy(l => l.EnglishName, StringComparer.Ordinal), VoiceCatalog.Languages);
        Assert.Contains(VoiceCatalog.For(ReaderLanguage.Swedish), v => v.Id == "sv_SE-lisa-medium");
    }

    [Fact]
    public void Catalog_reuses_the_english_and_swedish_instances_and_english_covers_us_and_gb()
    {
        Assert.Same(ReaderLanguage.English, VoiceCatalog.FindLanguage("en"));
        Assert.Same(ReaderLanguage.Swedish, VoiceCatalog.FindLanguage("sv"));
        Assert.Equal("German", VoiceCatalog.FindLanguage("de")?.EnglishName);
        Assert.Null(VoiceCatalog.FindLanguage("xx"));
        var english = VoiceCatalog.For(ReaderLanguage.English);
        Assert.Contains(english, v => v.Id.StartsWith("en_US-", StringComparison.Ordinal));
        Assert.Contains(english, v => v.Id.StartsWith("en_GB-", StringComparison.Ordinal));
    }

    [Fact]
    public void Display_names_are_unique_within_a_language_and_name_the_country_quality_and_size()
    {
        foreach (var language in VoiceCatalog.Languages)
        {
            var names = VoiceCatalog.For(language).Select(v => v.DisplayName).ToArray();
            Assert.Equal(names.Length, names.Distinct(StringComparer.Ordinal).Count());
        }

        Assert.Equal("Ryan – US, medium (63 MB)", VoiceCatalog.Find("en_US-ryan-medium")?.DisplayName);
        Assert.Equal("Hfc female – US, medium (63 MB)", VoiceCatalog.Find("en_US-hfc_female-medium")?.DisplayName);
        Assert.Equal("Eva k – DE, x-low (21 MB)", VoiceCatalog.Find("de_DE-eva_k-x_low")?.DisplayName);
    }

    [Fact]
    public void Voices_are_ordered_by_country_then_name_then_quality()
    {
        var english = VoiceCatalog.For(ReaderLanguage.English).Select(v => v.Id).ToArray();
        Assert.True(Array.FindLastIndex(english, id => id.StartsWith("en_GB-", StringComparison.Ordinal))
                    < Array.FindIndex(english, id => id.StartsWith("en_US-", StringComparison.Ordinal)));
        var ryan = english.Where(id => id.StartsWith("en_US-ryan-", StringComparison.Ordinal)).ToArray();
        Assert.Equal(["en_US-ryan-low", "en_US-ryan-medium", "en_US-ryan-high"], ryan);
    }

    [Fact]
    public void Other_languages_default_to_their_first_medium_voice_or_else_their_first_voice()
    {
        foreach (var language in VoiceCatalog.Languages.Where(l => l != ReaderLanguage.English && l != ReaderLanguage.Swedish))
        {
            var voices = VoiceCatalog.For(language);
            var expected = voices.FirstOrDefault(v => v.Id.EndsWith("-medium", StringComparison.Ordinal)) ?? voices[0];
            Assert.Same(expected, VoiceCatalog.Default(language));
        }

        Assert.Equal("de_DE-kerstin-medium", VoiceCatalog.Default(VoiceCatalog.FindLanguage("de")!).Id);
    }

    [Fact]
    public async Task A_language_other_than_english_and_swedish_reads_with_its_default_voice()
    {
        await _session.LoadDocumentAsync(EnglishDocument());
        var german = VoiceCatalog.FindLanguage("de")!;

        await _session.SetLanguageAsync(german);

        Assert.Equal(german, _session.Language);
        Assert.Equal(VoiceCatalog.Default(german), _session.Voice);
        await Assert.ThrowsAsync<ArgumentException>(() => _session.SetVoiceAsync(VoiceCatalog.Default(ReaderLanguage.English)));
    }

    [Fact]
    public async Task The_rate_goes_up_to_three()
    {
        await _session.SetRateAsync(5);
        Assert.Equal(3.0, _session.Rate);
        Assert.Equal(3.0, ReadingSession.MaxRate);
    }

    [Fact]
    public async Task New_session_reads_with_the_default_voice_of_the_detected_language()
    {
        await LoadAsync(SwedishDocument());

        Assert.Equal(VoiceCatalog.Default(ReaderLanguage.Swedish), _session.Voice);
    }

    [Fact]
    public async Task Voice_change_while_playing_stops_keeps_the_sentence_and_plays_in_the_new_voice()
    {
        await LoadAsync();
        await _session.PlayAsync();
        _player.RaiseEnded();

        await _session.SetVoiceAsync(SecondEnglishVoice);

        Assert.Equal(PlaybackState.Idle, _session.State);
        Assert.Equal(SecondEnglishVoice, _session.Voice);
        Assert.Equal(1, _session.SentenceIndex);
        Assert.Equal(1, _session.HighlightedSentenceIndex);
        Assert.Equal("stop", _player.Calls[^1]);
        Assert.False(_player.IsPlaying);
        await Eventually(() => _synthesizer.Clips.All(c => c.Disposed));

        await _session.PlayAsync();

        Assert.Equal(PlaybackState.Playing, _session.State);
        Assert.Equal(1, _session.SentenceIndex);
        Assert.Equal(SecondEnglishVoice, _synthesizer.Clip(SentenceText(1)).Voice);
        Assert.Equal(UrlOf(1), _player.LoadedUrl);
        Assert.All(_synthesizer.Clips.Where(c => !c.Disposed), c => Assert.Equal(SecondEnglishVoice, c.Voice));
    }

    [Fact]
    public async Task Voice_change_while_idle_without_a_position_keeps_no_highlight()
    {
        await LoadAsync();
        var changes = 0;
        _session.Changed += () => changes++;

        await _session.SetVoiceAsync(SecondEnglishVoice);

        Assert.Equal(PlaybackState.Idle, _session.State);
        Assert.Equal(-1, _session.HighlightedSentenceIndex);
        Assert.Equal(0, _session.SentenceIndex);
        Assert.Equal(SecondEnglishVoice, _session.Voice);
        Assert.True(changes > 0);
    }

    [Fact]
    public async Task Voice_change_clears_the_error_message()
    {
        await LoadAsync();
        _synthesizer.VoiceFailure = new InvalidOperationException("offline");
        await _session.PlayAsync();
        Assert.NotNull(_session.ErrorMessage);
        _synthesizer.VoiceFailure = null;
        _synthesizer.GateVoices = true;

        var change = _session.SetVoiceAsync(SecondEnglishVoice);

        Assert.Null(_session.ErrorMessage);
        _synthesizer.CompleteVoice(SecondEnglishVoice);
        await change;
        Assert.Null(_session.ErrorMessage);
    }

    [Fact]
    public async Task Same_voice_is_a_no_op()
    {
        await LoadAsync();
        await _session.PlayAsync();
        var calls = _player.Calls.Count;
        var changes = 0;
        _session.Changed += () => changes++;

        await _session.SetVoiceAsync(VoiceCatalog.Default(ReaderLanguage.English));

        Assert.Equal(PlaybackState.Playing, _session.State);
        Assert.Equal(calls, _player.Calls.Count);
        Assert.Equal(0, changes);
        Assert.True(_player.IsPlaying);
    }

    [Fact]
    public async Task Voice_of_another_language_is_rejected_and_changes_nothing()
    {
        await LoadAsync();
        await _session.PlayAsync();

        await Assert.ThrowsAsync<ArgumentException>(() => _session.SetVoiceAsync(VoiceCatalog.Default(ReaderLanguage.Swedish)));

        Assert.Equal(PlaybackState.Playing, _session.State);
        Assert.Equal(VoiceCatalog.Default(ReaderLanguage.English), _session.Voice);
        Assert.True(_player.IsPlaying);
    }

    [Fact]
    public async Task Language_switch_restores_the_voice_chosen_for_that_language()
    {
        await LoadAsync();
        await _session.SetVoiceAsync(SecondEnglishVoice);

        await _session.SetLanguageAsync(ReaderLanguage.Swedish);
        Assert.Equal(VoiceCatalog.Default(ReaderLanguage.Swedish), _session.Voice);

        await _session.SetLanguageAsync(ReaderLanguage.English);
        Assert.Equal(SecondEnglishVoice, _session.Voice);

        await _session.PlayAsync();
        Assert.Equal(SecondEnglishVoice, _synthesizer.Clip(SentenceText(0)).Voice);
    }

    [Fact]
    public async Task New_document_uses_the_voice_chosen_for_its_detected_language()
    {
        await LoadAsync();
        await _session.SetVoiceAsync(SecondEnglishVoice);

        await _session.LoadDocumentAsync(SwedishDocument());
        Assert.Equal(VoiceCatalog.Default(ReaderLanguage.Swedish), _session.Voice);

        await _session.LoadDocumentAsync(EnglishDocument());
        Assert.Equal(SecondEnglishVoice, _session.Voice);

        await _session.PlayAsync();
        Assert.Equal(SecondEnglishVoice, _synthesizer.Clip(SentenceText(0)).Voice);
    }

    [Fact]
    public async Task A_voice_not_yet_downloaded_goes_through_LoadingVoice_once()
    {
        await LoadAsync();
        await _session.PlayAsync();
        var states = new List<PlaybackState>();
        _session.Changed += () => states.Add(_session.State);
        await _session.SetVoiceAsync(SecondEnglishVoice);

        Assert.Equal([PlaybackState.LoadingVoice, PlaybackState.Idle], states.Distinct());
        states.Clear();
        await _session.PlayAsync();

        Assert.DoesNotContain(PlaybackState.LoadingVoice, states);
        Assert.Equal(PlaybackState.Playing, _session.State);
        Assert.Equal([VoiceCatalog.Default(ReaderLanguage.English), SecondEnglishVoice], _synthesizer.VoiceRequests);

        // Back to a voice that is ready: no second download.
        await _session.SetVoiceAsync(VoiceCatalog.Default(ReaderLanguage.English));
        states.Clear();
        await _session.PlayAsync();

        Assert.DoesNotContain(PlaybackState.LoadingVoice, states);
        Assert.Equal(2, _synthesizer.VoiceRequests.Count);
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

    private static ReaderVoice Ryan => VoiceCatalog.Default(ReaderLanguage.English);

    [Fact]
    public async Task Old_voice_download_finishing_after_a_voice_change_neither_plays_nor_marks_the_new_voice_ready()
    {
        _synthesizer.GateVoices = true;
        await LoadAsync();
        var play = _session.PlayAsync();
        Assert.Equal(PlaybackState.LoadingVoice, _session.State);

        var change = _session.SetVoiceAsync(SecondEnglishVoice);
        _synthesizer.CompleteVoice(Ryan);
        await play;

        Assert.Equal(PlaybackState.LoadingVoice, _session.State);
        Assert.Empty(_synthesizer.Requests);
        Assert.DoesNotContain(_player.Calls, c => c.StartsWith("load", StringComparison.Ordinal) || c == "play");
        Assert.Equal([Ryan, SecondEnglishVoice], _synthesizer.VoiceRequests);

        _synthesizer.CompleteVoice(SecondEnglishVoice);
        await change;
        Assert.Equal(PlaybackState.Idle, _session.State);
        await _session.PlayAsync();

        Assert.Equal(PlaybackState.Playing, _session.State);
        Assert.All(_synthesizer.Clips, c => Assert.Equal(SecondEnglishVoice, c.Voice));
    }

    [Fact]
    public async Task Old_voice_download_finishing_last_does_not_disturb_the_new_voice()
    {
        _synthesizer.GateVoices = true;
        await LoadAsync();
        var first = _session.PlayAsync();

        var change = _session.SetVoiceAsync(SecondEnglishVoice);
        await _session.PlayAsync();
        _synthesizer.CompleteVoice(SecondEnglishVoice);
        await change;
        var calls = _player.Calls.Count;
        _synthesizer.CompleteVoice(Ryan);
        await first;
        await Task.Delay(5);

        Assert.Equal(PlaybackState.Playing, _session.State);
        Assert.Equal(calls, _player.Calls.Count);
        Assert.Equal(UrlOf(0), _player.LoadedUrl);
        Assert.All(_synthesizer.Clips, c => Assert.Equal(SecondEnglishVoice, c.Voice));
    }

    [Fact]
    public async Task Old_voice_clip_finishing_after_a_voice_change_while_preparing_is_disposed_and_never_loaded()
    {
        _synthesizer.Manual = true;
        await LoadAsync();
        await _session.NextAsync();
        await _session.NextAsync();
        var first = _session.PlayAsync();
        Assert.Equal(PlaybackState.Preparing, _session.State);

        await _session.SetVoiceAsync(SecondEnglishVoice);
        var second = _session.PlayAsync();
        var old = _synthesizer.Complete(SentenceText(2), Ryan);
        await first;

        await Eventually(() => old.Disposed);
        Assert.DoesNotContain(_player.Calls, c => c.Contains(old.Url, StringComparison.Ordinal));
        Assert.Equal(PlaybackState.Preparing, _session.State);

        var current = _synthesizer.Complete(SentenceText(2), SecondEnglishVoice);
        await second;

        Assert.Equal(PlaybackState.Playing, _session.State);
        Assert.Equal(2, _session.SentenceIndex);
        Assert.Equal(current.Url, _player.LoadedUrl);
        Assert.False(current.Disposed);
    }

    [Fact]
    public async Task Old_voice_clip_finishing_after_a_voice_change_while_paused_is_disposed_and_never_loaded()
    {
        _synthesizer.Manual = true;
        await LoadAsync();
        await _session.NextAsync();
        await _session.NextAsync();
        var first = _session.PlayAsync();
        await _session.PauseAsync();
        Assert.Equal(PlaybackState.Paused, _session.State);

        await _session.SetVoiceAsync(SecondEnglishVoice);
        Assert.Equal((PlaybackState.Idle, 2), (_session.State, _session.HighlightedSentenceIndex));
        var second = _session.PlayAsync();
        var old = _synthesizer.Complete(SentenceText(2), Ryan);
        await first;

        await Eventually(() => old.Disposed);
        Assert.DoesNotContain(_player.Calls, c => c.Contains(old.Url, StringComparison.Ordinal));

        var current = _synthesizer.Complete(SentenceText(2), SecondEnglishVoice);
        await second;

        Assert.Equal(PlaybackState.Playing, _session.State);
        Assert.Equal(current.Url, _player.LoadedUrl);
        Assert.True(_player.IsPlaying);
    }

    private static ReaderVoice ThirdEnglishVoice => VoiceCatalog.For(ReaderLanguage.English)[2];

    [Fact]
    public async Task Choosing_a_voice_downloads_it_at_once_then_returns_to_Idle_without_playing()
    {
        _synthesizer.GateVoices = true;
        await LoadAsync();
        var player = _player.Calls.Count;

        var change = _session.SetVoiceAsync(SecondEnglishVoice);

        Assert.Equal(PlaybackState.LoadingVoice, _session.State);
        Assert.Equal(new VoiceDownloadProgress(50, 100), _session.DownloadProgress);
        Assert.True(_session.CanPlay);
        _synthesizer.CompleteVoice(SecondEnglishVoice);
        await change;

        Assert.Equal(PlaybackState.Idle, _session.State);
        Assert.Null(_session.ErrorMessage);
        Assert.Null(_session.DownloadProgress);
        Assert.Equal(-1, _session.HighlightedSentenceIndex);
        Assert.Equal([SecondEnglishVoice], _synthesizer.VoiceRequests);
        Assert.Empty(_synthesizer.Requests);
        Assert.DoesNotContain(_player.Calls.Skip(player), c => c.StartsWith("load", StringComparison.Ordinal) || c == "play");

        // The voice is ready now: Play does not download again.
        await _session.PlayAsync();
        Assert.Equal(PlaybackState.Playing, _session.State);
        Assert.Equal([SecondEnglishVoice], _synthesizer.VoiceRequests);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task Switching_again_during_a_voice_download_follows_only_the_last_voice(bool firstFails, bool ignoreCancellation)
    {
        _synthesizer.GateVoices = true;
        _synthesizer.IgnoreCancellation = ignoreCancellation;
        await LoadAsync();

        var toSecond = _session.SetVoiceAsync(SecondEnglishVoice);
        var toThird = _session.SetVoiceAsync(ThirdEnglishVoice);
        _synthesizer.ReportVoice(ThirdEnglishVoice, 10, 100);
        if (firstFails)
        {
            _synthesizer.FailVoice(SecondEnglishVoice, new InvalidOperationException("offline"));
        }
        else
        {
            _synthesizer.CompleteVoice(SecondEnglishVoice);
        }

        await toSecond;
        _synthesizer.ReportVoice(SecondEnglishVoice, 90, 100);

        Assert.Equal(PlaybackState.LoadingVoice, _session.State);
        Assert.Equal(ThirdEnglishVoice, _session.Voice);
        Assert.Equal(new VoiceDownloadProgress(10, 100), _session.DownloadProgress);
        Assert.Null(_session.ErrorMessage);

        _synthesizer.CompleteVoice(ThirdEnglishVoice);
        await toThird;
        Assert.Equal(PlaybackState.Idle, _session.State);
        Assert.Null(_session.ErrorMessage);

        // The abandoned voice was never marked ready: choosing it again asks for it again.
        _synthesizer.GateVoices = false;
        await _session.SetVoiceAsync(SecondEnglishVoice);
        Assert.Equal([SecondEnglishVoice, ThirdEnglishVoice, SecondEnglishVoice], _synthesizer.VoiceRequests);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_second_switch_during_a_download_only_switch_adds_no_highlight(bool lastFails)
    {
        _synthesizer.GateVoices = true;
        await LoadAsync();
        var toSecond = _session.SetVoiceAsync(SecondEnglishVoice);

        var toThird = _session.SetVoiceAsync(ThirdEnglishVoice);
        await toSecond;
        Assert.Equal(-1, _session.HighlightedSentenceIndex);
        if (lastFails)
        {
            _synthesizer.FailVoice(ThirdEnglishVoice, new InvalidOperationException("offline"));
        }
        else
        {
            _synthesizer.CompleteVoice(ThirdEnglishVoice);
        }

        await toThird;

        Assert.Equal(PlaybackState.Idle, _session.State);
        Assert.Equal(lastFails, _session.ErrorMessage is not null);
        Assert.Equal(-1, _session.HighlightedSentenceIndex);
    }

    [Fact]
    public async Task A_language_change_during_a_download_only_switch_adds_no_highlight()
    {
        _synthesizer.GateVoices = true;
        await LoadAsync();
        var change = _session.SetVoiceAsync(SecondEnglishVoice);

        await _session.SetLanguageAsync(ReaderLanguage.Swedish);
        _synthesizer.CompleteVoice(SecondEnglishVoice);
        await change;

        Assert.Equal(PlaybackState.Idle, _session.State);
        Assert.Equal(-1, _session.HighlightedSentenceIndex);
    }

    [Fact]
    public async Task Play_during_a_voice_download_starts_reading_once_the_voice_is_ready_without_a_second_download()
    {
        _synthesizer.GateVoices = true;
        await LoadAsync();
        await _session.NextAsync();
        var change = _session.SetVoiceAsync(SecondEnglishVoice);
        Assert.True(_session.CanPlay);

        await _session.PlayAsync();

        Assert.Equal(PlaybackState.LoadingVoice, _session.State);
        Assert.False(_session.CanPlay);
        Assert.Null(_session.ErrorMessage);
        Assert.Equal(1, _synthesizer.RunningDownloads(SecondEnglishVoice));
        Assert.Equal([SecondEnglishVoice], _synthesizer.VoiceRequests);

        _synthesizer.CompleteVoice(SecondEnglishVoice);
        await change;

        Assert.Equal(PlaybackState.Playing, _session.State);
        Assert.Equal(1, _session.SentenceIndex);
        Assert.Equal(SecondEnglishVoice, _synthesizer.Clip(SentenceText(1)).Voice);
        Assert.Equal(UrlOf(1), _player.LoadedUrl);
        Assert.Equal([SecondEnglishVoice], _synthesizer.VoiceRequests);
    }

    [Theory]
    [InlineData("stop")]
    [InlineData("language")]
    public async Task Stop_or_a_language_change_during_a_voice_download_ends_it_and_ignores_late_progress(string command)
    {
        _synthesizer.GateVoices = true;
        await LoadAsync();
        var change = _session.SetVoiceAsync(SecondEnglishVoice);
        await _session.PlayAsync();

        await (command == "stop" ? _session.StopAsync() : _session.SetLanguageAsync(ReaderLanguage.Swedish));

        Assert.Equal(PlaybackState.Idle, _session.State);
        Assert.Null(_session.DownloadProgress);
        _synthesizer.ReportVoice(SecondEnglishVoice, 90, 100);
        Assert.Null(_session.DownloadProgress);

        _synthesizer.CompleteVoice(SecondEnglishVoice);
        await change;

        Assert.Equal(PlaybackState.Idle, _session.State);
        Assert.Null(_session.ErrorMessage);
        Assert.Null(_session.DownloadProgress);
        Assert.Empty(_synthesizer.Requests);
        Assert.DoesNotContain(_player.Calls, c => c.StartsWith("load", StringComparison.Ordinal) || c == "play");
    }

    [Fact]
    public async Task A_failed_voice_download_after_a_switch_shows_a_message_keeps_the_voice_and_Play_retries()
    {
        _synthesizer.GateVoices = true;
        await LoadAsync();
        var change = _session.SetVoiceAsync(SecondEnglishVoice);

        _synthesizer.FailVoice(SecondEnglishVoice, new InvalidOperationException("offline"));
        await change;

        Assert.Equal(PlaybackState.Idle, _session.State);
        Assert.Equal(ReadingSession.VoiceDownloadFailedMessage, _session.ErrorMessage);
        Assert.Equal(SecondEnglishVoice, _session.Voice);
        Assert.Equal(-1, _session.HighlightedSentenceIndex);
        Assert.Null(_session.DownloadProgress);

        var play = _session.PlayAsync();
        Assert.Equal(PlaybackState.LoadingVoice, _session.State);
        Assert.Null(_session.ErrorMessage);
        _synthesizer.CompleteVoice(SecondEnglishVoice);
        await play;

        Assert.Equal(PlaybackState.Playing, _session.State);
        Assert.Equal([SecondEnglishVoice, SecondEnglishVoice], _synthesizer.VoiceRequests);
    }

    [Fact]
    public async Task Next_during_a_voice_download_moves_the_position_without_starting_or_downloading_again()
    {
        _synthesizer.GateVoices = true;
        await LoadAsync();
        var change = _session.SetVoiceAsync(SecondEnglishVoice);

        // Each move returns at once; it neither waits for nor starts a download.
        Assert.True(_session.NextAsync().IsCompleted);
        Assert.True(_session.NextAsync().IsCompleted);

        Assert.Equal(PlaybackState.LoadingVoice, _session.State);
        Assert.Equal(2, _session.HighlightedSentenceIndex);
        Assert.Equal([SecondEnglishVoice], _synthesizer.VoiceRequests);
        _synthesizer.CompleteVoice(SecondEnglishVoice);
        await change;

        Assert.Equal((PlaybackState.Idle, 2), (_session.State, _session.HighlightedSentenceIndex));
        Assert.Equal([SecondEnglishVoice], _synthesizer.VoiceRequests);
        Assert.Empty(_synthesizer.Requests);
    }

    [Fact]
    public async Task A_sentence_click_during_a_voice_download_reads_from_that_sentence_once_ready()
    {
        _synthesizer.GateVoices = true;
        await LoadAsync();
        var change = _session.SetVoiceAsync(SecondEnglishVoice);

        Assert.True(_session.StartFromAsync(3).IsCompleted);

        Assert.Equal(PlaybackState.LoadingVoice, _session.State);
        Assert.Equal([SecondEnglishVoice], _synthesizer.VoiceRequests);
        _synthesizer.CompleteVoice(SecondEnglishVoice);
        await change;

        Assert.Equal((PlaybackState.Playing, 3), (_session.State, _session.SentenceIndex));
        Assert.Equal(UrlOf(3), _player.LoadedUrl);
        Assert.Equal([SecondEnglishVoice], _synthesizer.VoiceRequests);
    }

    [Fact]
    public async Task Play_during_a_voice_change_plays_in_the_new_voice()
    {
        await LoadAsync();
        await _session.StartFromAsync(2);
        _player.Gated = true;

        var change = _session.SetVoiceAsync(SecondEnglishVoice);
        var play = _session.PlayAsync();
        await _player.ReleaseAllAsync();
        await Task.WhenAll(change, play);

        Assert.Equal(PlaybackState.Playing, _session.State);
        Assert.Equal(2, _session.SentenceIndex);
        Assert.Equal(SecondEnglishVoice, _synthesizer.Clip(SentenceText(2)).Voice);
        Assert.Equal(UrlOf(2), _player.LoadedUrl);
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
