namespace Reader.Core.Tests;

/// <summary>
/// Reads the real test PDFs (tests/assets/*.pdf) with <see cref="PdfTextReader"/>, runs the cleaning
/// pipeline on the lines and compares the result with the expected text.
/// </summary>
public class ExtractedPdfTests
{
    private static IReadOnlyList<IReadOnlyList<string>> LoadLines(string name)
        => PdfTextReader.Read(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "assets", $"{name}.pdf")));

    private static string[] LoadExpected(string name)
        => File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "assets", $"{name}.txt")).Where(l => l.Length > 0).ToArray();

    [Theory]
    [InlineData("english")]
    [InlineData("swedish")]
    public void Cleaned_paragraphs_match_the_expected_text(string name)
    {
        var paragraphs = new TextCleaner().Clean(LoadLines(name));

        Assert.Equal(LoadExpected(name), paragraphs);
    }

    [Theory]
    [InlineData("english", "en")]
    [InlineData("swedish", "sv")]
    public void Language_is_detected(string name, string expected)
    {
        Assert.Equal(expected, ReaderDocument.FromPages(LoadLines(name)).DetectedLanguage.Code);
    }

    [Fact]
    public void Swedish_document_keeps_its_letters()
    {
        var text = string.Join(' ', ReaderDocument.FromPages(LoadLines("swedish")).Sentences.Select(s => s.Text));

        Assert.Contains("Åsa, Örjan och Ärlige Älg-Åke gick över ån", text);
        Assert.Contains("ett bra exempel på", text);
        Assert.Contains("som en människa.", text);
    }

    [Fact]
    public void Abbreviations_in_the_test_documents_do_not_split_sentences()
    {
        var sentences = ReaderDocument.FromPages(LoadLines("swedish")).Sentences.Select(s => s.Text).ToArray();

        Assert.Contains("Det är också en hjälp för personer med dyslexi, nedsatt syn m.m.", sentences);
        Assert.Contains("Kl. 14.30 varje fredag läser biblioteket högt för de äldsta.", sentences);
        Assert.Contains(sentences, s => s.StartsWith("Långt innan tryckta böcker", StringComparison.Ordinal) && s.EndsWith("en berättelse.", StringComparison.Ordinal));
    }

    [Fact]
    public void Image_only_pdf_gives_an_empty_document()
    {
        Assert.All(LoadLines("image-only"), Assert.Empty);
        Assert.True(ReaderDocument.FromPages(LoadLines("image-only")).IsEmpty);
    }

    [Fact]
    public void Pages_can_be_read_one_at_a_time_and_only_existing_pages()
    {
        using var stream = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "assets", "english.pdf"));
        using var reader = PdfTextReader.Open(stream);

        Assert.Equal(3, reader.PageCount);
        Assert.Equal(LoadLines("english")[1], reader.ReadPage(2));
        Assert.Throws<ArgumentOutOfRangeException>(() => reader.ReadPage(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => reader.ReadPage(4));
    }

    [Theory]
    [InlineData("")]
    [InlineData("This is not a PDF.")]
    [InlineData("%PDF-1.7 broken after the header")]
    public void A_file_that_is_not_a_readable_pdf_is_refused(string content)
    {
        var error = Assert.Throws<InvalidDataException>(() => PdfTextReader.Read(System.Text.Encoding.ASCII.GetBytes(content)));
        Assert.Equal("This file could not be read as a PDF.", error.Message);
    }
}
