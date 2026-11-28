using System.Text.RegularExpressions;
using Microsoft.Playwright;
using Xunit.Abstractions;
using static Microsoft.Playwright.Assertions;

namespace Reader.BrowserTests;

public sealed class ReaderBrowserTests(ReaderFixture fixture, ITestOutputHelper output) : IClassFixture<ReaderFixture>
{
    private static string Normalize(string text) => Regex.Replace(text, @"\s+", " ").Trim();
    private static ILocator Id(IPage page, string id) => page.GetByTestId(id);
    private static async Task State(IPage page, string state, float timeout = 300_000)
        => await Expect(Id(page, "status")).ToHaveAttributeAsync("data-state", state, new() { Timeout = timeout });
    private static async Task Until(IPage page, string expression, object? argument = null, float timeout = 30_000)
        => await page.WaitForFunctionAsync(expression, argument, new() { Timeout = timeout });

    private async Task<IPage> Open(List<string> errors)
    {
        output.WriteLine($"Transport: {fixture.Transport}; persistent profile: {Path.Combine(Path.GetTempPath(), "Reader.BrowserTests", "edge-profile")}");
        var page = await fixture.Context.NewPageAsync();
        page.Console += (_, message) => { if (message.Type == "error") errors.Add(message.Text); };
        page.PageError += (_, error) => errors.Add(error);
        await page.GotoAsync(fixture.BaseUrl);
        await Id(page, "file-input").WaitForAsync(new() { State = WaitForSelectorState.Attached });
        return page;
    }

    private async Task Load(IPage page, string document)
    {
        await Id(page, "file-input").SetInputFilesAsync(fixture.Asset(document + ".pdf"));
        await Expect(Id(page, "detected-language")).ToHaveTextAsync(document == "english" ? "English" : "Swedish");
        await Expect(Id(page, "reading-view")).ToBeVisibleAsync();
    }

    private async Task CheckText(IPage page, string document)
    {
        var expected = File.ReadAllLines(fixture.Asset(document + ".txt")).Where(l => !string.IsNullOrWhiteSpace(l)).Select(Normalize).ToArray();
        var actual = (await Id(page, "reading-view").Locator("p").AllTextContentsAsync()).Select(Normalize).ToArray();
        Assert.Equal(expected, actual); // Exact comparison also rejects extra headers, footers and page numbers.
        if (document == "swedish") Assert.Contains("Åsa, Örjan och Ärlige Älg-Åke gick över ån", string.Join(' ', actual));
        output.WriteLine($"PASS {document}: all {actual.Length} paragraphs match the UTF-8 expected text exactly.");
    }

