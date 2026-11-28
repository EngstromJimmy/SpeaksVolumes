using System.Globalization;

namespace Reader.Core;

/// <summary>
/// Bionic text: the start of each word is set in bold, so the eye has a fixed point to land on.
/// </summary>
public static class BionicText
{
    /// <summary>
    /// How many characters at the start of <paramref name="word"/> to set in bold. The count covers any
    /// punctuation before the first letter. It is 0 for a word that does not start with a letter of an
    /// alphabet written as separate letters (numbers, symbols, Arabic, Chinese and so on).
    /// </summary>
    /// <param name="word">One word as <see cref="ReaderWord.Text"/> holds it, punctuation included.</param>
    public static int BoldLength(string word)
    {
        var start = 0;
        while (start < word.Length && !char.IsLetterOrDigit(word[start]))
        {
            start++;
        }

        if (start == word.Length || !IsSeparateLetter(word[start]))
        {
            return 0;
        }

        // The first run of letters: "don't" counts as one run, "well-known" stops at the hyphen.
        var letters = 0;
        for (var i = start; i < word.Length; i++)
        {
            var c = word[i];
            if (IsSeparateLetter(c))
            {
                letters++;
            }
            else if (!IsMark(c) && !(IsApostrophe(c) && i + 1 < word.Length && IsSeparateLetter(word[i + 1])))
            {
                break;
            }
        }

        var bold = letters <= 3 ? 1 : (letters + 1) / 2;
        var end = start;
        while (bold > 0)
        {
            if (IsSeparateLetter(word[end]))
            {
                bold--;
            }

            end++;
        }

        // Accents written as separate characters stay with their letter.
        while (end < word.Length && IsMark(word[end]))
        {
            end++;
        }

        return end;
    }

    /// <summary>Latin, Greek, Cyrillic, Armenian and Georgian letters: scripts where part of a word can be bold.</summary>
    private static bool IsSeparateLetter(char c)
        => char.IsLetter(c) && (c < '֐' || c is (>= 'Ⴀ' and <= 'ჿ') or (>= 'Ḁ' and <= '῿'));

    private static bool IsApostrophe(char c) => c is '\'' or '’';

    private static bool IsMark(char c)
        => char.GetUnicodeCategory(c) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark;
}
