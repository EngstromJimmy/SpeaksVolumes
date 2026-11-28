using Reader.Core;

namespace Reader.Core.Tests;

public class BionicTextTests
{
    [Theory]
    [InlineData("a", "a")]
    [InlineData("to", "t")]
    [InlineData("the", "t")]
    [InlineData("read", "re")]
    [InlineData("texts", "tex")]
    [InlineData("reader", "rea")]
    [InlineData("reading", "read")]
    [InlineData("exempel,", "exem")]
    [InlineData("(hello)", "(hel")]
    [InlineData("“Quoted”", "“Quo")]
    [InlineData("don't", "do")]
    [InlineData("well-known", "we")]
    [InlineData("åäö", "å")]
    [InlineData("läsning", "läsn")]
    [InlineData("Привет", "При")]
    public void Bolds_the_start_of_a_word(string word, string bold)
        => Assert.Equal(bold, word[..BionicText.BoldLength(word)]);

    [Theory]
    [InlineData("")]
    [InlineData("—")]
    [InlineData("...")]
    [InlineData("2024")]
    [InlineData("3rd")]
    [InlineData("مرحبا")]
    [InlineData("你好")]
    public void Leaves_other_words_alone(string word)
        => Assert.Equal(0, BionicText.BoldLength(word));

    [Fact]
    public void Keeps_a_combining_accent_with_its_letter()
    {
        // "e" + combining acute, then "t" + combining dot below + "e": the bold part ends after an accent, not before it.
        const string word = "éṭe";
        Assert.Equal("é", word[..BionicText.BoldLength(word)]);
    }
}
