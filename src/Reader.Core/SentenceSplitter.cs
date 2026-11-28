namespace Reader.Core;

/// <summary>
/// Splits a paragraph into sentences and words. Tuned for English and Swedish text; also ends
/// sentences at the CJK full stops 。！？ (even with no space after them), the Arabic question mark,
/// the Urdu full stop and the Devanagari danda.
/// Does not split on common abbreviations, initials, decimals or ellipses followed by
/// lowercase text, and breaks very long sentences at a comma or semicolon so that
/// synthesized clips stay short.
/// </summary>
public sealed class SentenceSplitter
{
    /// <summary>The default limit above which a sentence is broken into shorter parts.</summary>
    public const int DefaultMaxSentenceLength = 400;

    /// <summary>Abbreviations that never end a sentence (compared lowercase, with the final period).</summary>
    private static readonly HashSet<string> NonFinalAbbreviations = new(StringComparer.Ordinal)
    {
        // English
        // ("no.", "jul." and "mar." are left out: "no" is a word and "jul" is Swedish for Christmas.)
        "mr.", "mrs.", "ms.", "dr.", "prof.", "st.", "jr.", "sr.", "vs.", "fig.", "approx.", "dept.", "inc.", "ltd.",
        "jan.", "feb.", "apr.", "aug.", "sep.", "sept.", "oct.", "nov.", "dec.",
        // Swedish
        "ca.", "kl.", "nr.", "dvs.", "jfr.", "resp.", "ev.", "inkl.", "exkl.", "tel.", "sid.",
    };

    /// <summary>Abbreviations that may end a sentence: they split only when the next word starts with an uppercase letter.</summary>
    private static readonly HashSet<string> MaybeFinalAbbreviations = new(StringComparer.Ordinal)
    {
        "etc.", "osv.", "o.s.v.", "m.m.", "m.fl.", "usw.",
    };

    private const string Terminators = ".!?…。！？؟۔।॥";

    /// <summary>Terminators that end a sentence whatever follows: CJK text has no spaces and no letter case.</summary>
    private const string FullWidthTerminators = "。！？";

    private const string ClosingPunctuation = "\"'”’»)]}」』）】》〉";
    private const string OpeningPunctuation = "\"'“‘«([{";

    private readonly int _maxSentenceLength;

