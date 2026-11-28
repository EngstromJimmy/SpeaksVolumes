using System.Text.Json;

namespace Reader.Core.Tests;

/// <summary>
/// Runs the cleaning pipeline on lines that PDF.js extracted from the real test PDFs
/// (tests/assets/*.lines.json, regenerated with tests/assets/src/extract-lines.mjs)
/// and compares the result with the expected text.
/// </summary>
public class ExtractedPdfTests
{
    private static string[][] LoadLines(string name)
        => JsonSerializer.Deserialize<string[][]>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "assets", $"{name}.lines.json")))!;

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
    [InlineData("english", ReaderLanguage.English)]
    [InlineData("swedish", ReaderLanguage.Swedish)]
    public void Language_is_detected(string name, ReaderLanguage expected)
    {
        Assert.Equal(expected, ReaderDocument.FromPages(LoadLines(name)).DetectedLanguage);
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
        Assert.True(ReaderDocument.FromPages(LoadLines("image-only")).IsEmpty);
    }
}
