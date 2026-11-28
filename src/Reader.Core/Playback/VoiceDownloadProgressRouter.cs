namespace Reader.Core.Playback;

/// <summary>
/// Routes voice download progress to the current listener of each voice. Downloads may overlap and
/// Blazm.Piper reports them through one shared value, so a report is accepted for a voice only when
/// the downloaded file is that voice's model. A caller that joins a running download replaces the
/// listener and gets the last accepted progress at once.
/// </summary>
public sealed class VoiceDownloadProgressRouter
{
    private readonly Dictionary<string, Route> _routes = new(StringComparer.Ordinal);

    /// <summary>Starts routing for a new download of a voice: the listener is set and old progress is forgotten.</summary>
    public void Begin(string voiceId, IProgress<VoiceDownloadProgress>? listener)
        => _routes[voiceId] = new Route { Listener = listener };

    /// <summary>Makes <paramref name="listener"/> the only listener of a running download and reports its last progress to it.</summary>
    public void Attach(string voiceId, IProgress<VoiceDownloadProgress>? listener)
    {
        if (!_routes.TryGetValue(voiceId, out var route))
        {
            Begin(voiceId, listener);
            return;
        }

        route.Listener = listener;
        if (route.Last is { } last)
        {
            listener?.Report(last);
        }
    }

    /// <summary>
    /// Reports progress of a file download; it is accepted for <paramref name="voiceId"/> only when the
    /// file name in <paramref name="url"/> is that voice's model (e.g. <c>.../en_US-ryan-medium.onnx</c>).
    /// </summary>
    public void Report(string voiceId, string? url, long loaded, long total)
    {
        if (!_routes.TryGetValue(voiceId, out var route) || !IsFileOf(voiceId, url))
        {
            return;
        }

        var progress = new VoiceDownloadProgress(loaded, total);
        route.Last = progress;
        route.Listener?.Report(progress);
    }

    private static bool IsFileOf(string voiceId, string? url)
    {
        if (string.IsNullOrEmpty(url))
        {
            return false;
        }

        var path = url.Split('?', '#')[0];
        var fileName = path[(path.LastIndexOf('/') + 1)..];
        return fileName.StartsWith(voiceId + ".", StringComparison.Ordinal);
    }

    private sealed class Route
    {
        public IProgress<VoiceDownloadProgress>? Listener { get; set; }

        public VoiceDownloadProgress? Last { get; set; }
    }
}
