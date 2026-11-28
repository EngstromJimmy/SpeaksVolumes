namespace Reader.Core.Tests;

public class WordTimingEstimatorTests
{
    private readonly WordTimingEstimator _estimator = new();

    [Fact]
    public void Empty_sentence_has_no_timings()
    {
        var timeline = _estimator.Estimate(Array.Empty<string>());

        Assert.Empty(timeline.Timings);
        Assert.Equal(-1, timeline.IndexAt(0.5));
    }

    [Theory]
    [InlineData("The quick brown fox jumps over the lazy dog.")]
    [InlineData("Hej, jag heter Åsa – och du?")]
    [InlineData("I a , - …")]
    [InlineData("År 2026 kostade det 1 000,50 kr; sedan: mer.")]
    public void Timings_are_contiguous_monotonic_and_cover_zero_to_one(string sentence)
    {
        var timings = _estimator.Estimate(sentence.Split(' ')).Timings;

        Assert.Equal(0, timings[0].Start);
        Assert.Equal(1, timings[^1].End);
        for (var i = 0; i < timings.Count; i++)
        {
            Assert.True(timings[i].End >= timings[i].Start);
            if (i > 0)
            {
                Assert.Equal(timings[i - 1].End, timings[i].Start);
            }
        }
    }

    [Fact]
    public void Longer_words_get_longer_shares()
    {
        var timings = _estimator.Estimate(["hej", "världsmästerskapen"]).Timings;

        Assert.True(Duration(timings[1]) > 3 * Duration(timings[0]));
    }

    [Fact]
    public void Short_words_get_a_minimum_share()
    {
        var timings = _estimator.Estimate(["I", "am"]).Timings;

        Assert.Equal(Duration(timings[0]), Duration(timings[1]), 6);
    }

    [Fact]
    public void Comma_adds_a_pause_allowance()
    {
        var withComma = _estimator.Estimate(["word,", "word"]).Timings;
        var without = _estimator.Estimate(["word", "word"]).Timings;

        Assert.True(Duration(withComma[0]) > Duration(without[0]));
    }

    [Theory]
    [InlineData("semikolon;")]
    [InlineData("kolon:")]
    [InlineData("tankstreck–")]
    public void Clause_punctuation_adds_a_pause_allowance(string word)
    {
        var bare = word[..^1];
        var with = _estimator.Estimate([word, "x"]).Timings;
        var without = _estimator.Estimate([bare, "x"]).Timings;

        Assert.True(Duration(with[0]) > Duration(without[0]));
    }

    [Fact]
    public void Numbers_weigh_more_than_their_digit_count()
    {
        // "2026" (twenty twenty-six) is spoken for longer than the four-letter word "year".
        var timings = _estimator.Estimate(["2026", "year"]).Timings;

        Assert.True(Duration(timings[0]) > 2 * Duration(timings[1]));
    }

    [Fact]
    public void IndexAt_finds_the_word_for_a_fraction()
    {
        var timeline = _estimator.Estimate(["one", "two", "three"]);

        Assert.Equal(0, timeline.IndexAt(0));
        Assert.Equal(0, timeline.IndexAt(timeline.Timings[0].End - 0.001));
        Assert.Equal(1, timeline.IndexAt(timeline.Timings[1].Start));
        Assert.Equal(2, timeline.IndexAt(0.99));
        Assert.Equal(2, timeline.IndexAt(1));
        Assert.Equal(2, timeline.IndexAt(5));
        Assert.Equal(0, timeline.IndexAt(-1));
        Assert.Equal(0, timeline.IndexAt(double.NaN));
    }

    [Fact]
    public void Estimate_accepts_a_sentence()
    {
        var sentence = Assert.Single(new SentenceSplitter().Split("Hej på dig."));

        var timeline = _estimator.Estimate(sentence);

        Assert.Equal(3, timeline.Timings.Count);
    }

    private static double Duration(WordTiming timing) => timing.End - timing.Start;
}
