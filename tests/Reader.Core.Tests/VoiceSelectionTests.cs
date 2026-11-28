using Reader.Core.Playback;
using Reader.Core.Tests.Playback;

namespace Reader.Core.Tests;

public class VoiceSelectionTests
{
    [Fact]
    public void Every_language_has_voices_and_a_default_belonging_to_it()
    {
        foreach (var language in VoiceCatalog.Languages)
        {
            var voices = VoiceCatalog.For(language);
            Assert.NotEmpty(voices);
            Assert.All(voices, voice => Assert.Equal(language, voice.Language));
            Assert.Contains(VoiceCatalog.Default(language), voices);
        }
    }

    [Fact]
    public void Voice_ids_are_globally_unique_and_not_empty()
    {
        var ids = VoiceCatalog.Languages.SelectMany(VoiceCatalog.For).Select(v => v.Id).ToArray();
        Assert.All(ids, id => Assert.False(string.IsNullOrWhiteSpace(id)));
        Assert.Equal(ids.Length, ids.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void Finding_an_unknown_id_returns_null()
        => Assert.Null(VoiceCatalog.Find("unknown-voice-id"));

    [Fact]
    public void Catalog_covers_the_snapshot_and_lists_every_voices_language()
    {
        using var stream = typeof(VoiceCatalog).Assembly.GetManifestResourceStream("Reader.Core.Voices.piper-voices.json")!;
        using var snapshot = System.Text.Json.JsonDocument.Parse(stream);
        Assert.True(VoiceCatalog.Languages.Count > 20);
        Assert.Equal(VoiceCatalog.Languages.Count, VoiceCatalog.Languages.Select(l => l.Code).Distinct().Count());
        foreach (var entry in snapshot.RootElement.EnumerateArray())
        {
            var voice = Assert.IsType<ReaderVoice>(VoiceCatalog.Find(entry.GetProperty("key").GetString()!));
            Assert.Contains(voice.Language, VoiceCatalog.Languages);
            Assert.Equal(entry.GetProperty("languageFamily").GetString(), voice.Language.Code);
        }
        Assert.Equal(snapshot.RootElement.GetArrayLength(), VoiceCatalog.Languages.Sum(l => VoiceCatalog.For(l).Count));
        Assert.True(VoiceCatalog.For(ReaderLanguage.Swedish).Count > 1);
        Assert.Contains(VoiceCatalog.For(ReaderLanguage.Swedish), v => v.Id == "sv_SE-lisa-medium");
        Assert.Equal("en_US-ryan-medium", VoiceCatalog.Default(ReaderLanguage.English).Id);
        Assert.Equal("sv_SE-nst-medium", VoiceCatalog.Default(ReaderLanguage.Swedish).Id);
        foreach (var language in VoiceCatalog.Languages.Where(l => l.Code is not ("en" or "sv")))
        {
            var voices = VoiceCatalog.For(language);
            Assert.Equal(voices.FirstOrDefault(v => v.Id.EndsWith("-medium", StringComparison.Ordinal)) ?? voices[0], VoiceCatalog.Default(language));
        }
    }

    [Fact]
    public async Task Third_language_uses_its_default_and_remembers_a_changed_voice()
    {
        await using var session = new ReadingSession(new FakeSynthesizer(), new FakePlayer(), new WordTimingEstimator());
        await session.LoadDocumentAsync(ReaderDocument.FromPages([["The first sentence."]]));
        var german = VoiceCatalog.FindLanguage("de")!;
        await session.SetLanguageAsync(german);
        Assert.Equal(german, session.Language);
        Assert.Equal(VoiceCatalog.Default(german), session.Voice);
        var changed = VoiceCatalog.For(german).First(v => v != session.Voice);
        await session.SetVoiceAsync(changed);
        await session.SetLanguageAsync(ReaderLanguage.English);
        await session.SetLanguageAsync(german);
        Assert.Equal(changed, session.Voice);
    }

    [Theory]
    [InlineData(3, 3)]
    [InlineData(4, 3)]
    [InlineData(0.1, 0.5)]
    public async Task Rate_clamps_to_the_supported_range(double requested, double expected)
    {
        await using var session = new ReadingSession(new FakeSynthesizer(), new FakePlayer(), new WordTimingEstimator());
        await session.SetRateAsync(requested);
        Assert.Equal(expected, session.Rate);
    }

    [Fact]
    public async Task Language_selection_does_not_download_and_voice_selection_downloads_once_without_playing()
    {
        var synth = new FakeSynthesizer { GateVoices = true };
        var player = new FakePlayer();
        await using var session = new ReadingSession(synth, player, new WordTimingEstimator());
        await session.LoadDocumentAsync(ReaderDocument.FromPages([["A sentence to read."]]));
        var dutch = VoiceCatalog.FindLanguage("nl")!;
        await session.SetLanguageAsync(dutch);
        Assert.Empty(synth.VoiceRequests);
        Assert.Equal(PlaybackState.Idle, session.State);

        var voice = VoiceCatalog.Find("nl_BE-nathalie-x_low")!;
        Assert.NotEqual(session.Voice, voice);
        var switching = session.SetVoiceAsync(voice);
        Assert.Equal(voice, Assert.Single(synth.VoiceRequests));
        Assert.Equal(PlaybackState.LoadingVoice, session.State);
        Assert.False(player.IsPlaying);
        synth.CompleteVoice(voice);
        await switching;

        Assert.Equal(voice, Assert.Single(synth.VoiceRequests));
        Assert.Equal(PlaybackState.Idle, session.State);
        Assert.False(player.IsPlaying);
        Assert.Empty(synth.Requests);
        Assert.Null(session.ErrorMessage);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Voice_change_keeps_a_selected_sentence_while_stopped_or_paused(bool paused)
    {
        var synth = new FakeSynthesizer();
        var player = new FakePlayer();
        await using var session = new ReadingSession(synth, player, new WordTimingEstimator());
        await session.LoadDocumentAsync(ReaderDocument.FromPages([["The first sentence. The second sentence. The third sentence."]]));
        if (paused)
        {
            await session.StartFromAsync(1);
            player.RaiseTime(0.75);
            await session.PauseAsync();
        }
        else
        {
            await session.NextAsync();
        }

        var voice = VoiceCatalog.For(ReaderLanguage.English)[1];
        await session.SetVoiceAsync(voice);

        Assert.Equal(PlaybackState.Idle, session.State);
        Assert.Equal(1, session.SentenceIndex);
        Assert.Equal(1, session.HighlightedSentenceIndex);
        Assert.Equal(-1, session.HighlightedWordIndex);
        Assert.Equal(0, session.CurrentTime);
        Assert.False(player.IsPlaying);

        await session.PlayAsync();

        Assert.Equal(PlaybackState.Playing, session.State);
        Assert.Equal(1, session.SentenceIndex);
        Assert.Equal(voice, synth.Clip(session.Document.Sentences[1].Text).Voice);
        Assert.True(player.IsPlaying);
    }
}