    [BrowserTheory]
    [InlineData("english", "en", "sv", "en_US-ryan-medium")]
    [InlineData("swedish", "sv", "en", "sv_SE-nst-medium")]
    public async Task Pdf_read_aloud_workflow(string document, string language, string otherLanguage, string voice)
    {
        var errors = new List<string>();
        var page = await Open(errors);
        try
        {
            await Load(page, document);
            await CheckText(page, document);
            await Expect(Id(page, "language-" + language)).ToHaveAttributeAsync("aria-pressed", "true");
            await Id(page, "language-" + otherLanguage).ClickAsync();
            await Expect(Id(page, "language-" + otherLanguage)).ToHaveAttributeAsync("aria-pressed", "true");
            await Expect(Id(page, "reading-view")).ToHaveAttributeAsync("lang", otherLanguage);
            await Expect(Id(page, "detected-language")).ToHaveTextAsync(document == "english" ? "English" : "Swedish");
            await Id(page, "language-" + language).ClickAsync();
            output.WriteLine("PASS detected language and manual override.");

            var cached = await page.EvaluateAsync<bool>("""
                async voice => {
                  try {
                    const directory = await (await navigator.storage.getDirectory()).getDirectoryHandle('piper');
                    for (const suffix of ['.onnx', '.onnx.json'])
                      if (!(await (await directory.getFileHandle(voice + suffix)).getFile()).size) return false;
                    return true;
                  } catch { return false; }
                }
                """, voice);
            await page.EvaluateAsync("window.__progressSeen = false");
            await Id(page, "play").ClickAsync();
            await State(page, "playing");
            if (!cached)
            {
                Assert.True(await page.EvaluateAsync<bool>("window.__progressSeen"), "An uncached voice must display download progress.");
                output.WriteLine("PASS uncached voice displayed download progress.");
            }
            else output.WriteLine("NOT APPLICABLE download-progress assertion: model already cached.");

            // Capture and decode the real blob before it can be revoked on sentence advance.
            var peak = await page.EvaluateAsync<double>("""
                async () => {
                  const response = await fetch(window.__audio.src);
                  const bytes = await response.arrayBuffer();
                  const context = new AudioContext();
                  try {
                    const audio = await context.decodeAudioData(bytes);
                    let peak = 0;
                    for (let channel = 0; channel < audio.numberOfChannels; channel++)
                      for (const sample of audio.getChannelData(channel)) peak = Math.max(peak, Math.abs(sample));
                    return peak;
                  } finally { await context.close(); }
                }
                """);
            Assert.True(peak > 0.0001, $"Decoded WAV peak was {peak}; expected audible samples.");
            await Until(page, "() => window.__audio && !window.__audio.paused && window.__audio.currentTime > 0.1");
            var audioStart = await page.EvaluateAsync<double>("window.__audio.currentTime");
            await Until(page, "time => !window.__audio.paused && window.__audio.currentTime > time", audioStart);
            output.WriteLine($"PASS real audio playing, time advancing, non-silent decoded WAV (peak {peak:0.0000}).");

            var wordStart = await Id(page, "status").GetAttributeAsync("data-word-index");
            var sentenceStart = await Id(page, "status").GetAttributeAsync("data-sentence-index");
            await Until(page, "old => { const s=document.querySelector('[data-testid=status]'); return s.dataset.sentenceIndex===old.sentence && +s.dataset.wordIndex > +old.word; }", new { sentence = sentenceStart, word = wordStart });
            await Expect(page.Locator(".current-sentence .current-word")).ToHaveCountAsync(1);
            await Until(page, "old => +document.querySelector('.current-sentence')?.dataset.sentenceIndex > +old", sentenceStart, 60_000);
            output.WriteLine("PASS word highlight moves within a sentence and sentence highlight advances naturally.");

            // Restart a long sentence, then pause early so the resume assertion cannot cross its end.
            await Id(page, "sentence").Nth(0).ClickAsync();
            await State(page, "playing");
            await Until(page, "() => window.__audio.currentTime > 0.15");
            await Id(page, "pause").ClickAsync();
            await State(page, "paused");
            var paused = await page.EvaluateAsync<double>("window.__audio.currentTime");
            var pausedSentence = await Id(page, "status").GetAttributeAsync("data-sentence-index");
            Assert.True(await page.EvaluateAsync<bool>("window.__audio.paused"));
            await Task.Delay(400);
            Assert.InRange(await page.EvaluateAsync<double>("window.__audio.currentTime"), paused - 0.01, paused + 0.01);
            await Expect(Id(page, "pause")).ToHaveTextAsync("Resume");
            await Id(page, "pause").ClickAsync();
            await State(page, "playing");
            await Until(page, "time => !window.__audio.paused && window.__audio.currentTime > time", paused);
            Assert.Equal(pausedSentence, await Id(page, "status").GetAttributeAsync("data-sentence-index"));
            output.WriteLine($"PASS pause freezes time and resume continues in sentence {pausedSentence} from {paused:0.000}s.");

            await Id(page, "speed").FillAsync("1.5");
            await Expect(Id(page, "speed-value")).ToHaveTextAsync("1.5×");
            await Until(page, "() => window.__audio.playbackRate === 1.5");
            await Expect(Id(page, "status")).ToHaveAttributeAsync("data-rate", "1.5");
            output.WriteLine("PASS speed shown and applied immediately to real audio.");

            await Id(page, "pause").ClickAsync();
            await State(page, "paused");
            var before = int.Parse((await Id(page, "status").GetAttributeAsync("data-sentence-index"))!);
            await Id(page, "next").ClickAsync();
            await Expect(Id(page, "status")).ToHaveAttributeAsync("data-sentence-index", (before + 1).ToString());
            await Id(page, "prev").ClickAsync();
            await Expect(Id(page, "status")).ToHaveAttributeAsync("data-sentence-index", before.ToString());
            await Id(page, "sentence").Nth(10).ClickAsync();
            await State(page, "playing");
            await Expect(page.Locator(".current-sentence")).ToHaveAttributeAsync("data-sentence-index", "10");
            Assert.False(await page.EvaluateAsync<bool>("window.__audio.paused"));
            output.WriteLine("PASS next/previous move exactly one sentence; clicking starts sentence 10.");

            await Id(page, "stop").ClickAsync();
            await Expect(Id(page, "status")).ToHaveTextAsync("Stopped");
            await Expect(page.Locator(".current-sentence, .current-word")).ToHaveCountAsync(0);
            Assert.True(await page.EvaluateAsync<bool>("window.__audio.paused"));
            await Expect(Id(page, "status")).ToHaveAttributeAsync("data-current-time", "0");
            await Id(page, "play").ClickAsync();
            await State(page, "playing");
            await Expect(page.Locator(".current-sentence")).ToHaveAttributeAsync("data-sentence-index", "0");
            output.WriteLine("PASS stop pauses audio, clears highlights, resets time, and next Play starts at sentence 0.");

            // Replace the document during actual playback, not merely from a stopped state.
            await Load(page, document == "english" ? "swedish" : "english");
            await Expect(Id(page, "status")).ToHaveTextAsync("Stopped");
            Assert.True(await page.EvaluateAsync<bool>("window.__audio.paused"));
            await Expect(page.Locator(".current-sentence, .current-word")).ToHaveCountAsync(0);
            output.WriteLine("PASS opening a second PDF stops playback.");
            Assert.Empty(errors);
            output.WriteLine("PASS no browser console errors or page errors.");
        }
        finally
        {
            foreach (var error in errors) output.WriteLine("BROWSER ERROR: " + error);
            await page.CloseAsync();
        }
    }

