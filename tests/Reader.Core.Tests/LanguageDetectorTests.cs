namespace Reader.Core.Tests;

public class LanguageDetectorTests
{
    private readonly LanguageDetector _detector = new();

    [Theory]
    [InlineData("The quick brown fox jumps over the lazy dog and runs into the forest.")]
    [InlineData("It was the best of times, it was the worst of times.")]
    [InlineData("Mr. Åkesson visited the office in Malmö on Monday and stayed for a week.")]
    public void Detects_english(string text)
    {
        Assert.Equal(ReaderLanguage.English, _detector.Detect(text));
    }

    [Theory]
    [InlineData("Det var en gång en flicka som bodde i en liten stuga vid sjön.")]
    [InlineData("Hon gick till affären och köpte bröd, smör och ägg.")]
    [InlineData("Världen är större än vi tror.")]
    [InlineData("Jag har inte tid i dag men kanske i morgon.")]
    public void Detects_swedish(string text)
    {
        Assert.Equal(ReaderLanguage.Swedish, _detector.Detect(text));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("12345 67890")]
    [InlineData("Hello")]
    public void Falls_back_to_english_with_too_little_evidence(string text)
    {
        Assert.Equal(ReaderLanguage.English, _detector.Detect(text));
    }

    [Fact]
    public void Swedish_letters_alone_are_evidence()
    {
        Assert.Equal(ReaderLanguage.Swedish, _detector.Detect("Räksmörgås, blåbär, älg."));
    }
}
