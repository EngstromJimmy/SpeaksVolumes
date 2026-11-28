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
        page.Console += (_, message) => { if (message.Type == "error") errors.Add($"{message.Text} [{message.Location}]"); };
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

    private static async Task Paste(IPage page, string text)
    {
        if (!await Id(page, "paste-text").IsVisibleAsync())
            await page.Locator(".paste-toggle summary").ClickAsync();
        await Id(page, "paste-text").FillAsync(text);
        await Expect(Id(page, "paste-read")).ToBeEnabledAsync();
        await Id(page, "paste-read").ClickAsync();
        await Expect(Id(page, "reading-view")).ToHaveTextAsync(text);
        await State(page, "idle");
    }

    [BrowserTheory]
    [InlineData("swedish.docx", true)]
    [InlineData("swedish.txt", false)]
    public async Task Swedish_word_and_text_files_keep_the_text_and_detect_swedish(string file, bool play)
    {
        var errors = new List<string>();
        var page = await Open(errors);
        try
        {
            await WatchForErrorBanners(page);
            var accepted = await Id(page, "file-input").GetAttributeAsync("accept");
            foreach (var extension in new[] { ".pdf", ".docx", ".txt", ".md" }) Assert.Contains(extension, accepted);
            await Id(page, "file-input").SetInputFilesAsync(fixture.Asset(file));
            await Expect(Id(page, "reading-view")).ToBeVisibleAsync();
            await Expect(Id(page, "detected-language")).ToHaveTextAsync("Swedish");
            await Expect(Id(page, "reading-view")).ToHaveAttributeAsync("lang", "sv");
            var text = Normalize(await Id(page, "reading-view").InnerTextAsync());
            foreach (var paragraph in File.ReadAllLines(fixture.Asset("swedish.txt")).Where(l => !string.IsNullOrWhiteSpace(l)))
                Assert.Contains(Normalize(paragraph), text);
            Assert.Contains("Åsa, Örjan och Ärlige Älg-Åke gick över ån", text);
            if (file.EndsWith(".docx", StringComparison.Ordinal))
            {
                Assert.Contains("Tabellcell ett: blåbär och lingon.", text);
                Assert.Contains("Tabellcell två: äpplen och päron.", text);
                Assert.Contains("Det här stycket har en ändring.", text);
                Assert.DoesNotContain("borttagen text", text);
                Assert.DoesNotContain("Testdokument för Reader – Om läsning på svenska", text);
            }
            await State(page, "idle");
            if (play)
            {
                await Id(page, "play").ClickAsync();
                await State(page, "playing");
                await Until(page, "() => window.__audio && !window.__audio.paused && window.__audio.currentTime > 0.1");
                await Until(page, "() => +document.querySelector('[data-testid=status]').dataset.sentenceIndex > 0", timeout: 60_000);
                await Expect(page.Locator(".current-sentence")).ToHaveCountAsync(1);
            }
            await NoErrorBanners(page);
            Assert.Empty(errors);
            output.WriteLine($"PASS {file}: Swedish text and detection; playback and natural sentence advance checked: {play}.");
        }
        finally { foreach (var error in errors) output.WriteLine("BROWSER ERROR: " + error); await page.CloseAsync(); }
    }

    [BrowserFact]
    public async Task Pasted_english_text_loads_without_autoplay_and_can_play_then_stop()
    {
        const string text = "The reader can speak the text that we paste into this box. This second sentence keeps the reading going for a little longer.";
        var errors = new List<string>();
        var page = await Open(errors);
        try
        {
            await WatchForErrorBanners(page);
            await Expect(Id(page, "paste-read")).ToBeDisabledAsync();
            await Id(page, "paste-text").FillAsync(" \r\n\t ");
            await Expect(Id(page, "paste-read")).ToBeDisabledAsync();
            await Paste(page, text);
            await Expect(Id(page, "sentence")).ToHaveCountAsync(2);
            await Expect(Id(page, "detected-language")).ToHaveTextAsync("English");
            await Expect(Id(page, "status")).ToHaveAttributeAsync("data-sentence-index", "-1");
            Assert.True(await page.EvaluateAsync<bool>("!window.__audio || window.__audio.paused"));
            await Id(page, "play").ClickAsync();
            await State(page, "playing");
            await Until(page, "() => !window.__audio.paused && window.__audio.currentTime > 0.1");
            await Id(page, "stop").ClickAsync();
            await State(page, "idle");
            await Expect(Id(page, "status")).ToHaveAttributeAsync("data-sentence-index", "-1");
            Assert.True(await page.EvaluateAsync<bool>("window.__audio.paused"));
            await NoErrorBanners(page);
            Assert.Empty(errors);
        }
        finally { foreach (var error in errors) output.WriteLine("BROWSER ERROR: " + error); await page.CloseAsync(); }
    }

    [BrowserFact]
    public async Task Pasting_while_a_document_plays_stops_audio_and_replaces_the_text()
    {
        const string text = "The replacement text is now ready to read. The previous document has stopped playing.";
        var errors = new List<string>();
        var page = await Open(errors);
        try
        {
            await WatchForErrorBanners(page);
            await Load(page, "english");
            await Id(page, "sentence").Nth(1).ClickAsync();
            await State(page, "playing");
            await Until(page, "() => !window.__audio.paused && window.__audio.currentTime > 0.1");
            await page.EvaluateAsync("window.__previousAudio = window.__audio");
            await Expect(Id(page, "paste-text")).ToBeHiddenAsync();
            await Paste(page, text);
            await Expect(Id(page, "sentence")).ToHaveCountAsync(2);
            await Expect(Id(page, "detected-language")).ToHaveTextAsync("English");
            await Expect(Id(page, "status")).ToHaveAttributeAsync("data-sentence-index", "-1");
            await Expect(page.Locator(".current-sentence, .current-word")).ToHaveCountAsync(0);
            await Expect(Id(page, "paste-text")).ToBeHiddenAsync();
            await Task.Delay(500);
            Assert.True(await page.EvaluateAsync<bool>("window.__previousAudio.paused"));
            await State(page, "idle");
            await NoErrorBanners(page);
            Assert.Empty(errors);
        }
        finally { foreach (var error in errors) output.WriteLine("BROWSER ERROR: " + error); await page.CloseAsync(); }
    }

    [BrowserFact]
    public async Task Legacy_word_file_shows_the_supported_types_message()
    {
        var errors = new List<string>();
        var page = await Open(errors);
        try
        {
            await Id(page, "file-input").SetInputFilesAsync(new FilePayload
            {
                Name = "notes.doc", MimeType = "application/msword", Buffer = System.Text.Encoding.UTF8.GetBytes("Notes to read.")
            });
            await Expect(Id(page, "error-message")).ToContainTextAsync("SpeaksVolumes opens PDF, Word (.docx), text and Markdown (.md) files.");
            await Expect(Id(page, "reading-view")).ToHaveCountAsync(0);
            await Expect(Id(page, "play")).ToBeDisabledAsync();
            Assert.Empty(errors);
        }
        finally { await page.CloseAsync(); }
    }

    [BrowserFact]
    public async Task Markdown_file_opens_without_its_markup_and_bionic_bolds_word_starts_and_is_remembered()
    {
        var errors = new List<string>();
        var page = await Open(errors);
        try
        {
            await Id(page, "file-input").SetInputFilesAsync(new FilePayload
            {
                Name = "notes.md", MimeType = "text/markdown",
                Buffer = System.Text.Encoding.UTF8.GetBytes("# Reading notes\n\nSome **bold** words and a [link](https://example.com).\n\n- First item\n")
            });
            var view = Id(page, "reading-view");
            await Expect(view).ToBeVisibleAsync();
            var expected = new[] { "Reading notes", "Some bold words and a link.", "First item" };
            Assert.Equal(expected, (await view.Locator("p").AllTextContentsAsync()).Select(Normalize).ToArray());

            await Expect(Id(page, "bionic")).Not.ToBeCheckedAsync();
            await Expect(view.Locator("b")).ToHaveCountAsync(0);
            await Id(page, "bionic").CheckAsync();
            await Expect(view).ToHaveClassAsync(new Regex(@"\bbionic\b"));
            await Expect(view.Locator("b")).ToHaveCountAsync(10);
            await Expect(view.Locator("b").First).ToHaveCSSAsync("font-weight", "700");
            Assert.Equal(new[] { "Read", "not", "So", "bo", "wor", "a", "a", "li", "Fir", "it" }, await view.Locator("b").AllTextContentsAsync());
            Assert.Equal(expected, (await view.Locator("p").AllTextContentsAsync()).Select(Normalize).ToArray());
            Assert.Equal("on", await page.EvaluateAsync<string>("localStorage.getItem('reader-bionic')"));

            await page.ReloadAsync();
            await Expect(Id(page, "bionic")).ToBeCheckedAsync();
            await Id(page, "bionic").UncheckAsync();
            Assert.Null(await page.EvaluateAsync<string?>("localStorage.getItem('reader-bionic')"));
            Assert.Empty(errors);
        }
        finally
        {
            await page.EvaluateAsync("localStorage.removeItem('reader-bionic')");
            await page.CloseAsync();
        }
    }

    [BrowserFact]
    public async Task Whitespace_text_file_shows_the_non_pdf_no_text_message()
    {
        var errors = new List<string>();
        var page = await Open(errors);
        try
        {
            await Id(page, "file-input").SetInputFilesAsync(new FilePayload
            {
                Name = "blank.txt", MimeType = "text/plain", Buffer = System.Text.Encoding.UTF8.GetBytes("  \r\n\t  ")
            });
            await Expect(Id(page, "no-text-message")).ToHaveTextAsync("No readable text in this file");
            await Expect(Id(page, "reading-view")).ToHaveCountAsync(0);
            await Expect(Id(page, "play")).ToBeDisabledAsync();
            await Expect(Id(page, "error-message")).ToHaveCountAsync(0);
            Assert.Empty(errors);
        }
        finally { await page.CloseAsync(); }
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
            await Expect(Id(page, "language")).ToHaveValueAsync(language);
            await Id(page, "language").SelectOptionAsync(otherLanguage);
            await Expect(Id(page, "language")).ToHaveValueAsync(otherLanguage);
            await Expect(Id(page, "reading-view")).ToHaveAttributeAsync("lang", otherLanguage);
            await Expect(Id(page, "detected-language")).ToHaveTextAsync(document == "english" ? "English" : "Swedish");
            await Id(page, "language").SelectOptionAsync(language);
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
                // The first file is the same PDF a hundred times over (300 pages), so the app is still
                // reading it page by page when the second file is chosen.
                var pdf = await File.ReadAllBytesAsync(fixture.Asset(first + ".pdf"));
                var large = UglyToad.PdfPig.Writer.PdfMerger.Merge(Enumerable.Repeat(pdf, 100).ToList());
                await Id(page, "file-input").SetInputFilesAsync(new FilePayload { Name = first + "-large.pdf", MimeType = "application/pdf", Buffer = large });
                await State(page, "extracting");
            }
            else
            {
                await Id(page, "file-input").SetInputFilesAsync(fixture.Asset(first + ".pdf"));
            }
            // No wait for the first open to finish before selecting the next file.
            await Id(page, "file-input").SetInputFilesAsync(fixture.Asset(last + ".pdf"));
            await Expect(Id(page, "detected-language")).ToHaveTextAsync(last == "english" ? "English" : "Swedish");
            await State(page, "idle");
            await CheckText(page, last);
            // Observe for a while longer, catching late stale overwrites.
            await Task.Delay(1000);
            await CheckText(page, last);
            await Expect(Id(page, "detected-language")).ToHaveTextAsync(last == "english" ? "English" : "Swedish");
            await State(page, "idle");
            await Expect(Id(page, "error-message")).ToHaveCountAsync(0);
            Assert.Empty(errors);
            output.WriteLine($"PASS {first} then {last}; slow first file: {delayFirstResult}; latest document remains visible and extraction ends.");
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

    private static async Task GateDutchDownloads(IBrowserContext context)
    {
        // Keep real downloads, bytes, storage and synthesis. Hold each model's stream after
        // its first chunk so both voice switches happen during a download on every run.
        await context.AddInitScriptAsync("""
            window.__downloads = {};
            window.__playCalls = 0;
            const originalFetch = window.fetch.bind(window);
            window.fetch = async (...args) => {
              const response = await originalFetch(...args);
              const url = typeof args[0] === 'string' ? args[0] : args[0].url;
              const voice = ['nl_BE-nathalie-x_low', 'nl_BE-rdh-x_low']
                .find(id => new URL(url, location.href).pathname.endsWith('/' + id + '.onnx'));
              if (!voice || !response.ok || !response.body) return response;
              const reader = response.body.getReader();
              const download = window.__downloads[voice] = { waiting: false };
              const gate = new Promise(resolve => download.release = resolve);
              const stream = new ReadableStream({
                async start(controller) {
                  try {
                    const first = await reader.read();
                    if (!first.done) controller.enqueue(first.value);
                    download.waiting = true;
                    await gate;
                    for (;;) {
                      const {done, value} = await reader.read();
                      if (done) break;
                      controller.enqueue(value);
                    }
                    controller.close();
                    download.finished = true;
                  } catch (error) { controller.error(error); }
                }
              });
              return new Response(stream, {status: response.status, headers: response.headers});
            };
            const originalPlay = HTMLMediaElement.prototype.play;
            HTMLMediaElement.prototype.play = function() {
              window.__playCalls++;
              window.__audio = this;
              return originalPlay.call(this);
            };
            """);
    }

    private static async Task WatchStates(IPage page)
        => await page.EvaluateAsync("""
            () => {
              const status = document.querySelector('[data-testid=status]');
              window.__states = [status.dataset.state];
              new MutationObserver(() => window.__states.push(status.dataset.state))
                .observe(status, {attributes:true, attributeFilter:['data-state']});
            }
            """);

    [BrowserFact]
    public async Task Language_does_not_download_but_voice_choice_downloads_without_autoplay_then_play_reuses_it()
    {
        const string voice = "nl_BE-nathalie-x_low";
        await using var browser = await fixture.LaunchFreshBrowserAsync();
        await using var context = await browser.NewContextAsync(new() { ServiceWorkers = ServiceWorkerPolicy.Block });
        await fixture.ConfigureFreshContextAsync(context);
        await GateDutchDownloads(context);
        var errors = new List<string>();
        var requests = new List<string>();
        var page = await context.NewPageAsync();
        page.Console += (_, message) => { if (message.Type == "error") errors.Add($"{message.Text} [{message.Location}]"); };
        page.PageError += (_, error) => errors.Add(error);
        page.Request += (_, request) => { if (new Uri(request.Url).Host == "huggingface.co") requests.Add(request.Url); };
        try
        {
            await page.GotoAsync(fixture.BaseUrl);
            await Load(page, "swedish");
            await WatchForErrorBanners(page);
            await WatchStates(page);
            await Id(page, "language").SelectOptionAsync("nl");
            await Task.Delay(3000);
            await State(page, "idle");
            Assert.All(await page.EvaluateAsync<string[]>("window.__states"), state => Assert.Equal("idle", state));
            Assert.Empty(requests);
            await Expect(Id(page, "download-progress")).ToHaveCountAsync(0);

            await Id(page, "voice").SelectOptionAsync(voice);
            await Until(page, "voice => window.__downloads[voice]?.waiting === true", voice, 120_000);
            await State(page, "loading-voice");
            await Expect(Id(page, "download-progress")).ToBeVisibleAsync();
            await Expect(Id(page, "status")).ToHaveAttributeAsync("data-voice", voice);
            Assert.Equal(0, await page.EvaluateAsync<int>("window.__playCalls"));
            await page.EvaluateAsync("voice => window.__downloads[voice].release()", voice);
            await State(page, "idle");
            await Expect(Id(page, "download-progress")).ToHaveCountAsync(0);
            await Task.Delay(500);
            Assert.Equal(0, await page.EvaluateAsync<int>("window.__playCalls"));
            Assert.Single(requests, url => new Uri(url).AbsolutePath.EndsWith(voice + ".onnx", StringComparison.Ordinal));

            await page.EvaluateAsync("window.__states = []");
            var requestCount = requests.Count;
            await Id(page, "play").ClickAsync();
            await State(page, "playing");
            await Until(page, "() => window.__audio && !window.__audio.paused && window.__audio.currentTime > 0.1");
            Assert.DoesNotContain("loading-voice", await page.EvaluateAsync<string[]>("window.__states"));
            Assert.Equal(requestCount, requests.Count);
            await NoErrorBanners(page);
            Assert.Empty(errors);
            output.WriteLine("PASS fresh context: language idle for 3 seconds without Hugging Face requests; voice choice downloads with progress, returns idle without autoplay; Play reuses it without loading-voice or another request.");
        }
        finally { foreach (var error in errors) output.WriteLine("BROWSER ERROR: " + error); }
    }

    [BrowserFact]
    public async Task Rapid_voice_choices_finish_idle_with_the_last_voice_and_no_autoplay()
    {
        const string firstVoice = "nl_BE-nathalie-x_low";
        const string lastVoice = "nl_BE-rdh-x_low";
        await using var browser = await fixture.LaunchFreshBrowserAsync();
        await using var context = await browser.NewContextAsync(new() { ServiceWorkers = ServiceWorkerPolicy.Block });
        await fixture.ConfigureFreshContextAsync(context);
        await GateDutchDownloads(context);
        var errors = new List<string>();
        var page = await context.NewPageAsync();
        page.Console += (_, message) => { if (message.Type == "error") errors.Add($"{message.Text} [{message.Location}]"); };
        page.PageError += (_, error) => errors.Add(error);
        try
        {
            await page.GotoAsync(fixture.BaseUrl);
            await Load(page, "swedish");
            await WatchForErrorBanners(page);
            await Id(page, "language").SelectOptionAsync("nl");
            await Id(page, "voice").SelectOptionAsync(firstVoice);
            await Until(page, "voice => window.__downloads[voice]?.waiting === true", firstVoice, 120_000);
            await Id(page, "voice").SelectOptionAsync(lastVoice);
            await Until(page, "voice => window.__downloads[voice]?.waiting === true", lastVoice, 120_000);
            await State(page, "loading-voice");
            await Expect(Id(page, "status")).ToHaveAttributeAsync("data-voice", lastVoice);
            await Expect(Id(page, "status")).ToHaveAttributeAsync("data-sentence-index", "-1");
            // Finish C first, then let superseded B finish late to detect stale state/errors.
            await page.EvaluateAsync("voice => window.__downloads[voice].release()", lastVoice);
            await State(page, "idle");
            await page.EvaluateAsync("voice => window.__downloads[voice].release()", firstVoice);
            await Until(page, "voice => window.__downloads[voice].finished === true", firstVoice);
            using var snapshot = System.Text.Json.JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(fixture.Root, "src", "Reader.Core", "Voices", "piper-voices.json")));
            var expectedBytes = snapshot.RootElement.EnumerateArray().Single(v => v.GetProperty("key").GetString() == firstVoice).GetProperty("onnxBytes").GetInt64();
            await Until(page, """
                async ({voice, bytes}) => {
                  const directory = await (await navigator.storage.getDirectory()).getDirectoryHandle('piper');
                  return (await (await directory.getFileHandle(voice + '.onnx')).getFile()).size === bytes;
                }
                """, new { voice = firstVoice, bytes = expectedBytes });
            await Task.Delay(500);
            await State(page, "idle");
            await Expect(Id(page, "status")).ToHaveAttributeAsync("data-voice", lastVoice);
            await Expect(Id(page, "status")).ToHaveAttributeAsync("data-sentence-index", "-1");
            await Expect(page.Locator(".current-sentence, .current-word")).ToHaveCountAsync(0);
            await Expect(Id(page, "download-progress")).ToHaveCountAsync(0);
            Assert.Equal(0, await page.EvaluateAsync<int>("window.__playCalls"));
            await NoErrorBanners(page);
            Assert.Empty(errors);
            output.WriteLine("PASS fresh context: B then C download without Play; C completes first; late B leaves C selected and idle, with no autoplay or transient error.");
        }
        finally { foreach (var error in errors) output.WriteLine("BROWSER ERROR: " + error); }
    }

    [BrowserFact]
    public async Task Switching_away_and_back_during_fresh_voice_downloads_can_play_both_voices()
    {
        const string firstVoice = "nl_BE-nathalie-x_low";
        const string secondVoice = "nl_BE-rdh-x_low";
        await using var browser = await fixture.LaunchFreshBrowserAsync();
        await using var context = await browser.NewContextAsync(new() { ServiceWorkers = ServiceWorkerPolicy.Block });
        await fixture.ConfigureFreshContextAsync(context);
        await GateDutchDownloads(context);
        var errors = new List<string>();
        var page = await context.NewPageAsync();
        page.Console += (_, message) => { if (message.Type == "error") errors.Add($"{message.Text} [{message.Location}]"); };
        page.PageError += (_, error) => errors.Add(error);
        try
        {
            await page.GotoAsync(fixture.BaseUrl);
            await Id(page, "file-input").WaitForAsync(new() { State = WaitForSelectorState.Attached });
            await WatchForErrorBanners(page);
            await Load(page, "english");
            Assert.False(await page.EvaluateAsync<bool>("async () => { const root = await navigator.storage.getDirectory(); try { await root.getDirectoryHandle('piper'); return true; } catch { return false; } }"));
            await Id(page, "language").SelectOptionAsync("nl");
            await Id(page, "voice").SelectOptionAsync(firstVoice);
            await Id(page, "play").ClickAsync();
            await Until(page, "voice => window.__downloads[voice]?.waiting === true", firstVoice, 120_000);
            await State(page, "loading-voice");
            await Expect(Id(page, "status")).ToHaveAttributeAsync("data-voice", firstVoice);

            await Id(page, "voice").SelectOptionAsync(secondVoice);
            await Id(page, "play").ClickAsync();
            await Until(page, "voice => window.__downloads[voice]?.waiting === true", secondVoice, 120_000);
            await State(page, "loading-voice");
            await Expect(Id(page, "status")).ToHaveAttributeAsync("data-voice", secondVoice);

            await Id(page, "voice").SelectOptionAsync(firstVoice);
            await Id(page, "play").ClickAsync();
            await State(page, "loading-voice");
            await Expect(Id(page, "status")).ToHaveAttributeAsync("data-voice", firstVoice);
            await page.EvaluateAsync("() => Object.values(window.__downloads).forEach(download => download.release())");
            await State(page, "playing");
            await Expect(Id(page, "status")).ToHaveAttributeAsync("data-voice", firstVoice);
            await Until(page, "() => !window.__audio.paused && +document.querySelector('[data-testid=status]').dataset.currentTime > 0.1");

            await Id(page, "voice").SelectOptionAsync(secondVoice);
            await Id(page, "play").ClickAsync();
            await State(page, "playing");
            await Expect(Id(page, "status")).ToHaveAttributeAsync("data-voice", secondVoice);
            await Until(page, "() => !window.__audio.paused && +document.querySelector('[data-testid=status]').dataset.currentTime > 0.1");
            await NoErrorBanners(page);
            Assert.Empty(errors);
            output.WriteLine("PASS fresh context: Nathalie x-low and RDH x-low downloads overlap; returning to each voice plays real audio with matching voice status.");
        }
        finally
        {
            foreach (var error in errors) output.WriteLine("BROWSER ERROR: " + error);
        }
    }

    private async Task CheckVoicePicker(IPage page, string[] voices, string selected)
    {
        using var snapshot = System.Text.Json.JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(fixture.Root, "src", "Reader.Core", "Voices", "piper-voices.json")));
        var family = selected.Split('_')[0];
        var expected = snapshot.RootElement.EnumerateArray().Where(v => v.GetProperty("languageFamily").GetString() == family)
            .Select(v => v.GetProperty("key").GetString()!).Order().ToArray();
        var actual = await Id(page, "voice").Locator("option").EvaluateAllAsync<string[]>("options => options.map(option => option.value)");
        Assert.Equal(expected, actual.Order().ToArray());
        Assert.All(voices, voice => Assert.Contains(voice, actual));
        await Expect(Id(page, "voice")).ToHaveValueAsync(selected);
        await Expect(Id(page, "status")).ToHaveAttributeAsync("data-voice", selected);
    }

    [BrowserFact]
    public async Task Language_picker_offers_the_catalog_and_german_updates_voice_and_reading_language()
    {
        var errors = new List<string>();
        var page = await Open(errors);
        try
        {
            await Load(page, "english");
            Assert.True(await Id(page, "language").Locator("option").CountAsync() > 20);
            await Id(page, "language").SelectOptionAsync("de");
            await Expect(Id(page, "status")).ToHaveAttributeAsync("data-voice", new Regex("^de_"));
            await Expect(Id(page, "reading-view")).ToHaveAttributeAsync("lang", "de");
            await Expect(Id(page, "detected-language")).ToHaveTextAsync("English");
            Assert.Empty(errors);
        }
        finally { await page.CloseAsync(); }
    }

    [BrowserFact]
    public async Task Fresh_swedish_lisa_download_plays_real_audio_at_three_times_speed()
    {
        await using var browser = await fixture.LaunchFreshBrowserAsync();
        await using var context = await browser.NewContextAsync(new() { ServiceWorkers = ServiceWorkerPolicy.Block });
        await fixture.ConfigureFreshContextAsync(context);
        await context.AddInitScriptAsync("""
            window.__modelBytes = 0;
            const fetchActual = window.fetch.bind(window);
            window.fetch = async (...args) => {
              const response = await fetchActual(...args);
              if (String(args[0]).includes('sv_SE-lisa-medium.onnx'))
                window.__modelBytes += +(response.headers.get('content-length') || 0);
              return response;
            };
            const playActual = HTMLMediaElement.prototype.play;
            HTMLMediaElement.prototype.play = function() { window.__audio = this; return playActual.call(this); };
            """);
        var errors = new List<string>();
        var page = await context.NewPageAsync();
        page.Console += (_, message) => { if (message.Type == "error") errors.Add($"{message.Text} [{message.Location}]"); };
        page.PageError += (_, error) => errors.Add(error);
        try
        {
            await page.GotoAsync(fixture.BaseUrl);
            await Load(page, "swedish");
            await WatchForErrorBanners(page);
            await Id(page, "voice").SelectOptionAsync("sv_SE-lisa-medium");
            await State(page, "idle");
            await Id(page, "speed").FillAsync("3");
            await Id(page, "sentence").Nth(1).ClickAsync();
            await State(page, "playing");
            await Expect(Id(page, "status")).ToHaveAttributeAsync("data-voice", "sv_SE-lisa-medium");
            await Expect(Id(page, "status")).ToHaveAttributeAsync("data-rate", "3");
            await Until(page, "() => window.__audio.playbackRate === 3 && !window.__audio.paused && window.__audio.currentTime > 0.1");
            var time = await page.EvaluateAsync<double>("window.__audio.currentTime");
            await Until(page, "time => window.__audio.currentTime > time", time);
            Assert.True(await page.EvaluateAsync<double>("window.__modelBytes") > 0, "Fresh context must download Lisa's model.");
            output.WriteLine($"Lisa fresh model/config download: {await page.EvaluateAsync<double>("window.__modelBytes") / 1_000_000:0.000} MB.");
            await NoErrorBanners(page);
            Assert.Empty(errors);
        }
        finally { foreach (var error in errors) output.WriteLine("BROWSER ERROR: " + error); }
    }

    [BrowserFact]
    public async Task Theme_override_survives_reload_and_system_restores_dark_preference()
    {
        await using var browser = await fixture.LaunchFreshBrowserAsync();
        await using var context = await browser.NewContextAsync(new() { ColorScheme = ColorScheme.Dark, ServiceWorkers = ServiceWorkerPolicy.Block });
        await fixture.ConfigureFreshContextAsync(context);
        var page = await context.NewPageAsync();
        var errors = new List<string>();
        page.Console += (_, message) => { if (message.Type == "error") errors.Add($"{message.Text} [{message.Location}]"); };
        page.PageError += (_, error) => errors.Add(error);
        await page.GotoAsync(fixture.BaseUrl);
        var html = page.Locator("html");
        await Expect(Id(page, "theme")).ToHaveValueAsync("system");
        Assert.Null(await html.GetAttributeAsync("data-theme"));
        await Expect(html).ToHaveCSSAsync("background-color", "rgb(22, 22, 23)");
        await Id(page, "theme").SelectOptionAsync("light");
        await Expect(html).ToHaveAttributeAsync("data-theme", "light");
        await Expect(html).ToHaveCSSAsync("background-color", "rgb(246, 245, 242)");
        Assert.Equal("light", await page.EvaluateAsync<string>("localStorage.getItem('reader-theme')"));
        await page.ReloadAsync();
        await Expect(Id(page, "theme")).ToHaveValueAsync("light");
        await Expect(html).ToHaveAttributeAsync("data-theme", "light");
        await Expect(html).ToHaveCSSAsync("background-color", "rgb(246, 245, 242)");
        await Id(page, "theme").SelectOptionAsync("system");
        await Until(page, "() => !document.documentElement.hasAttribute('data-theme') && localStorage.getItem('reader-theme') === null");
        await Expect(html).ToHaveCSSAsync("background-color", "rgb(22, 22, 23)");
        Assert.Empty(errors);
    }

    [BrowserFact]
    public async Task Voice_picker_stops_playback_keeps_position_and_remembers_each_language()
    {
        string[] english = ["en_US-ryan-medium", "en_US-lessac-low"];
        string[] swedish = ["sv_SE-nst-medium", "sv_SE-lisa-medium"];
        var errors = new List<string>();
        var page = await Open(errors);
        try
        {
            await WatchForErrorBanners(page);
            await Load(page, "english");
            await CheckVoicePicker(page, english, english[0]);
            // Use a nonzero position so resetting to the first sentence cannot pass.
            await Id(page, "sentence").Nth(1).ClickAsync();
            await State(page, "playing");
            await Expect(Id(page, "status")).ToHaveAttributeAsync("data-sentence-index", "1");
            await Id(page, "voice").SelectOptionAsync(english[1]);
            await State(page, "idle");
            await CheckVoicePicker(page, english, english[1]);
            await Expect(Id(page, "status")).ToHaveAttributeAsync("data-sentence-index", "1");
            await Expect(page.Locator(".current-sentence")).ToHaveAttributeAsync("data-sentence-index", "1");
            await Expect(Id(page, "status")).ToHaveAttributeAsync("data-current-time", "0");
            Assert.True(await page.EvaluateAsync<bool>("window.__audio.paused"));
            await Id(page, "play").ClickAsync();
            await State(page, "playing");
            await CheckVoicePicker(page, english, english[1]);
            await Expect(Id(page, "status")).ToHaveAttributeAsync("data-sentence-index", "1");
            await Until(page, "() => +document.querySelector('[data-testid=status]').dataset.currentTime > 0.1 && !window.__audio.paused");
            var time = double.Parse((await Id(page, "status").GetAttributeAsync("data-current-time"))!, System.Globalization.CultureInfo.InvariantCulture);
            await Until(page, "time => +document.querySelector('[data-testid=status]').dataset.currentTime > time", time);
            output.WriteLine("PASS English catalog/default; switching to Lessac stops real audio, keeps sentence 1, and Play advances status time.");

            await Id(page, "language").SelectOptionAsync("sv");
            await State(page, "idle");
            await CheckVoicePicker(page, swedish, swedish[0]);
            Assert.True(await page.EvaluateAsync<bool>("window.__audio.paused"));
            await Id(page, "language").SelectOptionAsync("en");
            await CheckVoicePicker(page, english, english[1]);
            output.WriteLine("PASS Swedish catalog/default and English selection restored after language round trip.");

            await Load(page, "swedish");
            await CheckVoicePicker(page, swedish, swedish[0]);
            await Id(page, "play").ClickAsync();
            await State(page, "playing");
            await CheckVoicePicker(page, swedish, swedish[0]);
            await Until(page, "() => +document.querySelector('[data-testid=status]').dataset.currentTime > 0.1 && !window.__audio.paused");
            await NoErrorBanners(page);
            Assert.Empty(errors);
            output.WriteLine("PASS Swedish PDF plays with NST default; no transient banners, console errors or page errors.");
        }
        finally
        {
            foreach (var error in errors) output.WriteLine("BROWSER ERROR: " + error);
            await page.CloseAsync();
        }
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
            // The app requests the script by its fingerprinted name (audioPlayer.<hash>.js), so the route
            // matches both. Delay only the first load's completion, keeping the real HTMLAudioElement,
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
            await page.RouteAsync("**/js/audioPlayer*.js", route => route.FulfillAsync(new() { ContentType = "text/javascript", Body = source }));
            // The page's import map pins every script to a hash, and the browser refuses a script that
            // does not match. Give the changed script its own hash, then load the page again.
            var hash = "sha256-" + Convert.ToBase64String(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(source)));
            await page.RouteAsync(fixture.BaseUrl, async route =>
            {
                var response = await route.FetchAsync();
                var html = Regex.Replace(await response.TextAsync(), """("\./js/audioPlayer[^"]*":\s*")sha256-[^"]*""", "$1" + hash);
                await route.FulfillAsync(new() { Response = response, Body = html });
            });
            await page.ReloadAsync();
            await Id(page, "file-input").WaitForAsync(new() { State = WaitForSelectorState.Attached });
            await Load(page, "english");
            await Id(page, "sentence").Nth(1).ClickAsync();
            if (duringLoad) await Until(page, "() => typeof window.__releaseAudioLoad === 'function'", timeout: 300_000);
            // Immediate interaction after the sentence click in the first case; during the
            // in-flight load in the second. Neither case waits for Playing before changing speed.
            Assert.NotEqual("playing", await Id(page, "status").GetAttributeAsync("data-state"));
            await Id(page, "speed").FillAsync("3");
            await Expect(Id(page, "status")).ToHaveAttributeAsync("data-rate", "3");
            await Until(page, "() => typeof window.__releaseAudioLoad === 'function'", timeout: 300_000);
            await State(page, "preparing");
            await page.EvaluateAsync("window.__releaseAudioLoad()");
            await State(page, "playing");
            await Expect(Id(page, "status")).ToHaveAttributeAsync("data-rate", "3");
            Assert.Equal(3.0, await page.EvaluateAsync<double>("window.__audio.playbackRate"));
            Assert.False(await page.EvaluateAsync<bool>("window.__audio.paused"));
            await NoErrorBanners(page);
            Assert.Empty(errors);
            output.WriteLine($"PASS speed selected before Playing (during load: {duringLoad}): status and real audio both use 3×.");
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
            // Leave enough audio for the real drags and the one-second observation at 3x;
            // the short opening sentence can legitimately end during that observation.
            await Id(page, "sentence").Nth(1).ClickAsync();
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
            Assert.Equal("3", finalValue);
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
