namespace Reader.Core.Tests;

/// <summary>Sentence ends in scripts other than Latin: CJK full stops, Arabic, Urdu, Devanagari and caseless letters.</summary>
public class SentenceSplitterScriptTests
{
    private readonly SentenceSplitter _splitter = new();

    private string[] Split(string text) => _splitter.Split(text).Select(s => s.Text).ToArray();

    [Fact]
    public void Chinese_full_stops_end_sentences_without_a_space_after_them()
    {
        Assert.Equal(["你好。", "再见。"], Split("你好。再见。"));
    }

    [Fact]
    public void Full_width_question_and_exclamation_marks_end_sentences()
    {
        Assert.Equal(["你好吗？", "很好！", "谢谢。"], Split("你好吗？很好！谢谢。"));
        Assert.Equal(["今日は晴れです。", "明日は雨です。"], Split("今日は晴れです。 明日は雨です。"));
    }

    [Fact]
    public void Closing_quotes_after_a_full_stop_stay_with_their_sentence()
    {
        Assert.Equal(["他说：「好。」", "然后走了。"], Split("他说：「好。」然后走了。"));
    }

    [Fact]
    public void Text_after_the_last_full_stop_is_its_own_sentence()
    {
        Assert.Equal(["第一句。", "第二句没有句号"], Split("第一句。第二句没有句号"));
    }

    [Fact]
    public void Arabic_question_mark_and_period_end_sentences_before_caseless_letters()
    {
        Assert.Equal(["كيف حالك؟", "أنا بخير.", "شكرا"], Split("كيف حالك؟ أنا بخير. شكرا"));
    }

    [Fact]
    public void Urdu_full_stop_ends_sentences()
    {
        Assert.Equal(["یہ پہلا جملہ ہے۔", "یہ دوسرا ہے۔"], Split("یہ پہلا جملہ ہے۔ یہ دوسرا ہے۔"));
    }

    [Fact]
    public void Devanagari_danda_ends_sentences()
    {
        Assert.Equal(["यह पहला वाक्य है।", "यह दूसरा है।"], Split("यह पहला वाक्य है। यह दूसरा है।"));
    }

    [Fact]
    public void Georgian_period_followed_by_a_space_ends_the_sentence()
    {
        // Mkhedruli letters are Unicode lowercase, but Georgian has no capitals in running text.
        Assert.Equal(["ეს პირველია.", "ეს მეორეა."], Split("ეს პირველია. ეს მეორეა."));
    }

    [Fact]
    public void Persian_and_Greek_sentences_split_too()
    {
        Assert.Equal(["این جمله اول است.", "این دوم است."], Split("این جمله اول است. این دوم است."));
        Assert.Equal(["Αυτή είναι η πρώτη.", "Αυτή είναι η δεύτερη."], Split("Αυτή είναι η πρώτη. Αυτή είναι η δεύτερη."));
    }

    [Theory]
    [InlineData("Bring fruit, e.g. apples, i.e. something sweet.", 1)]
    [InlineData("wait... and then it stopped.", 1)]
    [InlineData("Vi ses kl. sju i morgon.", 1)]
    [InlineData("The value of pi is 3.14 and e is 2.72.", 1)]
    [InlineData("It rains. Does it? Yes! Fine", 4)]
    [InlineData("Det regnar. Gör det? Ja! Bra.", 4)]
    [InlineData("Hon kom hem 3. Sedan åt hon.", 2)]
    public void English_and_swedish_results_do_not_change(string text, int count)
    {
        Assert.Equal(count, Split(text).Length);
    }

    [Fact]
    public void A_chinese_sentence_without_spaces_has_one_word_and_a_timeline()
    {
        var sentence = Assert.Single(_splitter.Split("今天天气很好。"));

        var word = Assert.Single(sentence.Words);
        Assert.Equal("今天天气很好。", word.Text);
        var timeline = new WordTimingEstimator().Estimate(sentence);
        Assert.Equal(0, timeline.IndexAt(0));
        Assert.Equal(0, timeline.IndexAt(0.99));
    }
}
