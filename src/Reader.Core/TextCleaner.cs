using System.Text;
using System.Text.RegularExpressions;

namespace Reader.Core;

/// <summary>
/// Turns the raw text lines of a PDF into clean paragraphs: drops repeated page headers and
/// footers and page numbers, joins hyphenated line breaks and joins wrapped lines.
/// Only the first and last two lines of a page are checked. A labelled page number ("Page 3",
/// "Sida 1 av 1", "3 / 10", "- 3 -") is always dropped. A bare (digit-only) number is dropped only
/// when it belongs to a page-number sequence: its offset (number − 1-based page position) is shared
/// by at least two pages and by more than half of all pages. Bare numbers never fall under the
/// repeated header/footer rule (3 pages or more, digits ignored), so a one-page document keeps every
/// bare number and unrelated numbers such as years survive. Best effort by design.
/// </summary>
public sealed partial class TextCleaner
{
    /// <summary>How many lines at the top and at the bottom of a page are checked for headers, footers and page numbers.</summary>
    private const int EdgeLines = 2;

    /// <summary>Repeated header/footer detection needs at least this many pages.</summary>
    private const int MinPagesForRepeats = 3;

    /// <summary>
    /// Cleans the extracted text of a document.
    /// </summary>
    /// <param name="pages">For each page, its text lines top to bottom. An empty or whitespace line marks a paragraph gap.</param>
    /// <returns>The paragraphs in reading order, each a single line of text with normalized spaces.</returns>
    public IReadOnlyList<string> Clean(IReadOnlyList<IReadOnlyList<string>> pages)
    {
        ArgumentNullException.ThrowIfNull(pages);

        var normalizedPages = pages.Select(page => page.Select(NormalizeLine).ToList()).ToList();
        var repeated = FindRepeatedEdgeLines(normalizedPages);
        var numberedLines = FindPageNumberSequence(normalizedPages);

        var paragraphs = new List<string>();
        var current = new StringBuilder();

        foreach (var (page, pageIndex) in normalizedPages.Select((page, pageIndex) => (page, pageIndex)))
        {
            var keep = KeptLineIndexes(page, pageIndex, repeated, numberedLines);
            foreach (var (line, index) in page.Select((line, index) => (line, index)))
            {
                if (!keep.Contains(index))
                {
                    continue;
                }

                if (line.Length == 0)
                {
                    Flush(current, paragraphs);
                    continue;
                }

                Append(current, line);
            }

            // A page break ends the paragraph only when the text before it ends a sentence.
            if (current.Length > 0 && EndsSentence(current))
            {
                Flush(current, paragraphs);
            }
        }

        Flush(current, paragraphs);
        return paragraphs;
    }

    /// <summary>
    /// Joins text lines into paragraphs without any page rules (for text that has no pages, such as a
    /// .txt file or pasted text): a blank line ends a paragraph, other line breaks become spaces and
    /// hyphenated line breaks are joined as in <see cref="Clean"/>.
    /// </summary>
    /// <param name="lines">Text lines in reading order.</param>
    /// <returns>The paragraphs, each a single line of text with normalized spaces.</returns>
    public static IReadOnlyList<string> JoinLines(IEnumerable<string> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);

        var paragraphs = new List<string>();
        var current = new StringBuilder();
        foreach (var line in lines.Select(NormalizeLine))
        {
            if (line.Length == 0)
            {
                Flush(current, paragraphs);
            }
            else
            {
                Append(current, line);
            }
        }

