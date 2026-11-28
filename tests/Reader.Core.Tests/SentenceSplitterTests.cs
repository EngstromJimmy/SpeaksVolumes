namespace Reader.Core.Tests;

public class SentenceSplitterTests
{
    private readonly SentenceSplitter _splitter = new();

    private string[] Split(string text) => _splitter.Split(text).Select(s => s.Text).ToArray();

    [Fact]
    public void Empty_input_gives_no_sentences()
    {
        Assert.Empty(Split(""));
        Assert.Empty(Split("   "));
    }

    [Fact]
    public void Splits_on_period_question_and_exclamation_marks()
    {
        Assert.Equal(["It rains.", "Does it?", "Yes!", "Fine"], Split("It rains. Does it? Yes! Fine"));
    }

    [Theory]
    [InlineData("Mr. Smith met Dr. Jones and Mrs. Brown.")]
    [InlineData("Bring fruit, e.g. apples, i.e. something sweet.")]
    [InlineData("Apples, pears etc. are sold here.")]
    [InlineData("It was France vs. Spain in the final.")]
    [InlineData("She moved to the U.S. last year.")]
    [InlineData("The book was written by J. K. Rowling in Scotland.")]
    [InlineData("The value of pi is 3.14 and e is 2.72.")]
    [InlineData("Revenue grew to 1,234.56 dollars on 28.11.2026 in total.")]
    [InlineData("Wait... and then it happened.")]
    public void English_sentence_is_not_split(string text)
    {
        Assert.Equal([text], Split(text));
    }

    [Theory]
    [InlineData("Ta med frukt, t.ex. äpplen och päron.")]
    [InlineData("Hon köpte bl.a. bröd och smör.")]
    [InlineData("Det är d.v.s. samma sak som förut.")]
    [InlineData("Vi åt fisk, kött osv. hela veckan.")]
    [InlineData("Vi köpte mjölk, ost m.m. på torget.")]
    [InlineData("Det är en s.k. gråzon i lagen.")]
    [InlineData("Det kostar ca. 300 kronor.")]
    [InlineData("Mötet börjar kl. 14.30 i salen.")]
    [InlineData("Rapporten nr. 5 är klar.")]
    [InlineData("Vi köpte 3 st. äpplen.")]
    [InlineData("Summan blev 1 000,50 kronor för året.")]
    [InlineData("Det hände den 5. maj förra året.")]
    public void Swedish_sentence_is_not_split(string text)
    {
        Assert.Equal([text], Split(text));
    }

    [Fact]
    public void Swedish_text_is_split_into_sentences()
    {
        var result = Split("Hej på dig! Vad gör du i dag? Jag läser en bok om Åsa och Örjan. Den är bra.");

        Assert.Equal(["Hej på dig!", "Vad gör du i dag?", "Jag läser en bok om Åsa och Örjan.", "Den är bra."], result);
    }

    [Fact]
    public void Closing_quote_and_bracket_stay_with_the_sentence()
    {
        Assert.Equal(["He said \"Stop.\"", "Then he left (quickly.)", "End."], Split("He said \"Stop.\" Then he left (quickly.) End."));
        Assert.Equal(["Hon sa ”Nej!”", "Sedan gick hon."], Split("Hon sa ”Nej!” Sedan gick hon."));
    }

    [Fact]
    public void Ellipsis_before_uppercase_ends_sentence()
    {
        Assert.Equal(["I waited…", "Nothing happened."], Split("I waited… Nothing happened."));
    }

    [Fact]
    public void Sentence_ending_with_a_number_is_split()
    {
        Assert.Equal(["The year was 2025.", "Then came 2026."], Split("The year was 2025. Then came 2026."));
    }

    [Fact]
    public void Abbreviation_that_can_end_a_sentence_splits_before_uppercase()
    {
        Assert.Equal(["We sold apples, pears etc.", "Then we left."], Split("We sold apples, pears etc. Then we left."));
    }

    [Fact]
    public void Sentences_carry_offsets_into_the_paragraph()
    {
        const string paragraph = "First one.  Second one.";

        var sentences = _splitter.Split(paragraph);

        Assert.Equal(2, sentences.Count);
        Assert.All(sentences, s => Assert.Equal(s.Text, paragraph.Substring(s.Start, s.Text.Length)));
        Assert.Equal([0, 1], sentences.Select(s => s.Index));
    }

    [Fact]
    public void Words_include_punctuation_and_offsets()
    {
        var sentence = Assert.Single(_splitter.Split("Hej, världen! "));

        Assert.Equal(["Hej,", "världen!"], sentence.Words.Select(w => w.Text));
        Assert.Equal([0, 5], sentence.Words.Select(w => w.Start));
        Assert.All(sentence.Words, w => Assert.Equal(w.Text, sentence.Text[w.Start..w.End]));
    }

    [Fact]
    public void Very_long_sentence_is_broken_at_a_comma()
    {
        var clause = "and this clause goes on for quite a while without any full stop at all";
        var text = string.Join(", ", Enumerable.Repeat(clause, 12)) + ".";

        var sentences = Split(text);

        Assert.True(sentences.Length > 1);
        Assert.All(sentences, s => Assert.True(s.Length <= SentenceSplitter.DefaultMaxSentenceLength, $"Too long: {s.Length}"));
        Assert.All(sentences[..^1], s => Assert.EndsWith(",", s));
        Assert.Equal(text, string.Join(" ", sentences));
    }

    [Fact]
    public void Very_long_sentence_without_commas_is_broken_at_a_space()
    {
        var text = string.Join(" ", Enumerable.Repeat("ord", 300)) + ".";

        var sentences = Split(text);

        Assert.All(sentences, s => Assert.True(s.Length <= SentenceSplitter.DefaultMaxSentenceLength));
        Assert.Equal(text, string.Join(" ", sentences));
    }
}
