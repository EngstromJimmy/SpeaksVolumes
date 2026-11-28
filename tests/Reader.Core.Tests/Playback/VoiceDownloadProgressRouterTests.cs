using Reader.Core.Playback;

namespace Reader.Core.Tests.Playback;

public class VoiceDownloadProgressRouterTests
{
    private const string Ryan = "en_US-ryan-medium";
    private const string Lessac = "en_US-lessac-medium";
    private const string Base = "https://huggingface.co/diffusionstudio/piper-voices/resolve/main/en/en_US/";

    private static readonly string RyanUrl = $"{Base}ryan/medium/{Ryan}.onnx";
    private static readonly string LessacUrl = $"{Base}lessac/medium/{Lessac}.onnx";

    private readonly VoiceDownloadProgressRouter _router = new();

    private sealed class Listener : IProgress<VoiceDownloadProgress>
    {
        public List<VoiceDownloadProgress> Reports { get; } = [];

        public void Report(VoiceDownloadProgress value) => Reports.Add(value);
    }

    [Fact]
    public void Progress_of_the_voice_file_reaches_its_listener()
    {
        var listener = new Listener();
        _router.Begin(Ryan, listener);

        _router.Report(Ryan, RyanUrl, 10, 100);
        _router.Report(Ryan, RyanUrl, 40, 100);

        Assert.Equal([new VoiceDownloadProgress(10, 100), new VoiceDownloadProgress(40, 100)], listener.Reports);
    }

    [Theory]
    [InlineData("https://example.test/en_US-lessac-medium.onnx")]
    [InlineData("https://example.test/en_US-ryan-high.onnx")]
    [InlineData("https://example.test/en_US-ryan-medium/other.onnx")]
    [InlineData("")]
    [InlineData(null)]
    public void Progress_of_another_file_is_ignored(string? url)
    {
        var listener = new Listener();
        _router.Begin(Ryan, listener);

        _router.Report(Ryan, url, 10, 100);

        Assert.Empty(listener.Reports);
    }

    [Fact]
    public void Overlapping_downloads_keep_their_own_progress()
    {
        var ryan = new Listener();
        var lessac = new Listener();
        _router.Begin(Ryan, ryan);
        _router.Begin(Lessac, lessac);

        // Blazm.Piper's shared progress value is polled by both downloads.
        _router.Report(Ryan, LessacUrl, 5, 200);
        _router.Report(Lessac, LessacUrl, 5, 200);
        _router.Report(Ryan, RyanUrl, 30, 100);
        _router.Report(Lessac, RyanUrl, 30, 100);

        Assert.Equal([new VoiceDownloadProgress(30, 100)], ryan.Reports);
        Assert.Equal([new VoiceDownloadProgress(5, 200)], lessac.Reports);
    }

    [Fact]
    public void Joining_a_running_download_replaces_the_listener_and_reports_the_last_progress_at_once()
    {
        var first = new Listener();
        var second = new Listener();
        _router.Begin(Ryan, first);
        _router.Report(Ryan, RyanUrl, 30, 100);
        _router.Report(Ryan, LessacUrl, 90, 100);

        _router.Attach(Ryan, second);
        _router.Report(Ryan, RyanUrl, 60, 100);

        Assert.Equal([new VoiceDownloadProgress(30, 100)], first.Reports);
        Assert.Equal([new VoiceDownloadProgress(30, 100), new VoiceDownloadProgress(60, 100)], second.Reports);
    }

    [Fact]
    public void Joining_before_any_progress_reports_nothing_yet()
    {
        var first = new Listener();
        var second = new Listener();
        _router.Begin(Ryan, first);

        _router.Attach(Ryan, second);

        Assert.Empty(second.Reports);
    }

    [Fact]
    public void A_new_download_forgets_the_old_progress()
    {
        _router.Begin(Ryan, new Listener());
        _router.Report(Ryan, RyanUrl, 30, 100);
        var retry = new Listener();

        _router.Begin(Ryan, retry);
        _router.Attach(Ryan, retry);

        Assert.Empty(retry.Reports);
    }

    [Fact]
    public void Progress_for_a_voice_without_a_download_is_ignored()
    {
        _router.Report(Ryan, RyanUrl, 30, 100);

        var listener = new Listener();
        _router.Attach(Ryan, listener);

        Assert.Empty(listener.Reports);
    }
}