        Flush(current, paragraphs);
        return paragraphs;
    }

    private static HashSet<int> KeptLineIndexes(List<string> page, int pageIndex, HashSet<string> repeated, HashSet<(int Page, int Line)> numberedLines)
    {
        var keep = new HashSet<int>(Enumerable.Range(0, page.Count));
        foreach (var index in EdgeLineIndexes(page))
        {
            var line = page[index];
            var drop = IsBareNumber(line)
                ? numberedLines.Contains((pageIndex, index))
                : PageNumberRegex().IsMatch(line) || repeated.Contains(RepeatKey(line));
            if (drop)
            {
                keep.Remove(index);
            }
        }

        return keep;
    }

    /// <summary>A line of digits only, such as "3" or "2026".</summary>
    private static bool IsBareNumber(string line) => line.Length > 0 && line.All(char.IsAsciiDigit);

    /// <summary>
    /// Finds bare edge numbers that form a page-number sequence: for each one, offset = number − page
    /// position (1-based); an offset shared by at least two pages and by more than half of all pages
    /// marks those lines. "1", "2" on pages 1–2 and "37", "38", "39" on pages 1–3 qualify; years such
    /// as "1999", "2010", "2026" and any number on a one-page document do not.
    /// </summary>
    private static HashSet<(int Page, int Line)> FindPageNumberSequence(List<List<string>> pages)
    {
        var byOffset = new Dictionary<long, List<(int Page, int Line)>>();
        foreach (var (page, pageIndex) in pages.Select((page, pageIndex) => (page, pageIndex)))
        {
            foreach (var index in EdgeLineIndexes(page).Where(i => IsBareNumber(page[i]) && page[i].Length <= 9))
            {
                var offset = long.Parse(page[index], System.Globalization.CultureInfo.InvariantCulture) - (pageIndex + 1);
                if (!byOffset.TryGetValue(offset, out var lines))
                {
                    byOffset[offset] = lines = [];
                }

                lines.Add((pageIndex, index));
            }
        }

        var result = new HashSet<(int Page, int Line)>();
        foreach (var lines in byOffset.Values)
        {
            var pageCount = lines.Select(l => l.Page).Distinct().Count();
            if (pageCount >= 2 && pageCount * 2 > pages.Count)
            {
                result.UnionWith(lines);
            }
        }

        return result;
    }

    /// <summary>Lines (other than bare numbers) that repeat at the top or bottom of most pages, keyed with digits ignored.</summary>
    private static HashSet<string> FindRepeatedEdgeLines(List<List<string>> pages)
    {
        if (pages.Count < MinPagesForRepeats)
        {
            return [];
        }

        var counts = new Dictionary<string, int>();
        foreach (var page in pages)
        {
            var keysOnPage = EdgeLineIndexes(page).Where(i => !IsBareNumber(page[i])).Select(i => RepeatKey(page[i])).ToHashSet();
            foreach (var key in keysOnPage)
            {
                counts[key] = counts.GetValueOrDefault(key) + 1;
            }
        }

        return counts.Where(c => c.Value * 2 > pages.Count).Select(c => c.Key).ToHashSet();
    }

    /// <summary>The indexes of the first and last few non-empty lines of a page.</summary>
    private static IEnumerable<int> EdgeLineIndexes(List<string> page)
    {
        var nonEmpty = page.Select((line, index) => (line, index)).Where(x => x.line.Length > 0).Select(x => x.index).ToList();
        return nonEmpty.Take(EdgeLines).Concat(nonEmpty.TakeLast(EdgeLines)).Distinct();
    }

    /// <summary>Lines that differ only in digits (such as "Page 3" and "Page 4") share a key.</summary>
    private static string RepeatKey(string line) => DigitsRegex().Replace(line.ToLowerInvariant(), "#");

    /// <summary>Collapses whitespace; a soft or Unicode hyphen at the end of a line becomes '-', soft hyphens elsewhere are removed.</summary>
    private static string NormalizeLine(string line)
    {
        var text = WhitespaceRegex().Replace(line, " ").Trim();
        if (text.EndsWith('­') || text.EndsWith('‐'))
        {
            text = text[..^1] + "-";
        }

        return text.Replace("­", string.Empty);
    }

    private static void Append(StringBuilder current, string line)
    {
        if (current.Length == 0)
        {
            current.Append(line);
            return;
        }

        var last = current[^1];
        if (last == '-' && current.Length >= 2 && char.IsLetterOrDigit(current[^2]))
        {
            var prefix = TrailingWord(current);
            var keepHyphen = !char.IsLower(line[0]) || IsCompoundPrefix(prefix);
            if (!keepHyphen)
            {
                current.Length--;
            }

            current.Append(line);
            return;
        }

        current.Append(' ').Append(line);
    }

    /// <summary>The letters just before the trailing hyphen, such as "exem" in "ett exem-".</summary>
    private static string TrailingWord(StringBuilder current)
    {
        var end = current.Length - 1;
        var start = end;
        while (start > 0 && (char.IsLetterOrDigit(current[start - 1]) || current[start - 1] == '-'))
        {
            start--;
        }

        return current.ToString(start, end - start);
    }

    /// <summary>
    /// A hyphen is kept when the part before it is a single letter or an all-caps or numeric
    /// prefix ("e-post", "CD-skiva", "3-D") or already contains a hyphen.
    /// </summary>
    private static bool IsCompoundPrefix(string prefix)
        => prefix.Length == 1
           || prefix.Contains('-')
           || prefix.Any(char.IsDigit)
           || prefix.All(c => !char.IsLetter(c) || char.IsUpper(c));

    private static bool EndsSentence(StringBuilder current)
    {
        var i = current.Length - 1;
        while (i >= 0 && "\"'”’»)]".Contains(current[i]))
        {
            i--;
        }

        return i >= 0 && ".!?…:".Contains(current[i]);
    }

    private static void Flush(StringBuilder current, List<string> paragraphs)
    {
        if (current.Length > 0)
        {
            paragraphs.Add(current.ToString());
            current.Clear();
        }
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();

    [GeneratedRegex(@"\d+")]
    private static partial Regex DigitsRegex();

    /// <summary>"3", "- 3 -", "Page 3", "Page 3 of 10", "Sida 3 av 10", "s. 3", "3 / 10".</summary>
    [GeneratedRegex(@"^[-–—]?\s*(?:(?:page|sida|side|p\.|s\.)\s*)?\d{1,4}(?:\s*(?:of|av|/)\s*\d{1,4})?\s*[-–—]?$", RegexOptions.IgnoreCase)]
    private static partial Regex PageNumberRegex();
}
