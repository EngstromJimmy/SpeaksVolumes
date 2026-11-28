using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace Reader.Core;

/// <summary>
/// Reads Markdown (a .md file) into paragraphs of plain text for reading aloud: the markup is removed
/// and the words are kept. Headings, list items and table rows each become a paragraph; links and
/// images keep their text; code blocks, front matter, HTML comments and link definitions are skipped.
/// This is not a full Markdown parser: it covers the common syntax and leaves anything else as it is.
/// </summary>
public static partial class MarkdownTextReader
{
    // Escaped characters and code are moved here while the markup around them is removed, then moved back.
    private const char ProtectedBase = '';
    private const string Markup = "\\`*_[]()<>~!#|&";

    /// <summary>Decodes a Markdown file (as <see cref="PlainTextReader.Decode"/>) and reads it into paragraphs.</summary>
    public static IReadOnlyList<string> Read(ReadOnlySpan<byte> bytes) => Paragraphs(PlainTextReader.Decode(bytes));

    /// <summary>Reads Markdown text into paragraphs of plain text.</summary>
    public static IReadOnlyList<string> Paragraphs(string markdown)
    {
        ArgumentNullException.ThrowIfNull(markdown);

        var source = CommentRegex().Replace(markdown.ReplaceLineEndings("\n"), string.Empty).Split('\n');
        var lines = new List<string>();
        string? fence = null;
        var start = SkipFrontMatter(source);
        for (var i = start; i < source.Length; i++)
        {
            var line = source[i];
            var fenceMatch = FenceRegex().Match(line);
            if (fence is not null)
            {
                if (fenceMatch.Success && fenceMatch.Groups[1].Value.StartsWith(fence, StringComparison.Ordinal))
                {
                    fence = null;
                }

                continue;
            }

            if (fenceMatch.Success)
            {
                fence = fenceMatch.Groups[1].Value;
                lines.Add(string.Empty);
                continue;
            }

            AddBlockLine(QuoteRegex().Replace(line, string.Empty), lines);
        }

        var paragraphs = new List<string>();
        foreach (var paragraph in TextCleaner.JoinLines(lines))
        {
            var text = SpacesRegex().Replace(Inline(paragraph), " ").Trim();
            if (text.Length > 0)
            {
                paragraphs.Add(text);
            }
        }

        return paragraphs;
    }

    /// <summary>Index of the first line after a leading "---" front-matter block, or 0 when there is none.</summary>
    private static int SkipFrontMatter(string[] source)
    {
        if (source.Length == 0 || source[0].TrimEnd() != "---")
        {
            return 0;
        }

        for (var i = 1; i < source.Length; i++)
        {
            if (source[i].TrimEnd() is "---" or "...")
            {
                return i + 1;
            }
        }

        return 0;
    }

    /// <summary>Adds one source line without its block markup. An empty line ends the paragraph.</summary>
    private static void AddBlockLine(string line, List<string> lines)
    {
        var previousHasText = lines.Count > 0 && lines[^1].Length > 0;
        if (string.IsNullOrWhiteSpace(line)
            || AlertRegex().IsMatch(line)
            || RuleRegex().IsMatch(line)
            || (previousHasText && SetextRegex().IsMatch(line))
            || TableSeparatorRegex().IsMatch(line))
        {
            // A setext underline ("===" or "---") makes the lines above it a heading: a paragraph of its own.
            lines.Add(string.Empty);
        }
        else if (FootnoteDefinitionRegex().Match(line) is { Success: true } footnote)
        {
            lines.Add(string.Empty);
            lines.Add(footnote.Groups[1].Value);
        }
        else if (LinkDefinitionRegex().IsMatch(line))
        {
            // "[name]: https://…" is only an address.
        }
        else if (HeadingRegex().Match(line) is { Success: true } heading)
        {
            lines.Add(string.Empty);
            lines.Add(heading.Groups[1].Value);
            lines.Add(string.Empty);
        }
        else if (line.TrimStart().StartsWith('|'))
        {
            var cells = CellSeparatorRegex().Split(line.Trim().Trim('|')).Select(c => c.Trim()).Where(c => c.Length > 0);
            lines.Add(string.Empty);
            lines.Add(string.Join(", ", cells));
            lines.Add(string.Empty);
        }
        else if (BulletRegex().Match(line) is { Success: true } bullet)
        {
            // Following indented lines join the item.
            lines.Add(string.Empty);
            lines.Add(TaskRegex().Replace(bullet.Groups[1].Value, string.Empty));
        }
        else if (NumberedRegex().Match(line) is { Success: true } numbered)
        {
            // A numbered item keeps its number, which is worth hearing.
            lines.Add(string.Empty);
            lines.Add(numbered.Groups[1].Value + " " + TaskRegex().Replace(numbered.Groups[2].Value, string.Empty));
        }
        else
        {
            lines.Add(line.EndsWith('\\') ? line[..^1] : line);
        }
    }

    /// <summary>Removes inline markup from one paragraph: code, images, links, HTML tags and emphasis.</summary>
    private static string Inline(string text)
    {
        text = EscapeRegex().Replace(text, m => Protect(m.Groups[1].Value));
        text = CodeRegex().Replace(text, m => Protect(m.Groups[2].Value.Trim()));
        text = ImageRegex().Replace(text, "$1");
        text = FootnoteReferenceRegex().Replace(text, string.Empty);
        text = LinkRegex().Replace(text, "$1");
        text = AutolinkRegex().Replace(text, m => Protect(m.Groups[1].Value));
        text = LineBreakTagRegex().Replace(text, " ");
        text = TagRegex().Replace(text, string.Empty);
        text = StrongRegex().Replace(text, "$2");
        text = StrongUnderscoreRegex().Replace(text, "$1");
        text = EmphasisRegex().Replace(text, "$1");
        text = EmphasisUnderscoreRegex().Replace(text, "$1");
        text = StrikeRegex().Replace(text, "$1");
        return Restore(WebUtility.HtmlDecode(text));
    }

