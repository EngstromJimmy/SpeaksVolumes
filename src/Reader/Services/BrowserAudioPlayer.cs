using Microsoft.JSInterop;
using Reader.Core.Playback;

namespace Reader.Services;

/// <summary>
/// <see cref="IAudioPlayer"/> on one HTMLAudioElement through <c>wwwroot/js/audioPlayer.js</c>.
/// Events of a clip that has been replaced are ignored by comparing load ids.
/// </summary>
public sealed class BrowserAudioPlayer(IJSRuntime jsRuntime) : IAudioPlayer, IAsyncDisposable
{
    private IJSObjectReference? _module;
    private IJSObjectReference? _player;
    private DotNetObjectReference<BrowserAudioPlayer>? _selfReference;
    private int _loadId;

    /// <inheritdoc />
    public event Action<double>? TimeUpdated;

    /// <inheritdoc />
    public event Action? Ended;

    /// <inheritdoc />
    public async Task<double> LoadAsync(string url, double rate, CancellationToken cancellationToken)
    {
        var loadId = ++_loadId;
        try
        {
            var player = await GetPlayerAsync();
            return await player.InvokeAsync<double>("load", cancellationToken, url, rate, loadId);
        }
        catch (JSException ex)
        {
            throw new InvalidOperationException($"The audio clip could not be loaded: {ex.Message}", ex);
        }
    }

    /// <inheritdoc />
    public Task PlayAsync() => InvokeAsync("play");

    /// <inheritdoc />
    public Task PauseAsync() => InvokeAsync("pause");

    /// <inheritdoc />
    public Task ResumeAsync() => InvokeAsync("resume");

    /// <inheritdoc />
    public Task StopAsync()
    {
        _loadId++;
        return _player is null ? Task.CompletedTask : InvokeAsync("stop");
    }

    /// <inheritdoc />
    public Task SetRateAsync(double rate) => _player is null ? Task.CompletedTask : InvokeAsync("setRate", rate);

    /// <summary>Called by audioPlayer.js while playing.</summary>
    [JSInvokable]
    public void OnTimeUpdate(int loadId, double currentTime)
    {
        if (loadId == _loadId)
        {
            TimeUpdated?.Invoke(currentTime);
        }
    }

    /// <summary>Called by audioPlayer.js when the clip has played to its end.</summary>
    [JSInvokable]
    public void OnEnded(int loadId)
    {
        if (loadId == _loadId)
        {
            Ended?.Invoke();
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        try
        {
            if (_player is not null)
            {
                await _player.InvokeVoidAsync("dispose");
                await _player.DisposeAsync();
            }

            if (_module is not null)
            {
                await _module.DisposeAsync();
            }
        }
        catch (JSDisconnectedException)
        {
        }
        catch (JSException)
        {
        }

        _selfReference?.Dispose();
    }

    private async Task InvokeAsync(string method, params object?[] args)
    {
        try
        {
            var player = await GetPlayerAsync();
            await player.InvokeVoidAsync(method, args);
        }
        catch (JSException ex)
        {
            throw new InvalidOperationException($"Audio playback failed: {ex.Message}", ex);
        }
    }

    private async Task<IJSObjectReference> GetPlayerAsync()
    {
        if (_player is not null)
        {
            return _player;
        }

        try
        {
            _module ??= await jsRuntime.InvokeAsync<IJSObjectReference>("import", "./js/audioPlayer.js");
            _selfReference ??= DotNetObjectReference.Create(this);
            _player = await _module.InvokeAsync<IJSObjectReference>("createPlayer", _selfReference);
            return _player;
        }
        catch (JSException ex)
        {
            throw new InvalidOperationException($"The audio player could not start: {ex.Message}", ex);
        }
    }
}
