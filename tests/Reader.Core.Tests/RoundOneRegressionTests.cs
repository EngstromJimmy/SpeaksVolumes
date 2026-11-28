namespace Reader.Core.Tests;

public class RoundOneRegressionTests
{
    [Theory]
    [InlineData("Dr. Åberg met Mr. Smith on 2026-11-28. They left.", "Dr. Åberg met Mr. Smith on 2026-11-28.", "They left.")]
    [InlineData("Hon frågade ”Varför?” Sedan gick hon.", "Hon frågade ”Varför?”", "Sedan gick hon.")]
    [InlineData("Wait... Nothing happened.", "Wait...", "Nothing happened.")]
    public void Sentence_boundaries_keep_dates_abbreviations_and_quotes(string input, string first, string second)
        => Assert.Equal(new[] { first, second }, new SentenceSplitter().Split(input).Select(s => s.Text));

    [Theory]
    [InlineData("THE AND OF IN. Jag har.", ReaderLanguage.English)]
    [InlineData("JAG HAR INTE TID och det kan vi. The end.", ReaderLanguage.Swedish)]
    [InlineData("the and och att", ReaderLanguage.English)]
    [InlineData("jag har inte tid i dag", ReaderLanguage.Swedish)]
    public void Mixed_text_uses_the_stronger_evidence_and_english_for_a_tie(string input, ReaderLanguage expected)
        => Assert.Equal(expected, new LanguageDetector().Detect(input));

    [Fact]
    public void Single_word_owns_the_entire_timeline()
    {
        var timeline = new WordTimingEstimator().Estimate(new[] { "Räksmörgås!" });
        var timing = Assert.Single(timeline.Timings);
        Assert.Equal(0, timing.Start);
        Assert.Equal(1, timing.End);
        Assert.Equal(0, timeline.IndexAt(0));
        Assert.Equal(0, timeline.IndexAt(1));
    }

    [Fact]
    public void Every_internal_boundary_belongs_to_the_following_word()
    {
        var timeline = new WordTimingEstimator().Estimate(new[] { "År", "2026", "kostar", "det", "1", "000,50", "kr." });
        for (var i = 1; i < timeline.Timings.Count; i++)
        {
            var boundary = timeline.Timings[i].Start;
            Assert.Equal(i - 1, timeline.IndexAt(Math.BitDecrement(boundary)));
            Assert.Equal(i, timeline.IndexAt(boundary));
        }
    }

    [Theory]
    [InlineData("s. 1", "s. 2", "s. 3")]
    [InlineData("Sida 1 av 3", "Sida 2 av 3", "Sida 3 av 3")]
    public void Swedish_page_numbers_and_repeated_edges_are_removed(string first, string second, string third)
    {
        var pages = new string[][] {
            ["Rapport", "Första texten.", "Gemensam sidfot", first],
            ["Rapport", "Andra texten.", "Gemensam sidfot", second],
            ["Rapport", "Tredje texten.", "Gemensam sidfot", third]
        };
        Assert.Equal(new[] { "Första texten.", "Andra texten.", "Tredje texten." }, new TextCleaner().Clean(pages));
    }

    [Fact]
    public void One_page_drops_labelled_page_number_and_keeps_year()
        => Assert.Equal(new[] { "Body text. 2026" }, new TextCleaner().Clean(new string[][] { ["Sida 1 av 1", "Body text.", "2026"] }));
}