    /// <summary>Creates a splitter.</summary>
    /// <param name="maxSentenceLength">Sentences longer than this many characters are broken at a comma, semicolon or space.</param>
    public SentenceSplitter(int maxSentenceLength = DefaultMaxSentenceLength)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxSentenceLength, 20);
        _maxSentenceLength = maxSentenceLength;
    }

    /// <summary>
    /// Splits one paragraph into sentences. Each sentence carries its offset in the paragraph and its words;
    /// <see cref="ReaderSentence.Index"/> is the position within this paragraph and
    /// <see cref="ReaderSentence.ParagraphIndex"/> is 0 (<see cref="ReaderDocument"/> renumbers them).
    /// </summary>
    public IReadOnlyList<ReaderSentence> Split(string paragraph)
    {
        ArgumentNullException.ThrowIfNull(paragraph);

        var sentences = new List<ReaderSentence>();
        foreach (var (start, end) in SentenceRanges(paragraph).SelectMany(r => BreakLongRange(paragraph, r)))
        {
            var (trimmedStart, trimmedEnd) = Trim(paragraph, start, end);
            if (trimmedEnd <= trimmedStart)
            {
                continue;
            }

            var text = paragraph[trimmedStart..trimmedEnd];
            sentences.Add(new ReaderSentence(sentences.Count, 0, text, trimmedStart, SplitWords(text)));
        }

        return sentences;
    }

    /// <summary>Splits text into words: runs of non-whitespace characters, punctuation included.</summary>
    public static IReadOnlyList<ReaderWord> SplitWords(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        var words = new List<ReaderWord>();
        var i = 0;
        while (i < text.Length)
        {
            while (i < text.Length && char.IsWhiteSpace(text[i]))
            {
                i++;
            }

            var start = i;
            while (i < text.Length && !char.IsWhiteSpace(text[i]))
            {
                i++;
            }

            if (i > start)
            {
                words.Add(new ReaderWord(words.Count, text[start..i], start));
            }
        }

        return words;
    }

    private static IEnumerable<(int Start, int End)> SentenceRanges(string text)
    {
        var start = 0;
        var i = 0;
        while (i < text.Length)
        {
            if (!Terminators.Contains(text[i]))
            {
                i++;
                continue;
            }

            var terminatorStart = i;
            while (i < text.Length && Terminators.Contains(text[i]))
            {
                i++;
            }

            while (i < text.Length && ClosingPunctuation.Contains(text[i]))
            {
                i++;
            }

            if (text.AsSpan(terminatorStart, i - terminatorStart).IndexOfAny(FullWidthTerminators) >= 0)
            {
                // "你好。再见。": a full-width stop ends the sentence even with no space after it.
                yield return (start, i);
                start = i;
                continue;
            }

            if (i < text.Length && !char.IsWhiteSpace(text[i]))
            {
                // "3.14", "t.ex", "www.example.com": not a boundary.
                continue;
            }

            if (IsBoundary(text, terminatorStart, i))
            {
                yield return (start, i);
                start = i;
            }
        }

        if (start < text.Length)
        {
            yield return (start, text.Length);
        }
    }

    /// <summary>Decides whether the terminator run starting at <paramref name="terminatorStart"/> and ending before <paramref name="end"/> ends a sentence.</summary>
    private static bool IsBoundary(string text, int terminatorStart, int end)
    {
        var next = NextVisibleChar(text, end);
        if (next is null)
        {
            return true;
        }

        var nextChar = next.Value;
        var caseless = IsCaseless(nextChar);
        if (char.IsLower(nextChar) && !caseless)
        {
            // "e.g. this", "kl. sju", "the 3. place", "wait... and": never split before lowercase.
            return false;
        }

        var startsLikeSentence = char.IsUpper(nextChar) || caseless || char.IsDigit(nextChar) || OpeningPunctuation.Contains(nextChar)
                                 || nextChar is '-' or '–' or '—';
        if (!startsLikeSentence)
        {
            return false;
        }

        var terminators = text[terminatorStart..end].TrimEnd(ClosingPunctuation.ToCharArray());
        if (terminators != ".")
        {
            // "?", "!", "?!", "..." or "…" before an uppercase word.
            return true;
        }

        var token = TokenBefore(text, terminatorStart);
        if (token.Length == 0)
        {
            return true;
        }

        if (MaybeFinalAbbreviations.Contains(token))
        {
            return char.IsUpper(nextChar);
        }

        if (NonFinalAbbreviations.Contains(token))
        {
            return false;
        }

        // Initials such as "J." in "J. K. Rowling".
        if (token.Length == 2 && char.IsLetter(token[0]))
        {
            return false;
        }

        // Dotted abbreviations such as "e.g.", "i.e.", "U.S.", "t.ex.", "bl.a.", "d.v.s.", "s.k.".
        if (token[..^1].Contains('.'))
        {
            return false;
        }

        return true;
    }

    /// <summary>
    /// True for letters of scripts without letter case (Arabic, Devanagari, CJK...), whose sentences
    /// cannot start with an uppercase letter. Georgian Mkhedruli counts too: Unicode files it as
    /// lowercase (U+10D0–U+10FF) since capital Mtavruli was added, but running text never uses capitals.
    /// </summary>
    private static bool IsCaseless(char c)
        => char.IsLetter(c) && ((!char.IsUpper(c) && !char.IsLower(c)) || c is >= 'ა' and <= 'ჿ');

    /// <summary>The lowercased word ending with the period at <paramref name="periodIndex"/>, without opening punctuation.</summary>
    private static string TokenBefore(string text, int periodIndex)
    {
        var start = periodIndex;
        while (start > 0 && !char.IsWhiteSpace(text[start - 1]))
        {
            start--;
        }

        while (start < periodIndex && OpeningPunctuation.Contains(text[start]))
        {
            start++;
        }

        return start == periodIndex ? string.Empty : text[start..(periodIndex + 1)].ToLowerInvariant();
    }

    private static char? NextVisibleChar(string text, int index)
    {
        for (var i = index; i < text.Length; i++)
        {
            if (!char.IsWhiteSpace(text[i]))
            {
                return text[i];
            }
        }

        return null;
    }

    private IEnumerable<(int Start, int End)> BreakLongRange(string text, (int Start, int End) range)
    {
        var (start, end) = range;
        while (Trim(text, start, end) is var (s, e) && e - s > _maxSentenceLength)
        {
            var limit = s + _maxSentenceLength;
            var cut = LastBreakBefore(text, s, limit, ",;:") ?? LastBreakBefore(text, s, limit, " ") ?? limit;
            yield return (s, cut);
            start = cut;
        }

        yield return (start, end);
    }

    /// <summary>The index just after the last break character followed by whitespace in the second half of the window, or null.</summary>
    private static int? LastBreakBefore(string text, int start, int limit, string breakChars)
    {
        var minimum = start + ((limit - start) / 2);
        for (var i = limit - 1; i > minimum; i--)
        {
            if (breakChars.Contains(text[i]) && (text[i] == ' ' || (i + 1 < text.Length && char.IsWhiteSpace(text[i + 1]))))
            {
                return i + 1;
            }
        }

        return null;
    }

    private static (int Start, int End) Trim(string text, int start, int end)
    {
        while (start < end && char.IsWhiteSpace(text[start]))
        {
            start++;
        }

        while (end > start && char.IsWhiteSpace(text[end - 1]))
        {
            end--;
        }

        return (start, end);
    }
}
