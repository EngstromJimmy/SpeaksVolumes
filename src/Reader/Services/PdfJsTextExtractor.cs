using Microsoft.JSInterop;

namespace Reader.Services;

/// <summary>
/// <see cref="IPdfTextExtractor"/> on top of the vendored PDF.js build, through <c>wwwroot/js/pdfText.js</c>.
/// PDF.js parses in a Web Worker, so large files do not block the UI thread.
/// </summary>
public sealed class PdfJsTextExtractor(IJSRuntime jsRuntime) : IPdfTextExtractor, IAsyncDisposable
{
    private IJSObjectReference? _module;

    /// <inheritdoc />
    public async Task<PdfText> ExtractAsync(Stream pdf, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pdf);

        string[][] pages;
        try
        {
            _module ??= await jsRuntime.InvokeAsync<IJSObjectReference>("import", cancellationToken, "./js/pdfText.js");
            using var streamReference = new DotNetStreamReference(pdf, leaveOpen: true);
            pages = await _module.InvokeAsync<string[][]>("extractLines", cancellationToken, streamReference);
        }
        catch (JSException ex)
        {
            throw new InvalidDataException("This file could not be read as a PDF.", ex);
        }

        return pages.Any(page => page.Any(line => line.Length > 0)) ? new PdfText(pages) : PdfText.Empty;
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (_module is null)
        {
            return;
        }

        try
        {
            await _module.DisposeAsync();
        }
        catch (JSDisconnectedException)
        {
        }
    }
}
