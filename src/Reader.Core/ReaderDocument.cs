namespace Reader.Core;

/// <summary>One word of a sentence: a run of non-whitespace characters, including any punctuation attached to it.</summary>
/// <param name="Index">Position of the word within its sentence, starting at 0.</param>
/// <param name="Text">The word as it appears in the text, for example <c>"exempel,"</c>.</param>
/// <param name="Start">Character offset of the word within <see cref="ReaderSentence.Text"/>.</param>
public sealed record ReaderWord(int Index, string Text, int Start)
{
    /// <summary>Character offset just past the end of the word within the sentence text.</summary>
    public int End => Start + Text.Length;
}

/// <summary>One sentence: the unit that is synthesized and highlighted as a whole.</summary>
/// <param name="Index">Global position of the sentence in the document, starting at 0.</param>
/// <param name="ParagraphIndex">Index of the paragraph the sentence belongs to.</param>
/// <param name="Text">The sentence text, trimmed.</param>
/// <param name="Start">Character offset of the sentence within its paragraph text.</param>
/// <param name="Words">The words of the sentence in reading order.</param>
public sealed record ReaderSentence(int Index, int ParagraphIndex, string Text, int Start, IReadOnlyList<ReaderWord> Words);

/// <summary>One paragraph of cleaned text and the sentences it was split into.</summary>
/// <param name="Index">Position of the paragraph in the document, starting at 0.</param>
/// <param name="Text">The cleaned paragraph text.</param>
/// <param name="Sentences">The sentences of the paragraph in reading order.</param>
public sealed record ReaderParagraph(int Index, string Text, IReadOnlyList<ReaderSentence> Sentences);

/// <summary>
/// A document ready to be read aloud: paragraphs, then sentences with a global index, then words.
/// The UI addresses "sentence N, word M" through <see cref="Sentences"/>.
/// </summary>
public sealed record ReaderDocument
{
    private ReaderDocument(IReadOnlyList<ReaderParagraph> paragraphs, ReaderLanguage detectedLanguage)
    {
        Paragraphs = paragraphs;
        Sentences = paragraphs.SelectMany(p => p.Sentences).ToArray();
        DetectedLanguage = detectedLanguage;
    }

    /// <summary>A document with no text, as produced from a PDF without a text layer.</summary>
    public static ReaderDocument Empty { get; } = new([], ReaderLanguage.English);

    /// <summary>The paragraphs in reading order.</summary>
    public IReadOnlyList<ReaderParagraph> Paragraphs { get; }

    /// <summary>All sentences of all paragraphs; <c>Sentences[n].Index == n</c>.</summary>
    public IReadOnlyList<ReaderSentence> Sentences { get; }

    /// <summary>The language detected from the text; English when there was too little evidence.</summary>
    public ReaderLanguage DetectedLanguage { get; }

    /// <summary>True when the document has no sentences to read.</summary>
    public bool IsEmpty => Sentences.Count == 0;

    /// <summary>Builds a document from paragraphs that are already cleaned.</summary>
    /// <param name="paragraphs">Cleaned paragraph texts in reading order; blank entries are skipped.</param>
    /// <param name="splitter">Splits each paragraph into sentences and words.</param>
    /// <param name="detector">Detects the document language from the whole text.</param>
    public static ReaderDocument Create(IEnumerable<string> paragraphs, SentenceSplitter splitter, LanguageDetector detector)
    {
        ArgumentNullException.ThrowIfNull(paragraphs);
        ArgumentNullException.ThrowIfNull(splitter);
        ArgumentNullException.ThrowIfNull(detector);

        var result = new List<ReaderParagraph>();
        var sentenceIndex = 0;
        foreach (var text in paragraphs.Where(p => !string.IsNullOrWhiteSpace(p)))
        {
            var paragraphIndex = result.Count;
            var sentences = splitter.Split(text)
                .Select(s => s with { Index = sentenceIndex++, ParagraphIndex = paragraphIndex })
                .ToArray();
            if (sentences.Length > 0)
            {
                result.Add(new ReaderParagraph(paragraphIndex, text, sentences));
            }
        }

        if (result.Count == 0)
        {
            return Empty;
        }

        var language = detector.Detect(string.Join('\n', result.Select(p => p.Text)));
        return new ReaderDocument(result, language);
    }

    /// <summary>
    /// Builds a document straight from extracted PDF text: cleans the per-page lines,
    /// splits the paragraphs and detects the language with default settings.
    /// </summary>
    /// <param name="pages">For each page, its text lines top to bottom; an empty line marks a paragraph gap.</param>
    public static ReaderDocument FromPages(IReadOnlyList<IReadOnlyList<string>> pages)
        => Create(new TextCleaner().Clean(pages), new SentenceSplitter(), new LanguageDetector());

    /// <summary>
    /// Builds a document from paragraphs of a source without pages (Word, plain text, pasted text):
    /// no header, footer or page-number rules run. Splits and detects the language with default settings.
    /// </summary>
    /// <param name="paragraphs">Paragraph texts in reading order; blank entries are skipped.</param>
    public static ReaderDocument FromParagraphs(IEnumerable<string> paragraphs)
        => Create(paragraphs, new SentenceSplitter(), new LanguageDetector());
}
