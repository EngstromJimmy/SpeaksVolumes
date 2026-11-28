using System.Text;

namespace Reader.Core;

/// <summary>
/// Reads plain text (a .txt file or pasted text) into paragraphs. Bytes are decoded by their
/// byte-order mark (UTF-8, UTF-16 LE or BE); without one as strict UTF-8, and when that fails as
/// Latin-1, so å, ä and ö in old Windows files survive. A blank line ends a paragraph; other line
/// breaks become spaces and hyphenated line breaks are joined (<see cref="TextCleaner.JoinLines"/>).
/// </summary>
public static class PlainTextReader
{
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>Decodes and splits a text file into paragraphs.</summary>
    public static IReadOnlyList<string> Read(ReadOnlySpan<byte> bytes) => Paragraphs(Decode(bytes));

    /// <summary>Decodes text bytes: by BOM, else strict UTF-8, else Latin-1.</summary>
    public static string Decode(ReadOnlySpan<byte> bytes)
    {
        if (bytes.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]))
        {
            return Encoding.UTF8.GetString(bytes[3..]);
        }

        if (bytes.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xFE]))
        {
            return Encoding.Unicode.GetString(bytes[2..]);
        }

        if (bytes.StartsWith((ReadOnlySpan<byte>)[0xFE, 0xFF]))
        {
            return Encoding.BigEndianUnicode.GetString(bytes[2..]);
        }

        try
        {
            return StrictUtf8.GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            return Encoding.Latin1.GetString(bytes);
        }
    }

    /// <summary>Splits text into paragraphs: a blank line ends one, other line breaks (CRLF, LF or CR) become spaces.</summary>
    public static IReadOnlyList<string> Paragraphs(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return TextCleaner.JoinLines(text.ReplaceLineEndings("\n").Split('\n'));
    }
}
