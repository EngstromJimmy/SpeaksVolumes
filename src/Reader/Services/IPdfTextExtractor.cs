namespace Reader.Services;

/// <summary>The text lines of a PDF, per page, as input for <see cref="Core.TextCleaner"/>.</summary>
/// <param name="Pages">For each page, its lines top to bottom; an empty line marks a paragraph gap. Empty when the PDF has no text layer.</param>
public sealed record PdfText(IReadOnlyList<IReadOnlyList<string>> Pages)
{
    /// <summary>The result for a PDF without any text, such as a scanned document.</summary>
    public static PdfText Empty { get; } = new([]);

    /// <summary>True when no page has any text.</summary>
    public bool IsEmpty => Pages.Count == 0;
}

/// <summary>Extracts the text of a PDF inside the browser. The file is never uploaded.</summary>
public interface IPdfTextExtractor
{
    /// <summary>Reads the PDF and returns its text lines per page.</summary>
    /// <param name="pdf">The PDF file contents.</param>
    /// <param name="cancellationToken">Cancels the extraction.</param>
    /// <returns>The lines per page, or <see cref="PdfText.Empty"/> when no page has text.</returns>
    /// <exception cref="InvalidDataException">The file is not a readable PDF (corrupt or password protected).</exception>
    Task<PdfText> ExtractAsync(Stream pdf, CancellationToken cancellationToken = default);
}