    private static string Protect(string text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            var index = Markup.IndexOf(c);
            builder.Append(index < 0 ? c : (char)(ProtectedBase + index));
        }

        return builder.ToString();
    }

    private static string Restore(string text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            var index = c - ProtectedBase;
            builder.Append(index >= 0 && index < Markup.Length ? Markup[index] : c);
        }

        return builder.ToString();
    }

    [GeneratedRegex(@"<!--.*?-->", RegexOptions.Singleline)]
    private static partial Regex CommentRegex();

    /// <summary>An opening or closing code fence: three or more backticks or tildes.</summary>
    [GeneratedRegex(@"^\s*(`{3,}|~{3,})")]
    private static partial Regex FenceRegex();

    [GeneratedRegex(@"^\s*(>\s?)+")]
    private static partial Regex QuoteRegex();

    /// <summary>A GitHub alert marker on its own line, such as "[!NOTE]".</summary>
    [GeneratedRegex(@"^\s*\[!\w+\]\s*$")]
    private static partial Regex AlertRegex();

    [GeneratedRegex(@"^\s*([-*_])(\s*\1){2,}\s*$")]
    private static partial Regex RuleRegex();

    [GeneratedRegex(@"^\s*(=+|-+)\s*$")]
    private static partial Regex SetextRegex();

    /// <summary>The row under a table header, such as "|---|:--:|".</summary>
    [GeneratedRegex(@"^\s*\|?(\s*:?-+:?\s*\|)+(\s*:?-+:?\s*)?$")]
    private static partial Regex TableSeparatorRegex();

    [GeneratedRegex(@"^\s{0,3}\[\^[^\]]+\]:\s*(.*)$")]
    private static partial Regex FootnoteDefinitionRegex();

    [GeneratedRegex(@"^\s{0,3}\[[^\]]+\]:\s+\S+")]
    private static partial Regex LinkDefinitionRegex();

    [GeneratedRegex(@"^\s{0,3}#{1,6}\s+(.*?)(\s+#+)?\s*$")]
    private static partial Regex HeadingRegex();

    [GeneratedRegex(@"(?<!\\)\|")]
    private static partial Regex CellSeparatorRegex();

    [GeneratedRegex(@"^\s*[-*+]\s+(.*)$")]
    private static partial Regex BulletRegex();

    /// <summary>A numbered list item: group 1 is the number ("3." or "3)"), group 2 the text.</summary>
    [GeneratedRegex(@"^\s*(\d{1,9}[.)])\s+(.*)$")]
    private static partial Regex NumberedRegex();

    /// <summary>A task-list box: "[ ] " or "[x] ".</summary>
    [GeneratedRegex(@"^\[[ xX]\]\s+")]
    private static partial Regex TaskRegex();

    [GeneratedRegex(@"\\([\\`*_{}\[\]()<>#+\-.!|~&])")]
    private static partial Regex EscapeRegex();

    [GeneratedRegex(@"(`+)(.+?)\1")]
    private static partial Regex CodeRegex();

    /// <summary>An image, "![text](address)" or "![text][name]": the text is kept.</summary>
    [GeneratedRegex(@"!\[([^\]]*)\](?:\([^)]*\)|\[[^\]]*\])")]
    private static partial Regex ImageRegex();

    [GeneratedRegex(@"\[\^[^\]]+\]")]
    private static partial Regex FootnoteReferenceRegex();

    /// <summary>A link, "[text](address)" or "[text][name]": the text is kept.</summary>
    [GeneratedRegex(@"\[([^\]]+)\](?:\([^)]*\)|\[[^\]]*\])")]
    private static partial Regex LinkRegex();

    [GeneratedRegex(@"<((?:https?://|mailto:)[^>\s]+|[^>\s@]+@[^>\s]+)>")]
    private static partial Regex AutolinkRegex();

    [GeneratedRegex(@"<br\s*/?>", RegexOptions.IgnoreCase)]
    private static partial Regex LineBreakTagRegex();

    [GeneratedRegex(@"</?[A-Za-z][^>]*>")]
    private static partial Regex TagRegex();

    [GeneratedRegex(@"(\*\*)(?=\S)(.+?)(?<=\S)\1")]
    private static partial Regex StrongRegex();

    [GeneratedRegex(@"(?<!\w)__(?=\S)(.+?)(?<=\S)__(?!\w)")]
    private static partial Regex StrongUnderscoreRegex();

    [GeneratedRegex(@"\*(?=\S)([^*]+?)(?<=\S)\*")]
    private static partial Regex EmphasisRegex();

    /// <summary>Underscores inside a word, as in "snake_case", are not emphasis.</summary>
    [GeneratedRegex(@"(?<!\w)_(?=\S)([^_]+?)(?<=\S)_(?!\w)")]
    private static partial Regex EmphasisUnderscoreRegex();

    [GeneratedRegex(@"~~(?=\S)(.+?)(?<=\S)~~")]
    private static partial Regex StrikeRegex();

    [GeneratedRegex(@"\s{2,}")]
    private static partial Regex SpacesRegex();
}