    [BrowserFact]
    public async Task Image_only_pdf_shows_the_exact_message()
    {
        var errors = new List<string>();
        var page = await Open(errors);
        try
        {
            await Id(page, "file-input").SetInputFilesAsync(fixture.Asset("image-only.pdf"));
            await Expect(Id(page, "no-text-message")).ToHaveTextAsync("No readable text in this PDF");
            await Expect(Id(page, "reading-view")).ToHaveCountAsync(0);
            await Expect(Id(page, "play")).ToBeDisabledAsync();
            Assert.Empty(errors);
        }
        finally { await page.CloseAsync(); }
    }

    [BrowserFact]
    public async Task Pdf_drag_and_drop_opens_the_document()
    {
        var errors = new List<string>();
        var page = await Open(errors);
        try
        {
            var transfer = await page.EvaluateHandleAsync("""
                base64 => {
                  const transfer = new DataTransfer();
                  transfer.items.add(new File([Uint8Array.from(atob(base64), c=>c.charCodeAt(0))], 'english.pdf', {type:'application/pdf'}));
                  return transfer;
                }
                """, Convert.ToBase64String(await File.ReadAllBytesAsync(fixture.Asset("english.pdf"))));
            await Id(page, "drop-zone").DispatchEventAsync("dragenter", new { dataTransfer = transfer });
            await Expect(Id(page, "drop-zone")).ToHaveClassAsync(new Regex(@"\bdragging\b"));
            await Id(page, "drop-zone").DispatchEventAsync("drop", new { dataTransfer = transfer });
            await Expect(Id(page, "reading-view")).ToBeVisibleAsync();
            await CheckText(page, "english");
            await Expect(Id(page, "drop-zone")).Not.ToHaveClassAsync(new Regex(@"\bdragging\b"));
            Assert.Empty(errors);
            await transfer.DisposeAsync();
        }
        finally { await page.CloseAsync(); }
    }

    [BrowserFact]
    public async Task Stop_exposes_idle_without_a_highlight()
    {
        var errors = new List<string>();
        var page = await Open(errors);
        try
        {
            await Load(page, "english");
            await Id(page, "play").ClickAsync();
            await State(page, "playing");
            await Id(page, "stop").ClickAsync();
            await State(page, "idle");
            await Expect(Id(page, "status")).ToHaveAttributeAsync("data-sentence-index", "-1");
            await Expect(Id(page, "status")).ToHaveTextAsync("Stopped");
            await Expect(page.Locator(".current-sentence")).ToHaveCountAsync(0);
            Assert.Empty(errors);
        }
        finally { await page.CloseAsync(); }
    }

