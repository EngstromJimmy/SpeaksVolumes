namespace Reader.Core.Tests;

public class ReaderDocumentTests
{
    [Fact]
    public void No_pages_give_an_empty_document()
    {
        Assert.True(ReaderDocument.FromPages([]).IsEmpty);
        Assert.True(ReaderDocument.FromPages([[], []]).IsEmpty);
        Assert.Same(ReaderDocument.Empty, ReaderDocument.FromPages([["", " "]]));
    }

    [Fact]
    public void Sentences_get_global_indexes_across_paragraphs()
    {
        var document = ReaderDocument.FromPages([["Ett. Två.", "", "Tre. Fyra."]]);

        Assert.Equal(2, document.Paragraphs.Count);
        Assert.Equal([0, 1, 2, 3], document.Sentences.Select(s => s.Index));
        Assert.Equal([0, 0, 1, 1], document.Sentences.Select(s => s.ParagraphIndex));
        Assert.Equal(["Tre.", "Fyra."], document.Paragraphs[1].Sentences.Select(s => s.Text));
        Assert.Same(document.Sentences[2], document.Paragraphs[1].Sentences[0]);
    }

    [Fact]
    public void Language_is_detected_for_the_document()
    {
        var swedish = ReaderDocument.FromPages([["Det här är en text på svenska och den är ganska kort."]]);
        var english = ReaderDocument.FromPages([["This is a short text in English and it is quite short."]]);

        Assert.Equal(ReaderLanguage.Swedish, swedish.DetectedLanguage);
        Assert.Equal(ReaderLanguage.English, english.DetectedLanguage);
    }

    [Fact]
    public void Words_are_addressable_by_sentence_and_index()
    {
        var document = ReaderDocument.FromPages([["Första meningen här. Andra meningen där."]]);

        Assert.Equal("där.", document.Sentences[1].Words[2].Text);
    }
}
