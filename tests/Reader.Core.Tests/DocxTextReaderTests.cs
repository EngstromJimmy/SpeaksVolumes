using System.IO.Compression;
using System.Text;

namespace Reader.Core.Tests;

public class DocxTextReaderTests
{
    private const string Namespaces =
        "xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\" " +
        "xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\"";

    /// <summary>Builds a minimal .docx in memory: word/document.xml with the given body, plus any extra parts.</summary>
    internal static MemoryStream Docx(string body, params (string Name, string Content)[] extraParts)
    {
        var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            Write(archive, "[Content_Types].xml", "<?xml version=\"1.0\"?><Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"/>");
            Write(archive, "word/document.xml", $"<?xml version=\"1.0\" encoding=\"UTF-8\"?><w:document {Namespaces}><w:body>{body}</w:body></w:document>");
            foreach (var (name, content) in extraParts)
            {
                Write(archive, name, content);
            }
        }

        stream.Position = 0;
        return stream;
    }

    private static void Write(ZipArchive archive, string name, string content)
    {
        using var writer = new StreamWriter(archive.CreateEntry(name).Open(), new UTF8Encoding(false));
        writer.Write(content);
    }

    private static string P(string runs) => $"<w:p>{runs}</w:p>";

    private static string R(string text) => $"<w:r><w:t xml:space=\"preserve\">{text}</w:t></w:r>";

    [Fact]
    public void Reads_one_paragraph_per_w_p_in_order_and_skips_empty_ones()
    {
        using var docx = Docx(P(R("First paragraph.")) + P("") + P(R("Second ") + R("paragraph.")));

        Assert.Equal(["First paragraph.", "Second paragraph."], DocxTextReader.Read(docx));
    }

    [Fact]
    public void Reads_paragraphs_inside_tables_in_document_order()
    {
        var table = "<w:tbl><w:tr><w:tc>" + P(R("Cell one.")) + "</w:tc><w:tc>" + P(R("Cell two.")) + "</w:tc></w:tr></w:tbl>";
        using var docx = Docx(P(R("Before.")) + table + P(R("After.")));

        Assert.Equal(["Before.", "Cell one.", "Cell two.", "After."], DocxTextReader.Read(docx));
    }

    [Fact]
    public void Tabs_and_breaks_become_spaces()
    {
        using var docx = Docx(P(R("Name") + "<w:r><w:tab/></w:r>" + R("Value") + "<w:r><w:br/></w:r>" + R("next line") + "<w:r><w:cr/></w:r>" + R("end.")));

        Assert.Equal(["Name Value next line end."], DocxTextReader.Read(docx));
    }

    [Fact]
    public void Deleted_and_moved_away_text_is_skipped_and_inserted_text_is_kept()
    {
        var runs = R("Keep ")
                   + "<w:del w:id=\"1\" w:author=\"A\"><w:r><w:delText>gone </w:delText></w:r></w:del>"
                   + "<w:del w:id=\"2\" w:author=\"A\"><w:r><w:t>also gone </w:t></w:r></w:del>"
                   + "<w:ins w:id=\"3\" w:author=\"A\">" + R("this ") + "</w:ins>"
                   + "<w:moveFrom w:id=\"4\" w:author=\"A\">" + R("moved ") + "</w:moveFrom>"
                   + R("text.");
        using var docx = Docx(P(runs));

        Assert.Equal(["Keep this text."], DocxTextReader.Read(docx));
    }

    [Fact]
    public void Swedish_letters_survive()
    {
        using var docx = Docx(P(R("Räksmörgås på en blå båt. Ålänningar äter ärtsoppa.")));

        Assert.Equal(["Räksmörgås på en blå båt. Ålänningar äter ärtsoppa."], DocxTextReader.Read(docx));
    }

    [Fact]
    public void Headers_footers_footnotes_and_comments_are_not_read()
    {
        var part = $"<?xml version=\"1.0\"?><w:hdr {Namespaces}>{P(R("Header text"))}</w:hdr>";
        using var docx = Docx(
            P(R("Body.")),
            ("word/header1.xml", part),
            ("word/footer1.xml", part.Replace("hdr", "ftr")),
            ("word/footnotes.xml", part.Replace("hdr", "footnotes")),
            ("word/comments.xml", part.Replace("hdr", "comments")));

        Assert.Equal(["Body."], DocxTextReader.Read(docx));
    }

    [Fact]
    public void A_text_box_paragraph_is_read_once_and_not_merged_into_its_anchor()
    {
        var textBox = "<w:r><mc:AlternateContent><mc:Choice Requires=\"wps\"><w:drawing><w:txbxContent>" + P(R("Box text.")) +
                      "</w:txbxContent></w:drawing></mc:Choice><mc:Fallback><w:pict><w:txbxContent>" + P(R("Box text.")) +
                      "</w:txbxContent></w:pict></mc:Fallback></mc:AlternateContent></w:r>";
        using var docx = Docx(P(R("Anchor.") + textBox));

        Assert.Equal(["Anchor.", "Box text."], DocxTextReader.Read(docx));
    }

    [Fact]
    public void A_file_that_is_not_a_zip_is_rejected_with_the_message()
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("This is plain text, not a Word file."));

        var ex = Assert.Throws<InvalidDataException>(() => DocxTextReader.Read(stream));
        Assert.Equal("This file could not be read as a Word document.", ex.Message);
    }

    [Fact]
    public void A_zip_without_document_xml_is_rejected_with_the_message()
    {
        var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            Write(archive, "readme.txt", "hello");
        }

        stream.Position = 0;

        var ex = Assert.Throws<InvalidDataException>(() => DocxTextReader.Read(stream));
        Assert.Equal(DocxTextReader.UnreadableMessage, ex.Message);
    }

    [Fact]
    public void Broken_xml_is_rejected_with_the_message()
    {
        var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            Write(archive, "word/document.xml", "<w:document><w:body>");
        }

        stream.Position = 0;

        Assert.Equal(DocxTextReader.UnreadableMessage, Assert.Throws<InvalidDataException>(() => DocxTextReader.Read(stream)).Message);
    }

    [Fact]
    public void Generated_test_assets_read_with_their_letters_and_language()
    {
        using var swedish = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "assets", "swedish.docx"));
        using var english = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "assets", "english.docx"));

        var sv = ReaderDocument.FromParagraphs(DocxTextReader.Read(swedish));
        var en = ReaderDocument.FromParagraphs(DocxTextReader.Read(english));

        Assert.Equal(ReaderLanguage.Swedish, sv.DetectedLanguage);
        Assert.Contains("å", string.Join(' ', sv.Paragraphs.Select(p => p.Text)), StringComparison.Ordinal);
        Assert.Contains(sv.Paragraphs, p => p.Text.Contains("Tabellcell", StringComparison.Ordinal));
        Assert.Equal(ReaderLanguage.English, en.DetectedLanguage);
        Assert.True(en.Sentences.Count >= 3);
    }
}