    [BrowserTheory]
    [InlineData("english", "swedish", false)]
    [InlineData("swedish", "english", false)]
    [InlineData("english", "swedish", true)]
    [InlineData("swedish", "english", true)]
    public async Task Overlapping_opens_keep_the_last_document(string first, string last, bool delayFirstResult)
    {
        var errors = new List<string>();
        var page = await Open(errors);
        try
        {
            if (delayFirstResult)
            {
                // Keep real PDF.js extraction, but gate the first result so it finishes after
                // the second open. Consume the first stream before InputFile replaces its files.
                var source = await File.ReadAllTextAsync(Path.Combine(fixture.Root, "src", "Reader", "wwwroot", "js", "pdfText.js"));
                source = source.Replace("export async function extractLines(source)", "async function extractLinesActual(source)", StringComparison.Ordinal);
                source += """

                    let extractionCount = 0;
                    export async function extractLines(source) {
                      const index = ++extractionCount;
                      const result = await extractLinesActual(source);
                      if (index === 1) {
                        await new Promise(resolve => { window.__releaseFirstPdf = resolve; });
                        window.__firstPdfReleased = true;
                      }
                      return result;
                    }
                    """;
                await page.RouteAsync("**/js/pdfText.js", route => route.FulfillAsync(new() { ContentType = "text/javascript", Body = source }));
            }

            await Id(page, "file-input").SetInputFilesAsync(fixture.Asset(first + ".pdf"));
            if (delayFirstResult)
                await Until(page, "() => typeof window.__releaseFirstPdf === 'function'");
            // No wait for the first open to finish before selecting the next file.
            await Id(page, "file-input").SetInputFilesAsync(fixture.Asset(last + ".pdf"));
            await Expect(Id(page, "detected-language")).ToHaveTextAsync(last == "english" ? "English" : "Swedish");
            await State(page, "idle");
            await CheckText(page, last);
            if (delayFirstResult)
            {
                await page.EvaluateAsync("window.__releaseFirstPdf()");
                await Until(page, "() => window.__firstPdfReleased === true");
            }
            // Observe beyond the first extraction's completion, catching late stale overwrites.
            await Task.Delay(1000);
            await CheckText(page, last);
            await Expect(Id(page, "detected-language")).ToHaveTextAsync(last == "english" ? "English" : "Swedish");
            await State(page, "idle");
            await Expect(Id(page, "error-message")).ToHaveCountAsync(0);
            Assert.Empty(errors);
            output.WriteLine($"PASS {first} then {last}; delayed first result: {delayFirstResult}; latest document remains visible and extraction ends.");
        }
        finally { await page.CloseAsync(); }
    }

    private async Task CheckStateAgreesWithAudio(IPage page)
    {
        var observation = await page.EvaluateAsync<string>("""
            async () => {
              const samples = [];
              for (let i = 0; i <= 10; i++) {
                const status = document.querySelector('[data-testid=status]');
                samples.push({state:status.dataset.state, time:+status.dataset.currentTime,
                  audioTime:window.__audio.currentTime, paused:window.__audio.paused});
                if (i < 10) await new Promise(resolve => setTimeout(resolve, 100));
              }
              const first = samples[0], last = samples.at(-1);
              if (!samples.every(s => s.state === first.state)) throw new Error(JSON.stringify(samples));
              if (first.state === 'idle' || first.state === 'paused') {
                if (!samples.every(s => s.paused && Math.abs(s.time-first.time)<0.02 && Math.abs(s.audioTime-first.audioTime)<0.02))
                  throw new Error('Stopped/paused state has advancing audio: '+JSON.stringify(samples));
              } else if (first.state === 'playing') {
                if (last.paused || last.time <= first.time || last.audioTime <= first.audioTime)
                  throw new Error('Playing state has stationary audio: '+JSON.stringify(samples));
              } else throw new Error('Unsettled state: '+JSON.stringify(samples));
              return JSON.stringify(samples);
            }
            """);
        output.WriteLine("PASS state and real audio agree over one second: " + observation);
    }

    [BrowserFact]
    public async Task Rapid_pause_stop_and_stop_play_keep_state_and_audio_consistent()
    {
        var errors = new List<string>();
        var page = await Open(errors);
        try
        {
            await Load(page, "english");
            await Id(page, "play").ClickAsync();
            await State(page, "playing");
            // Both events are dispatched in one browser task, without waiting for Pause.
            await page.EvaluateAsync("""
                () => {
                  document.querySelector('[data-testid=pause]').click();
                  document.querySelector('[data-testid=stop]').click();
                }
                """);
            await State(page, "idle");
            await CheckStateAgreesWithAudio(page);

            await Id(page, "play").ClickAsync();
            await State(page, "playing");
            // No intervening state/synthesis wait; ClickAsync waits only for the control to be actionable.
            await Id(page, "stop").ClickAsync();
            await Id(page, "play").ClickAsync();
            await State(page, "playing");
            await CheckStateAgreesWithAudio(page);
            Assert.Empty(errors);
        }
        finally { await page.CloseAsync(); }
    }

