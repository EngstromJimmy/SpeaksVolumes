using System.Diagnostics;
using System.Net.Sockets;
using System.Text;
using Microsoft.Playwright;

namespace Reader.BrowserTests;

public sealed class BrowserFactAttribute : FactAttribute
{
    public BrowserFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("READER_BROWSER_TESTS") != "1")
            Skip = "Set READER_BROWSER_TESTS=1 to run Edge and download the voice models.";
    }
}

public sealed class BrowserTheoryAttribute : TheoryAttribute
{
    public BrowserTheoryAttribute()
    {
        if (Environment.GetEnvironmentVariable("READER_BROWSER_TESTS") != "1")
            Skip = "Set READER_BROWSER_TESTS=1 to run Edge and download the voice models.";
    }
}

public sealed class ReaderFixture : IAsyncLifetime
{
    private const string LocalUrl = "http://127.0.0.1:5289/";
    private Process? _app;
    private IPlaywright? _playwright;
    private Func<IRoute, Task>? _servePublishedApp;
    private readonly StringBuilder _serverLog = new();
    public IBrowserContext Context { get; private set; } = null!;
    public string BaseUrl { get; private set; } = LocalUrl;
    public string Transport { get; private set; } = "loopback";
    public string Root { get; } = FindRoot();
    public string Asset(string name) => Path.Combine(Root, "tests", "assets", name);
    private void Diagnostic(string message)
    {
        var directory = Path.Combine(Root, "tests", "Reader.BrowserTests", "TestResults");
        Directory.CreateDirectory(directory);
        File.AppendAllText(Path.Combine(directory, "fixture.log"), $"{DateTimeOffset.Now:o} {message}{Environment.NewLine}");
    }

