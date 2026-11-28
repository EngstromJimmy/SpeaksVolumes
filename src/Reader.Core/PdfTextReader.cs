using System.Text;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.DocumentLayoutAnalysis.WordExtractor;

namespace Reader.Core;

/// <summary>
/// Reads the text layer of a PDF with PdfPig, one page at a time, as input for <see cref="TextCleaner"/>.
/// A page is a list of text lines, top to bottom; an empty line marks a vertical gap that is larger than
/// normal line spacing (a paragraph break). A page without text, such as a scan, has no lines.
/// </summary>
/// <remarks>
/// Pages are read one by one so that a caller on a single thread (the browser) can let the page
/// redraw between them. Multi-column layouts are not handled: words on the same baseline are joined
/// left to right.
/// </remarks>
public sealed class PdfTextReader : IDisposable
{
    private const string UnreadableMessage = "This file could not be read as a PDF.";

    private readonly PdfDocument _document;

    private PdfTextReader(PdfDocument document) => _document = document;

    /// <summary>The number of pages in the PDF.</summary>
    public int PageCount => _document.NumberOfPages;

    /// <summary>Opens a PDF.</summary>
    /// <param name="pdf">The PDF file contents, in a stream that can seek. It must stay open while the reader is used.</param>
    /// <exception cref="InvalidDataException">The file is not a readable PDF (corrupt or password protected).</exception>
    public static PdfTextReader Open(Stream pdf)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        try
        {
            return new PdfTextReader(PdfDocument.Open(pdf));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // PdfPig has no single exception type for a file it cannot parse.
            throw new InvalidDataException(UnreadableMessage, ex);
        }
    }

    /// <summary>Reads every page of a PDF.</summary>
    /// <param name="pdf">The PDF file contents.</param>
    /// <returns>The lines of each page. See <see cref="ReadPage"/>.</returns>
    /// <exception cref="InvalidDataException">The file is not a readable PDF (corrupt or password protected).</exception>
    public static IReadOnlyList<IReadOnlyList<string>> Read(byte[] pdf)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        using var stream = new MemoryStream(pdf, writable: false);
        using var reader = Open(stream);
        var pages = new List<IReadOnlyList<string>>(reader.PageCount);
        for (var number = 1; number <= reader.PageCount; number++)
        {
            pages.Add(reader.ReadPage(number));
        }

        return pages;
    }

    /// <summary>Reads the text lines of one page.</summary>
    /// <param name="number">The page number, starting at 1.</param>
    /// <returns>The lines top to bottom, with an empty line at each paragraph gap; empty when the page has no text.</returns>
    /// <exception cref="InvalidDataException">The page could not be read.</exception>
    public IReadOnlyList<string> ReadPage(int number)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(number, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(number, PageCount);

        IEnumerable<Word> words;
        try
        {
            words = _document.GetPage(number).GetWords(NearestNeighbourWordExtractor.Instance);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            throw new InvalidDataException(UnreadableMessage, ex);
        }

        return Lines(words);
    }

    /// <inheritdoc />
    public void Dispose() => _document.Dispose();

    /// <summary>
    /// Groups words into lines: words whose baselines are within half a font size share a line. Lines go
    /// top to bottom and words left to right.
    /// </summary>
    private static List<string> Lines(IEnumerable<Word> words)
    {
        var placed = new List<PlacedWord>();
        foreach (var word in words)
        {
            var text = word.Text.Normalize(NormalizationForm.FormC).Trim();
            if (text.Length == 0 || word.Letters.Count == 0)
            {
                continue;
            }

            var size = word.Letters.Max(letter => letter.PointSize);
            if (!(size > 0))
            {
                size = word.BoundingBox.Height > 0 ? word.BoundingBox.Height : 10;
            }

            placed.Add(new PlacedWord(text, word.BoundingBox.Left, word.Letters[0].StartBaseLine.Y, size));
        }

        // In PDF coordinates y grows upwards, so the top of the page comes first.
        placed.Sort((a, b) => a.Y != b.Y ? b.Y.CompareTo(a.Y) : a.X.CompareTo(b.X));

        var lines = new List<Line>();
        foreach (var word in placed)
        {
            if (lines.Count > 0 && Math.Abs(lines[^1].Y - word.Y) <= Math.Min(lines[^1].Size, word.Size) / 2)
            {
                lines[^1].Words.Add(word);
            }
            else
            {
                lines.Add(new Line(word.Y, word.Size, [word]));
            }
        }

        return WithParagraphGaps(lines);
    }

    /// <summary>Joins each line's words and puts an empty line where the gap to the line above is larger than normal.</summary>
    private static List<string> WithParagraphGaps(List<Line> lines)
    {
        var gaps = new double[Math.Max(lines.Count - 1, 0)];
        for (var i = 1; i < lines.Count; i++)
        {
            gaps[i - 1] = lines[i - 1].Y - lines[i].Y;
        }

        // The lower quartile is the normal line spacing even when many of the gaps are paragraph gaps.
        var positive = gaps.Where(gap => gap > 0).Order().ToArray();
        var typical = positive.Length == 0 ? 0 : positive[positive.Length / 4];

        var result = new List<string>(lines.Count);
        for (var i = 0; i < lines.Count; i++)
        {
            if (i > 0)
            {
                var size = Math.Max(lines[i - 1].Size, lines[i].Size);
                if ((typical > 0 && gaps[i - 1] > typical * 1.3) || gaps[i - 1] > size * 2.1)
                {
                    result.Add(string.Empty);
                }
            }

            result.Add(string.Join(' ', lines[i].Words.OrderBy(word => word.X).Select(word => word.Text)));
        }

        return result;
    }

    private readonly record struct PlacedWord(string Text, double X, double Y, double Size);

    private sealed record Line(double Y, double Size, List<PlacedWord> Words);
}