    [BrowserFact]
    public async Task Reduced_motion_playback_keeps_the_current_word_visible()
    {
        var errors = new List<string>();
        var page = await Open(errors);
        try
        {
            await page.EmulateMediaAsync(new() { ReducedMotion = ReducedMotion.Reduce });
            await page.SetViewportSizeAsync(800, 500);
            await page.EvaluateAsync("""
                () => {
                  window.__followScrolls = [];
                  const original = Element.prototype.scrollIntoView;
                  Element.prototype.scrollIntoView = function(options) {
                    window.__followScrolls.push(options?.behavior);
                    return original.call(this, options);
                  };
                }
                """);
            Assert.True(await page.EvaluateAsync<bool>("matchMedia('(prefers-reduced-motion: reduce)').matches"));
            await Load(page, "english");
            await Id(page, "play").ClickAsync();
            await State(page, "playing");
            await page.EvaluateAsync("() => { window.__followScrolls = []; window.scrollTo(0, document.body.scrollHeight); }");
            await Until(page, """
                () => {
                  const word = document.querySelector('.current-word');
                  if (!word || !window.__followScrolls.length) return false;
                  const rect = word.getBoundingClientRect();
                  const controls = document.querySelector('.controls').getBoundingClientRect();
                  return rect.top >= Math.max(0, controls.bottom) && rect.bottom <= innerHeight && rect.left >= 0 && rect.right <= innerWidth;
                }
                """);
            Assert.All(await page.EvaluateAsync<string[]>("window.__followScrolls"), behavior => Assert.Equal("auto", behavior));
            var wordIndex = await Id(page, "status").GetAttributeAsync("data-word-index");
            await Until(page, "old => document.querySelector('[data-testid=status]').dataset.wordIndex !== old", wordIndex);
            await Until(page, """
                () => {
                  const rect = document.querySelector('.current-word')?.getBoundingClientRect();
                  return rect && rect.top >= document.querySelector('.controls').getBoundingClientRect().bottom && rect.bottom <= innerHeight;
                }
                """);
            Assert.Empty(errors);
            output.WriteLine("PASS reduced motion: real playback follows the moving word into the viewport using auto scrolling.");
        }
        finally { await page.CloseAsync(); }
    }

    private static async Task WatchForErrorBanners(IPage page)
        => await page.EvaluateAsync("""
            () => {
              window.__errorBannerSeen = false;
              new MutationObserver(records => {
                const selector = '[data-testid=error-message]';
                if (document.querySelector(selector) || records.some(record =>
                  [...record.addedNodes].some(node => node.nodeType === 1 &&
                    (node.matches(selector) || node.querySelector(selector)))))
                  window.__errorBannerSeen = true;
              }).observe(document.body, {subtree:true, childList:true});
            }
            """);

    private static async Task NoErrorBanners(IPage page)
    {
        await Expect(Id(page, "error-message")).ToHaveCountAsync(0);
        Assert.False(await page.EvaluateAsync<bool>("window.__errorBannerSeen"), "An error banner appeared during the interaction.");
    }

    [BrowserTheory]
    [InlineData(2)]
    [InlineData(5)]
    public async Task Rapid_resume_pause_toggles_keep_state_and_audio_consistent(int clicks)
    {
        var errors = new List<string>();
        var page = await Open(errors);
        try
        {
            await WatchForErrorBanners(page);
            await Load(page, "english");
            await Id(page, "play").ClickAsync();
            await State(page, "playing");
            await Id(page, "pause").ClickAsync();
            await State(page, "paused");
            // Begin with Resume, then immediately toggle again in the same browser task.
            var dispatched = await page.EvaluateAsync<int>("""
                count => {
                  const button = document.querySelector('[data-testid=pause]');
                  let dispatched = 0;
                  button.addEventListener('click', () => dispatched++);
                  for (let i = 0; i < count; i++) button.click();
                  return dispatched;
                }
                """, clicks);
            Assert.Equal(clicks, dispatched);
            await State(page, clicks % 2 == 0 ? "paused" : "playing");
            await CheckStateAgreesWithAudio(page);
            await NoErrorBanners(page);
            Assert.Empty(errors);
            output.WriteLine($"PASS {clicks} rapid Resume/Pause clicks: no banner or browser errors, status agrees with real audio.");
        }
        finally { await page.CloseAsync(); }
    }

