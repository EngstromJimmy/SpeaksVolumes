namespace Reader.Core;

/// <summary>A language Reader can read aloud, keyed by Piper's language family. Its voices are listed in <see cref="VoiceCatalog"/>.</summary>
/// <param name="Code">Piper's language family code, e.g. "en", "sv", "de"; also used as the HTML lang value.</param>
/// <param name="EnglishName">The language's English name, e.g. "Swedish".</param>
public sealed record ReaderLanguage(string Code, string EnglishName)
{
    /// <summary>English (US and UK voices).</summary>
    public static ReaderLanguage English { get; } = new("en", "English");

    /// <summary>Swedish.</summary>
    public static ReaderLanguage Swedish { get; } = new("sv", "Swedish");

    /// <inheritdoc />
    public override string ToString() => EnglishName;
}