    private static string FindRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
            if (File.Exists(Path.Combine(directory.FullName, "Reader.slnx"))) return directory.FullName;
        throw new DirectoryNotFoundException("Reader.slnx not found above test output.");
    }

    public async Task InitializeAsync()
    {
        if (Environment.GetEnvironmentVariable("READER_BROWSER_TESTS") != "1") return;
        try
        {
            Diagnostic("Starting fixture");
            // Fail rather than attach to an unrelated process already using the fixed port.
            var probe = new TcpListener(System.Net.IPAddress.Loopback, 5289);
            probe.Start();
            probe.Stop();
            _app = Start("run", "--project", "src/Reader", "--no-launch-profile", "--no-build", "--", "--urls", LocalUrl);
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(2) };
            var ready = false;
            for (var i = 0; i < 120; i++)
            {
                if (_app.HasExited) throw new InvalidOperationException($"App exited: {_serverLog}");
                try { ready = (await http.GetAsync(LocalUrl)).IsSuccessStatusCode; }
                catch (HttpRequestException) { }
                catch (TaskCanceledException) { }
                if (ready) break;
                await Task.Delay(500);
            }
            if (!ready) throw new TimeoutException($"App did not become ready: {_serverLog}");
            Diagnostic("App ready");
            _playwright = await Playwright.CreateAsync();
            Context = await _playwright.Chromium.LaunchPersistentContextAsync(
                Path.Combine(Path.GetTempPath(), "Reader.BrowserTests", "edge-profile"),
                new() { Channel = "msedge", Headless = true, Args = ["--autoplay-policy=no-user-gesture-required"], ServiceWorkers = ServiceWorkerPolicy.Block });
            Context.SetDefaultTimeout(30_000);
            var page = await Context.NewPageAsync();
            try { await page.GotoAsync(LocalUrl, new() { Timeout = 15_000 }); }
            catch (PlaywrightException ex) when (ex.Message.Contains("ERR_CONNECTION_REFUSED"))
            {
                Diagnostic("Loopback refused; publishing");
                // Host policy blocks Edge loopback. Serve this run's fresh publish at a secure
                // fake origin; WebAssembly requires crypto.subtle, so HTTP is insufficient.
                var publish = Path.Combine(Path.GetTempPath(), "Reader.BrowserTests", "publish");
                // Avoid persistent build servers holding redirected output pipes open after
                // publish exits; Process.WaitForExitAsync also waits for those pipes to close.
                using var process = Start("publish", "src/Reader", "--disable-build-servers", "-c", "Release", "-o", publish);
                using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(5));
                try { await process.WaitForExitAsync(deadline.Token); }
                catch
                {
                    if (!process.HasExited) process.Kill(entireProcessTree: true);
                    await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
                    throw;
                }
                Diagnostic($"Publish exited {process.ExitCode}");
                if (process.ExitCode != 0) throw new InvalidOperationException($"Publish failed: {_serverLog}");
                var webroot = Path.GetFullPath(Path.Combine(publish, "wwwroot"));
                _servePublishedApp = async route =>
                {
                    var relative = Uri.UnescapeDataString(new Uri(route.Request.Url).AbsolutePath).TrimStart('/');
                    var file = Path.GetFullPath(Path.Combine(webroot, relative));
                    if (!file.Equals(webroot, StringComparison.OrdinalIgnoreCase) && !file.StartsWith(webroot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                    { await route.AbortAsync(); return; }
                    if (!File.Exists(file)) file = Path.Combine(webroot, "index.html");
                    var type = Path.GetExtension(file) switch
                    {
                        ".html" => "text/html", ".js" or ".mjs" => "text/javascript",
                        ".wasm" => "application/wasm", ".json" => "application/json", ".css" => "text/css",
                        ".svg" => "image/svg+xml", ".png" => "image/png", _ => "application/octet-stream"
                    };
                    await route.FulfillAsync(new() { Status = 200, ContentType = type, BodyBytes = await File.ReadAllBytesAsync(file) });
                };
                await Context.RouteAsync("https://reader.test/**", _servePublishedApp);
                BaseUrl = "https://reader.test/";
                Transport = "fresh Release publish routed at https://reader.test (Edge loopback refused)";
                Diagnostic("Route installed");
            }
            await page.CloseAsync();
            Diagnostic("Probe closed");
            await Context.AddInitScriptAsync("""
                window.__progressSeen = false;
                new MutationObserver(() => {
                  if (document.querySelector('[data-testid=download-progress]')) window.__progressSeen = true;
                }).observe(document, {subtree:true, childList:true});
                const originalPlay = HTMLMediaElement.prototype.play;
                HTMLMediaElement.prototype.play = function() {
                  window.__audio = this;
                  return originalPlay.call(this);
                };
                """);
            Diagnostic("Fixture initialized");
        }
        catch { await DisposeAsync(); throw; }
    }

    public Task<IBrowser> LaunchFreshBrowserAsync()
        => _playwright!.Chromium.LaunchAsync(new()
        {
            Channel = "msedge", Headless = true,
            Args = ["--autoplay-policy=no-user-gesture-required"]
        });

    public async Task ConfigureFreshContextAsync(IBrowserContext context)
    {
        if (_servePublishedApp is not null)
            await context.RouteAsync("https://reader.test/**", _servePublishedApp);
        context.SetDefaultTimeout(30_000);
    }

    private Process Start(params string[] arguments)
    {
        var info = new ProcessStartInfo("dotnet") { WorkingDirectory = Root, UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in arguments) info.ArgumentList.Add(argument);
        var process = Process.Start(info)!;
        process.OutputDataReceived += (_, e) => { lock (_serverLog) _serverLog.AppendLine(e.Data); };
        process.ErrorDataReceived += (_, e) => { lock (_serverLog) _serverLog.AppendLine(e.Data); };
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        return process;
    }

    public async Task DisposeAsync()
    {
        try { if (Context is not null) await Context.CloseAsync(); }
        finally
        {
            _playwright?.Dispose();
            if (_app is not null)
            {
                if (!_app.HasExited) _app.Kill(entireProcessTree: true);
                await _app.WaitForExitAsync();
                _app.Dispose();
                _app = null;
            }
        }
    }
}
