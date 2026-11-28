namespace Reader.Core;

/// <summary>The estimated share of a clip in which one word is spoken.</summary>
/// <param name="Start">Start as a fraction of the clip duration, 0..1.</param>
/// <param name="End">End as a fraction of the clip duration, 0..1; equals the next word's start.</param>
public readonly record struct WordTiming(double Start, double End);

/// <summary>Estimated word timings for one sentence clip, in the same order as the sentence words.</summary>
/// <param name="Timings">One timing per word; contiguous, starting at 0 and ending at 1.</param>
public sealed record WordTimeline(IReadOnlyList<WordTiming> Timings)
{
    /// <summary>
    /// The index of the word being spoken at <paramref name="fraction"/> of the clip
    /// (clamped to 0..1), or -1 when there are no words.
    /// </summary>
    public int IndexAt(double fraction)
    {
        if (Timings.Count == 0)
        {
            return -1;
        }

        var f = double.IsNaN(fraction) ? 0 : Math.Clamp(fraction, 0, 1);
        int low = 0, high = Timings.Count - 1;
        while (low < high)
        {
            var mid = (low + high) / 2;
            if (Timings[mid].End > f)
            {
                high = mid;
            }
            else
            {
                low = mid + 1;
            }
        }

        return low;
    }
}

/// <summary>
/// Estimates when each word of a sentence is spoken, because Piper gives no word timings.
/// Each word gets a share of the clip weighted by its letter count, with a minimum per word,
/// digits counted as longer than letters, and an extra pause allowance after , ; : and dashes.
/// Approximate by design.
/// </summary>
public sealed class WordTimingEstimator
{
    /// <summary>Weight of one letter.</summary>
    private const double LetterWeight = 1;

    /// <summary>Weight of one digit: "2026" is spoken as "twenty twenty-six", much longer than four letters.</summary>
    private const double DigitWeight = 3;

    /// <summary>The smallest weight a word with letters or digits gets, so "a" and "I" stay visible.</summary>
    private const double MinWordWeight = 2;

    /// <summary>Extra weight for the short pause after , ; : and sentence-internal dashes.</summary>
    private const double ClausePause = 3;

    /// <summary>Extra weight after a sentence terminator inside the clip (a long sentence part may contain several).</summary>
    private const double SentencePause = 4;

    private static readonly char[] ClosingPunctuation = ['"', '\'', '”', '’', '»', ')', ']'];

    /// <summary>Estimates the timings of the given words.</summary>
    /// <param name="words">The words of one sentence, punctuation included, for example <c>["Hello,", "world."]</c>.</param>
    public WordTimeline Estimate(IReadOnlyList<string> words)
    {
        ArgumentNullException.ThrowIfNull(words);
        if (words.Count == 0)
        {
            return new WordTimeline([]);
        }

        var weights = words.Select((word, index) => Weight(word, isLast: index == words.Count - 1)).ToArray();
        var total = weights.Sum();
        if (total <= 0)
        {
            weights = Enumerable.Repeat(1.0, words.Count).ToArray();
            total = words.Count;
        }

        var timings = new WordTiming[words.Count];
        var cumulative = 0.0;
        for (var i = 0; i < words.Count; i++)
        {
            var start = cumulative / total;
            cumulative += weights[i];
            var end = i == words.Count - 1 ? 1.0 : cumulative / total;
            timings[i] = new WordTiming(start, end);
        }

        return new WordTimeline(timings);
    }

    /// <summary>Estimates the timings of a sentence's words.</summary>
    public WordTimeline Estimate(ReaderSentence sentence)
    {
        ArgumentNullException.ThrowIfNull(sentence);
        return Estimate(sentence.Words.Select(w => w.Text).ToArray());
    }

    private static double Weight(string word, bool isLast)
    {
        var letters = word.Count(char.IsLetter);
        var digits = word.Count(char.IsDigit);
        var spoken = (letters * LetterWeight) + (digits * DigitWeight);
        var weight = spoken > 0 ? Math.Max(spoken, MinWordWeight) : 0;

        var trimmed = word.TrimEnd(ClosingPunctuation);
        if (trimmed.Length == 0 || isLast)
        {
            return weight;
        }

        var last = trimmed[^1];
        if (last is ',' or ';' or ':' or '–' or '—' || (spoken == 0 && last == '-'))
        {
            weight += ClausePause;
        }
        else if (last is '.' or '!' or '?' or '…' && spoken > 0 && !IsAbbreviationLike(trimmed))
        {
            weight += SentencePause;
        }

        return weight;
    }

    /// <summary>"e.g.", "t.ex.", "J.": dots inside or a single letter, not a sentence end.</summary>
    private static bool IsAbbreviationLike(string word)
        => word.Length <= 2 || word[..^1].Contains('.');
}
