using System.Text;

namespace Reader.Core.Tests;

public class PlainTextReaderTests
{
    private const string Swedish = "Räksmörgås på en blå båt.";

    [Fact]
    public void Utf8_without_a_bom_is_decoded()
        => Assert.Equal(Swedish, PlainTextReader.Decode(new UTF8Encoding(false).GetBytes(Swedish)));

    [Fact]
    public void Utf8_with_a_bom_is_decoded_without_the_bom()
        => Assert.Equal(Swedish, PlainTextReader.Decode([0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes(Swedish)]));

    [Fact]
    public void Utf16_little_and_big_endian_with_a_bom_are_decoded()
    {
        Assert.Equal(Swedish, PlainTextReader.Decode([0xFF, 0xFE, .. Encoding.Unicode.GetBytes(Swedish)]));
        Assert.Equal(Swedish, PlainTextReader.Decode([0xFE, 0xFF, .. Encoding.BigEndianUnicode.GetBytes(Swedish)]));
    }

    [Fact]
    public void Bytes_that_are_not_utf8_fall_back_to_latin1_and_keep_swedish_letters()
    {
        // "åäö ÅÄÖ" as an old Windows (Latin-1 / cp1252) file writes it: E5 E4 F6 20 C5 C4 D6.
        Assert.Equal("åäö ÅÄÖ", PlainTextReader.Decode([0xE5, 0xE4, 0xF6, 0x20, 0xC5, 0xC4, 0xD6]));
    }

    [Fact]
    public void Blank_lines_separate_paragraphs_and_single_line_breaks_become_spaces()
    {
        var text = "First line\nof one paragraph.\n\nSecond paragraph.\n   \nThird\r\nwith CRLF.\r\n\r\nFourth\rwith CR.";

        Assert.Equal(
            ["First line of one paragraph.", "Second paragraph.", "Third with CRLF.", "Fourth with CR."],
            PlainTextReader.Paragraphs(text));
    }

    [Fact]
    public void Hyphenated_line_breaks_are_joined_like_pdf_text_and_compounds_keep_their_hyphen()
    {
        Assert.Equal(["Ett bra exempel på e-post."], PlainTextReader.Paragraphs("Ett bra exem-\npel på e-\npost."));
    }

    [Fact]
    public void Page_number_and_header_rules_do_not_run_for_plain_text()
    {
        var text = "Page 3\n\n2026\n\nPage 3\n\nThe end.";

        var document = ReaderDocument.FromParagraphs(PlainTextReader.Paragraphs(text));

        Assert.Equal(["Page 3", "2026", "Page 3", "The end."], document.Paragraphs.Select(p => p.Text));
    }

    [Fact]
    public void Read_decodes_and_splits_and_an_empty_file_has_no_paragraphs()
    {
        Assert.Equal(["Hej.", "Då."], PlainTextReader.Read(Encoding.UTF8.GetBytes("Hej.\r\n\r\nDå.\r\n")));
        Assert.Empty(PlainTextReader.Read([]));
        Assert.True(ReaderDocument.FromParagraphs(PlainTextReader.Read(Encoding.UTF8.GetBytes(" \n\n "))).IsEmpty);
    }

    [Fact]
    public void The_swedish_text_asset_reads_with_its_letters_and_is_detected_as_swedish()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "assets", "swedish.txt"));

        var document = ReaderDocument.FromParagraphs(PlainTextReader.Read(bytes));

        Assert.Equal(ReaderLanguage.Swedish, document.DetectedLanguage);
        Assert.StartsWith("Högläsning är ett av de äldsta", document.Sentences[0].Text, StringComparison.Ordinal);
    }
}