    [BrowserTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Speed_selected_before_playing_is_applied_to_the_real_audio(bool duringLoad)
    {
        var errors = new List<string>();
        var page = await Open(errors);
        try
        {
            await WatchForErrorBanners(page);
            // Delay only the first load's completion, keeping the real HTMLAudioElement,
            // metadata loading, synthesis and playback. This makes the loading race repeatable.
            var source = await File.ReadAllTextAsync(Path.Combine(fixture.Root, "src", "Reader", "wwwroot", "js", "audioPlayer.js"));
            source = source.Replace("export function createPlayer(dotNetRef)", "function createPlayerActual(dotNetRef)", StringComparison.Ordinal);
            source += """

                export function createPlayer(dotNetRef) {
                  const player = createPlayerActual(dotNetRef);
                  const originalLoad = player.load.bind(player);
                  let first = true;
                  player.load = async (...args) => {
                    const duration = await originalLoad(...args);
                    if (first) {
                      first = false;
                      await new Promise(resolve => { window.__releaseAudioLoad = resolve; });
                    }
                    return duration;
                  };
                  return player;
                }
                """;
            await page.RouteAsync("**/js/audioPlayer.js", route => route.FulfillAsync(new() { ContentType = "text/javascript", Body = source }));
            await Load(page, "english");
            await Id(page, "sentence").Nth(1).ClickAsync();
            if (duringLoad) await Until(page, "() => typeof window.__releaseAudioLoad === 'function'", timeout: 300_000);
            // Immediate interaction after the sentence click in the first case; during the
            // in-flight load in the second. Neither case waits for Playing before changing speed.
            Assert.NotEqual("playing", await Id(page, "status").GetAttributeAsync("data-state"));
            await Id(page, "speed").FillAsync("2");
            await Expect(Id(page, "status")).ToHaveAttributeAsync("data-rate", "2");
            await Until(page, "() => typeof window.__releaseAudioLoad === 'function'", timeout: 300_000);
            await State(page, "preparing");
            await page.EvaluateAsync("window.__releaseAudioLoad()");
            await State(page, "playing");
            await Expect(Id(page, "status")).ToHaveAttributeAsync("data-rate", "2");
            Assert.Equal(2.0, await page.EvaluateAsync<double>("window.__audio.playbackRate"));
            Assert.False(await page.EvaluateAsync<bool>("window.__audio.paused"));
            await NoErrorBanners(page);
            Assert.Empty(errors);
            output.WriteLine($"PASS speed selected before Playing (during load: {duringLoad}): status and real audio both use 2×.");
        }
        finally { await page.CloseAsync(); }
    }

    [BrowserFact]
    public async Task Rapid_speed_slider_drags_keep_the_final_rate_without_errors()
    {
        var errors = new List<string>();
        var page = await Open(errors);
        try
        {
            await WatchForErrorBanners(page);
            await Load(page, "english");
            await Id(page, "play").ClickAsync();
            await State(page, "playing");
            var slider = Id(page, "speed");
            var bounds = (await slider.BoundingBoxAsync())!;
            var y = bounds.Y + bounds.Height / 2;
            var inputCount = await slider.EvaluateAsync<int>("""
                element => {
                  window.__speedInputs = 0;
                  element.addEventListener('input', () => window.__speedInputs++);
                  return window.__speedInputs;
                }
                """);
            Assert.Equal(0, inputCount);
            await page.Mouse.MoveAsync(bounds.X + bounds.Width / 2, y);
            await page.Mouse.DownAsync();
            try
            {
                foreach (var fraction in new[] { 0.02f, 0.98f, 0.1f, 0.9f, 0.02f, 0.98f })
                    await page.Mouse.MoveAsync(bounds.X + bounds.Width * fraction, y);
            }
            finally { await page.Mouse.UpAsync(); }
            var finalValue = await slider.InputValueAsync();
            Assert.Equal("2", finalValue);
            Assert.True(await page.EvaluateAsync<int>("window.__speedInputs") >= 6, "Expected multiple real slider input events.");
            await Expect(Id(page, "status")).ToHaveAttributeAsync("data-rate", finalValue);
            await Until(page, "rate => window.__audio.playbackRate === +rate", finalValue);
            await CheckStateAgreesWithAudio(page);
            await NoErrorBanners(page);
            Assert.Empty(errors);
            output.WriteLine($"PASS rapid real mouse drags: final slider, status and audio rate all equal {finalValue}.");
        }
        finally { await page.CloseAsync(); }
    }
}
