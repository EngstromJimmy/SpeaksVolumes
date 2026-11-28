using System.IO.Compression;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace Reader.Core;

/// <summary>
/// Reads the body text of a Word (.docx) file: one paragraph per w:p in word/document.xml, in
/// document order, paragraphs inside tables included. Text comes from w:t; w:tab, w:br and w:cr
/// become spaces. Deleted or moved-away tracked changes are skipped, and so are headers, footers,
/// footnotes and comments (they live in other parts of the file).
/// </summary>
public static class DocxTextReader
{
    /// <summary>The message of the <see cref="InvalidDataException"/> thrown for a file that is not a readable .docx.</summary>
    public const string UnreadableMessage = "This file could not be read as a Word document.";

    private static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private static readonly XNamespace Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";

    /// <summary>Reads the paragraphs of a .docx file; blank paragraphs are left out.</summary>
    /// <exception cref="InvalidDataException">The stream is not a zip file or has no word/document.xml.</exception>
    public static IReadOnlyList<string> Read(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);

        XDocument document;
        try
        {
            using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
            var entry = archive.GetEntry("word/document.xml") ?? throw new InvalidDataException(UnreadableMessage);
            using var xml = entry.Open();
            document = XDocument.Load(xml);
        }
        catch (Exception ex) when (ex is InvalidDataException or XmlException or IOException)
        {
            throw new InvalidDataException(UnreadableMessage, ex);
        }

        var body = document.Root?.Element(W + "body") ?? throw new InvalidDataException(UnreadableMessage);
        return body.Descendants(W + "p")
            .Where(p => !IsSkipped(p))
            .Select(ParagraphText)
            .Where(text => text.Length > 0)
            .ToArray();
    }

    private static string ParagraphText(XElement paragraph)
    {
        var text = new StringBuilder();
        foreach (var element in paragraph.Descendants())
        {
            // Text of a paragraph nested inside this one (a text box) belongs to that paragraph.
            if (element.Ancestors(W + "p").First() != paragraph || IsSkipped(element))
            {
                continue;
            }

            if (element.Name == W + "t")
            {
                text.Append(element.Value);
            }
            else if (element.Name == W + "tab" || element.Name == W + "br" || element.Name == W + "cr")
            {
                text.Append(' ');
            }
            else if (element.Name == W + "noBreakHyphen")
            {
                text.Append('-');
            }
        }

        return string.Join(' ', text.ToString().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>Deleted or moved-away text, and the fallback copy of alternate content, is not read.</summary>
    private static bool IsSkipped(XElement element)
        => element.Ancestors().Any(a => a.Name == W + "del" || a.Name == W + "moveFrom" || a.Name == Mc + "Fallback");
}
