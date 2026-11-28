namespace Reader.Core;

/// <summary>
/// Tells English from Swedish with a simple local method: words containing å, ä or ö and
/// Swedish stop words count for Swedish, English stop words count for English.
/// Returns English when there is too little evidence either way.
/// </summary>
public sealed class LanguageDetector
{
    /// <summary>The detector looks at no more than this many characters from the start of the text.</summary>
    public const int MaxSampleLength = 20_000;

    /// <summary>Below this combined score the text is treated as English.</summary>
    private const int MinEvidence = 3;

    private static readonly HashSet<string> SwedishStopWords = new(StringComparer.Ordinal)
    {
        "och", "att", "det", "som", "en", "ett", "är", "på", "för", "med", "har", "inte", "av", "till", "den", "jag",
        "var", "men", "så", "de", "vi", "eller", "från", "också", "när", "hur", "efter", "vid", "sig", "han", "hon",
        "om", "kan", "ska", "skulle", "detta", "denna", "dessa", "vara", "blir", "blev", "sedan", "mycket", "alla",
        "nu", "här", "där", "vad", "vem", "eftersom", "utan", "mellan", "hade", "även", "bara", "något",
    };

    private static readonly HashSet<string> EnglishStopWords = new(StringComparer.Ordinal)
    {
        "the", "and", "of", "to", "is", "in", "that", "it", "for", "was", "on", "are", "with", "as", "be", "this",
        "by", "have", "not", "at", "from", "or", "an", "but", "which", "you", "they", "we", "he", "she", "his",
        "her", "were", "been", "has", "had", "would", "could", "should", "will", "there", "their", "what", "when",
        "who", "all", "one", "about", "into", "than", "then", "these", "those", "some", "only", "also", "very",
    };

    /// <summary>Detects whether the text is English or Swedish.</summary>
    /// <param name="text">Any amount of text; only the first <see cref="MaxSampleLength"/> characters are used.</param>
    public ReaderLanguage Detect(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        var sample = text.Length > MaxSampleLength ? text[..MaxSampleLength] : text;
        var swedish = 0;
        var english = 0;
        foreach (var word in Words(sample))
        {
            if (SwedishStopWords.Contains(word) || word.AsSpan().IndexOfAny("åäö") >= 0)
            {
                swedish++;
            }

            if (EnglishStopWords.Contains(word))
            {
                english++;
            }
        }

        if (swedish + english < MinEvidence)
        {
            return ReaderLanguage.English;
        }

        return swedish > english ? ReaderLanguage.Swedish : ReaderLanguage.English;
    }

    private static IEnumerable<string> Words(string text)
    {
        var start = -1;
        for (var i = 0; i <= text.Length; i++)
        {
            var isLetter = i < text.Length && char.IsLetter(text[i]);
            if (isLetter && start < 0)
            {
                start = i;
            }
            else if (!isLetter && start >= 0)
            {
                yield return text[start..i].ToLowerInvariant();
                start = -1;
            }
        }
    }
}
